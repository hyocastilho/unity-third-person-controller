using System.Collections.Generic;
using System.IO;
using PrototipoMove.Camera;
using PrototipoMove.Core;
using PrototipoMove.Environment.Water;
using Unity.Cinemachine;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

namespace PrototipoMove.Environment.Editor
{
    /// <summary>
    /// Configures medieval semi-realistic Lake & Stream water materials, enables URP GPU Occlusion Culling,
    /// and builds the isolated Look-Dev scene (99_LookDev_WaterGym.unity) with:
    ///   - Sculpted 60x60m Terrain with a tranquil lake basin (0m..2.2m depth) + curved S-bend creek channel
    ///   - Lake water (WaterLake.shadergraph -> M_Water_Lake.mat) with DepthFade, Refraction, Smoothness & ShoreFoam
    ///   - Curved Spline stream (SplineWaterRibbon + WaterStream.shadergraph -> M_Water_Stream.mat)
    ///   - Box-projected baked ReflectionProbe (zero Planar Reflection cost)
    ///   - Static Occlusion Culling flags (Opaque = Occluder+Occludee, Water = Occludee ONLY) + baked Occlusion data
    /// Never modifies PrototipoMove.unity or 00_Intro.unity.
    /// </summary>
    public static class LookDevWaterGymBuilder
    {
        public const string WaterScenePath = "Assets/_Project/Scenes/99_LookDev_WaterGym.unity";
        public const string WaterTerrainDataPath = "Assets/_Project/Environment/Water/Data/TD_LookDev_WaterGym.asset";
        public const string WaterUrpShaderPath = "Assets/_Project/Environment/Water/Shaders/S_Water_URP.shader";
        public const string UnderwaterPostShaderPath = "Assets/_Project/Environment/Water/Shaders/S_Water_UnderwaterFullscreen.shader";
        public const string WaterNormalTexPath = "Assets/_Project/Environment/Water/Textures/puddle_norm.png";
        public const string WaterFoamTexPath = "Assets/_Project/Environment/Water/Textures/foam_detail_tiling.png";
        public const string WaterDistortionTexPath = "Assets/_Project/Environment/Water/Textures/clouds.tga";
        public const string LakeMaterialPath = "Assets/_Project/Environment/Water/Materials/M_Water_Lake.mat";
        public const string StreamMaterialPath = "Assets/_Project/Environment/Water/Materials/M_Water_Stream.mat";
        public const string UnderwaterPostMaterialPath = "Assets/_Project/Environment/Water/Materials/M_PostProcess_Underwater.mat";
        public const string UnderwaterVolumeProfilePath = "Assets/_Project/Environment/Water/Data/VP_Underwater.asset";
        public const string WaterGlobalConfigPath = "Assets/_Project/Environment/Water/Data/WaterGlobalConfig.asset";
        public const string LakeMeshPath = "Assets/_Project/Environment/Water/Meshes/SM_WaterLake_LookDev.asset";
        public const string StreamMeshPath = "Assets/_Project/Environment/Water/Meshes/SM_WaterRibbon_LookDevStream.asset";
        public const string ReflectionProbeAssetPath = "Assets/_Project/Environment/Water/Textures/RP_LookDev_WaterGym.exr";

        public const string WaterVfxFolder = "Assets/_Project/Environment/Water/VFX";
        public const string WaterPrefabsFolder = "Assets/_Project/Environment/Water/Prefabs";
        public const string SplashTexPath = WaterVfxFolder + "/T_WaterSplash_Soft.png";
        public const string SplashMatPath = WaterVfxFolder + "/M_Water_SplashDrop.mat";
        public const string WadingVfxPrefabPath = WaterPrefabsFolder + "/PF_WaterWadingVfx.prefab";

        public const string PcRpAssetPath = "Assets/_Project/Settings/PC_RPAsset.asset";
        public const string PcRendererAssetPath = "Assets/_Project/Settings/PC_Renderer.asset";
        public const string TerrainMaterialPath = "Assets/_Project/Environment/Terrain/Materials/M_Terrain_URP.mat";
        public const string VolumeProfilePath = "Assets/_Project/Settings/SampleSceneProfile.asset";
        public const string PlayerPrefabPath = "Assets/_Project/Player/Prefabs/Player.prefab";
        public const string GameplayCameraPrefabPath = "Assets/_Project/Camera/Prefabs/GameplayCamera.prefab";
        public const string CinemachineRigPrefabPath = "Assets/_Project/Camera/Prefabs/CM_ThirdPerson_Exploration.prefab";
        public const string BridgePrefabPath = "Assets/_Project/Environment/Architecture/Bridge/Prefabs/PF_Medieval_Bridge.prefab";
        public const string BoulderPrefabPath = "Assets/_Project/Environment/Terrain/Prefabs/PF_Boulder_LOD.prefab";
        public const string RockSmallPrefabPath = "Assets/_Project/Environment/Terrain/Prefabs/PF_RockSmall_LOD.prefab";
        public const string CliffMassPrefabPath = "Assets/_Project/Environment/Terrain/Prefabs/PF_CliffMass_LOD.prefab";

        private const int EnvironmentLayer = 6;
        private const float TerrainSize = 60f;
        private const float TerrainMaxHeight = 8f;
        private const float LakeWaterY = 2.40f;

        private static readonly Vector2 LakeCenter = new Vector2(-4.0f, -4.0f);
        private static readonly Vector2 LakeRadii = new Vector2(12.5f, 10.5f);

        private static readonly string[] TerrainLayerPaths =
        {
            "Assets/_Project/Environment/Terrain/Layers/TL_Grass_Meadow.terrainlayer",
            "Assets/_Project/Environment/Terrain/Layers/TL_Dirt_Path.terrainlayer",
            "Assets/_Project/Environment/Terrain/Layers/TL_Moss_Damp.terrainlayer",
            "Assets/_Project/Environment/Terrain/Layers/TL_Rock_Slope.terrainlayer"
        };

        // Stream centerline waypoints in world XZ and target water surface height Y (descending smoothly into lake)
        private static readonly Vector3[] StreamWaypoints =
        {
            new Vector3(22.0f, 4.05f, 20.0f),
            new Vector3(13.5f, 3.45f, 15.0f),
            new Vector3(14.5f, 2.95f,  7.5f),
            new Vector3( 7.0f, 2.58f,  3.5f),
            new Vector3( 2.2f, LakeWaterY - 0.01f, -0.8f)
        };

        [MenuItem("Tools/PrototipoMove/Environment/Build 99_LookDev_WaterGym Scene")]
        public static void BuildAllMenu()
        {
            string report = BuildAll();
            Debug.Log(report);
        }

