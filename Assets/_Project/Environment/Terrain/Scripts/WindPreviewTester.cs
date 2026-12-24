using UnityEngine;

namespace PrototipoMove.Environment.Terrain
{
    /// <summary>
    /// Look-Dev utility to test the global wind shader contract (WindCommon.hlsl)
    /// directly from the Inspector without coupling foliage shaders to any scene manager.
    /// Defaults to windStrength = 0 (wind OFF).
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class WindPreviewTester : MonoBehaviour
    {
        private static readonly int GlobalWindDirectionId = Shader.PropertyToID("_GlobalWindDirection");
        private static readonly int GlobalWindParamsId = Shader.PropertyToID("_GlobalWindParams");
        private static readonly int GlobalWindGustMapId = Shader.PropertyToID("_GlobalWindGustMap");

        [Header("Wind Direction & Strength (0 = Disabled)")]
        [Tooltip("Horizontal wind direction in degrees (0 = +Z, 90 = +X).")]
        [Range(0f, 360f)]
        [SerializeField] private float windAzimuthDegrees = 45f;

        [Tooltip("Global wind strength. Keep at 0 when wind is disabled.")]
        [Range(0f, 2.5f)]
        [SerializeField] private float windStrength = 0f;

        [Header("Wave & Turbulence Parameters")]
        [Range(0.1f, 6f)]
        [SerializeField] private float waveSpeed = 1.75f;

        [Range(0f, 2f)]
        [SerializeField] private float gustStrength = 0.70f;

        [Range(0f, 1.5f)]
        [SerializeField] private float turbulence = 0.22f;

        [Range(0.01f, 0.4f)]
        [SerializeField] private float worldScale = 0.075f;

        [Tooltip("Optional tileable grayscale noise texture for world-space gusts.")]
        [SerializeField] private Texture2D gustMap;

        private bool _isDrivingWind;

        private void OnEnable()
        {
            ApplyWindGlobals();
        }

        private void Update()
        {
            // Only write global wind while actively driving wind (> 0) so we never clobber
            // another Look-Dev controller (e.g. WeatherPreviewTester's Drive Storm Wind).
            if (windStrength > 0.0001f || _isDrivingWind)
            {
                ApplyWindGlobals();
            }
        }

        private void OnValidate()
        {
            ApplyWindGlobals();
        }

        private void OnDisable()
        {
            if (_isDrivingWind)
            {
                _isDrivingWind = false;
                ResetWindGlobals();
            }
        }

        public void ApplyWindGlobals()
        {
            if (windStrength <= 0.0001f)
            {
                if (_isDrivingWind)
                {
                    _isDrivingWind = false;
                    ResetWindGlobals();
                }
                return;
            }

            _isDrivingWind = true;
            float rad = windAzimuthDegrees * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)).normalized;

            Shader.SetGlobalVector(GlobalWindDirectionId, new Vector4(dir.x, dir.y, dir.z, windStrength));
            Shader.SetGlobalVector(GlobalWindParamsId, new Vector4(waveSpeed, gustStrength, turbulence, worldScale));

            if (gustMap != null)
            {
                Shader.SetGlobalTexture(GlobalWindGustMapId, gustMap);
            }
        }

        [ContextMenu("Reset Wind To Zero")]
        public void ResetWindToZero()
        {
            windStrength = 0f;
            _isDrivingWind = false;
            ResetWindGlobals();
        }

        public static void ResetWindGlobals()
        {
            Shader.SetGlobalVector(GlobalWindDirectionId, Vector4.zero);
            Shader.SetGlobalVector(GlobalWindParamsId, Vector4.zero);
        }

        private void OnDrawGizmosSelected()
        {
            if (windStrength <= 0.0001f)
            {
                return;
            }

            float rad = windAzimuthDegrees * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)).normalized;
            Vector3 start = transform.position + Vector3.up * 1.5f;
            float len = 1.5f + windStrength * 2.0f;
            Vector3 end = start + dir * len;

            Gizmos.color = new Color(0.35f, 0.85f, 1f, 0.9f);
            Gizmos.DrawLine(start, end);

            Vector3 right = Vector3.Cross(Vector3.up, dir) * 0.35f;
            Vector3 arrowBack = end - dir * 0.55f;
            Gizmos.DrawLine(end, arrowBack + right);
            Gizmos.DrawLine(end, arrowBack - right);
        }
    }
}
