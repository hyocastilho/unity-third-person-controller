#ifndef PROTOTIPOMOVE_WEATHER_COMMON_INCLUDED
#define PROTOTIPOMOVE_WEATHER_COMMON_INCLUDED

// ============================================================================
// Global Weather & Wetness Shader Contract (PrototipoMove | Unity 6 URP 17)
// Set globally via Shader.SetGlobalVector by Weather/Climate controllers.
// Zeroed by default -> zero wetness, zero puddles, zero ripples when dry.
// Intentionally OUTSIDE UnityPerMaterial CBUFFER to preserve SRP Batcher.
// ============================================================================
float4 _GlobalWeatherParams; // x: wetness (0..1), y: rainIntensity (0..1), z: puddleLevel (0..1), w: rippleStrength (0..1)

half GetGlobalWetness()
{
    return saturate((half)_GlobalWeatherParams.x);
}

half GetGlobalRainIntensity()
{
    return saturate((half)_GlobalWeatherParams.y);
}

float WeatherHash21(float2 p)
{
    p = frac(p * float2(127.1, 311.7));
    p += dot(p, p + 34.5);
    return frac(p.x * p.y);
}

float2 WeatherHash22(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.xx + p3.yz) * p3.zy);
}

float WeatherValueNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);

    float a = WeatherHash21(i);
    float b = WeatherHash21(i + float2(1.0, 0.0));
    float c = WeatherHash21(i + float2(0.0, 1.0));
    float d = WeatherHash21(i + float2(1.0, 1.0));

    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// Single tiled layer of expanding circular raindrop ripples in World XZ.
float2 EvaluateRippleLayer(float2 uv, float time)
{
    float2 cell = floor(uv);
    float2 local = frac(uv);

    float2 rnd = WeatherHash22(cell);
    float2 center = lerp(float2(0.22, 0.22), float2(0.78, 0.78), rnd);

    float t = frac(time + WeatherHash21(cell + 17.3));
    float2 delta = local - center;
    float dist = length(delta);

    float radius = t * 0.48;
    float ringDist = dist - radius;
    float band = exp(-ringDist * ringDist * 140.0);
    float wave = sin(ringDist * 38.0) * band;

    // Fade smoothly in at birth and out before cell wrap.
    float lifeFade = smoothstep(0.0, 0.08, t) * (1.0 - smoothstep(0.35, 1.0, t));
    float2 dir = delta / max(dist, 0.001);

    return dir * (wave * lifeFade);
}

// Lightweight procedural 2-layer raindrop ripple normal perturbation in World Space (zero texture reads).
half3 ComputeRainRippleNormalOffsetWS(float2 worldXZ, half rainIntensity, half rippleStrength)
{
    if (rainIntensity <= 0.001h || rippleStrength <= 0.001h)
    {
        return half3(0.0h, 0.0h, 0.0h);
    }

    float t = _Time.y * (1.15 + rainIntensity * 0.85);
    float2 r0 = EvaluateRippleLayer(worldXZ * 2.15, t);
    float2 r1 = EvaluateRippleLayer(worldXZ * 3.40 + float2(11.7, 5.3), t * 1.23 + 0.37);
    float2 grad = (r0 + r1 * 0.75) * (rainIntensity * rippleStrength * 0.42);

    return half3((half)grad.x, 0.0h, (half)grad.y);
}

