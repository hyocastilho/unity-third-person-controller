Shader "PrototipoMove/Environment/GrassFoliage"
{
    Properties
    {
        _BaseMap ("Albedo (RGB)", 2D) = "white" {}
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        _RootColor ("Root Color (AO)", Color) = (0.09, 0.12, 0.05, 1)
        _TipColor ("Tip Color", Color) = (0.27, 0.34, 0.14, 1)
        _DryColor ("Dry Patch Color", Color) = (0.36, 0.31, 0.15, 1)
        _Translucency ("Backlit Translucency", Range(0, 1)) = 0.35
        _Smoothness ("Smoothness", Range(0, 1)) = 0.18
        _WindSpeed ("Wind Speed", Float) = 1.65
        _WindStrength ("Wind Strength", Float) = 0.09
        _WindFrequency ("Wind World Frequency", Float) = 0.28
        _MacroScale ("Macro Color Scale", Float) = 0.065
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

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float3 positionWS  : TEXCOORD1;
                float3 normalWS    : TEXCOORD2;
                float  fogFactor   : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _RootColor;
                half4 _TipColor;
                half4 _DryColor;
                half _Translucency;
                half _Smoothness;
                float _WindSpeed;
                float _WindStrength;
                float _WindFrequency;
                float _MacroScale;
            CBUFFER_END

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float valueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1, 0));
                float c = hash21(i + float2(0, 1));
                float d = hash21(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);

                float heightMask = saturate(input.uv.y);
                heightMask *= heightMask;
                float gust = valueNoise(posWS.xz * 0.08 + _Time.y * 0.25);
                float phase = _Time.y * _WindSpeed + dot(posWS.xz, float2(_WindFrequency, _WindFrequency * 0.71));
                float amp = _WindStrength * (0.65 + gust * 0.85) * heightMask;
                posWS.x += sin(phase) * amp;
                posWS.z += cos(phase * 0.79 + 1.2) * (amp * 0.65);

                output.positionWS = posWS;
                output.positionHCS = TransformWorldToHClip(posWS);
                float3 nWS = TransformObjectToWorldNormal(input.normalOS);
                output.normalWS = normalize(lerp(nWS, float3(0, 1, 0), 0.75));
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(output.positionHCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float macro = valueNoise(input.positionWS.xz * _MacroScale);
                float micro = valueNoise(input.positionWS.xz * 0.9);
                half3 tipTint = lerp(_TipColor.rgb, _DryColor.rgb, saturate(macro * 0.75 + (micro - 0.5) * 0.2));
                half3 albedo = lerp(_RootColor.rgb, tipTint, pow(saturate(input.uv.y), 0.75));

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = normalize(input.normalWS);
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = input.fogFactor;
                inputData.bakedGI = SampleSH(inputData.normalWS);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = 0.0h;
                surfaceData.specular = half3(0, 0, 0);
                surfaceData.smoothness = _Smoothness;
                surfaceData.normalTS = half3(0, 0, 1);
                surfaceData.occlusion = lerp(0.35h, 1.0h, saturate(input.uv.y));
                surfaceData.alpha = 1.0h;

                half4 color = UniversalFragmentPBR(inputData, surfaceData);

                Light mainLight = GetMainLight(inputData.shadowCoord);
                half backLight = saturate(dot(-inputData.viewDirectionWS, mainLight.direction));
                half sss = pow(backLight, 3.0h) * _Translucency * saturate(input.uv.y) * mainLight.shadowAttenuation;
                color.rgb += albedo * mainLight.color * sss;

                color.rgb = MixFog(color.rgb, input.fogFactor);
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthNormalsPass.hlsl"
            ENDHLSL
        }
    }
}
