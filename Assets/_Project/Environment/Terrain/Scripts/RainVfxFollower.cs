using UnityEngine;

namespace PrototipoMove.Environment.Terrain
{
    /// <summary>
    /// Lightweight 60 FPS rain particle rig that follows the active camera/player zone
    /// so particles are only simulated inside the player's visible area.
    /// Zero allocations per frame and zero particles simulated when rainIntensity == 0.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class RainVfxFollower : MonoBehaviour
    {
        [Header("Particle Systems")]
        [SerializeField] private ParticleSystem rainStreaksSystem;
        [SerializeField] private ParticleSystem groundSplashSystem;

        [Header("Follow Settings")]
        [SerializeField] private Transform fallbackTarget;
        [SerializeField] private float heightAboveCamera = 10.5f;
        [SerializeField] private float forwardLeadDistance = 5.0f;
        [SerializeField] private float splashGroundOffset = 0.06f;

        [Header("60 FPS Emission Budget")]
        [SerializeField] private float maxStreakRate = 420f;
        [SerializeField] private float maxSplashRate = 95f;

        private float _lastAppliedIntensity = -1f;
        private Vector3 _lastAppliedWind;
        private UnityEngine.Terrain _cachedTerrain;

        public void ConfigureReferences(ParticleSystem streaks, ParticleSystem splashes, Transform fallback)
        {
            rainStreaksSystem = streaks;
            groundSplashSystem = splashes;
            fallbackTarget = fallback;
        }

        private void LateUpdate()
        {
            if (_lastAppliedIntensity <= 0.005f)
            {
                return;
            }

            Transform anchor = ResolveAnchor();
            if (anchor == null)
            {
                return;
            }

            Vector3 forwardXZ = anchor.forward;
            forwardXZ.y = 0f;
            if (forwardXZ.sqrMagnitude > 0.0001f)
            {
                forwardXZ.Normalize();
            }
            else
            {
                forwardXZ = Vector3.forward;
            }

            Vector3 basePos = anchor.position + forwardXZ * forwardLeadDistance;
            transform.position = new Vector3(basePos.x, basePos.y + heightAboveCamera, basePos.z);

            if (groundSplashSystem != null)
            {
                float groundY = SampleGroundY(basePos);
                groundSplashSystem.transform.position = new Vector3(basePos.x, groundY + splashGroundOffset, basePos.z);
            }
        }

        public void SetRainState(float rainIntensity, Vector3 windDirectionXZ, float windStrength)
        {
            float clamped = Mathf.Clamp01(rainIntensity);
            Vector3 windVel = windDirectionXZ * (windStrength * 3.8f);

            if (Mathf.Approximately(clamped, _lastAppliedIntensity) && (windVel - _lastAppliedWind).sqrMagnitude < 0.0004f)
            {
                return;
            }

            _lastAppliedIntensity = clamped;
            _lastAppliedWind = windVel;

            bool active = clamped > 0.005f;
            ApplyToSystem(rainStreaksSystem, active, clamped * maxStreakRate, windVel, applyWindVel: true);
            ApplyToSystem(groundSplashSystem, active, clamped * maxSplashRate, Vector3.zero, applyWindVel: false);

            if (active)
            {
                LateUpdate();
            }
        }

        private static void ApplyToSystem(ParticleSystem ps, bool active, float rate, Vector3 windVel, bool applyWindVel)
        {
            if (ps == null)
            {
                return;
            }

            var emission = ps.emission;
            emission.enabled = active;
            emission.rateOverTime = active ? rate : 0f;

            if (applyWindVel)
            {
                var vel = ps.velocityOverLifetime;
                vel.enabled = active && windVel.sqrMagnitude > 0.001f;
                if (vel.enabled)
                {
                    vel.space = ParticleSystemSimulationSpace.World;
                    vel.x = windVel.x;
                    vel.y = 0f;
                    vel.z = windVel.z;
                }
            }

            if (active)
            {
                if (!ps.isPlaying)
                {
                    ps.Play(false);
                }
            }
            else
            {
                if (ps.isPlaying || ps.particleCount > 0)
                {
                    ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
        }

        private Transform ResolveAnchor()
        {
            if (Application.isPlaying)
            {
                UnityEngine.Camera mainCam = UnityEngine.Camera.main;
                if (mainCam != null)
                {
                    return mainCam.transform;
                }
            }

            if (fallbackTarget != null)
            {
                return fallbackTarget;
            }

            UnityEngine.Camera cam = UnityEngine.Camera.main;
            return cam != null ? cam.transform : null;
        }

        private float SampleGroundY(Vector3 worldPos)
        {
            if (_cachedTerrain == null)
            {
                _cachedTerrain = UnityEngine.Terrain.activeTerrain;
            }

            if (_cachedTerrain != null)
            {
                return _cachedTerrain.SampleHeight(worldPos) + _cachedTerrain.transform.position.y;
            }

            return worldPos.y - 1.5f;
        }
    }
}
