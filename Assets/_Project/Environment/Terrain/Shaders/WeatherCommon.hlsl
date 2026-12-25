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

    float radius = t * 0.46;
    float ringDist = dist - radius;
    // Slightly broader band & smoother wave to prevent sub-pixel specular aliasing.
    float band = exp(-ringDist * ringDist * 90.0);
    float wave = sin(ringDist * 28.0) * band;

    // Fade smoothly in at birth and out before cell wrap.
    float lifeFade = smoothstep(0.0, 0.10, t) * (1.0 - smoothstep(0.35, 1.0, t));
    float2 dir = delta / max(dist, 0.001);

    return dir * (wave * lifeFade);
}

// Distance-culled, screen-derivative anti-aliased raindrop ripple normal perturbation in World Space.
// - Skips all ripple ALU beyond 24m from camera or when rain/ripple/puddle is negligible.
// - Runs secondary high-frequency layer only within 13m for crisp close-ups without distant shimmering.
half3 ComputeRainRippleNormalOffsetWS(float2 worldXZ, float camDist, half rainIntensity, half rippleStrength)
{
    if (rainIntensity <= 0.001h || rippleStrength <= 0.001h || camDist >= 24.0)
    {
        return half3(0.0h, 0.0h, 0.0h);
    }

    // Distance LOD fade: full detail near player, smoothly gone by 24m.
    float distFade = 1.0 - smoothstep(10.0, 24.0, camDist);

    // Analytic screen-space anti-aliasing: damp ripples smoothly when world pixel footprint
    // approaches the ring width (eliminates grazing-angle & mid-range pixelation).
    float2 worldD = fwidth(worldXZ);
    float pixelFootprint = max(worldD.x, worldD.y);
    float aaFade = 1.0 - smoothstep(0.018, 0.075, pixelFootprint);

    float combinedFade = distFade * aaFade;
    if (combinedFade <= 0.005)
    {
        return half3(0.0h, 0.0h, 0.0h);
    }

    float t = _Time.y * (1.10 + rainIntensity * 0.75);
    float2 grad = EvaluateRippleLayer(worldXZ * 1.85, t);

    // Secondary finer ripple layer only close to the camera (< 13m).
    if (camDist < 13.0)
    {
        float detailFade = 1.0 - smoothstep(5.5, 13.0, camDist);
        float2 r1 = EvaluateRippleLayer(worldXZ * 2.95 + float2(11.7, 5.3), t * 1.21 + 0.37);
        grad += r1 * (0.65 * detailFade);
    }

    grad *= (rainIntensity * rippleStrength * 0.36 * combinedFade);
    return half3((half)grad.x, 0.0h, (half)grad.y);
}

/// Applies physically grounded dynamic rain wetness, height-driven road/terrain puddles,
/// porous albedo darkening, and distance-culled anti-aliased raindrop ripples to URP Terrain Lit.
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

    float camDist = distance(_WorldSpaceCameraPos.xyz, positionWS);

    // Layer affinity & porosity (splatControl: R=Grass_Meadow, G=Dirt_Path, B=Moss_Damp, A=Rock_Slope).
    half layerPuddleAffinity = saturate(
        splatControl.r * 0.38h +
        splatControl.g * 1.15h +
        splatControl.b * 0.92h +
        splatControl.a * 0.55h);

    half dampMask = saturate(wetness * (0.65h + 0.35h * layerPuddleAffinity));

    half porosity = saturate(
        splatControl.r * 0.60h +
        splatControl.g * 1.00h +
        splatControl.b * 0.85h +
        splatControl.a * 0.72h);

    // Fast distant path (> 72m): mountains & far horizon are deep in storm fog,
    // so apply cheap porous darkening + damp sheen only and skip all puddle/ripple noise.
    if (camDist >= 72.0)
    {
        albedo *= lerp(1.0h, 0.52h, saturate(dampMask * porosity));
        smoothness = saturate(max(smoothness, lerp(smoothness, 0.48h, dampMask * 0.65h)));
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

    // 2. Macro puddle distribution (fades smoothly 34m -> 72m to avoid distant specular aliasing on hills).
    float macroPuddleNoise = WeatherValueNoise(positionWS.xz * 0.14 + float2(3.7, 9.2));
    half slopeFlatness = smoothstep(0.72h, 0.95h, normalWS.y);
    half puddleDistFade = (half)(1.0 - smoothstep(34.0, 72.0, camDist));

    half effectiveWaterLine = puddleLevel * (0.65h + (half)macroPuddleNoise * 0.55h) * layerPuddleAffinity;
    half puddleMask = smoothstep(effectiveWaterLine + 0.08h, effectiveWaterLine - 0.10h, surfaceHeight)
                    * slopeFlatness
                    * smoothstep(0.18h, 0.55h, wetness)
                    * puddleDistFade;

    // 3. Physical porous darkening (wet dirt/stone/moss scatters less diffuse light).
    half darkenFactor = lerp(1.0h, 0.48h, saturate(dampMask * porosity + puddleMask * 0.35h));
    albedo *= darkenFactor;

    // 4. Smoothness: damp sheen everywhere + mirror-like water in nearby puddles (softened with distance).
    half dampSmoothness = saturate(max(smoothness, lerp(smoothness, 0.54h, dampMask * 0.72h)));
    half targetPuddleSmooth = lerp(0.76h, 0.93h, puddleDistFade);
    smoothness = lerp(dampSmoothness, targetPuddleSmooth, puddleMask);

    // 5. Flatten puddle normal to horizontal water plane + add distance-culled anti-aliased ripples.
    if (puddleMask > 0.02h)
    {
        half3 waterNormalWS = half3(0.0h, 1.0h, 0.0h);
        half3 rippleOffset = ComputeRainRippleNormalOffsetWS(positionWS.xz, camDist, rainIntensity, rippleStrength);
        waterNormalWS = normalize(waterNormalWS + rippleOffset);
        normalWS = normalize(lerp(normalWS, waterNormalWS, puddleMask * 0.92h));
    }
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
