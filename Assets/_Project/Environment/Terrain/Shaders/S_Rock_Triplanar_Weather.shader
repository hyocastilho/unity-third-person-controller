Shader "PrototipoMove/Environment/RockTriplanarWeather"
{
    Properties
    {
        [Header(Triplanar Rock PBR)]
        _BaseMap ("Rock Albedo (Tileable)", 2D) = "gray" {}
        [Normal] _BumpMap ("Rock Normal (Tileable)", 2D) = "bump" {}
        _MaskMap ("Rock Mask (R=Met G=AO B=Height A=Smooth)", 2D) = "white" {}
        _BaseColor ("Rock Tint", Color) = (0.86, 0.84, 0.80, 1)
        _TriplanarScale ("Triplanar World Scale", Range(0.05, 1.5)) = 0.28
        _DetailScale ("Macro Variation Scale", Range(0.01, 0.4)) = 0.075
        _BumpScale ("Normal Strength", Range(0, 2.5)) = 1.35
        _SmoothnessScale ("Smoothness Multiplier", Range(0, 1.5)) = 0.85
        _TriplanarSharpness ("Triplanar Blend Sharpness", Range(1, 12)) = 5.0

        [Header(Sculpted Edge Wear and AO)]
        _EdgeWearColor ("Edge Wear Tint", Color) = (0.92, 0.90, 0.84, 1)
        _EdgeWearStrength ("Edge Wear Strength (Vertex R)", Range(0, 1)) = 0.35
        _CreviceAOStrength ("Crevice AO Strength (Vertex G)", Range(0, 1)) = 0.72
        _GroundBlendStrength ("Base Grounding Darkness (Vertex B)", Range(0, 1)) = 0.48
        _GroundTint ("Base Ground Tint", Color) = (0.18, 0.17, 0.13, 1)

        [Header(World Up Moss)]
        _MossColor ("Top Moss Color", Color) = (0.15, 0.18, 0.085, 1)
        _MossAmount ("Moss Coverage", Range(0, 1)) = 0.52
        _MossSlopeMin ("Moss Min Up Normal", Range(0.2, 0.95)) = 0.58
        _MossSlopeSharpness ("Moss Edge Sharpness", Range(0.02, 0.4)) = 0.18
        _MossNoiseScale ("Moss Patch World Scale", Range(0.05, 1.5)) = 0.32
        _MossSmoothness ("Moss Smoothness", Range(0, 0.6)) = 0.14
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
            "UniversalMaterialType" = "Lit"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "WeatherCommon.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);
        SAMPLER(sampler_BumpMap);
        TEXTURE2D(_MaskMap);
        SAMPLER(sampler_MaskMap);

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            float _TriplanarScale;
            float _DetailScale;
            half _BumpScale;
            half _SmoothnessScale;
            half _TriplanarSharpness;
            half4 _EdgeWearColor;
            half _EdgeWearStrength;
            half _CreviceAOStrength;
            half _GroundBlendStrength;
            half4 _GroundTint;
            half4 _MossColor;
            half _MossAmount;
            half _MossSlopeMin;
            half _MossSlopeSharpness;
            float _MossNoiseScale;
            half _MossSmoothness;
        CBUFFER_END
        ENDHLSL

        // ====================================================================
        // Pass 1: UniversalForward (Triplanar PBR + Moss + Weather Wetness)
        // ====================================================================
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex RockVert
            #pragma fragment RockFrag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float4 color      : TEXCOORD2;
                float  fogFactor  : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings RockVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(input.normalOS));
                output.color = input.color;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half3 BlendTriplanarNormalWS(float3 worldPos, half3 geomNormalWS, half3 weights, float scale, half bumpScale)
            {
                float2 uvX = worldPos.zy * scale;
                float2 uvY = worldPos.xz * scale;
                float2 uvZ = worldPos.xy * scale;

                half3 tX = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvX), bumpScale);
                half3 tY = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvY), bumpScale);
                half3 tZ = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvZ), bumpScale);

                // Whiteout / Swizzle triplanar normal blend in world space.
                half3 axisSign = geomNormalWS < 0.0h ? -1.0h : 1.0h;
                tX.z *= axisSign.x;
                tY.z *= axisSign.y;
                tZ.z *= axisSign.z;

                half3 nX = half3(tX.z + geomNormalWS.x, tX.y + geomNormalWS.y, tX.x + geomNormalWS.z);
                half3 nY = half3(tY.x + geomNormalWS.x, tY.z + geomNormalWS.y, tY.y + geomNormalWS.z);
                half3 nZ = half3(tZ.x + geomNormalWS.x, tZ.y + geomNormalWS.y, tZ.z + geomNormalWS.z);

                return normalize(nX * weights.x + nY * weights.y + nZ * weights.z);
            }

            half4 RockFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 geomNormalWS = NormalizeNormalPerPixel(input.normalWS);

                // Triplanar blend weights from world-space geometric normal.
                half3 blendW = pow(abs(geomNormalWS), _TriplanarSharpness);
                blendW /= max(dot(blendW, half3(1.0h, 1.0h, 1.0h)), 1e-4h);

                float2 uvX = input.positionWS.zy * _TriplanarScale;
                float2 uvY = input.positionWS.xz * _TriplanarScale;
                float2 uvZ = input.positionWS.xy * _TriplanarScale;

                // 1. Albedo & MaskMap triplanar samples (zero UV distortion under any non-uniform scale).
                half3 colX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX).rgb;
                half3 colY = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY).rgb;
                half3 colZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ).rgb;
                half3 rockAlbedo = (colX * blendW.x + colY * blendW.y + colZ * blendW.z) * _BaseColor.rgb;

                half4 maskX = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uvX);
                half4 maskY = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uvY);
                half4 maskZ = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uvZ);
                half4 rockMask = maskX * blendW.x + maskY * blendW.y + maskZ * blendW.z;

                half3 normalWS = BlendTriplanarNormalWS(input.positionWS, geomNormalWS, blendW, _TriplanarScale, _BumpScale);

                // 2. Macro world-space geological color breakup (prevents visible tiling on large cliffs).
                float macroNoise = WeatherValueNoise(input.positionWS.xz * _DetailScale + input.positionWS.y * 0.12);
                float strataNoise = WeatherValueNoise(float2(input.positionWS.x * 0.14 + input.positionWS.z * 0.11, input.positionWS.y * 0.65));
                half macroMod = lerp(0.84h, 1.14h, (half)(macroNoise * 0.65 + strataNoise * 0.35));
                rockAlbedo *= macroMod;

                // 3. Sculpted Vertex Color shading: R = Edge Wear, G = Crevice AO, B = Base Grounding.
                //    Graceful fallback if vertex colors are absent (default white).
                half edgeWear = saturate(input.color.r);
                half creviceAO = lerp(1.0h, saturate(input.color.g), _CreviceAOStrength);
                half groundMask = 1.0h - saturate(input.color.b);

                rockAlbedo = lerp(rockAlbedo, rockAlbedo * _EdgeWearColor.rgb * 1.28h, edgeWear * _EdgeWearStrength * rockMask.b);
                rockAlbedo = lerp(rockAlbedo, rockAlbedo * _GroundTint.rgb * 2.2h, groundMask * _GroundBlendStrength);

                half occlusion = saturate(creviceAO * lerp(1.0h, rockMask.g, 0.70h));
                half smoothness = saturate(rockMask.a * _SmoothnessScale);

                // 4. World-Up Moss accumulation on upward-facing ledges & crevices.
                half mossNoise = (half)WeatherValueNoise(input.positionWS.xz * _MossNoiseScale + float2(4.2, 9.7));
                half upFactor = saturate(normalWS.y * 0.72h + geomNormalWS.y * 0.28h);
                half mossThreshold = _MossSlopeMin + (mossNoise - 0.5h) * 0.28h - (1.0h - rockMask.b) * 0.10h;
                half mossMask = smoothstep(mossThreshold, mossThreshold + max(_MossSlopeSharpness, 0.02h), upFactor)
                              * _MossAmount
                              * saturate(0.55h + mossNoise * 0.65h);

                half3 mossVariation = _MossColor.rgb * lerp(0.82h, 1.18h, mossNoise);
                half3 albedo = lerp(rockAlbedo, mossVariation, mossMask);
                smoothness = lerp(smoothness, _MossSmoothness, mossMask);

                // 5. Dynamic Rain Wetness from WeatherCommon.hlsl (zero-cost early out when dry).
                half wetness = GetGlobalWetness();
                if (wetness > 0.001h)
                {
                    half skyExposure = saturate(geomNormalWS.y * 0.65h + 0.45h);
                    half rockWet = wetness * skyExposure;

                    // Porous darkening of wet stone & moss.
                    albedo *= lerp(1.0h, 0.48h, saturate(rockWet * 0.92h));

                    // Wet specular sheen: stronger on upward-facing stone, softer on moss.
                    half wetSmoothTarget = lerp(0.76h, 0.46h, mossMask);
                    smoothness = lerp(smoothness, max(smoothness, wetSmoothTarget), saturate(rockWet * (0.65h + 0.35h * rockMask.b)));

                    // Subtle raindrop ripple sheen on flat horizontal rock tops close to camera.
                    half flatTop = smoothstep(0.84h, 0.97h, geomNormalWS.y) * (1.0h - mossMask * 0.75h);
                    if (flatTop > 0.05h)
                    {
                        float camDist = distance(_WorldSpaceCameraPos.xyz, input.positionWS);
                        half3 ripple = ComputeRainRippleNormalOffsetWS(input.positionWS.xz, camDist, GetGlobalRainIntensity(), saturate((half)_GlobalWeatherParams.w));
                        normalWS = normalize(normalWS + ripple * (flatTop * wetness * 0.65h));
                    }
                }

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor);
                inputData.bakedGI = SampleSH(inputData.normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1.0h, 1.0h, 1.0h, 1.0h);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = 0.0h;
                surfaceData.specular = half3(0.0h, 0.0h, 0.0h);
                surfaceData.smoothness = smoothness;
                surfaceData.normalTS = half3(0.0h, 0.0h, 1.0h);
                surfaceData.occlusion = occlusion;
                surfaceData.emission = half3(0.0h, 0.0h, 0.0h);
                surfaceData.alpha = 1.0h;

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return color;
            }
            ENDHLSL
        }

        // ====================================================================
        // Pass 2: ShadowCaster
        // ====================================================================
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShadowPassVertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                output.positionCS = positionCS;
                return output;
            }

            half4 ShadowPassFragment(Varyings input) : SV_TARGET
            {
                return 0;
            }
            ENDHLSL
        }

        // ====================================================================
        // Pass 3: DepthOnly
        // ====================================================================
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthOnlyVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half DepthOnlyFragment(Varyings input) : SV_TARGET
            {
                return input.positionCS.z;
            }
            ENDHLSL
        }

        // ====================================================================
        // Pass 4: DepthNormals (for SSAO)
        // ====================================================================
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthNormalsVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(input.normalOS));
                return output;
            }

            void DepthNormalsFragment(
                Varyings input,
                out half4 outNormalWS : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
                #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                outNormalWS = half4(PackNormalWSToTexture(NormalizeNormalPerPixel(input.normalWS)), 0.0h);
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
