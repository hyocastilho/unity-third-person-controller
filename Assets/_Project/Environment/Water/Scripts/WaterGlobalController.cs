using System.Collections.Generic;
using PrototipoMove.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PrototipoMove.Environment.Water
{
    /// <summary>
    /// Common contract implemented by every water shape (flat Box lakes/pools AND curved/sloped Spline streams)
    /// so per-pixel underwater waterline, audio, shader-driven ripples, and walking splashes work identically everywhere.
    /// </summary>
    public interface IWaterSurfaceBody
    {
        WaterGlobalConfig GlobalConfig { get; }
        bool TrySampleWaterSurface(Vector3 worldPos, float lateralPadding, out float surfaceY, out float bottomY);
    }

    /// <summary>
    /// Unified, single-tick-per-frame global water coordinator:
    ///   1. Per-pixel waterline & underwater fullscreen post-process (zero dry-dirt split bug; 0.00ms when above water).
    ///   2. Shader-driven concentric ripples & contact foam via _WaterInteractorPos / _WaterInteractorVel
    ///      (zero ugly billboard rings; automatically fades out when player is dry OR fully submerged).
    ///   3. Subtle walking water droplets ONLY when moving in shallow-to-waist water.
    ///   4. Underwater Volume grading & AudioLowPassFilter when camera eye is below water surface.
    /// </summary>
    public static class WaterGlobalController
    {
        public const string DefaultUnderwaterFeatureName = "UnderwaterDistortion";

        // Global underwater fullscreen shader uniforms
        private static readonly int UnderwaterParamsId = Shader.PropertyToID("_WaterUnderwaterParams");
        private static readonly int UnderwaterFogColorId = Shader.PropertyToID("_WaterUnderwaterFogColor");
        private static readonly int UnderwaterFogRangeId = Shader.PropertyToID("_WaterUnderwaterFogRange");

        // Global water surface interactor uniforms (sampled by S_Water_URP.shader)
        private static readonly int InteractorPosId = Shader.PropertyToID("_WaterInteractorPos");
        private static readonly int InteractorVelId = Shader.PropertyToID("_WaterInteractorVel");
        private static readonly int RippleCountId = Shader.PropertyToID("_WaterRippleCount");
        private static readonly int RippleOriginsId = Shader.PropertyToID("_WaterRipples");
        private static readonly int RippleParamsId = Shader.PropertyToID("_WaterRippleParams");

        private const int MaxRippleSlots = 12;

        private struct ActiveRipple
        {
            public float OriginX;
            public float OriginZ;
            public float Age;
            public float Strength;
            public float WaveSpeed;
            public float Lifetime;
        }

        private static readonly ActiveRipple[] RippleBuffer = new ActiveRipple[MaxRippleSlots];
        private static readonly Vector4[] GpuRippleOrigins = new Vector4[MaxRippleSlots];
        private static readonly Vector4[] GpuRippleParams = new Vector4[MaxRippleSlots];
        private static int _nextRippleSlot;
        private static bool _hasActiveRipples;
        private static float _distSinceWaveEmit;
        private static float _timeSinceWaveEmit;
        private static float _idleWaveTimer;
        private static bool _wasInSurfaceContact;

        private static readonly List<IWaterSurfaceBody> RegisteredBodies = new List<IWaterSurfaceBody>(16);

        private static int _lastTickFrame = -1;
        private static UnityEngine.Camera _cachedCamera;
        private static Transform _cachedPlayer;

        // Underwater camera state
        private static float _fullscreenPassWeight;
        private static float _eyeSubmergedBlend;
        private static float _activeSurfaceY;
        private static WaterGlobalConfig _activeConfig;
        private static bool _wasFullscreenActive;
        private static bool _wasAudioOrVolumeActive;

        private static ScriptableRendererData _cachedRendererData;
        private static string _cachedFeatureName;
        private static ScriptableRendererFeature _cachedFeature;
        private static Volume _runtimeUnderwaterVolume;

        // Shader-driven player ripple & walking splash state
        private static float _interactorContactWeight;
        private static float _interactorMoveEnergy;
        private static Vector3 _lastTrackedPlayerPos;
        private static bool _hasLastPlayerPos;
        private static bool _wasPlayerInWater;
        private static float _distSinceSplash;

        private static GameObject _splashVfxInstance;
        private static GameObject _splashVfxSourcePrefab;
        private static ParticleSystem _splashPs;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            RestoreAll();
            RegisteredBodies.Clear();
            _lastTickFrame = -1;
            _cachedCamera = null;
            _cachedPlayer = null;
            _activeConfig = null;
            _cachedRendererData = null;
            _cachedFeatureName = null;
            _cachedFeature = null;
            _runtimeUnderwaterVolume = null;
            _splashVfxInstance = null;
            _splashVfxSourcePrefab = null;
            _splashPs = null;
            _hasLastPlayerPos = false;
            _wasPlayerInWater = false;
            ClearAllRipples();
        }

        public static void Register(IWaterSurfaceBody body)
        {
            if (body != null && !RegisteredBodies.Contains(body))
            {
                RegisteredBodies.Add(body);
            }
        }

        public static void Unregister(IWaterSurfaceBody body)
        {
            if (body == null) return;
            RegisteredBodies.Remove(body);
            if (RegisteredBodies.Count == 0)
            {
                RestoreAll();
            }
        }

        /// <summary>
        /// Called from LateUpdate of registered water bodies (DefaultExecutionOrder 500 -> runs AFTER ThirdPersonCamera).
        /// Executes strictly once per frame regardless of how many lakes/streams exist in the scene.
        /// </summary>
        public static void TickFrame()
        {
            if (!Application.isPlaying) return;
            int frame = Time.frameCount;
            if (_lastTickFrame == frame) return;
            _lastTickFrame = frame;

            if (RegisteredBodies.Count == 0) return;

            UpdateCameraUnderwater();
            UpdatePlayerShaderRipplesAndSplashes();
        }

        /// <summary>
        /// Editor-only preview helper (never saves dirty state to assets).
        /// </summary>
        public static void ApplyUnderwaterPreviewImmediate(
            WaterGlobalConfig config,
            float activeWeight,
            float waterSurfaceY,
            UnityEngine.Camera camera)
        {
            if (config == null) return;
            _activeConfig = config;
            _activeSurfaceY = waterSurfaceY;
            _fullscreenPassWeight = Mathf.Clamp01(activeWeight);
            _eyeSubmergedBlend = (camera != null && camera.transform.position.y < waterSurfaceY) ? _fullscreenPassWeight : 0f;

            ApplyFullscreenPass(config, _fullscreenPassWeight, waterSurfaceY);
        }

        /// <summary>
        /// Editor-only preview helper to visualize a realistic trailing chain of propagating wake waves.
        /// </summary>
        public static void ApplyWakePreviewImmediate(Vector3 playerWorldPos, Vector3 moveDir)
        {
            ClearAllRipples();
            Vector3 dir = new Vector3(moveDir.x, 0f, moveDir.z);
            if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
            dir.Normalize();

            // Simulate 5 progressively older world-space wake packets trailing behind the walking player
            for (int i = 0; i < 5; i++)
            {
                float backDist = i * 0.65f;
                Vector3 origin = playerWorldPos - dir * backDist;
                RippleBuffer[i] = new ActiveRipple
                {
                    OriginX = origin.x,
                    OriginZ = origin.z,
                    Age = 0.16f + i * 0.38f,
                    Strength = Mathf.Lerp(0.95f, 0.72f, i / 4f),
                    WaveSpeed = 1.35f,
                    Lifetime = 2.65f
                };
            }
            _hasActiveRipples = true;
            UploadRippleBufferToGpu();

            Shader.SetGlobalVector(InteractorPosId, new Vector4(playerWorldPos.x, playerWorldPos.y, playerWorldPos.z, 1.0f));
            Shader.SetGlobalVector(InteractorVelId, new Vector4(dir.x, dir.z, 3.2f, 0.7f));
        }

        public static void RestoreAll()
        {
            Shader.SetGlobalVector(UnderwaterParamsId, Vector4.zero);
            Shader.SetGlobalVector(UnderwaterFogColorId, Vector4.zero);
            Shader.SetGlobalVector(UnderwaterFogRangeId, Vector4.zero);
            Shader.SetGlobalVector(InteractorPosId, Vector4.zero);
            Shader.SetGlobalVector(InteractorVelId, Vector4.zero);
            ClearAllRipples();

            if (_cachedFeature != null)
            {
                _cachedFeature.SetActive(false);
            }

            if (_runtimeUnderwaterVolume != null)
            {
                _runtimeUnderwaterVolume.weight = 0f;
                _runtimeUnderwaterVolume.enabled = false;
            }

            if (_cachedCamera != null && _cachedCamera.TryGetComponent(out AudioLowPassFilter lpf))
            {
                lpf.cutoffFrequency = 22000f;
                lpf.enabled = false;
            }

            _fullscreenPassWeight = 0f;
            _eyeSubmergedBlend = 0f;
            _interactorContactWeight = 0f;
            _interactorMoveEnergy = 0f;
            _wasFullscreenActive = false;
            _wasAudioOrVolumeActive = false;
            _wasPlayerInWater = false;
        }

        private static void UpdateCameraUnderwater()
        {
            if (_cachedCamera == null) _cachedCamera = UnityEngine.Camera.main;
            if (_cachedCamera == null) return;

            Vector3 camPos = _cachedCamera.transform.position;
            float nearHalfH = _cachedCamera.nearClipPlane * Mathf.Tan(_cachedCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);

            bool nearOrBelowWater = false;
            bool eyeBelowWater = false;
            float bestSurfaceY = float.NegativeInfinity;
            WaterGlobalConfig matchedConfig = null;

            for (int i = 0; i < RegisteredBodies.Count; i++)
            {
                IWaterSurfaceBody body = RegisteredBodies[i];
                if (body == null) continue;
                WaterGlobalConfig cfg = body.GlobalConfig;
                if (cfg == null) continue;

                if (body.TrySampleWaterSurface(camPos, cfg.cameraLateralMargin, out float surfaceY, out float bottomY))
                {
                    float activationTopY = surfaceY + nearHalfH + cfg.waterlineActivationMargin;
                    if (camPos.y <= activationTopY && camPos.y >= bottomY - 1.0f)
                    {
                        if (surfaceY > bestSurfaceY)
                        {
                            bestSurfaceY = surfaceY;
                            matchedConfig = cfg;
                            nearOrBelowWater = true;
                            eyeBelowWater = camPos.y < surfaceY;
                        }
                    }
                }
            }

            if (matchedConfig != null)
            {
                _activeConfig = matchedConfig;
                _activeSurfaceY = bestSurfaceY;
            }
            else if (_activeConfig == null)
            {
                for (int i = 0; i < RegisteredBodies.Count; i++)
                {
                    if (RegisteredBodies[i]?.GlobalConfig != null)
                    {
                        _activeConfig = RegisteredBodies[i].GlobalConfig;
                        break;
                    }
                }
            }

            if (_activeConfig == null) return;

            // Keep FullScreen pass ON instantaneously while lens touches or is below water
            // so per-pixel waterline never lags even 1 frame behind fast camera dives!
            float targetPassWeight = nearOrBelowWater ? _activeConfig.maxFullscreenWeight : 0f;
            if (nearOrBelowWater)
            {
                _fullscreenPassWeight = targetPassWeight;
            }
            else
            {
                _fullscreenPassWeight = Mathf.MoveTowards(_fullscreenPassWeight, 0f, Time.unscaledDeltaTime * _activeConfig.transitionSpeed);
            }

            ApplyFullscreenPass(_activeConfig, _fullscreenPassWeight, _activeSurfaceY);

            // Smoothly drive URP Volume + Audio Low-Pass when the camera eye is actually underwater
            float targetEyeBlend = eyeBelowWater ? 1f : 0f;
            if (!Mathf.Approximately(_eyeSubmergedBlend, targetEyeBlend))
            {
                _eyeSubmergedBlend = Mathf.MoveTowards(_eyeSubmergedBlend, targetEyeBlend, Time.unscaledDeltaTime * _activeConfig.transitionSpeed);
            }

            ApplyVolumeAndAudio(_activeConfig, _eyeSubmergedBlend, _cachedCamera);
        }

        private static void ApplyFullscreenPass(WaterGlobalConfig cfg, float weight, float surfaceY)
        {
            ScriptableRendererFeature feature = ResolveFeature(cfg.rendererData, cfg.fullscreenFeatureName);

            if (weight <= 0.001f)
            {
                if (_wasFullscreenActive)
                {
                    Shader.SetGlobalVector(UnderwaterParamsId, Vector4.zero);
                    if (feature != null) feature.SetActive(false);
                    _wasFullscreenActive = false;
                }
                return;
            }

            if (feature != null && !feature.isActive)
            {
                feature.SetActive(true);
            }

            Shader.SetGlobalVector(UnderwaterParamsId, new Vector4(weight, surfaceY, cfg.waterlineWaveAmplitude, 0f));
            Shader.SetGlobalVector(UnderwaterFogColorId, new Vector4(
                cfg.underwaterFogColor.r,
                cfg.underwaterFogColor.g,
                cfg.underwaterFogColor.b,
                1f));
            Shader.SetGlobalVector(UnderwaterFogRangeId, new Vector4(
                cfg.underwaterFogStart,
                cfg.underwaterFogEnd,
                cfg.maxFullscreenWeight,
                0f));

            _wasFullscreenActive = true;
        }

        private static void ApplyVolumeAndAudio(WaterGlobalConfig cfg, float eyeBlend, UnityEngine.Camera cam)
        {
            if (eyeBlend <= 0.001f)
            {
                if (_wasAudioOrVolumeActive)
                {
                    if (_runtimeUnderwaterVolume != null)
                    {
                        _runtimeUnderwaterVolume.weight = 0f;
                        _runtimeUnderwaterVolume.enabled = false;
                    }
                    if (cam != null && cam.TryGetComponent(out AudioLowPassFilter lpfOff))
                    {
                        lpfOff.cutoffFrequency = 22000f;
                        lpfOff.enabled = false;
                    }
                    _wasAudioOrVolumeActive = false;
                }
                return;
            }

            if (cfg.underwaterVolumeProfile != null)
            {
                EnsureRuntimeUnderwaterVolume(cfg.underwaterVolumeProfile);
                if (_runtimeUnderwaterVolume != null)
                {
                    _runtimeUnderwaterVolume.sharedProfile = cfg.underwaterVolumeProfile;
                    _runtimeUnderwaterVolume.enabled = true;
                    _runtimeUnderwaterVolume.weight = eyeBlend;
                }
            }

            if (cfg.enableAudioLowPass && cam != null)
            {
                if (!cam.TryGetComponent(out AudioLowPassFilter lpf))
                {
                    lpf = cam.gameObject.AddComponent<AudioLowPassFilter>();
                }
                lpf.enabled = true;
                lpf.cutoffFrequency = Mathf.Lerp(22000f, cfg.underwaterLowPassHz, eyeBlend);
            }

            _wasAudioOrVolumeActive = true;
        }

        private static void UpdatePlayerShaderRipplesAndSplashes()
        {
            Transform player = ResolvePlayerTransform();
            if (player == null)
            {
                Shader.SetGlobalVector(InteractorPosId, Vector4.zero);
                return;
            }

            Vector3 pPos = player.position;
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 horizDelta = _hasLastPlayerPos ? (pPos - _lastTrackedPlayerPos) : Vector3.zero;
            horizDelta.y = 0f;
            float stepDist = horizDelta.magnitude;
            float horizSpeed = stepDist / dt;
            _lastTrackedPlayerPos = pPos;
            _hasLastPlayerPos = true;

            bool inAnyWater = false;
            float bestSurfaceY = float.NegativeInfinity;
            WaterGlobalConfig matchedConfig = null;

            for (int i = 0; i < RegisteredBodies.Count; i++)
            {
                IWaterSurfaceBody body = RegisteredBodies[i];
                if (body == null) continue;
                WaterGlobalConfig cfg = body.GlobalConfig;
                if (cfg == null) continue;

                if (body.TrySampleWaterSurface(pPos, 0f, out float surfaceY, out float bottomY))
                {
                    float depthAtFeet = surfaceY - pPos.y;
                    if (depthAtFeet >= cfg.minContactDepth && pPos.y >= bottomY - 0.5f)
                    {
                        if (surfaceY > bestSurfaceY)
                        {
                            bestSurfaceY = surfaceY;
                            matchedConfig = cfg;
                            inAnyWater = true;
                        }
                    }
                }
            }

            // Compute smooth surface-intersection contact weight:
            //   - 0 when dry
            //   - 1 when body intersects water surface (ankles..shoulders)
            //   - smoothly fades back to 0 when head is completely submerged deep underwater!
            float targetContact = 0f;
            float targetMoveEnergy = 0f;
            float depth = inAnyWater ? (bestSurfaceY - pPos.y) : 0f;

            if (inAnyWater && matchedConfig != null && matchedConfig.enableShaderRipples)
            {
                float enterFade = Mathf.Clamp01((depth - matchedConfig.minContactDepth) / 0.15f);
                float submergeFade = 1f - Mathf.Clamp01((depth - (matchedConfig.maxSurfaceContactDepth - 0.25f)) / 0.25f);
                targetContact = enterFade * submergeFade;
                targetMoveEnergy = Mathf.Clamp01(horizSpeed / Mathf.Max(1f, matchedConfig.playerMaxRunSpeed));
            }

            _interactorContactWeight = Mathf.MoveTowards(_interactorContactWeight, targetContact, dt * 6.5f);
            _interactorMoveEnergy = Mathf.MoveTowards(_interactorMoveEnergy, targetMoveEnergy, dt * 4.5f);

            // Advance all already-emitted world-space wave packets independently of player input!
            // Existing waves ALWAYS continue expanding and dissipating smoothly — never overwritten!
            AdvanceRippleBuffer(dt);

            if (_interactorContactWeight > 0.001f && matchedConfig != null && matchedConfig.enableShaderRipples)
            {
                Vector2 moveDir = stepDist > 0.002f
                    ? new Vector2(horizDelta.x, horizDelta.z).normalized
                    : new Vector2(player.forward.x, player.forward.z).normalized;

                Shader.SetGlobalVector(InteractorPosId, new Vector4(pPos.x, bestSurfaceY, pPos.z, _interactorContactWeight));
                Shader.SetGlobalVector(InteractorVelId, new Vector4(moveDir.x, moveDir.y, horizSpeed, _interactorMoveEnergy));

                _timeSinceWaveEmit += dt;

                if (!_wasInSurfaceContact)
                {
                    // Single crisp entry wave at the exact world point where player entered the water
                    _wasInSurfaceContact = true;
                    _distSinceWaveEmit = 0f;
                    _timeSinceWaveEmit = 0f;
                    _idleWaveTimer = 0f;
                    EmitWorldRipple(pPos.x, pPos.z, 0.95f * _interactorContactWeight, matchedConfig.rippleWaveSpeed, matchedConfig.rippleLifetime);
                }
                else if (stepDist > 0.004f)
                {
                    // Distance-based wake emission: tapping directional keys barely moves -> never overwrites/spams!
                    // Continuous walking/running leaves a true physical V-shaped Kelvin wake trailing behind.
                    _distSinceWaveEmit += stepDist;
                    _idleWaveTimer = 0f;

                    if (_distSinceWaveEmit >= matchedConfig.rippleSpawnDistance &&
                        _timeSinceWaveEmit >= matchedConfig.rippleMinInterval)
                    {
                        float strength = Mathf.Lerp(0.45f, 1.0f, _interactorMoveEnergy) * _interactorContactWeight;
                        EmitWorldRipple(pPos.x, pPos.z, strength, matchedConfig.rippleWaveSpeed, matchedConfig.rippleLifetime);
                        _distSinceWaveEmit = 0f;
                        _timeSinceWaveEmit = 0f;
                    }
                }
                else
                {
                    // Very gentle periodic breathing ripple when standing still in water
                    _idleWaveTimer += dt;
                    if (_idleWaveTimer >= matchedConfig.rippleIdleInterval &&
                        _timeSinceWaveEmit >= matchedConfig.rippleMinInterval)
                    {
                        EmitWorldRipple(pPos.x, pPos.z, 0.28f * _interactorContactWeight, matchedConfig.rippleWaveSpeed * 0.85f, matchedConfig.rippleLifetime * 0.85f);
                        _idleWaveTimer = 0f;
                        _timeSinceWaveEmit = 0f;
                    }
                }
            }
            else
            {
                _wasInSurfaceContact = false;
                _distSinceWaveEmit = 0f;
                Shader.SetGlobalVector(InteractorPosId, Vector4.zero);
                Shader.SetGlobalVector(InteractorVelId, Vector4.zero);
            }

            UploadRippleBufferToGpu();

            // Subtle walking splash droplets ONLY when moving in shallow-to-waist water (never idle, never submerged!)
            if (!inAnyWater || matchedConfig == null || !matchedConfig.enableWalkingSplashes || depth > matchedConfig.maxSplashDepth)
            {
                _wasPlayerInWater = inAnyWater;
                return;
            }

            EnsureSharedSplashVfx(matchedConfig.wadingVfxPrefab);
            if (_splashPs == null)
            {
                _wasPlayerInWater = true;
                return;
            }

            _splashVfxInstance.transform.position = new Vector3(pPos.x, bestSurfaceY + matchedConfig.surfaceSplashYOffset, pPos.z);

            if (!_wasPlayerInWater)
            {
                _wasPlayerInWater = true;
                _distSinceSplash = 0f;
                if (matchedConfig.entrySplashBurstCount > 0)
                {
                    _splashPs.Emit(matchedConfig.entrySplashBurstCount);
                }
                return;
            }

            if (stepDist > 0.008f)
            {
                _distSinceSplash += stepDist;
                if (_distSinceSplash >= matchedConfig.movingSplashDistance)
                {
                    _splashPs.Emit(horizSpeed > 3.5f ? 4 : 2);
                    _distSinceSplash = 0f;
                }
            }
        }

        private static void EmitWorldRipple(float worldX, float worldZ, float strength, float waveSpeed, float lifetime)
        {
            if (strength <= 0.01f) return;

            // Prefer any expired/inactive slot first; otherwise overwrite the oldest ring-buffer slot
            int targetSlot = -1;
            for (int i = 0; i < MaxRippleSlots; i++)
            {
                if (RippleBuffer[i].Strength <= 0.001f)
                {
                    targetSlot = i;
                    break;
                }
            }

            if (targetSlot < 0)
            {
                targetSlot = _nextRippleSlot;
                _nextRippleSlot = (_nextRippleSlot + 1) % MaxRippleSlots;
            }

            RippleBuffer[targetSlot] = new ActiveRipple
            {
                OriginX = worldX,
                OriginZ = worldZ,
                Age = 0f,
                Strength = Mathf.Clamp01(strength),
                WaveSpeed = Mathf.Max(0.25f, waveSpeed),
                Lifetime = Mathf.Max(0.4f, lifetime)
            };
            _hasActiveRipples = true;
        }

        private static void AdvanceRippleBuffer(float dt)
        {
            if (!_hasActiveRipples) return;

            bool anyAlive = false;
            for (int i = 0; i < MaxRippleSlots; i++)
            {
                if (RippleBuffer[i].Strength <= 0.001f) continue;

                RippleBuffer[i].Age += dt;
                if (RippleBuffer[i].Age >= RippleBuffer[i].Lifetime)
                {
                    RippleBuffer[i].Strength = 0f;
                    RippleBuffer[i].Age = 0f;
                }
                else
                {
                    anyAlive = true;
                }
            }

            _hasActiveRipples = anyAlive;
        }

        private static void UploadRippleBufferToGpu()
        {
            int activeCount = 0;
            for (int i = 0; i < MaxRippleSlots; i++)
            {
                ActiveRipple r = RippleBuffer[i];
                if (r.Strength > 0.001f && r.Age < r.Lifetime)
                {
                    GpuRippleOrigins[activeCount] = new Vector4(r.OriginX, r.OriginZ, r.Age, r.Strength);
                    GpuRippleParams[activeCount] = new Vector4(r.WaveSpeed, r.Lifetime, 0f, 0f);
                    activeCount++;
                }
            }

            for (int i = activeCount; i < MaxRippleSlots; i++)
            {
                GpuRippleOrigins[i] = Vector4.zero;
                GpuRippleParams[i] = Vector4.zero;
            }

            Shader.SetGlobalInt(RippleCountId, activeCount);
            Shader.SetGlobalVectorArray(RippleOriginsId, GpuRippleOrigins);
            Shader.SetGlobalVectorArray(RippleParamsId, GpuRippleParams);
        }

        private static void ClearAllRipples()
        {
            for (int i = 0; i < MaxRippleSlots; i++)
            {
                RippleBuffer[i] = default;
                GpuRippleOrigins[i] = Vector4.zero;
                GpuRippleParams[i] = Vector4.zero;
            }
            _nextRippleSlot = 0;
            _hasActiveRipples = false;
            _distSinceWaveEmit = 0f;
            _timeSinceWaveEmit = 0f;
            _idleWaveTimer = 0f;
            _wasInSurfaceContact = false;

            Shader.SetGlobalInt(RippleCountId, 0);
            Shader.SetGlobalVectorArray(RippleOriginsId, GpuRippleOrigins);
            Shader.SetGlobalVectorArray(RippleParamsId, GpuRippleParams);
        }

        private static Transform ResolvePlayerTransform()
        {
            if (_cachedPlayer != null) return _cachedPlayer;

            if (ActivePlayerRegistry.Current != null && ActivePlayerRegistry.Current.Transform != null)
            {
                _cachedPlayer = ActivePlayerRegistry.Current.Transform;
                return _cachedPlayer;
            }

            GameObject tagged = GameObject.FindWithTag("Player");
            if (tagged != null) _cachedPlayer = tagged.transform;
            return _cachedPlayer;
        }

        private static void EnsureRuntimeUnderwaterVolume(VolumeProfile profile)
        {
            if (_runtimeUnderwaterVolume != null) return;

            var go = new GameObject("_WaterUnderwaterVolume_Runtime")
            {
                hideFlags = HideFlags.DontSave
            };
            _runtimeUnderwaterVolume = go.AddComponent<Volume>();
            _runtimeUnderwaterVolume.isGlobal = true;
            _runtimeUnderwaterVolume.priority = 12f;
            _runtimeUnderwaterVolume.weight = 0f;
            _runtimeUnderwaterVolume.sharedProfile = profile;
            _runtimeUnderwaterVolume.enabled = false;
        }

        private static void EnsureSharedSplashVfx(GameObject prefab)
        {
            if (prefab == null) return;
            if (_splashVfxInstance != null && _splashVfxSourcePrefab == prefab) return;

            if (_splashVfxInstance != null)
            {
                Object.Destroy(_splashVfxInstance);
            }

            _splashVfxSourcePrefab = prefab;
            _splashVfxInstance = Object.Instantiate(prefab);
            _splashVfxInstance.name = "_WaterFootSplashVfx_Runtime";
            _splashVfxInstance.hideFlags = HideFlags.DontSave;

            Transform splashChild = _splashVfxInstance.transform.Find("PS_WaterFootSplash");
            _splashPs = splashChild != null
                ? splashChild.GetComponent<ParticleSystem>()
                : _splashVfxInstance.GetComponentInChildren<ParticleSystem>();
        }

        private static ScriptableRendererFeature ResolveFeature(ScriptableRendererData rendererData, string featureName)
        {
            if (rendererData == null) return _cachedFeature;
            string targetName = string.IsNullOrEmpty(featureName) ? DefaultUnderwaterFeatureName : featureName;

            if (_cachedRendererData == rendererData && _cachedFeatureName == targetName && _cachedFeature != null)
            {
                return _cachedFeature;
            }

            _cachedRendererData = rendererData;
            _cachedFeatureName = targetName;
            _cachedFeature = null;

            var features = rendererData.rendererFeatures;
            if (features == null) return null;

            for (int i = 0; i < features.Count; i++)
            {
                ScriptableRendererFeature f = features[i];
                if (f != null && f.name == targetName)
                {
                    _cachedFeature = f;
                    break;
                }
            }
            return _cachedFeature;
        }
    }
}
