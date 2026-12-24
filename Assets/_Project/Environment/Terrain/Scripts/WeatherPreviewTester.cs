using UnityEngine;

namespace PrototipoMove.Environment.Terrain
{
    /// <summary>
    /// Look-Dev Weather & Rain controller driving the global shader contract (WeatherCommon.hlsl),
    /// lightweight camera-following Rain VFX, optional storm atmosphere, and optional storm wind.
    /// Defaults strictly to Dry (all globals = 0, zero particles).
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class WeatherPreviewTester : MonoBehaviour
    {
        public enum WeatherPreset
        {
            Dry,
            DampAfterRain,
            LightRain,
            HeavyStorm,
            Custom
        }

        private static readonly int GlobalWeatherParamsId = Shader.PropertyToID("_GlobalWeatherParams");
        private static readonly int GlobalWindDirectionId = Shader.PropertyToID("_GlobalWindDirection");
        private static readonly int GlobalWindParamsId = Shader.PropertyToID("_GlobalWindParams");

        [Header("Quick Look-Dev Preset (Default = Dry)")]
        [SerializeField] private WeatherPreset preset = WeatherPreset.Dry;

        [Header("Manual Weather Parameters")]
        [Range(0f, 1f)]
        [SerializeField] private float wetness = 0f;

        [Range(0f, 1f)]
        [SerializeField] private float rainIntensity = 0f;

        [Range(0f, 1f)]
        [SerializeField] private float puddleLevel = 0.55f;

        [Range(0f, 1f)]
        [SerializeField] private float rippleStrength = 0.85f;

        [Header("Optional Atmosphere & Storm Wind (Look-Dev Only)")]
        [Tooltip("Smoothly cools sunlight & thickens overcast fog as rain increases, restoring sunny defaults at 0.")]
        [SerializeField] private bool adaptLookDevAtmosphere = true;

        [Tooltip("Keep OFF to preserve zero global wind. Turn ON to test rain + grass Arc Bending together.")]
        [SerializeField] private bool driveStormWind = false;

        [Range(0f, 360f)]
        [SerializeField] private float stormWindAzimuthDegrees = 65f;

        [Range(0f, 2f)]
        [SerializeField] private float maxStormWindStrength = 1.15f;

        [Header("Scene References")]
        [SerializeField] private Light sunLight;
        [SerializeField] private RainVfxFollower rainVfx;

        private WeatherPreset _lastPreset = WeatherPreset.Dry;
        private bool _isDrivingStormWind;

        // Sunny baseline values matching PrototipoMove.unity
        private const float DrySunIntensity = 2.0f;
        private const float DrySunColorTemp = 5000f;
        private const float DryFogStart = 40f;
        private const float DryFogEnd = 110f;
        private static readonly Color DryFogColor = new Color(0.50f, 0.50f, 0.50f, 1f);

        private const float StormSunIntensity = 1.05f;
        private const float StormSunColorTemp = 7000f;
        private const float StormFogStart = 18f;
        private const float StormFogEnd = 68f;
        private static readonly Color StormFogColor = new Color(0.36f, 0.40f, 0.45f, 1f);

        public void ConfigureReferences(Light directionalLight, RainVfxFollower vfxFollower)
        {
            sunLight = directionalLight;
            rainVfx = vfxFollower;
        }

        private void OnEnable()
        {
            ApplyWeather();
        }

        private void OnValidate()
        {
            if (preset != _lastPreset)
            {
                ApplyPresetValues(preset);
                _lastPreset = preset;
            }

            ApplyWeather();
        }

        private void Update()
        {
            ApplyWeather();
        }

        private void OnDisable()
        {
            ResetWeatherGlobals();
            if (_isDrivingStormWind)
            {
                _isDrivingStormWind = false;
                WindPreviewTester.ResetWindGlobals();
            }

            if (rainVfx != null)
            {
                rainVfx.SetRainState(0f, Vector3.zero, 0f);
            }
        }

        [ContextMenu("Preset: Dry (OFF)")]
        public void SetDry()
        {
            preset = WeatherPreset.Dry;
            _lastPreset = preset;
            ApplyPresetValues(preset);
            ApplyWeather();
        }

        [ContextMenu("Preset: Damp After Rain (Wet Puddles, No Falling Rain)")]
        public void SetDampAfterRain()
        {
            preset = WeatherPreset.DampAfterRain;
            _lastPreset = preset;
            ApplyPresetValues(preset);
            ApplyWeather();
        }

        [ContextMenu("Preset: Light Rain")]
        public void SetLightRain()
        {
            preset = WeatherPreset.LightRain;
            _lastPreset = preset;
            ApplyPresetValues(preset);
            ApplyWeather();
        }

        [ContextMenu("Preset: Heavy Storm")]
        public void SetHeavyStorm()
        {
            preset = WeatherPreset.HeavyStorm;
            _lastPreset = preset;
            ApplyPresetValues(preset);
            ApplyWeather();
        }

        private void ApplyPresetValues(WeatherPreset targetPreset)
        {
            switch (targetPreset)
            {
                case WeatherPreset.Dry:
                    wetness = 0f;
                    rainIntensity = 0f;
                    puddleLevel = 0.55f;
                    rippleStrength = 0.85f;
                    break;
                case WeatherPreset.DampAfterRain:
                    wetness = 0.80f;
                    rainIntensity = 0f;
                    puddleLevel = 0.58f;
                    rippleStrength = 0.0f;
                    break;
                case WeatherPreset.LightRain:
                    wetness = 0.72f;
                    rainIntensity = 0.45f;
                    puddleLevel = 0.56f;
                    rippleStrength = 0.80f;
                    break;
                case WeatherPreset.HeavyStorm:
                    wetness = 1.0f;
                    rainIntensity = 1.0f;
                    puddleLevel = 0.68f;
                    rippleStrength = 1.0f;
                    break;
            }
        }

        public void ApplyWeather()
        {
            if (wetness <= 0.001f && rainIntensity <= 0.001f)
            {
                ResetWeatherGlobals();
            }
            else
            {
                Shader.SetGlobalVector(
                    GlobalWeatherParamsId,
                    new Vector4(wetness, rainIntensity, puddleLevel, rippleStrength));
            }

            Vector3 windDir = Vector3.zero;
            float windStrength = 0f;

            if (driveStormWind && rainIntensity > 0.005f)
            {
                _isDrivingStormWind = true;
                float rad = stormWindAzimuthDegrees * Mathf.Deg2Rad;
                windDir = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)).normalized;
                windStrength = rainIntensity * maxStormWindStrength;
                Shader.SetGlobalVector(GlobalWindDirectionId, new Vector4(windDir.x, 0f, windDir.z, windStrength));
                Shader.SetGlobalVector(GlobalWindParamsId, new Vector4(2.4f, 0.95f, 0.38f, 0.085f));
            }
            else if (_isDrivingStormWind)
            {
                _isDrivingStormWind = false;
                WindPreviewTester.ResetWindGlobals();
            }

            if (rainVfx != null)
            {
                rainVfx.SetRainState(rainIntensity, windDir, windStrength);
            }

            if (adaptLookDevAtmosphere)
            {
                float mood = Mathf.Clamp01(Mathf.Max(rainIntensity, wetness * 0.35f));
                if (sunLight != null)
                {
                    sunLight.intensity = Mathf.Lerp(DrySunIntensity, StormSunIntensity, mood);
                    sunLight.colorTemperature = Mathf.Lerp(DrySunColorTemp, StormSunColorTemp, mood);
                }

                RenderSettings.fogColor = Color.Lerp(DryFogColor, StormFogColor, mood);
                RenderSettings.fogStartDistance = Mathf.Lerp(DryFogStart, StormFogStart, mood);
                RenderSettings.fogEndDistance = Mathf.Lerp(DryFogEnd, StormFogEnd, mood);
            }
        }

        public static void ResetWeatherGlobals()
        {
            Shader.SetGlobalVector(GlobalWeatherParamsId, Vector4.zero);
        }
    }
}