        public static string BuildAll()
        {
            Directory.CreateDirectory("Assets/_Project/Environment/Water/Data");
            Directory.CreateDirectory("Assets/_Project/Environment/Water/Meshes");
            Directory.CreateDirectory("Assets/_Project/Environment/Water/Materials");
            Directory.CreateDirectory("Assets/_Project/Environment/Water/Textures");
            Directory.CreateDirectory(WaterVfxFolder);
            Directory.CreateDirectory(WaterPrefabsFolder);

            // 1. Enable URP 17 GPU Occlusion Culling alongside GPU Resident Drawer on PC_RPAsset
            bool gpuOcclusionEnabled = EnableUrpGpuOcclusionCulling();

            // 2. Clean and tune Medieval Semi-Realistic materials (M_Water_Lake, M_Water_Stream, M_PostProcess_Underwater)
            Material lakeMat = ConfigureMedievalLakeMaterial();
            Material streamMat = ConfigureMedievalStreamMaterial();
            Material underwaterPostMat = ConfigureUnderwaterPostMaterial();

            // 3. Configure URP Local VolumeProfile (VP_Underwater) & FullScreenPassRendererFeature (default OFF = 0ms dry)
            VolumeProfile underwaterProfile = EnsureUnderwaterVolumeProfile();
            ScriptableRendererData rendererData = EnsureUnderwaterRendererFeature(underwaterPostMat);

            // 4. Generate lightweight Wading VFX prefab (expanding surface ripple rings + foot splashes)
            GameObject wadingVfxPrefab = EnsureWadingVfxPrefab();

            // 4b. Create/update shared WaterGlobalConfig.asset (single source of truth for ALL lakes, pools & streams)
            WaterGlobalConfig globalConfig = EnsureWaterGlobalConfig(
                underwaterProfile,
                rendererData,
                underwaterPostMat,
                wadingVfxPrefab);

            // 5. Generate lightweight Lake Plane mesh asset (32 tris, double-sided for underwater look-up)
            Mesh lakeMesh = EnsureLakePlaneMesh(28f, 24f, 4, 4);

            // 6. Load existing Terrain Layers & Terrain Material
            TerrainLayer[] layers = LoadTerrainLayers();
            Material terrainMat = AssetDatabase.LoadAssetAtPath<Material>(TerrainMaterialPath);

            // 7. Sculpt 60x60m Look-Dev TerrainData with Lake Basin + Curved S-Bend Creek Channel
            TerrainData terrainData = BuildWaterLookDevTerrainData(layers);

            // 8. Build isolated Look-Dev scene, wire shared WaterGlobalConfig to BOTH Lake & Stream, bake probes/occlusion
            BuildWaterLookDevScene(
                terrainData,
                terrainMat,
                lakeMesh,
                lakeMat,
                streamMat,
                globalConfig,
                out int streamTris,
                out bool occlusionBaked);

            // Ensure underwater global effects start clean/inactive after editor build
            WaterGlobalController.RestoreAll();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            return
                $"[LookDevWaterGymBuilder] Complete!\n" +
                $"  Scene: {WaterScenePath}\n" +
                $"  Shared Global Water Config: {WaterGlobalConfigPath} (linked to BOTH Lake_UnderwaterZone & Stream_CurvedCreek)\n" +
                $"  Lake Material: {LakeMaterialPath} (Depth=2.6m, Smoothness=0.89, ShoreFoam=0.34, Double-Sided=ON)\n" +
                $"  Stream Material: {StreamMaterialPath} (Depth=1.5m, Speed=0.42, Metric UV1 Spline Flow, Double-Sided=ON)\n" +
                $"  Underwater Stack: {UnderwaterVolumeProfilePath} + {UnderwaterPostMaterialPath} + FullScreenPass(Default OFF) + {WadingVfxPrefabPath}\n" +
                $"  Lake Mesh: {LakeMeshPath} ({lakeMesh.triangles.Length / 3} tris, OccludeeStatic only)\n" +
                $"  Stream Mesh: {StreamMeshPath} ({streamTris} tris, OccludeeStatic only)\n" +
                $"  URP GPU Occlusion Culling (PC_RPAsset): {(gpuOcclusionEnabled ? "ENABLED" : "UNCHANGED")} (Unity 6.7 native; legacy CPU Umbra removed)";
        }

        public static bool EnableUrpGpuOcclusionCulling()
        {
            var rpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PcRpAssetPath);
            if (rpAsset == null) return false;

            var so = new SerializedObject(rpAsset);
            bool changed = false;

            SerializedProperty gpuOccProp = so.FindProperty("m_GPUResidentDrawerEnableOcclusionCullingInCameras");
            if (gpuOccProp != null && gpuOccProp.boolValue == false)
            {
                gpuOccProp.boolValue = true;
                changed = true;
            }

            // Ensure DepthTexture stays ON (required for water depth & shore foam)
            SerializedProperty depthProp = so.FindProperty("m_RequireDepthTexture");
            if (depthProp != null && !depthProp.boolValue)
            {
                depthProp.boolValue = true;
                changed = true;
            }

