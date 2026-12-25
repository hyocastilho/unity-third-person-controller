using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PrototipoMove.Environment.Water
{
    /// <summary>
    /// Global, single-source-of-truth configuration for ALL water bodies in the project
    /// (lakes, ponds, pools, straight rivers, and curved/sloped spline streams).
    /// </summary>
    [CreateAssetMenu(
        fileName = "WaterGlobalConfig",
        menuName = "PrototipoMove/Environment/Water Global Config")]
    public sealed class WaterGlobalConfig : ScriptableObject
    {
        [Header("Underwater Atmosphere & Per-Pixel Waterline")]
        public Color underwaterFogColor = new Color(0.065f, 0.14f, 0.12f, 1f);
        [Min(0f)] public float underwaterFogStart = 0.35f;
        [Min(1f)] public float underwaterFogEnd = 13.0f;
        [Range(0f, 1f)] public float maxFullscreenWeight = 1.0f;
        [Range(0f, 0.05f)] public float waterlineWaveAmplitude = 0.0024f;
        [Min(0.05f)] public float waterlineActivationMargin = 0.22f;
        [Min(0f)] public float cameraLateralMargin = 1.6f;
        [Min(1f)] public float transitionSpeed = 14f;

        [Header("URP Post-Processing & Fullscreen References")]
        public VolumeProfile underwaterVolumeProfile;
        public ScriptableRendererData rendererData;
        public Material underwaterFullscreenMaterial;
        public string fullscreenFeatureName = "UnderwaterDistortion";

        [Header("Underwater Audio")]
        public bool enableAudioLowPass = true;
        [Range(250f, 3000f)] public float underwaterLowPassHz = 650f;

        [Header("Shader-Driven Player Ripples & Walking Splashes")]
        public bool enableShaderRipples = true;
        [Min(0.02f)] public float minContactDepth = 0.05f;
        [Min(0.5f)] public float maxSurfaceContactDepth = 1.72f;
        [Min(0.1f)] public float playerMaxRunSpeed = 5.5f;

        [Header("Subtle Walking Foot Splashes (Moving Only — No Ring Billboards)")]
        public bool enableWalkingSplashes = true;
        public GameObject wadingVfxPrefab;
        [Min(0.2f)] public float maxSplashDepth = 1.25f;
        [Min(0f)] public float surfaceSplashYOffset = 0.03f;
        [Min(0.1f)] public float movingSplashDistance = 0.55f;
        [Range(0, 16)] public int entrySplashBurstCount = 6;
    }
}