/// Applies physically grounded dynamic rain wetness, height-driven road/terrain puddles,
/// porous albedo darkening, and animated raindrop ripples to URP Terrain Lit surfaces.
/// Early-outs with zero visual change when _GlobalWeatherParams.x <= 0.001.
void ApplyTerrainWeatherSurface(
    float3 positionWS,
    half4 splatControl,
    half4 masks[4],
    half4 hasMask,
    inout half3 albedo,
    inout half smoothness,
    inout half3 normalWS)
{
    half wetness = GetGlobalWetness();
    if (wetness <= 0.001h)
    {
        return;
    }

    half rainIntensity = GetGlobalRainIntensity();
    half puddleLevel = (_GlobalWeatherParams.z > 0.001) ? saturate((half)_GlobalWeatherParams.z) : (wetness * 0.58h);
    half rippleStrength = (_GlobalWeatherParams.w > 0.001) ? saturate((half)_GlobalWeatherParams.w) : 0.85h;

    // 1. Surface micro-height: use real MaskMap.b (Height) when present, or organic world-XZ cavity fallback.
    float procCavity = WeatherValueNoise(positionWS.xz * 0.42) * 0.62
                     + WeatherValueNoise(positionWS.xz * 1.35 + 7.1) * 0.38;

    half4 layerHeights = half4(
        lerp((half)procCavity, masks[0].b, hasMask.r),
        lerp((half)procCavity, masks[1].b, hasMask.g),
        lerp((half)procCavity, masks[2].b, hasMask.b),
        lerp((half)procCavity, masks[3].b, hasMask.a));

    half surfaceHeight = dot(splatControl, layerHeights);

    // 2. Macro puddle distribution + layer affinity:
    //    splatControl: R=Grass_Meadow, G=Dirt_Path, B=Moss_Damp, A=Rock_Slope
    //    Dirt roads & damp moss collect deeper reflective puddles; grass stays damp without flooding.
    float macroPuddleNoise = WeatherValueNoise(positionWS.xz * 0.14 + float2(3.7, 9.2));
    half layerPuddleAffinity = saturate(
        splatControl.r * 0.38h +
        splatControl.g * 1.15h +
        splatControl.b * 0.92h +
        splatControl.a * 0.55h);

    // Flat ground collects water; steep slopes drain cleanly.
    half slopeFlatness = smoothstep(0.72h, 0.95h, normalWS.y);

    half effectiveWaterLine = puddleLevel * (0.65h + (half)macroPuddleNoise * 0.55h) * layerPuddleAffinity;
    half puddleMask = smoothstep(effectiveWaterLine + 0.08h, effectiveWaterLine - 0.10h, surfaceHeight)
                    * slopeFlatness
                    * smoothstep(0.18h, 0.55h, wetness);

    // Damp rim surrounding puddles + general rain-soaked soil.
    half dampMask = saturate(wetness * (0.65h + 0.35h * layerPuddleAffinity));

    // 3. Physical porous darkening (wet dirt/stone/moss scatters less diffuse light).
    half porosity = saturate(
        splatControl.r * 0.60h +
        splatControl.g * 1.00h +
        splatControl.b * 0.85h +
        splatControl.a * 0.72h);
    half darkenFactor = lerp(1.0h, 0.48h, saturate(dampMask * porosity + puddleMask * 0.35h));
    albedo *= darkenFactor;

    // 4. Smoothness: damp sheen everywhere + mirror-like water in puddles.
    half dampSmoothness = saturate(max(smoothness, lerp(smoothness, 0.56h, dampMask * 0.75h)));
    smoothness = lerp(dampSmoothness, 0.94h, puddleMask);

    // 5. Flatten puddle normal to horizontal water plane + add expanding raindrop ripples!
    half3 waterNormalWS = half3(0.0h, 1.0h, 0.0h);
    half3 rippleOffset = ComputeRainRippleNormalOffsetWS(positionWS.xz, rainIntensity, rippleStrength);
    waterNormalWS = normalize(waterNormalWS + rippleOffset);

    normalWS = normalize(lerp(normalWS, waterNormalWS, puddleMask * 0.92h));
}

/// Applies subtle wet-blade darkening and specular sheen to foliage when raining.
void ApplyFoliageWeatherSurface(inout half3 albedo, inout half smoothness, half heightMask)
{
    half wetness = GetGlobalWetness();
    if (wetness <= 0.001h)
    {
        return;
    }

    // Wet grass darkens slightly and catches cool sky/sun specular highlights along upper blades.
    albedo *= lerp(1.0h, 0.72h, wetness * 0.85h);
    half wetSheen = lerp(smoothness, max(smoothness, 0.62h), wetness * saturate(0.25h + heightMask * 0.75h));
    smoothness = wetSheen;
}

#endif // PROTOTIPOMOVE_WEATHER_COMMON_INCLUDED
