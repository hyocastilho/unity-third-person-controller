Shader "PrototipoMove/Environment/GrassFoliage"
{
    Properties
    {
        [Header(Surface)]
        _BaseMap ("Albedo (RGB) Alpha (A)", 2D) = "white" {}
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clipping (Herbs / Flowers)", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        _Smoothness ("Smoothness", Range(0, 1)) = 0.16

        [Header(Medieval Color Palette)]
        _RootColor ("Root Color (Fallback)", Color) = (0.10, 0.11, 0.06, 1)
        _MidColor ("Mid Blade Color", Color) = (0.17, 0.21, 0.10, 1)
        _TipColor ("Tip Color", Color) = (0.28, 0.29, 0.14, 1)
        _DryColor ("Dry Patch Color", Color) = (0.31, 0.25, 0.14, 1)
        _DryPatchScale ("Dry Patch World Scale", Float) = 0.075
        _DryPatchAmount ("Dry Patch Amount", Range(0, 1)) = 0.45
        _RootAOStrength ("Root AO Strength (Vertex B)", Range(0, 1)) = 0.72

        [Header(Translucency)]
        _Translucency ("Backlit SSS Translucency", Range(0, 1)) = 0.35
        _TranslucencyColor ("SSS Tint", Color) = (0.55, 0.58, 0.24, 1)

        [Header(Wind and Distance Fade)]
        _WindMultiplier ("Material Wind Multiplier", Range(0, 2)) = 1.0
        _FadeStartDistance ("Distance Fade Start (m)", Float) = 45.0
        _FadeEndDistance ("Distance Fade End (m)", Float) = 60.0

        [Header(Optional Terrain Ground Tint)]
        _TerrainAlbedoMap ("Terrain Macro Albedo (Optional)", 2D) = "black" {}
        _TerrainBounds ("Terrain Bounds (MinX, MinZ, SizeX, SizeZ)", Vector) = (-25, -25, 50, 50)
        _TerrainTintStrength ("Ground Root Tint Strength", Range(0, 1)) = 0.0
        _TerrainTintHeight ("Ground Tint Height Falloff", Range(0.05, 1)) = 0.45
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "WindCommon.hlsl"
        #include "WeatherCommon.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_TerrainAlbedoMap);
        SAMPLER(sampler_TerrainAlbedoMap);
        float4 _TerrainAlbedoMap_TexelSize;

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half _Cutoff;
            half _Smoothness;
            half4 _RootColor;
            half4 _MidColor;
            half4 _TipColor;
            half4 _DryColor;
            float _DryPatchScale;
            half _DryPatchAmount;
            half _RootAOStrength;
            half _Translucency;
            half4 _TranslucencyColor;
            float _WindMultiplier;
            float _FadeStartDistance;
            float _FadeEndDistance;
            float4 _TerrainBounds;
            half _TerrainTintStrength;
            half _TerrainTintHeight;
        CBUFFER_END

        float ComputeGrassDistanceFade(float3 pivotWS)
        {
            float dist = distance(_WorldSpaceCameraPos.xyz, pivotWS);
            float endDist = max(_FadeEndDistance, _FadeStartDistance + 0.01);
            return 1.0 - smoothstep(_FadeStartDistance, endDist, dist);
        }

        // Shared vertex displacement across ForwardLit, DepthOnly, DepthNormals, and MotionVectors.
        float3 ComputeGrassWorldPosition(float3 positionOS, float4 vertexColor, float windTime, out float3 outPivotWS)
        {
            outPivotWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
            float fade = ComputeGrassDistanceFade(outPivotWS);
            if (fade <= 0.001)
            {
                return outPivotWS;
            }

            float3 posWS = TransformObjectToWorld(positionOS);
            posWS = lerp(outPivotWS, posWS, fade);

            float3 windOffset = EvaluateGrassArcWindWS(posWS, outPivotWS, vertexColor, _WindMultiplier, windTime);
            return posWS + windOffset * fade;
        }

        float3 ComputeGrassPrevWorldPosition(float3 positionOS, float4 vertexColor, float prevWindTime)
        {
            float3 prevPivotWS = mul(UNITY_PREV_MATRIX_M, float4(0.0, 0.0, 0.0, 1.0)).xyz;
            float fade = ComputeGrassDistanceFade(prevPivotWS);
            if (fade <= 0.001)
            {
                return prevPivotWS;
            }

            float3 prevPosWS = mul(UNITY_PREV_MATRIX_M, float4(positionOS, 1.0)).xyz;
            prevPosWS = lerp(prevPivotWS, prevPosWS, fade);

            float3 prevWindOffset = EvaluateGrassArcWindWS(prevPosWS, prevPivotWS, vertexColor, _WindMultiplier, prevWindTime);
            return prevPosWS + prevWindOffset * fade;
        }
        ENDHLSL

        // ====================================================================
        // Pass 1: UniversalForward (PBR + Forward+ + Backlit SSS + Ground Tint)
        // ====================================================================
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GrassForwardVert
            #pragma fragment GrassForwardFrag

            #pragma shader_feature_local _ALPHATEST_ON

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
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float4 color      : TEXCOORD3;
                float  fogFactor  : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings GrassForwardVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 pivotWS;
                float3 posWS = ComputeGrassWorldPosition(input.positionOS.xyz, input.color, _Time.y, pivotWS);

                output.positionWS = posWS;
                output.positionCS = TransformWorldToHClip(posWS);
                output.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(input.normalOS));
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.color = input.color;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 GrassForwardFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                #if defined(_ALPHATEST_ON)
                    clip(baseSample.a - _Cutoff);
                #endif

                // Height gradient along blade (VertexColor.r = 0 root -> 1 tip).
                half h = saturate(input.color.r);

                // Macro dry patches + per-blade variation (VertexColor.g).
                float macroNoise = WindValueNoise(input.positionWS.xz * _DryPatchScale);
                float microNoise = WindValueNoise(input.positionWS.xz * 0.85 + 7.3);
                half dryMask = saturate((macroNoise * 0.75 + microNoise * 0.25 - 0.35) * 1.65) * _DryPatchAmount;

                // Optional terrain ground tint near root with clean manual _RootColor fallback.
                half3 rootCol = _RootColor.rgb;
                float hasTerrainTex = step(8.0, _TerrainAlbedoMap_TexelSize.z) * step(0.001, _TerrainTintStrength) * step(0.001, _TerrainBounds.z) * step(0.001, _TerrainBounds.w);
                if (hasTerrainTex > 0.5)
                {
                    float2 terrainUV = saturate((input.positionWS.xz - _TerrainBounds.xy) / max(_TerrainBounds.zw, float2(0.001, 0.001)));
                    half3 groundSample = SAMPLE_TEXTURE2D(_TerrainAlbedoMap, sampler_TerrainAlbedoMap, terrainUV).rgb;
                    rootCol = lerp(rootCol, groundSample * 0.85h, _TerrainTintStrength);
                }

                // 3-stop medieval color ramp: Root -> Mid -> Tip (modulated with dry grass).
                half3 bladeTip = lerp(_TipColor.rgb, _DryColor.rgb, dryMask);
                half3 bladeMid = lerp(_MidColor.rgb, _DryColor.rgb * 0.78h, dryMask * 0.65h);
                half3 lowGrad = lerp(rootCol, bladeMid, saturate(h / max(_TerrainTintHeight, 0.05h)));
                half3 gradColor = lerp(lowGrad, bladeTip, smoothstep(0.32h, 1.0h, h));

                // Subtle per-blade brightness variance from VertexColor.g.
                half bladeVariance = lerp(0.88h, 1.12h, input.color.g);
                half3 albedo = gradColor * baseSample.rgb * bladeVariance;
                half smoothness = _Smoothness * lerp(0.45h, 1.0h, h);

                // Dynamic rain wetness (zero-cost early out when _GlobalWeatherParams.x == 0).
                ApplyFoliageWeatherSurface(albedo, smoothness, h);

                // Root Ambient Occlusion baked in VertexColor.b.
                half vertexAO = lerp(1.0h, saturate(input.color.b), _RootAOStrength);

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = NormalizeNormalPerPixel(input.normalWS);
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
                surfaceData.occlusion = vertexAO;
                surfaceData.emission = half3(0.0h, 0.0h, 0.0h);
                surfaceData.alpha = 1.0h;

                half4 color = UniversalFragmentPBR(inputData, surfaceData);

                // Cheap view-dependent backlit SSS translucency.
                Light mainLight = GetMainLight(inputData.shadowCoord);
                half backLight = saturate(dot(-inputData.viewDirectionWS, mainLight.direction));
                half wrapSun = saturate(dot(inputData.normalWS, mainLight.direction) * 0.5h + 0.5h);
                half sssFactor = (pow(backLight, 3.0h) * 0.85h + wrapSun * 0.15h) * _Translucency * h * vertexAO * mainLight.shadowAttenuation;
                color.rgb += albedo * _TranslucencyColor.rgb * mainLight.color * sssFactor;

                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return color;
            }
            ENDHLSL
        }

        // ====================================================================
        // Pass 2: DepthOnly (Wind-synchronized for Early-Z / Depth Prepass)
        // ====================================================================
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GrassDepthOnlyVert
            #pragma fragment GrassDepthOnlyFrag

            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                #if defined(_ALPHATEST_ON)
                    float2 uv     : TEXCOORD0;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings GrassDepthOnlyVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 pivotWS;
                float3 posWS = ComputeGrassWorldPosition(input.positionOS.xyz, input.color, _Time.y, pivotWS);
                output.positionCS = TransformWorldToHClip(posWS);

                #if defined(_ALPHATEST_ON)
                    output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                #endif
                return output;
            }

            half GrassDepthOnlyFrag(Varyings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                #if defined(_ALPHATEST_ON)
                    half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
                    clip(alpha - _Cutoff);
                #endif
                return input.positionCS.z;
            }
            ENDHLSL
        }

        // ====================================================================
        // Pass 3: DepthNormals (Wind-synchronized for SSAO / Screen-Space FX)
        // ====================================================================
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GrassDepthNormalsVert
            #pragma fragment GrassDepthNormalsFrag

            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                #if defined(_ALPHATEST_ON)
                    float2 uv     : TEXCOORD1;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings GrassDepthNormalsVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 pivotWS;
                float3 posWS = ComputeGrassWorldPosition(input.positionOS.xyz, input.color, _Time.y, pivotWS);
                output.positionCS = TransformWorldToHClip(posWS);
                output.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(input.normalOS));

                #if defined(_ALPHATEST_ON)
                    output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                #endif
                return output;
            }

            void GrassDepthNormalsFrag(
                Varyings input,
                out half4 outNormalWS : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
                #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                #if defined(_ALPHATEST_ON)
                    half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
                    clip(alpha - _Cutoff);
                #endif

                outNormalWS = half4(PackNormalWSToTexture(NormalizeNormalPerPixel(input.normalWS)), 0.0h);

                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }

        // ====================================================================
        // Pass 4: MotionVectors (Wind-synchronized Current vs Previous Frame)
        // Prevents ghosting with TAA, DLSS/FSR/STP upscalers, and Motion Blur.
        // ====================================================================
        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }

            ZWrite On
            ColorMask RG
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GrassMotionVert
            #pragma fragment GrassMotionFrag

            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS                 : SV_POSITION;
                float4 positionCSNoJitter         : POSITION_CS_NO_JITTER;
                float4 previousPositionCSNoJitter : PREV_POSITION_CS_NO_JITTER;
                #if defined(_ALPHATEST_ON)
                    float2 uv                     : TEXCOORD0;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings GrassMotionVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float currentTime = _Time.y;
                float prevTime = currentTime - max(unity_DeltaTime.x, 0.0);

                float3 pivotWS;
                float3 currentPosWS = ComputeGrassWorldPosition(input.positionOS.xyz, input.color, currentTime, pivotWS);
                float3 prevPosWS = ComputeGrassPrevWorldPosition(input.positionOS.xyz, input.color, prevTime);

                output.positionCS = TransformWorldToHClip(currentPosWS);
                output.positionCSNoJitter = mul(_NonJitteredViewProjMatrix, float4(currentPosWS, 1.0));
                output.previousPositionCSNoJitter = mul(_PrevViewProjMatrix, float4(prevPosWS, 1.0));

                #if defined(_ALPHATEST_ON)
                    output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                #endif
                return output;
            }

            float4 GrassMotionFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                #if defined(_ALPHATEST_ON)
                    half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
                    clip(alpha - _Cutoff);
                #endif

                return float4(CalcNdcMotionVectorFromCsPositions(input.positionCSNoJitter, input.previousPositionCSNoJitter), 0.0, 0.0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
