Shader "PrototipoMove/Environment/WaterURP"
{
    Properties
    {
        [Header(Water Mode)]
        [Enum(Lake Calm, 0, Stream Spline Flow, 1)] _FlowMode ("Flow Mode", Float) = 0

        [Header(Colors and Depth Absorption)]
        _ShallowColor ("Shallow Tint", Color) = (0.68, 0.76, 0.69, 1)
        _DeepColor ("Deep Water Color", Color) = (0.065, 0.135, 0.115, 1)
        _UndersideTint ("Underside Sky Window Tint", Color) = (0.45, 0.68, 0.62, 1)
        _OpaqueDepth ("Depth Absorption Distance (m)", Range(0.2, 12.0)) = 2.6
        _EdgeFadeDepth ("Shoreline Edge Softness (m)", Range(0.02, 1.0)) = 0.22

        [Header(Normal Maps and Motion)]
        [Normal] _NormalMap ("Water Normal Map", 2D) = "bump" {}
        _LargeRippleScale ("Large Ripple Scale", Vector) = (0.36, 0.30, 0, 0)
        _SmallRippleScale ("Small Ripple Scale", Vector) = (0.14, 0.26, 0, 0)
        _RippleSpeed ("Ripple Speed (XY=Large, ZW=Small)", Vector) = (-0.07, 0.03, 0.05, -0.05)
        _StreamFlowSpeed ("Stream Flow Speed (Stream Mode)", Range(0.05, 3.0)) = 0.52
        _NormalStrength ("Normal Strength", Range(0.0, 2.0)) = 0.72
        _NormalFadeDistance ("Normal Distance Fade (m)", Range(10.0, 120.0)) = 55.0

        [Header(PBR Reflections and Refraction)]
        _Smoothness ("Water Smoothness", Range(0.2, 0.98)) = 0.89
        _RefractionStrength ("Refraction Strength", Range(0.0, 0.06)) = 0.014
        _SpecularIntensity ("Sun Specular Intensity", Range(0.0, 2.5)) = 1.15
        _ReflectionIntensity ("Reflection Probe Intensity", Range(0.0, 2.0)) = 1.0

        [Header(Shoreline and Current Foam)]
        _FoamMap ("Foam Detail Texture", 2D) = "white" {}
        _FoamColor ("Foam Color", Color) = (0.80, 0.84, 0.79, 1)
        _ShoreFoamDepth ("Shoreline Foam Width (m)", Range(0.0, 1.5)) = 0.36
        _ShoreFoamIntensity ("Shoreline Foam Intensity", Range(0.0, 1.0)) = 0.34
        _FoamScale ("Foam Texture Scale", Range(0.1, 3.0)) = 0.62
        _StreamFoamIntensity ("Stream Current Foam (Stream Mode)", Range(0.0, 1.0)) = 0.26

        [Header(Shader Driven Player Ripples)]
        _InteractorRippleRadius ("Player Ripple Radius (m)", Range(0.5, 5.0)) = 2.6
        _InteractorRippleStrength ("Player Ripple Normal Strength", Range(0.0, 2.0)) = 0.85
        _InteractorFoamStrength ("Player Contact Foam Strength", Range(0.0, 1.0)) = 0.42
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex WaterVert
            #pragma fragment WaterFrag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_NormalMap);
            SAMPLER(sampler_NormalMap);
            TEXTURE2D(_FoamMap);
            SAMPLER(sampler_FoamMap);

            // Global interactor & world-space wave packet ring buffer updated once per frame by WaterGlobalController
            // _WaterInteractorPos: xyz = player world pos, w = surface contact weight [0..1]
            // _WaterInteractorVel: xy = move dir XZ, z = speed (m/s), w = smoothed ripple energy [0..1]
            // _WaterRipples[i]:    xy = world origin XZ, z = age (s), w = initial strength [0..1]
            // _WaterRippleParams[i]: x = wave propagation speed (m/s), y = lifetime (s)
            float4 _WaterInteractorPos;
            float4 _WaterInteractorVel;
            int    _WaterRippleCount;
            float4 _WaterRipples[12];
            float4 _WaterRippleParams[12];

            CBUFFER_START(UnityPerMaterial)
                float  _FlowMode;
                half4  _ShallowColor;
                half4  _DeepColor;
                half4  _UndersideTint;
                float  _OpaqueDepth;
                float  _EdgeFadeDepth;
                float4 _LargeRippleScale;
                float4 _SmallRippleScale;
                float4 _RippleSpeed;
                float  _StreamFlowSpeed;
                half   _NormalStrength;
                float  _NormalFadeDistance;
                half   _Smoothness;
                float  _RefractionStrength;
                half   _SpecularIntensity;
                half   _ReflectionIntensity;
                half4  _FoamColor;
                float  _ShoreFoamDepth;
                half   _ShoreFoamIntensity;
                float  _FoamScale;
                half   _StreamFoamIntensity;
                float  _InteractorRippleRadius;
                half   _InteractorRippleStrength;
                half   _InteractorFoamStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv0        : TEXCOORD0;
                float2 uv1        : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv0        : TEXCOORD2;
                float2 uv1        : TEXCOORD3;
                float4 screenPos  : TEXCOORD4;
                float  fogFactor  : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings WaterVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv0 = input.uv0;
                output.uv1 = input.uv1;
                output.screenPos = ComputeScreenPos(posInputs.positionCS);
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return output;
            }

            float2 SampleNormalXY(float2 uv)
            {
                float3 n = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv));
                return n.xy;
            }

            // Physical linear superposition of independent world-space Gaussian wave packets.
            // Each wave packet stays anchored at its world-space emission point, propagates outward
            // at constant physical speed, broadens via dispersion, and dissipates back to calm water —
            // so new movements NEVER overwrite or reset earlier waves.
            void ComputePlayerInteraction(
                float3 posWS,
                float2 waterNormalNoise,
                out float2 rippleNormalOffset,
                out half contactFoam)
            {
                rippleNormalOffset = 0.0;
                contactFoam = 0.0;

                float2 summedSlope = 0.0;
                float foamWaveAccum = 0.0;
                float noiseWarp = (waterNormalNoise.x + waterNormalNoise.y) * 0.09;

                int count = min(_WaterRippleCount, 12);
                for (int i = 0; i < count; i++)
                {
                    float4 rData = _WaterRipples[i];
                    float strength = rData.w;
                    if (strength <= 0.001)
                        continue;

                    float age = rData.z;
                    float4 rParam = _WaterRippleParams[i];
                    float waveSpeed = max(0.25, rParam.x);
                    float lifetime = max(0.4, rParam.y);
                    if (age >= lifetime)
                        continue;

                    float frontRadius = 0.18 + age * waveSpeed;
                    // Physical dispersion: wave packet widens gently as it travels outward
                    float packetWidth = 0.22 + age * 0.14;
                    float maxReach = frontRadius + packetWidth * 2.8;

                    float2 toPixel = posWS.xz - rData.xy;
                    float distSq = dot(toPixel, toPixel);
                    if (distSq >= maxReach * maxReach)
                        continue;

                    float dist = sqrt(distSq);
                    float2 radialDir = dist > 0.001 ? (toPixel / dist) : float2(0.0, 1.0);

                    // Subtle organic breakup from the water's own normal map
                    float organicDist = dist + noiseWarp;
                    float deltaR = organicDist - frontRadius;

                    // Localized Gaussian wave packet traveling at constant phase velocity (zero phase jumps!)
                    float invW = 1.0 / packetWidth;
                    float gauss = exp(-0.5 * (deltaR * invW) * (deltaR * invW));

                    // Physical wave train inside the packet (constant wavenumber k -> smooth continuous crests)
                    float k = 12.5;
                    float waveSlope = -sin(deltaR * k) * gauss;

                    // Smooth birth fade-in + geometric 2D spreading (1/sqrt(r)) + viscous dissipation to 0
                    float lifeNorm = saturate(age / lifetime);
                    float birthFade = smoothstep(0.0, 0.14, age);
                    float deathFade = (1.0 - lifeNorm) * (1.0 - lifeNorm);
                    float spreading = rsqrt(1.0 + frontRadius * 2.2);
                    float amp = strength * birthFade * deathFade * spreading;

                    summedSlope += radialDir * (waveSlope * amp);

                    // Subtle broken foam highlight only on fresh energetic inner crests
                    foamWaveAccum += saturate(-waveSlope) * amp * (1.0 - lifeNorm) * 0.45;
                }

                // Soft physical slope limiter (tanh) so multiple superposed wakes blend naturally without clipping
                rippleNormalOffset = tanh(summedSlope * (_InteractorRippleStrength * 1.15)) * 0.85;

                // Soft continuous organic foam collar right where the body pierces the water surface
                float contactWeight = _WaterInteractorPos.w;
                float collarMask = 0.0;
                if (contactWeight > 0.001)
                {
                    float2 toBody = posWS.xz - _WaterInteractorPos.xz;
                    float bodyDist = length(toBody) + noiseWarp;
                    float moveEnergy = _WaterInteractorVel.w;
                    collarMask = smoothstep(lerp(0.46, 0.72, moveEnergy), 0.14, bodyDist)
                               * lerp(0.28, 0.92, moveEnergy) * contactWeight;
                }

                float foamSignal = saturate(collarMask + foamWaveAccum * 0.55);
                if (foamSignal > 0.005)
                {
                    float2 foamUv = posWS.xz * (_FoamScale * 1.35) + float2(_Time.y * 0.05, -_Time.y * 0.04);
                    half foamTex = SAMPLE_TEXTURE2D(_FoamMap, sampler_FoamMap, foamUv).r;
                    contactFoam = saturate(foamSignal * foamTex * _InteractorFoamStrength);
                }
            }

            half4 WaterFrag(Varyings input, FRONT_FACE_TYPE frontFace : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                bool isFrontFace = IS_FRONT_VFACE(frontFace, true, false);
                float2 screenUV = input.screenPos.xy / max(input.screenPos.w, 1e-5);

                // Distance fade to eliminate distant normal shimmering (specular aliasing)
                float camDist = distance(_WorldSpaceCameraPos.xyz, input.positionWS);
                float normalDistFade = saturate(1.0 - (camDist / max(10.0, _NormalFadeDistance)));

                // ----------------------------------------------------------------
                // 1. Dual-layer Normal Map + Optional Curved Spline Stream Flow
                // ----------------------------------------------------------------
                float2 nXY = 0.0;
                half streamCurrentFoam = 0.0;
                half streamCapFade = 1.0;

                if (_FlowMode < 0.5)
                {
                    // Lake / Calm River (world-space XZ tiling, zero seam across planes)
                    float2 uvA = input.positionWS.xz * _LargeRippleScale.xy + _Time.y * _RippleSpeed.xy;
                    float2 uvB = input.positionWS.xz * _SmallRippleScale.xy + _Time.y * _RippleSpeed.zw;
                    float2 uvC = input.positionWS.xz * (_SmallRippleScale.xy * 1.85) - _Time.y * (_RippleSpeed.zw * 0.75);

                    float2 nA = SampleNormalXY(uvA);
                    float2 nB = SampleNormalXY(uvB);
                    float2 nC = SampleNormalXY(uvC);
                    nXY = (nA * 0.55 + nB * 0.30 + nC * 0.15);
                }
                else
                {
                    // Curved Spline Stream (shear-free continuous metric advection along UV1):
                    //   uv0.x = [0..1] across banks (used ONLY for ripple/foam intensity, NEVER multiplied by _Time.y!)
                    //   uv0.y = [0..1] normalized along spline (soft start/end cap blend into lake/terrain)
                    //   uv1   = continuous metric coordinates following every curve without stretching
                    float centerMask = pow(saturate(1.0 - abs(input.uv0.x - 0.5) * 2.0), 0.65);

                    // Constant-speed advection guarantees zero UV shearing even after hours of gameplay!
                    float2 uvA = input.uv1 * _LargeRippleScale.xy - float2(0.0, _Time.y * _StreamFlowSpeed);

                    // Rotate second detail layer slightly (~18 deg) so ripples look organic and never striped
                    float2 rotUv1 = float2(
                        input.uv1.x * 0.951 - input.uv1.y * 0.309,
                        input.uv1.x * 0.309 + input.uv1.y * 0.951);
                    float2 uvB = rotUv1 * (_SmallRippleScale.xy * 1.35) - float2(0.0, _Time.y * _StreamFlowSpeed * 1.32);

                    // Third counter-drifting micro-detail layer for crisp turbulent reflections from all angles
                    float2 uvC = input.uv1 * (_SmallRippleScale.xy * 2.15) - float2(_Time.y * 0.04, _Time.y * _StreamFlowSpeed * 0.85);

                    float2 nA = SampleNormalXY(uvA);
                    float2 nB = SampleNormalXY(uvB);
                    float2 nC = SampleNormalXY(uvC);
                    nXY = (nA * 0.50 + nB * 0.32 + nC * 0.18) * lerp(0.72, 1.15, centerMask);

                    // Organic flowing current foam streaks (constant-speed advection -> zero streaking artifacts)
                    float2 foamUvA = input.uv1 * float2(_FoamScale * 0.75, _FoamScale * 0.45) - float2(0.0, _Time.y * _StreamFlowSpeed * 0.95);
                    float2 foamUvB = rotUv1 * float2(_FoamScale * 1.15, _FoamScale * 0.70) - float2(0.0, _Time.y * _StreamFlowSpeed * 1.25) + nXY * 0.10;
                    half fA = SAMPLE_TEXTURE2D(_FoamMap, sampler_FoamMap, foamUvA).r;
                    half fB = SAMPLE_TEXTURE2D(_FoamMap, sampler_FoamMap, foamUvB).r;
                    streamCurrentFoam = saturate((fA * fB * 1.85) * _StreamFoamIntensity * lerp(0.55, 1.15, centerMask));

                    // Smooth feather at start cap and mouth where stream merges seamlessly into the lake
                    streamCapFade = saturate(smoothstep(0.0, 0.04, input.uv0.y) * smoothstep(1.0, 0.84, input.uv0.y));
                }

                // ----------------------------------------------------------------
                // 2. Shader-Driven Player Ripples & Contact Foam (Normal Perturbation!)
                // ----------------------------------------------------------------
                float2 playerRippleN;
                half playerFoam;
                ComputePlayerInteraction(input.positionWS, nXY, playerRippleN, playerFoam);

                float2 finalNormalXY = nXY * (_NormalStrength * normalDistFade) + playerRippleN;
                float3 baseUp = normalize(input.normalWS);
                float3 normalWS = normalize(float3(baseUp.x + finalNormalXY.x, max(0.25, baseUp.y), baseUp.z + finalNormalXY.y));

                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS));

                // ----------------------------------------------------------------
                // 3. UNDERSIDE RENDERING (Snell's Window — when camera is underwater looking UP!)
                // ----------------------------------------------------------------
                if (!isFrontFace)
                {
                    float3 underNormal = -normalWS;
                    float ndotv = saturate(dot(underNormal, viewDirWS));

                    // Snell's Window: overhead cone refracts bright sky/world above; grazing angles reflect rippled dark pond
                    float snellWindow = smoothstep(0.16, 0.54, ndotv);

                    float2 underRefractUV = saturate(screenUV + finalNormalXY * (_RefractionStrength * 2.6));
                    half3 aboveWorldCol = SampleSceneColor(underRefractUV);

                    // Bright refracted window + crisp rippled sunlight glints through the water ceiling
                    half3 windowCol = aboveWorldCol * _UndersideTint.rgb * 1.45;
                    float3 halfVecUnder = normalize(mainLight.direction + viewDirWS);
                    float sunGlint = pow(saturate(dot(normalWS, halfVecUnder)), 72.0) * _SpecularIntensity;
                    float rippleSheen = saturate((finalNormalXY.x - finalNormalXY.y) * 1.6 + 0.35);
                    windowCol += mainLight.color * (sunGlint * 1.15 + rippleSheen * 0.14);

                    // Total internal reflection outside Snell's window shows dark rippled pond surface
                    half3 tirCol = _DeepColor.rgb * (0.85 + rippleSheen * 0.65);
                    half3 underCol = lerp(tirCol, windowCol, snellWindow);

                    return half4(underCol, 0.92 * streamCapFade);
                }

                // ----------------------------------------------------------------
                // 4. TOP SURFACE RENDERING (Depth Absorption + Refraction + Foam + PBR)
                // ----------------------------------------------------------------
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                float surfaceEyeDepth = input.screenPos.w;
                float waterDepth = max(0.0, sceneEyeDepth - surfaceEyeDepth);

                // Safe refraction: reduce refraction near shoreline & reject foreground objects above surface
                float refractMask = saturate(waterDepth / max(0.25, _EdgeFadeDepth * 2.0));
                float2 refractUV = saturate(screenUV + finalNormalXY * (_RefractionStrength * refractMask));
                float refractRawDepth = SampleSceneDepth(refractUV);
                float refractEyeDepth = LinearEyeDepth(refractRawDepth, _ZBufferParams);
                if (refractEyeDepth < surfaceEyeDepth)
                {
                    // Foreground object (e.g. player torso above water) — fall back to unrefracted UV
                    refractUV = screenUV;
                    refractEyeDepth = sceneEyeDepth;
                }
                float refractedDepth = max(0.0, refractEyeDepth - surfaceEyeDepth);

                half3 sceneBehind = SampleSceneColor(refractUV);

                // Beer-Lambert exponential depth absorption (natural semi-realistic medieval pond falloff)
                float depthFactor = 1.0 - exp(-refractedDepth / max(0.2, _OpaqueDepth * 0.55));
                half3 shallowLit = sceneBehind * _ShallowColor.rgb;
                half3 waterBodyCol = lerp(shallowLit, _DeepColor.rgb, depthFactor);

                // Shoreline & Obstacle Foam (automatically wraps around terrain banks, rocks & player legs!)
                float shoreMask = 1.0 - saturate(waterDepth / max(0.05, _ShoreFoamDepth));
                shoreMask = shoreMask * shoreMask;
                float2 shoreFoamUV = input.positionWS.xz * _FoamScale + float2(_Time.y * 0.03, -_Time.y * 0.02) + finalNormalXY * 0.08;
                half foamDetail = SAMPLE_TEXTURE2D(_FoamMap, sampler_FoamMap, shoreFoamUV).r;
                half shoreFoam = saturate(shoreMask * foamDetail * 1.45 * _ShoreFoamIntensity);

                half totalFoam = saturate(shoreFoam + streamCurrentFoam + playerFoam);
                half effectiveSmoothness = lerp(_Smoothness, 0.24, totalFoam);

                // Reflections (URP Reflection Probes with Box Projection + Skybox) & Physical Fresnel (F0 = 0.02)
                float ndotvTop = saturate(dot(normalWS, viewDirWS));
                float fresnel = 0.02 + 0.98 * pow(1.0 - ndotvTop, 5.0);
                fresnel = saturate(fresnel * lerp(1.0, 0.15, totalFoam));

                float3 reflectDir = reflect(-viewDirWS, normalWS);
                half perceptualRoughness = 1.0 - effectiveSmoothness;
                half3 envReflection = GlossyEnvironmentReflection(reflectDir, input.positionWS, perceptualRoughness, 1.0) * _ReflectionIntensity;

                // Direct Sun Specular (GGX-style crisp water sparkle + shadow attenuation)
                float3 halfVec = normalize(mainLight.direction + viewDirWS);
                float ndoth = saturate(dot(normalWS, halfVec));
                float specPower = lerp(48.0, 380.0, effectiveSmoothness * effectiveSmoothness);
                float specTerm = pow(ndoth, specPower) * _SpecularIntensity * mainLight.shadowAttenuation;
                half3 sunSpecular = mainLight.color * specTerm * (1.0 - totalFoam * 0.85);

                // Foam diffuse shading (matches scene sun + ambient so foam never glows unnaturally at night/shadow)
                float ndotl = saturate(dot(normalWS, mainLight.direction));
                half3 ambientSH = SampleSH(normalWS);
                half3 litFoam = _FoamColor.rgb * (mainLight.color * (ndotl * mainLight.shadowAttenuation) + ambientSH);

                half3 surfaceCol = lerp(waterBodyCol, envReflection, fresnel) + sunSpecular;
                surfaceCol = lerp(surfaceCol, litFoam, totalFoam);

                // Apply scene atmospheric fog cleanly
                surfaceCol = MixFog(surfaceCol, input.fogFactor);

                // Soft shoreline feathering (eliminates hard intersection seams on banks)
                half edgeAlpha = saturate(waterDepth / max(0.02, _EdgeFadeDepth));
                half finalAlpha = saturate(max(edgeAlpha, totalFoam * 0.85)) * streamCapFade;

                return half4(surfaceCol, finalAlpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
