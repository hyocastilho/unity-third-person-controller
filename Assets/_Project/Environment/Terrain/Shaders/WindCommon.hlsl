#ifndef PROTOTIPOMOVE_WIND_COMMON_INCLUDED
#define PROTOTIPOMOVE_WIND_COMMON_INCLUDED

// ============================================================================
// Global Wind Shader Contract (PrototipoMove | Unity 6 URP 17)
// Set globally via Shader.SetGlobalVector / Shader.SetGlobalTexture by future
// WindZone / Weather controllers. Zeroed by default -> zero wind displacement.
// Intentionally OUTSIDE UnityPerMaterial CBUFFER to preserve SRP Batcher.
// ============================================================================
float4 _GlobalWindDirection;        // xyz: normalized world direction, w: strength (0 = off)
float4 _GlobalWindParams;           // x: wave speed, y: gust strength, z: turbulence/flutter, w: world scale
TEXTURE2D(_GlobalWindGustMap);
SAMPLER(sampler_GlobalWindGustMap);
float4 _GlobalWindGustMap_TexelSize;

float WindHash21(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float WindValueNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);

    float a = WindHash21(i);
    float b = WindHash21(i + float2(1.0, 0.0));
    float c = WindHash21(i + float2(0.0, 1.0));
    float d = WindHash21(i + float2(1.0, 1.0));

    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

float SampleGlobalWindGust(float2 worldXZ, float2 windDirXZ, float worldScale, float waveSpeed, float windTime)
{
    float2 uv = worldXZ * worldScale - windDirXZ * (windTime * waveSpeed * 0.25);

    // If a real gust texture (>= 8px wide) is bound globally, sample it;
    // otherwise fall back cleanly to lightweight procedural value noise.
    float hasGustTex = step(8.0, _GlobalWindGustMap_TexelSize.z);
    float texGust = SAMPLE_TEXTURE2D_LOD(_GlobalWindGustMap, sampler_GlobalWindGustMap, uv, 0.0).r;
    float procGust = WindValueNoise(uv * 2.2) * 0.65 + WindValueNoise(uv * 5.1 + 13.7) * 0.35;

    return lerp(procGust, texGust, hasGustTex);
}

/// Computes world-space arc-bending displacement for foliage vertices.
/// - positionWS: vertex position in world space (before wind)
/// - pivotWS: tuft/instance root position in world space
/// - vertexColor: R = bend mask (0 root -> 1 tip), G = per-blade phase, B = AO, A = flexibility
/// - windMultiplier: per-material scalar multiplier
/// - windTime: time value (_Time.y for current frame, _Time.y - dt for previous frame in MotionVectors)
float3 EvaluateGrassArcWindWS(
    float3 positionWS,
    float3 pivotWS,
    float4 vertexColor,
    float windMultiplier,
    float windTime)
{
    float windStrength = _GlobalWindDirection.w * windMultiplier;

    // Strict zero-wind early out: when global wind strength is 0, displacement is exactly zero.
    if (windStrength <= 0.0001)
    {
        return float3(0.0, 0.0, 0.0);
    }

    float dirLenSq = dot(_GlobalWindDirection.xyz, _GlobalWindDirection.xyz);
    if (dirLenSq <= 1e-6)
    {
        return float3(0.0, 0.0, 0.0);
    }

    float3 windDir = _GlobalWindDirection.xyz * rsqrt(dirLenSq);
    float2 windDirXZ = windDir.xz;
    float xzLenSq = dot(windDirXZ, windDirXZ);
    windDirXZ = (xzLenSq > 1e-6) ? (windDirXZ * rsqrt(xzLenSq)) : float2(1.0, 0.0);
    float2 windPerpXZ = float2(-windDirXZ.y, windDirXZ.x);

    // Sensible fallbacks if only _GlobalWindDirection was set without _GlobalWindParams.
    float waveSpeed = (_GlobalWindParams.x > 0.0001) ? _GlobalWindParams.x : 1.75;
    float gustStrength = (_GlobalWindParams.y > 0.0001) ? _GlobalWindParams.y : 0.70;
    float flutterStrength = (_GlobalWindParams.z > 0.0001) ? _GlobalWindParams.z : 0.22;
    float worldScale = (_GlobalWindParams.w > 0.0001) ? _GlobalWindParams.w : 0.075;

    // Bend mask: quadratic from root (0) to tip (1) + species flexibility in alpha.
    float bendMask = saturate(vertexColor.r);
    float bendWeight = bendMask * bendMask;
    float flexibility = max(vertexColor.a, 0.15);

    // De-synchronize neighboring tufts by combining per-blade phase (G) with world-space hash.
    float tuftHash = WindHash21(floor(pivotWS.xz * 8.0 + 0.5));
    float bladePhase = (vertexColor.g + tuftHash) * 6.2831853;

    // 1. Directional lean + rolling gusts traveling along windDirXZ.
    float gust = SampleGlobalWindGust(positionWS.xz, windDirXZ, worldScale, waveSpeed, windTime);
    float mainWave = sin(windTime * waveSpeed + dot(pivotWS.xz, windDirXZ) * (worldScale * 6.2831853) + tuftHash * 2.5);
    float directionalPush = windStrength * (0.34 + gust * gustStrength * 1.15 + mainWave * 0.36 * gustStrength);

    // 2. High-frequency per-blade flutter (axial + lateral micro-turbulence).
    float flutterPhase = windTime * (waveSpeed * 2.85) + bladePhase;
    float flutterLateral = sin(flutterPhase) * windStrength * flutterStrength * 0.34;
    float flutterAxial = cos(flutterPhase * 1.37 + 0.8) * windStrength * flutterStrength * 0.24;

    // Blade height above root pivot drives true arc radius.
    float bladeHeight = max(positionWS.y - pivotWS.y, 0.001);

    float2 rawHorizDisp =
        windDirXZ * ((directionalPush + flutterAxial) * bendWeight * flexibility * bladeHeight) +
        windPerpXZ * (flutterLateral * bendWeight * flexibility * bladeHeight);

    // Soft-clamp horizontal travel to <= 85% of blade height so extreme wind bends cleanly
    // without stretching or inverting the blade into the terrain.
    float horizDist = length(rawHorizDisp);
    float maxHoriz = bladeHeight * 0.85;
    float clampedDist = (horizDist > 1e-5) ? (maxHoriz * (horizDist / (horizDist + maxHoriz))) : 0.0;
    float2 finalHorizDisp = (horizDist > 1e-5) ? (rawHorizDisp * (clampedDist / horizDist)) : float2(0.0, 0.0);

    // Geometric Arc Bending: preserve blade length L = bladeHeight -> deltaY = -(L - sqrt(L^2 - d^2)).
    float arcY = sqrt(max(bladeHeight * bladeHeight - clampedDist * clampedDist, 0.0));
    float deltaY = -(bladeHeight - arcY);

    return float3(finalHorizDisp.x, deltaY, finalHorizDisp.y);
}

#endif // PROTOTIPOMOVE_WIND_COMMON_INCLUDED