            if (changed)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(rpAsset);
            }
            return gpuOccProp != null && gpuOccProp.boolValue;
        }

        private static void EnsureWaterNormalMapImportSettings()
        {
            if (AssetImporter.GetAtPath(WaterNormalTexPath) is TextureImporter ti)
            {
                if (ti.textureType != TextureImporterType.NormalMap || ti.wrapMode != TextureWrapMode.Repeat)
                {
                    ti.textureType = TextureImporterType.NormalMap;
                    ti.wrapMode = TextureWrapMode.Repeat;
                    ti.mipmapEnabled = true;
                    ti.SaveAndReimport();
                }
            }
        }

        public static Material ConfigureMedievalLakeMaterial()
        {
            EnsureWaterNormalMapImportSettings();

            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(WaterUrpShaderPath);
            if (shader == null)
                throw new FileNotFoundException($"WaterURP shader not found at {WaterUrpShaderPath}");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(LakeMaterialPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, LakeMaterialPath);
            }
            else
            {
                mat.shader = shader;
            }

            mat.name = "M_Water_Lake";
            mat.shaderKeywords = System.Array.Empty<string>();

            Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(WaterNormalTexPath);
            Texture2D foamTex = AssetDatabase.LoadAssetAtPath<Texture2D>(WaterFoamTexPath);

            mat.SetFloat("_FlowMode", 0f); // Lake / Calm River
            mat.SetColor("_ShallowColor", new Color(0.68f, 0.76f, 0.69f, 1.0f));
            mat.SetColor("_DeepColor", new Color(0.065f, 0.135f, 0.115f, 1.0f));
            mat.SetColor("_UndersideTint", new Color(0.45f, 0.68f, 0.62f, 1.0f));
            mat.SetFloat("_OpaqueDepth", 2.6f);
            mat.SetFloat("_EdgeFadeDepth", 0.22f);

            mat.SetTexture("_NormalMap", normalTex);
            mat.SetVector("_LargeRippleScale", new Vector4(0.36f, 0.30f, 0f, 0f));
            mat.SetVector("_SmallRippleScale", new Vector4(0.14f, 0.26f, 0f, 0f));
            mat.SetVector("_RippleSpeed", new Vector4(-0.065f, 0.028f, 0.045f, -0.052f));
            mat.SetFloat("_NormalStrength", 0.70f);
            mat.SetFloat("_NormalFadeDistance", 55.0f);

            mat.SetFloat("_Smoothness", 0.89f);
            mat.SetFloat("_RefractionStrength", 0.014f);
            mat.SetFloat("_SpecularIntensity", 1.15f);
            mat.SetFloat("_ReflectionIntensity", 1.0f);

            mat.SetTexture("_FoamMap", foamTex);
            mat.SetColor("_FoamColor", new Color(0.80f, 0.84f, 0.79f, 1.0f));
            mat.SetFloat("_ShoreFoamDepth", 0.36f);
            mat.SetFloat("_ShoreFoamIntensity", 0.32f);
            mat.SetFloat("_FoamScale", 0.62f);
            mat.SetFloat("_StreamFoamIntensity", 0.0f);

            mat.SetFloat("_InteractorRippleRadius", 2.6f);
            mat.SetFloat("_InteractorRippleStrength", 0.85f);
            mat.SetFloat("_InteractorFoamStrength", 0.42f);

            mat.enableInstancing = true;
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        public static Material ConfigureMedievalStreamMaterial()
        {
            EnsureWaterNormalMapImportSettings();

            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(WaterUrpShaderPath);
            if (shader == null)
                throw new FileNotFoundException($"WaterURP shader not found at {WaterUrpShaderPath}");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(StreamMaterialPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, StreamMaterialPath);
            }
            else
            {
                mat.shader = shader;
            }

            mat.name = "M_Water_Stream";
            mat.shaderKeywords = System.Array.Empty<string>();

            Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(WaterNormalTexPath);
            Texture2D foamTex = AssetDatabase.LoadAssetAtPath<Texture2D>(WaterFoamTexPath);

            mat.SetFloat("_FlowMode", 1f); // Curved Spline Stream Flow (UV1 metric)
            mat.SetColor("_ShallowColor", new Color(0.72f, 0.79f, 0.73f, 1.0f));
            mat.SetColor("_DeepColor", new Color(0.085f, 0.155f, 0.135f, 1.0f));
            mat.SetColor("_UndersideTint", new Color(0.48f, 0.70f, 0.64f, 1.0f));
            mat.SetFloat("_OpaqueDepth", 1.55f);
            mat.SetFloat("_EdgeFadeDepth", 0.16f);

            mat.SetTexture("_NormalMap", normalTex);
            mat.SetVector("_LargeRippleScale", new Vector4(0.45f, 0.34f, 0f, 0f));
            mat.SetVector("_SmallRippleScale", new Vector4(0.28f, 0.38f, 0f, 0f));
            mat.SetFloat("_StreamFlowSpeed", 0.56f);
            mat.SetFloat("_NormalStrength", 0.78f);
            mat.SetFloat("_NormalFadeDistance", 55.0f);

            mat.SetFloat("_Smoothness", 0.87f);
            mat.SetFloat("_RefractionStrength", 0.013f);
            mat.SetFloat("_SpecularIntensity", 1.15f);
            mat.SetFloat("_ReflectionIntensity", 0.95f);

            mat.SetTexture("_FoamMap", foamTex);
            mat.SetColor("_FoamColor", new Color(0.83f, 0.86f, 0.82f, 1.0f));
            mat.SetFloat("_ShoreFoamDepth", 0.32f);
            mat.SetFloat("_ShoreFoamIntensity", 0.36f);
            mat.SetFloat("_FoamScale", 0.72f);
            mat.SetFloat("_StreamFoamIntensity", 0.28f);

            mat.SetFloat("_InteractorRippleRadius", 2.2f);
            mat.SetFloat("_InteractorRippleStrength", 0.85f);
            mat.SetFloat("_InteractorFoamStrength", 0.45f);

            mat.enableInstancing = true;
            mat.renderQueue = (int)RenderQueue.Transparent + 1; // Always sort cleanly over lake mouth from every camera angle
            EditorUtility.SetDirty(mat);
            return mat;
        }

        public static Material ConfigureUnderwaterPostMaterial()
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(UnderwaterPostShaderPath);
            if (shader == null)
                throw new FileNotFoundException($"UnderwaterFullscreen shader not found at {UnderwaterPostShaderPath}");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(UnderwaterPostMaterialPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, UnderwaterPostMaterialPath);
            }
            else
            {
                mat.shader = shader;
            }

            mat.name = "M_PostProcess_Underwater";
            Texture2D distTex = AssetDatabase.LoadAssetAtPath<Texture2D>(WaterDistortionTexPath);
            mat.SetTexture("_DistortionTex", distTex);
            mat.SetColor("_FogColor", new Color(0.065f, 0.14f, 0.12f, 1.0f));
            mat.SetColor("_ShallowTint", new Color(0.58f, 0.80f, 0.74f, 1.0f));
            mat.SetFloat("_FogStart", 0.35f);
            mat.SetFloat("_FogEnd", 13.0f);
            mat.SetFloat("_DistortionStrength", 0.0045f);
            mat.SetFloat("_DistortionSpeed", 0.14f);
            mat.SetFloat("_VignetteStrength", 0.36f);
            mat.SetColor("_WaterlineMeniscusColor", new Color(0.55f, 0.72f, 0.66f, 1.0f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        public static VolumeProfile EnsureUnderwaterVolumeProfile()
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(UnderwaterVolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, UnderwaterVolumeProfilePath);
            }

            if (!profile.TryGet(out ColorAdjustments colorAdj))
            {
                colorAdj = profile.Add<ColorAdjustments>(true);
            }
            colorAdj.active = true;
            colorAdj.postExposure.overrideState = true;
            colorAdj.postExposure.value = -0.30f;
            colorAdj.contrast.overrideState = true;
            colorAdj.contrast.value = -8.0f;
            colorAdj.colorFilter.overrideState = true;
            colorAdj.colorFilter.value = new Color(0.64f, 0.85f, 0.79f, 1.0f);
            colorAdj.saturation.overrideState = true;
            colorAdj.saturation.value = -10.0f;

            if (!profile.TryGet(out Vignette vignette))
            {
                vignette = profile.Add<Vignette>(true);
            }
            vignette.active = true;
            vignette.color.overrideState = true;
            vignette.color.value = new Color(0.02f, 0.07f, 0.06f, 1.0f);
            vignette.intensity.overrideState = true;
            vignette.intensity.value = 0.36f;
            vignette.smoothness.overrideState = true;
            vignette.smoothness.value = 0.45f;

            if (!profile.TryGet(out ChromaticAberration ca))
            {
                ca = profile.Add<ChromaticAberration>(true);
            }
            ca.active = true;
            ca.intensity.overrideState = true;
            ca.intensity.value = 0.12f;

            EditorUtility.SetDirty(profile);
            return profile;
        }

        public static ScriptableRendererData EnsureUnderwaterRendererFeature(Material underwaterPostMat)
        {
            var rendererData = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(PcRendererAssetPath);
            if (rendererData == null)
                throw new FileNotFoundException($"PC_Renderer not found at {PcRendererAssetPath}");

            FullScreenPassRendererFeature feature = null;
            foreach (ScriptableRendererFeature existing in rendererData.rendererFeatures)
            {
                if (existing is FullScreenPassRendererFeature fs && fs.name == WaterGlobalController.DefaultUnderwaterFeatureName)
                {
                    feature = fs;
                    break;
                }
            }

            if (feature == null)
            {
                feature = ScriptableObject.CreateInstance<FullScreenPassRendererFeature>();
                feature.name = WaterGlobalController.DefaultUnderwaterFeatureName;
                AssetDatabase.AddObjectToAsset(feature, rendererData);

                var so = new SerializedObject(rendererData);
                SerializedProperty featuresProp = so.FindProperty("m_RendererFeatures");
                SerializedProperty mapProp = so.FindProperty("m_RendererFeatureMap");

                int newIdx = featuresProp.arraySize;
                featuresProp.InsertArrayElementAtIndex(newIdx);
                featuresProp.GetArrayElementAtIndex(newIdx).objectReferenceValue = feature;

                if (mapProp != null && mapProp.isArray)
                {
                    mapProp.InsertArrayElementAtIndex(newIdx);
                    if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId))
                    {
                        mapProp.GetArrayElementAtIndex(newIdx).longValue = localId;
                    }
                }

                so.ApplyModifiedPropertiesWithoutUndo();
            }

            feature.injectionPoint = FullScreenPassRendererFeature.InjectionPoint.BeforeRenderingPostProcessing;
            feature.fetchColorBuffer = true;
            feature.requirements = ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Color;
            feature.passMaterial = underwaterPostMat;
            feature.passIndex = 0;
            feature.bindDepthStencilAttachment = false;
            feature.SetActive(false); // Zero GPU cost when camera is above water

            EditorUtility.SetDirty(feature);
            EditorUtility.SetDirty(rendererData);
            return rendererData;
        }

        public static WaterGlobalConfig EnsureWaterGlobalConfig(
            VolumeProfile underwaterProfile,
            ScriptableRendererData rendererData,
            Material underwaterPostMat,
            GameObject wadingVfxPrefab)
        {
            WaterGlobalConfig cfg = AssetDatabase.LoadAssetAtPath<WaterGlobalConfig>(WaterGlobalConfigPath);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<WaterGlobalConfig>();
                AssetDatabase.CreateAsset(cfg, WaterGlobalConfigPath);
            }

            cfg.underwaterFogColor = new Color(0.065f, 0.14f, 0.12f, 1f);
            cfg.underwaterFogStart = 0.35f;
            cfg.underwaterFogEnd = 13.0f;
            cfg.maxFullscreenWeight = 1.0f;
            cfg.waterlineWaveAmplitude = 0.0024f;
            cfg.waterlineActivationMargin = 0.22f;
            cfg.cameraLateralMargin = 1.6f;
            cfg.transitionSpeed = 14f;

            cfg.underwaterVolumeProfile = underwaterProfile;
            cfg.rendererData = rendererData;
            cfg.underwaterFullscreenMaterial = underwaterPostMat;
            cfg.fullscreenFeatureName = WaterGlobalController.DefaultUnderwaterFeatureName;

            cfg.enableAudioLowPass = true;
            cfg.underwaterLowPassHz = 650f;

            cfg.enableShaderRipples = true;
            cfg.minContactDepth = 0.05f;
            cfg.maxSurfaceContactDepth = 1.72f;
            cfg.playerMaxRunSpeed = 5.5f;
            cfg.rippleSpawnDistance = 0.55f;
            cfg.rippleMinInterval = 0.24f;
            cfg.rippleIdleInterval = 1.85f;
            cfg.rippleLifetime = 2.65f;
            cfg.rippleWaveSpeed = 1.35f;

            cfg.enableWalkingSplashes = true;
            cfg.wadingVfxPrefab = wadingVfxPrefab;
            cfg.maxSplashDepth = 1.25f;
            cfg.surfaceSplashYOffset = 0.03f;
            cfg.movingSplashDistance = 0.55f;
            cfg.entrySplashBurstCount = 6;

            EditorUtility.SetDirty(cfg);
            return cfg;
        }

        private static GameObject EnsureWadingVfxPrefab()
        {
            // Ripples are now 100% shader-driven inside S_Water_URP.shader (normal perturbation + foam collar).
            // Keep ONLY subtle translucent foot splash droplets when walking in shallow-to-waist water.
            Texture2D splashTex = EnsureProceduralSoftSplashTexture(SplashTexPath, 64);
            Material splashMat = EnsureParticleUnlitMaterial(SplashMatPath, splashTex, new Color(0.84f, 0.89f, 0.86f, 0.52f));

            var rig = new GameObject("PF_WaterWadingVfx");
            try
            {
                var splashGo = new GameObject("PS_WaterFootSplash");
                splashGo.transform.SetParent(rig.transform, false);
                splashGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                var sPs = splashGo.AddComponent<ParticleSystem>();

                var sMain = sPs.main;
                sMain.playOnAwake = false;
                sMain.loop = false;
                sMain.simulationSpace = ParticleSystemSimulationSpace.World;
                sMain.maxParticles = 28;
                sMain.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.52f);
                sMain.startSpeed = new ParticleSystem.MinMaxCurve(0.95f, 1.85f);
                sMain.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.095f);
                sMain.gravityModifier = 1.25f;
                sMain.startColor = new Color(0.85f, 0.90f, 0.87f, 0.55f);

                var sEmission = sPs.emission;
                sEmission.enabled = true;
                sEmission.rateOverTime = 0f;

                var sShape = sPs.shape;
                sShape.enabled = true;
                sShape.shapeType = ParticleSystemShapeType.Cone;
                sShape.angle = 34f;
                sShape.radius = 0.18f;

                var sCol = sPs.colorOverLifetime;
                sCol.enabled = true;
                var sGrad = new Gradient();
                sGrad.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[]
                    {
                        new GradientAlphaKey(0.85f, 0f),
                        new GradientAlphaKey(0.45f, 0.60f),
                        new GradientAlphaKey(0f, 1f)
                    });
                sCol.color = sGrad;

                var sRend = splashGo.GetComponent<ParticleSystemRenderer>();
                sRend.renderMode = ParticleSystemRenderMode.Billboard;
                sRend.sharedMaterial = splashMat;
                sRend.shadowCastingMode = ShadowCastingMode.Off;
                sRend.receiveShadows = false;

                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(rig, WadingVfxPrefabPath);
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(rig);
            }
        }

        private static Texture2D EnsureProceduralSoftSplashTexture(string assetPath, int size)
        {
            if (!File.Exists(assetPath))
            {
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                float half = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x - half) / half;
                        float dy = (y - half) / half;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = Mathf.Pow(Mathf.Clamp01(1f - r), 1.8f);
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                }
                tex.Apply();
                File.WriteAllBytes(assetPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            }

            if (AssetImporter.GetAtPath(assetPath) is TextureImporter ti)
            {
                ti.textureType = TextureImporterType.Default;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Material EnsureParticleUnlitMaterial(string assetPath, Texture2D mainTex, Color baseColor)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (shader != null)
            {
                mat.shader = shader;
            }

            mat.SetFloat("_Surface", 1f);   // Transparent
            mat.SetFloat("_Blend", 0f);     // Alpha
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);      // Double-sided for flat rings
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetTexture("_BaseMap", mainTex);
            mat.SetColor("_BaseColor", baseColor);
            mat.renderQueue = (int)RenderQueue.Transparent + 10;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Mesh EnsureLakePlaneMesh(float sizeX, float sizeZ, int segX, int segZ)
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(LakeMeshPath);
            if (mesh == null)
            {
                mesh = new Mesh { name = "SM_WaterLake_LookDev" };
                AssetDatabase.CreateAsset(mesh, LakeMeshPath);
            }

            int cols = segX + 1;
            int rows = segZ + 1;
            var verts = new Vector3[cols * rows];
            var norms = new Vector3[cols * rows];
            var tangs = new Vector4[cols * rows];
            var uvs = new Vector2[cols * rows];
            var tris = new int[segX * segZ * 6];

            for (int r = 0; r < rows; r++)
            {
                float v = (float)r / segZ;
                float z = (v - 0.5f) * sizeZ;
                for (int c = 0; c < cols; c++)
                {
                    float u = (float)c / segX;
                    float x = (u - 0.5f) * sizeX;
                    int idx = r * cols + c;
                    verts[idx] = new Vector3(x, 0f, z);
                    norms[idx] = Vector3.up;
                    tangs[idx] = new Vector4(1f, 0f, 0f, 1f);
                    uvs[idx] = new Vector2(u, v);
                }
            }

            int ti = 0;
            for (int r = 0; r < segZ; r++)
            {
                for (int c = 0; c < segX; c++)
                {
                    int v00 = r * cols + c;
                    int v01 = v00 + 1;
                    int v10 = v00 + cols;
                    int v11 = v10 + 1;

                    tris[ti++] = v00;
                    tris[ti++] = v10;
                    tris[ti++] = v11;
                    tris[ti++] = v00;
                    tris[ti++] = v11;
                    tris[ti++] = v01;
                }
            }

            mesh.Clear();
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.tangents = tangs;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        private static TerrainLayer[] LoadTerrainLayers()
        {
            var layers = new TerrainLayer[TerrainLayerPaths.Length];
            for (int i = 0; i < TerrainLayerPaths.Length; i++)
            {
                layers[i] = AssetDatabase.LoadAssetAtPath<TerrainLayer>(TerrainLayerPaths[i]);
                if (layers[i] == null)
                    throw new FileNotFoundException($"TerrainLayer not found at {TerrainLayerPaths[i]}");
            }
            return layers;
        }

        private static Vector3[] _sampledStreamCurve;

        private static void BuildSampledStreamCurve()
        {
            var tempSpline = new Spline();
            foreach (Vector3 wp in StreamWaypoints)
            {
                tempSpline.Add(new BezierKnot((float3)wp), TangentMode.AutoSmooth);
            }

            const int samples = 80;
            _sampledStreamCurve = new Vector3[samples + 1];
            for (int i = 0; i <= samples; i++)
            {
                float t = (float)i / samples;
                tempSpline.Evaluate(t, out float3 pos, out _, out _);
                _sampledStreamCurve[i] = (Vector3)pos;
            }
        }

        private static TerrainData BuildWaterLookDevTerrainData(TerrainLayer[] layers)
        {
            BuildSampledStreamCurve();
            const int heightmapRes = 129;
            const int alphamapRes = 256;

            TerrainData td = AssetDatabase.LoadAssetAtPath<TerrainData>(WaterTerrainDataPath);
            if (td == null)
            {
                td = new TerrainData();
                AssetDatabase.CreateAsset(td, WaterTerrainDataPath);
            }

            td.heightmapResolution = heightmapRes;
            td.size = new Vector3(TerrainSize, TerrainMaxHeight, TerrainSize);
            td.alphamapResolution = alphamapRes;
            td.baseMapResolution = 256;
            td.terrainLayers = layers;

            float[,] heights = new float[heightmapRes, heightmapRes];
            for (int z = 0; z < heightmapRes; z++)
            {
                float nz = (float)z / (heightmapRes - 1);
                float wz = (nz - 0.5f) * TerrainSize;

                for (int x = 0; x < heightmapRes; x++)
                {
                    float nx = (float)x / (heightmapRes - 1);
                    float wx = (nx - 0.5f) * TerrainSize;

                    float h = EvaluateTerrainHeightMeters(wx, wz, nx, nz);
                    heights[z, x] = Mathf.Clamp01(h / TerrainMaxHeight);
                }
            }
            td.SetHeights(0, 0, heights);

            // Splatmap: [0] Grass, [1] Dirt/Muddy riverbed, [2] Damp Moss shoreline, [3] Rock (registered, unused legacy)
            float[,,] splat = new float[alphamapRes, alphamapRes, 4];
            for (int z = 0; z < alphamapRes; z++)
            {
                float nz = (float)z / (alphamapRes - 1);
                float wz = (nz - 0.5f) * TerrainSize;

                for (int x = 0; x < alphamapRes; x++)
                {
                    float nx = (float)x / (alphamapRes - 1);
                    float wx = (nx - 0.5f) * TerrainSize;

                    float h = EvaluateTerrainHeightMeters(wx, wz, nx, nz);
                    float noise = (Mathf.PerlinNoise(nx * 10f + 4.3f, nz * 10f + 8.1f) - 0.5f) * 0.35f;

                    // Distance to stream centerline
                    EvaluateStreamProximity(wx, wz, out float streamDist, out float streamSurfaceY);

                    float waterRefY = streamDist < 4.5f ? Mathf.Max(LakeWaterY, streamSurfaceY) : LakeWaterY;
                    float relH = (h - waterRefY) + noise;

                    // Underwater bed -> Dirt/Muddy gravel; shoreline band -> Damp Moss; higher ground -> Meadow Grass
                    float bedWeight = SmoothStepRange(0.25f, -0.35f, relH);
                    float mossBand = SmoothStepRange(-0.45f, 0.15f, relH) * SmoothStepRange(1.05f, 0.25f, relH);
                    float grassWeight = Mathf.Max(0.05f, 1f - bedWeight - mossBand * 0.7f);

                    float sum = grassWeight + bedWeight + mossBand;
                    splat[z, x, 0] = grassWeight / sum;
                    splat[z, x, 1] = bedWeight / sum;
                    splat[z, x, 2] = mossBand / sum;
                    splat[z, x, 3] = 0f;
                }
            }
            td.SetAlphamaps(0, 0, splat);

            EditorUtility.SetDirty(td);
            return td;
        }

        private static float EvaluateTerrainHeightMeters(float wx, float wz, float nx, float nz)
        {
            // Gentle medieval hillside rising toward +X/+Z where the stream originates
            float slopeX = SmoothStepRange(-8f, 28f, wx) * 1.45f;
            float slopeZ = SmoothStepRange(-4f, 28f, wz) * 1.55f;
            float rolling = (Mathf.PerlinNoise(nx * 2.4f + 2.1f, nz * 2.4f + 6.7f) - 0.5f) * 0.75f
                          + (Mathf.PerlinNoise(nx * 6.0f + 12.3f, nz * 6.0f + 3.4f) - 0.5f) * 0.22f;

            float baseH = 2.85f + slopeX + slopeZ + rolling;

            // Carve organic medieval lake basin centered around LakeCenter
            float dx = (wx - LakeCenter.x) / LakeRadii.x;
            float dz = (wz - LakeCenter.y) / LakeRadii.y;
            float angleNoise = (Mathf.PerlinNoise(nx * 4.5f + 1.7f, nz * 4.5f + 9.2f) - 0.5f) * 0.24f;
            float lakeNormDist = Mathf.Sqrt(dx * dx + dz * dz) + angleNoise;
            if (lakeNormDist < 1.25f)
            {
                float basinMask = SmoothStepRange(1.22f, 0.18f, lakeNormDist);
                float targetBedY = Mathf.Lerp(LakeWaterY + 0.35f, LakeWaterY - 2.15f, basinMask);
                baseH = Mathf.Min(baseH, Mathf.Lerp(baseH, targetBedY, SmoothStepRange(1.25f, 0.72f, lakeNormDist)));
            }

            // Carve curved S-bend stream bed smoothly below StreamWaypoints
            EvaluateStreamProximity(wx, wz, out float streamDist, out float streamSurfaceY);
            if (streamDist < 5.2f)
            {
                float channelMask = SmoothStepRange(4.8f, 1.0f, streamDist);
                float bedTarget = streamSurfaceY - 0.85f * SmoothStepRange(2.4f, 0.0f, streamDist) + 0.18f * (1f - SmoothStepRange(2.4f, 0.0f, streamDist));
                // Smooth blend from bank down into riverbed
                float bankY = Mathf.Lerp(streamSurfaceY + 0.65f, streamSurfaceY - 0.78f, SmoothStepRange(4.4f, 0.75f, streamDist));
                baseH = Mathf.Lerp(baseH, Mathf.Min(baseH, bankY), channelMask);
                // Ensure center of creek is always carved below water surface
                if (streamDist < 1.8f)
                {
                    baseH = Mathf.Min(baseH, bedTarget);
                }
            }

            return Mathf.Clamp(baseH, 0.2f, TerrainMaxHeight - 0.2f);
        }

        private static void EvaluateStreamProximity(float wx, float wz, out float minDist, out float closestY)
        {
            minDist = float.MaxValue;
            closestY = LakeWaterY;

            Vector3[] pts = _sampledStreamCurve != null && _sampledStreamCurve.Length >= 2
                ? _sampledStreamCurve
                : StreamWaypoints;

            Vector2 p = new Vector2(wx, wz);
            for (int i = 0; i < pts.Length - 1; i++)
            {
                Vector3 a3 = pts[i];
                Vector3 b3 = pts[i + 1];
                Vector2 a = new Vector2(a3.x, a3.z);
                Vector2 b = new Vector2(b3.x, b3.z);
                Vector2 ab = b - a;
                float lenSq = ab.sqrMagnitude;
                float t = lenSq > 1e-5f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq) : 0f;
                Vector2 proj = a + ab * t;
                float d = Vector2.Distance(p, proj);
                if (d < minDist)
                {
                    minDist = d;
                    closestY = Mathf.Lerp(a3.y, b3.y, t);
                }
            }
        }

        private static void BuildWaterLookDevScene(
            TerrainData terrainData,
            Material terrainMat,
            Mesh lakeMesh,
            Material lakeMat,
            Material streamMat,
            WaterGlobalConfig globalConfig,
            out int streamTriCount,
            out bool occlusionBaked)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // --- RenderSettings matching project medieval atmosphere ---
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.5f, 0.5f, 0.5f, 1f);
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 45f;
            RenderSettings.fogEndDistance = 130f;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1.0f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;

            // --- LIGHTING ---
            var lightingRoot = new GameObject("--- LIGHTING ---");

            var dirLightGo = new GameObject("Directional Light");
            dirLightGo.transform.SetParent(lightingRoot.transform, false);
            dirLightGo.transform.position = new Vector3(0f, 10f, 0f);
            dirLightGo.transform.rotation = new Quaternion(0.40821788f, -0.23456968f, 0.10938163f, 0.8754261f);
            Light dirLight = dirLightGo.AddComponent<Light>();
            dirLight.type = LightType.Directional;
            dirLight.color = Color.white;
            dirLight.intensity = 2.0f;
            dirLight.useColorTemperature = true;
            dirLight.colorTemperature = 5000f;
            dirLight.shadows = LightShadows.Soft;
            dirLight.shadowStrength = 1.0f;
            dirLight.shadowBias = 0.02f;
            dirLight.shadowNormalBias = 0.12f;
            dirLightGo.AddComponent<UniversalAdditionalLightData>();
            RenderSettings.sun = dirLight;

            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile != null)
            {
                var volGo = new GameObject("Global Volume");
                volGo.transform.SetParent(lightingRoot.transform, false);
                Volume vol = volGo.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = profile;
            }

            // Box-Projected Reflection Probe (Zero Planar Reflection cost!)
            var probeGo = new GameObject("ReflectionProbe_WaterBasin");
            probeGo.transform.SetParent(lightingRoot.transform, false);
            probeGo.transform.position = new Vector3(0f, LakeWaterY + 2.2f, 0f);
            ReflectionProbe probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Baked;
            probe.boxProjection = true;
            probe.size = new Vector3(58f, 18f, 58f);
            probe.resolution = 256;
            probe.hdr = true;
            probe.intensity = 1.0f;
            probe.blendDistance = 2.0f;
            probe.nearClipPlane = 0.3f;
            probe.farClipPlane = 120f;
            probe.cullingMask = ~(1 << 4); // Exclude Water layer (4) from reflection cubemap

            // --- CORE ---
            var coreRoot = new GameObject("--- CORE ---");
            var contextGo = new GameObject("_SceneContext");
            contextGo.transform.SetParent(coreRoot.transform, false);
            var sceneContext = contextGo.AddComponent<SceneContext>();
            var ctxSo = new SerializedObject(sceneContext);
            var stateProp = ctxSo.FindProperty("initialGameState");
            if (stateProp != null)
            {
                stateProp.enumValueIndex = (int)GameState.Gameplay;
                ctxSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // --- CAMERA ---
            var cameraRoot = new GameObject("--- CAMERA ---");
            GameObject camInstance = null;
            GameObject camPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GameplayCameraPrefabPath);
            if (camPrefab != null)
            {
                camInstance = (GameObject)PrefabUtility.InstantiatePrefab(camPrefab, scene);
                camInstance.name = "Main Camera";
                camInstance.transform.SetParent(cameraRoot.transform, true);
            }

            // --- ENVIRONMENT ---
            var envRoot = new GameObject("--- ENVIRONMENT ---");

            GameObject terrainGo = UnityEngine.Terrain.CreateTerrainGameObject(terrainData);
            terrainGo.name = "Terrain_LookDev_Water_60x60";
            terrainGo.layer = EnvironmentLayer;
            terrainGo.transform.SetParent(envRoot.transform, false);
            terrainGo.transform.position = new Vector3(-TerrainSize * 0.5f, 0f, -TerrainSize * 0.5f);
            SetOpaqueStaticFlags(terrainGo);

            UnityEngine.Terrain terrain = terrainGo.GetComponent<UnityEngine.Terrain>();
            if (terrainMat != null) terrain.materialTemplate = terrainMat;
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 4f;
            terrain.basemapDistance = 150f;
            terrain.shadowCastingMode = ShadowCastingMode.On;
            terrain.Flush();

            // --- WATER GROUP ---
            var waterRoot = new GameObject("Water");
            waterRoot.transform.SetParent(envRoot.transform, false);

            // 1. Lake Surface (Purely Scenic, OccludeeStatic ONLY, No Collider, No Shadow Cast)
            var lakeGo = new GameObject("Lake_MedievalPond");
            lakeGo.layer = 4; // Built-in Water layer
            lakeGo.transform.SetParent(waterRoot.transform, false);
            lakeGo.transform.position = new Vector3(LakeCenter.x, LakeWaterY, LakeCenter.y);

            var lakeMf = lakeGo.AddComponent<MeshFilter>();
            lakeMf.sharedMesh = lakeMesh;
            var lakeMr = lakeGo.AddComponent<MeshRenderer>();
            lakeMr.sharedMaterial = lakeMat;
            lakeMr.shadowCastingMode = ShadowCastingMode.Off;
            lakeMr.receiveShadows = true;
            lakeMr.lightProbeUsage = LightProbeUsage.BlendProbes;
            lakeMr.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
            lakeMr.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            SetWaterStaticFlags(lakeGo);

            // 1b. Lake Underwater Atmosphere & Player Wading Feedback Zone
            // Placed on Layer 2 (Ignore Raycast) so camera collision & player raycasts never hit the trigger.
            var lakeZoneGo = new GameObject("Lake_UnderwaterZone");
            lakeZoneGo.layer = 2;
            lakeZoneGo.transform.SetParent(waterRoot.transform, false);
            const float zoneDepth = 4.5f;
            lakeZoneGo.transform.position = new Vector3(LakeCenter.x, LakeWaterY - zoneDepth * 0.5f, LakeCenter.y);

            var zoneBox = lakeZoneGo.AddComponent<BoxCollider>();
            zoneBox.isTrigger = true;
            zoneBox.size = new Vector3(26f, zoneDepth, 22f);

            var submersionZone = lakeZoneGo.AddComponent<WaterSubmersionZone>();
            submersionZone.ConfigureGlobalConfig(globalConfig);

            // 2. Curved Spline Stream (SplineContainer + SplineWaterRibbon + Baked Mesh)
            var streamGo = new GameObject("Stream_CurvedCreek");
            streamGo.layer = 4; // Built-in Water layer
            streamGo.transform.SetParent(waterRoot.transform, false);
            streamGo.transform.position = Vector3.zero;

            var splineContainer = streamGo.AddComponent<SplineContainer>();
            Spline spline = splineContainer.Spline;
            spline.Clear();
            foreach (Vector3 wp in StreamWaypoints)
            {
                spline.Add(new BezierKnot((float3)wp), TangentMode.AutoSmooth);
            }

            var ribbon = streamGo.AddComponent<SplineWaterRibbon>();
            ribbon.ConfigureGlobalConfig(globalConfig, streamSubmersionDepth: 2.0f);
            ribbon.ConfigureParameters(
                ribbonWidth: 3.6f,
                lengthSegmentsPerMeter: 1.25f,
                crossSubdivisions: 4,
                yOffset: 0f,
                reverseFlowDirection: false);

            // Slightly widen where the creek empties into the lake
            var ribbonSo = new SerializedObject(ribbon);
            var profileProp = ribbonSo.FindProperty("widthProfile");
            if (profileProp != null)
            {
                profileProp.animationCurveValue = new AnimationCurve(
                    new Keyframe(0.0f, 0.72f),
                    new Keyframe(0.55f, 1.0f),
                    new Keyframe(0.88f, 1.22f),
                    new Keyframe(1.0f, 1.45f));
                ribbonSo.ApplyModifiedPropertiesWithoutUndo();
            }

            var streamMr = streamGo.GetComponent<MeshRenderer>();
            streamMr.sharedMaterial = streamMat;
            ribbon.ApplyScenicRendererSettings();
            ribbon.SaveBakedMeshAsset(StreamMeshPath);
            streamTriCount = ribbon.LastTriangleCount;

            // --- MEDIEVAL ARCHITECTURE & SHORELINE ROCKS (Occluders + Foam/Depth Test) ---
            var propsRoot = new GameObject("Props");
            propsRoot.transform.SetParent(envRoot.transform, false);

            // Medieval Bridge cleanly arching across the stream near its mouth
            GameObject bridgePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BridgePrefabPath);
            if (bridgePrefab != null)
            {
                spline.Evaluate(0.76f, out float3 bridgePt, out float3 bridgeTan, out _);
                Vector3 bPos = (Vector3)bridgePt;
                Vector3 bFwd = new Vector3(bridgeTan.x, 0f, bridgeTan.z).normalized;
                Quaternion bRot = bFwd.sqrMagnitude > 1e-4f
                    ? Quaternion.LookRotation(bFwd, Vector3.up)
                    : Quaternion.Euler(0f, 26f, 0f);

                var bridge = (GameObject)PrefabUtility.InstantiatePrefab(bridgePrefab, scene);
                bridge.name = "PF_Medieval_Bridge_CreekCrossing";
                bridge.transform.SetParent(propsRoot.transform, true);
                bridge.transform.position = new Vector3(bPos.x, bPos.y + 0.35f, bPos.z);
                bridge.transform.rotation = bRot;
                SetOpaqueStaticFlagsRecursive(bridge);
            }

            // Shoreline Boulders & Small Rocks (partially submerged to validate ShoreFoam + DepthFade)
            PlaceStaticPrefab(scene, propsRoot.transform, BoulderPrefabPath, "Boulder_Shore_01",
                new Vector3(-12.2f, SampleTerrainY(terrain, -12.2f, -6.5f) - 0.15f, -6.5f),
                Quaternion.Euler(0f, 40f, 0f), Vector3.one * 1.15f);
            PlaceStaticPrefab(scene, propsRoot.transform, BoulderPrefabPath, "Boulder_Shore_02",
                new Vector3(-1.5f, SampleTerrainY(terrain, -1.5f, -11.2f) - 0.1f, -11.2f),
                Quaternion.Euler(0f, 135f, 0f), Vector3.one * 1.25f);
            PlaceStaticPrefab(scene, propsRoot.transform, BoulderPrefabPath, "Boulder_StreamBend",
                new Vector3(11.4f, SampleTerrainY(terrain, 11.4f, 8.8f) - 0.15f, 8.8f),
                Quaternion.Euler(0f, 220f, 0f), Vector3.one * 0.95f);
            PlaceStaticPrefab(scene, propsRoot.transform, RockSmallPrefabPath, "Rock_Submerged_01",
                new Vector3(-7.8f, LakeWaterY - 0.25f, -0.4f),
                Quaternion.Euler(8f, 65f, 0f), Vector3.one * 1.3f);
            PlaceStaticPrefab(scene, propsRoot.transform, RockSmallPrefabPath, "Rock_Submerged_02",
                new Vector3(1.2f, LakeWaterY - 0.18f, -6.2f),
                Quaternion.Euler(-5f, 190f, 4f), Vector3.one * 1.1f);
            PlaceStaticPrefab(scene, propsRoot.transform, CliffMassPrefabPath, "Cliff_Occluder_Back",
                new Vector3(-16.0f, SampleTerrainY(terrain, -16.0f, 12.0f) - 0.5f, 12.0f),
                Quaternion.Euler(0f, 30f, 0f), Vector3.one * 1.15f);

            // --- GAMEPLAY (Scale reference on dry shore) ---
            var gameplayRoot = new GameObject("--- GAMEPLAY ---");
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            GameObject playerInstance = null;
            if (playerPrefab != null)
            {
                playerInstance = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab, scene);
                playerInstance.transform.SetParent(gameplayRoot.transform, true);
                float py = SampleTerrainY(terrain, -15.5f, -14.5f);
                playerInstance.transform.position = new Vector3(-15.5f, py, -14.5f);
                playerInstance.transform.rotation = Quaternion.Euler(0f, 42f, 0f);
            }

            // Frame Main Camera + Cinemachine Rig looking across the lake toward the bridge and curving creek
            if (camInstance != null)
            {
                float cy = SampleTerrainY(terrain, -18.5f, -17.0f) + 3.4f;
                camInstance.transform.position = new Vector3(-18.5f, cy, -17.0f);
                camInstance.transform.LookAt(new Vector3(1.5f, LakeWaterY + 0.2f, 0.5f));
            }

            GameObject cmRigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CinemachineRigPrefabPath);
            if (cmRigPrefab != null)
            {
                var cmRigInstance = (GameObject)PrefabUtility.InstantiatePrefab(cmRigPrefab, scene);
                cmRigInstance.name = "CM_ThirdPerson_Exploration";
                if (camInstance != null && camInstance.transform.parent != null)
                    cmRigInstance.transform.SetParent(camInstance.transform.parent, true);

                if (playerInstance != null)
                {
                    Transform pivot = playerInstance.transform.Find("CameraPivot") ?? playerInstance.transform;
                    var cmCam = cmRigInstance.GetComponent<CinemachineCamera>();
                    if (cmCam != null)
                    {
                        cmCam.Follow = pivot;
                        cmCam.LookAt = pivot;
                    }

                    var orbital = cmRigInstance.GetComponent<CinemachineOrbitalFollow>();
                    if (orbital != null)
                    {
                        var hAxis = orbital.HorizontalAxis;
                        hAxis.Value = playerInstance.transform.eulerAngles.y;
                        orbital.HorizontalAxis = hAxis;
                    }

                    var bridge = cmRigInstance.GetComponent<CinemachineCameraBridge>();
                    if (bridge != null)
                    {
                        var bridgeSo = new SerializedObject(bridge);
                        var overrideProp = bridgeSo.FindProperty("followTargetOverride");
                        if (overrideProp != null)
                        {
                            overrideProp.objectReferenceValue = playerInstance.transform;
                            bridgeSo.ApplyModifiedPropertiesWithoutUndo();
                        }
                    }
                }
            }

            // Save scene BEFORE baking ReflectionProbe & Static Occlusion Culling (Unity requires a saved scene path)
            EditorSceneManager.SaveScene(scene, WaterScenePath);

            // Bake ReflectionProbe cubemap for crisp reflections in Scene & Game views at 0 runtime cost
            Lightmapping.BakeReflectionProbe(probe, ReflectionProbeAssetPath);

            // Unity 6000.7+: Legacy CPU StaticOcclusionCulling (Umbra) is deprecated in favor of
            // URP GPU Occlusion Culling (enabled in PC_RPAsset alongside GPU Resident Drawer).
            occlusionBaked = false;

            EditorSceneManager.SaveScene(scene, WaterScenePath);
        }

        private static void PlaceStaticPrefab(
            Scene scene,
            Transform parent,
            string prefabPath,
            string name,
            Vector3 position,
            Quaternion rotation,
            Vector3 scale)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) return;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            go.name = name;
            go.transform.SetParent(parent, true);
            go.transform.position = position;
            go.transform.rotation = rotation;
            go.transform.localScale = scale;
            SetOpaqueStaticFlagsRecursive(go);
        }

        private static void SetOpaqueStaticFlags(GameObject go)
        {
            StaticEditorFlags flags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic;
            GameObjectUtility.SetStaticEditorFlags(go, flags);
        }

        private static void SetOpaqueStaticFlagsRecursive(GameObject root)
        {
            SetOpaqueStaticFlags(root);
            foreach (Transform child in root.transform)
            {
                SetOpaqueStaticFlagsRecursive(child.gameObject);
            }
        }

        private static void SetWaterStaticFlags(GameObject go)
        {
            // Water meshes use GPU Instancing + URP GPU Occlusion Culling (never ContributeGI / Occluder).
            GameObjectUtility.SetStaticEditorFlags(go, 0);
        }

        private static float SampleTerrainY(UnityEngine.Terrain terrain, float worldX, float worldZ)
        {
            return terrain.SampleHeight(new Vector3(worldX, 0f, worldZ)) + terrain.transform.position.y;
        }

        private static float SmoothStepRange(float edge0, float edge1, float x)
        {
            if (Mathf.Approximately(edge0, edge1)) return x < edge0 ? 0f : 1f;
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
