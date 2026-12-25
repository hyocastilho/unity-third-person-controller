Shader "PrototipoMove/Environment/UnderwaterFullscreen"
{
    Properties
    {
        _DistortionTex ("Distortion Noise (clouds)", 2D) = "gray" {}
        _FogColor ("Underwater Fog Color", Color) = (0.065, 0.14, 0.12, 1)
        _ShallowTint ("Underwater Shallow Tint", Color) = (0.58, 0.80, 0.74, 1)
        _FogStart ("Underwater Fog Start (m)", Float) = 0.4
        _FogEnd ("Underwater Fog End (m)", Float) = 13.0
        _DistortionStrength ("Lens Distortion Strength", Range(0.0, 0.02)) = 0.0045
        _DistortionSpeed ("Distortion Speed", Range(0.0, 1.0)) = 0.14
        _VignetteStrength ("Underwater Vignette", Range(0.0, 1.0)) = 0.36
        _WaterlineMeniscusColor ("Waterline Meniscus Color", Color) = (0.55, 0.72, 0.66, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "UnderwaterFullscreenPass"
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment UnderwaterFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_DistortionTex);
            SAMPLER(sampler_DistortionTex);

            // Global underwater state updated once per frame by WaterGlobalController
            // _WaterUnderwaterParams: x = activeWeight [0..1], y = waterSurfaceY, z = waveAmp, w = reserved
            float4 _WaterUnderwaterParams;
            float4 _WaterUnderwaterFogColor;
            float4 _WaterUnderwaterFogRange; // x = fogStart, y = fogEnd, z = maxWeight, w = unused

            CBUFFER_START(UnityPerMaterial)
                half4 _FogColor;
                half4 _ShallowTint;
                float _FogStart;
                float _FogEnd;
                float _DistortionStrength;
                float _DistortionSpeed;
                half  _VignetteStrength;
                half4 _WaterlineMeniscusColor;
            CBUFFER_END

            half4 UnderwaterFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;

                float activeWeight = _WaterUnderwaterParams.x;
                if (activeWeight <= 0.001)
                {
                    return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                }

                float waterSurfaceY = _WaterUnderwaterParams.y;
                float waveAmp = _WaterUnderwaterParams.z;

                // ----------------------------------------------------------------
                // 1. Per-Pixel Near-Plane World Y -> Exact Waterline Split!
                //    Even when the camera lens straddles the water surface, every
                //    pixel below the wavy waterline renders underwater (ZERO dry dirt!)
                // ----------------------------------------------------------------
                float3 nearWorldPos = ComputeWorldSpacePosition(uv, UNITY_NEAR_CLIP_VALUE, UNITY_MATRIX_I_VP);

                // Subtle organic wave along the waterline across the camera lens (near-plane metric scale)
                float waveOffset =
                    sin(uv.x * 10.0 + _Time.y * 2.2) * waveAmp +
                    sin(uv.x * 21.0 - _Time.y * 3.4) * (waveAmp * 0.42);
                float localWaterY = waterSurfaceY + waveOffset;

                // Crisp liquid waterline mask: 1.0 below waterline, 0.0 above waterline
                float distBelowWaterline = localWaterY - nearWorldPos.y;
                float pixelSubmerged = smoothstep(-0.0022, 0.0022, distBelowWaterline);

                // Delicate thin wet meniscus glint right where the camera lens cuts the water surface
                float meniscusBand = exp(-pow(distBelowWaterline / 0.0030, 2.0)) * activeWeight;

                float underwaterMask = pixelSubmerged * activeWeight;
                if (underwaterMask <= 0.001 && meniscusBand <= 0.005)
                {
                    return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                }

                // ----------------------------------------------------------------
                // 2. Subtle Animated Underwater Distortion (masked safely at edges & waterline)
                // ----------------------------------------------------------------
                float2 edgeSafe = saturate(min(uv, 1.0 - uv) * 14.0);
                float edgeMask = edgeSafe.x * edgeSafe.y;

                float2 noiseUvA = uv * 1.35 + float2(_Time.y * _DistortionSpeed * 0.35, _Time.y * _DistortionSpeed * 0.22);
                float2 noiseUvB = uv * 2.10 - float2(_Time.y * _DistortionSpeed * 0.25, -_Time.y * _DistortionSpeed * 0.18);
                float nA = SAMPLE_TEXTURE2D(_DistortionTex, sampler_DistortionTex, noiseUvA).r - 0.5;
                float nB = SAMPLE_TEXTURE2D(_DistortionTex, sampler_DistortionTex, noiseUvB).r - 0.5;

                float2 distortOffset = float2(nA, nB) * (_DistortionStrength * underwaterMask * edgeMask);
                float2 sampleUV = saturate(uv + distortOffset);

                half3 dryCol = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
                half3 underwaterScene = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, sampleUV).rgb;

                // ----------------------------------------------------------------
                // 3. Reconstruct True Scene Distance -> Murky Medieval Underwater Depth Fog
                // ----------------------------------------------------------------
                float rawDepth = SampleSceneDepth(sampleUV);
                float linearDist = LinearEyeDepth(rawDepth, _ZBufferParams);

                float fogStart = _WaterUnderwaterFogRange.x > 0.001 ? _WaterUnderwaterFogRange.x : _FogStart;
                float fogEnd = _WaterUnderwaterFogRange.y > 0.001 ? _WaterUnderwaterFogRange.y : _FogEnd;
                half3 fogColor = _WaterUnderwaterFogColor.a > 0.001 ? _WaterUnderwaterFogColor.rgb : _FogColor.rgb;

                // Exponential-style Beer-Lambert absorption so nearby player stays clear while distant lakebed/bridge fades softly
                float normDist = saturate((linearDist - fogStart) / max(0.5, fogEnd - fogStart));
                float fogFactor = 1.0 - exp(-normDist * 2.65);

                // Subtle shallow tint + gentle underwater caustics on submerged geometry (not skybox!)
                half3 tintedUnderwater = underwaterScene * lerp(half3(1, 1, 1), _ShallowTint.rgb, 0.55);

                #if UNITY_REVERSED_Z
                    bool isSky = rawDepth <= 0.0001;
                #else
                    bool isSky = rawDepth >= 0.9999;
                #endif

                if (!isSky && linearDist < fogEnd)
                {
                    float3 worldPos = ComputeWorldSpacePosition(sampleUV, rawDepth, UNITY_MATRIX_I_VP);
                    float depthFromSurface = saturate((waterSurfaceY - worldPos.y) / 3.5);
                    float2 cUv1 = worldPos.xz * 0.35 + float2(_Time.y * 0.06, _Time.y * 0.04);
                    float2 cUv2 = worldPos.xz * 0.48 - float2(_Time.y * 0.05, -_Time.y * 0.07);
                    half c1 = SAMPLE_TEXTURE2D(_DistortionTex, sampler_DistortionTex, cUv1).r;
                    half c2 = SAMPLE_TEXTURE2D(_DistortionTex, sampler_DistortionTex, cUv2).r;
                    half caustic = pow(saturate(c1 * c2 * 2.2), 2.2) * (1.0 - fogFactor) * (1.0 - depthFromSurface * 0.55);
                    tintedUnderwater += half3(0.16, 0.24, 0.20) * caustic;
                }

                half3 foggedUnderwater = lerp(tintedUnderwater, fogColor, fogFactor);

                // Subtle underwater edge vignette
                float2 centered = (uv - 0.5) * 2.0;
                float vig = saturate(dot(centered, centered) * _VignetteStrength);
                foggedUnderwater *= (1.0 - vig * 0.55);

                // Blend seamlessly across the per-pixel wavy waterline + subtle meniscus highlight
                half3 finalCol = lerp(dryCol, foggedUnderwater, underwaterMask);
                finalCol = lerp(finalCol, _WaterlineMeniscusColor.rgb * 0.85, saturate(meniscusBand * 0.55));

                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
