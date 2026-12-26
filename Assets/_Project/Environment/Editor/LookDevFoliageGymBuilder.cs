using System.Collections.Generic;
using System.IO;
using PrototipoMove.Camera;
using PrototipoMove.Core;
using PrototipoMove.Environment.Terrain;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace PrototipoMove.Environment.Editor
{
    /// <summary>
    /// Builds the isolated Look-Dev validation scene (99_LookDev_FoliageGym.unity)
    /// without modifying PrototipoMove.unity:
    ///   - Enables _EnableHeightBlend on M_Terrain_URP.mat
    ///   - Cleans misassigned MetallicSmoothness maps from the 4 TerrainLayer MaskMap slots
    ///   - Generates the 3 opaque semi-realistic grass clumps + prefabs
    ///   - Creates a 50x50m TerrainData with <= 4 Terrain Layers and GPU-instanced grass at 60m detail distance
    ///   - Places Player.prefab, PF_Horse_Arabian.prefab, matching project lighting, and WindPreviewTester (strength=0)
    /// </summary>
    public static class LookDevFoliageGymBuilder
    {
        public const string LookDevScenePath = "Assets/_Project/Scenes/99_LookDev_FoliageGym.unity";
        public const string LookDevTerrainDataPath = "Assets/_Project/Environment/Terrain/Data/TD_LookDev_FoliageGym.asset";
        public const string TerrainMaterialPath = "Assets/_Project/Environment/Terrain/Materials/M_Terrain_URP.mat";
        public const string WeatherTerrainShaderPath = "Assets/_Project/Environment/Terrain/Shaders/S_Terrain_URP_Weather.shader";
        public const string VfxFolder = "Assets/_Project/Environment/Terrain/VFX";
        public const string RainStreakMatPath = VfxFolder + "/M_Rain_Streak.mat";
        public const string RainSplashMatPath = VfxFolder + "/M_Rain_Splash.mat";
        public const string RainStreakTexPath = VfxFolder + "/T_RainStreak_Mask.png";
        public const string RainSplashTexPath = VfxFolder + "/T_RainSplash_Mask.png";
        public const string RainRigPrefabPath = GrassClumpMeshGenerator.PrefabsFolder + "/PF_RainVfxRig.prefab";
        public const string VolumeProfilePath = "Assets/_Project/Settings/SampleSceneProfile.asset";
        public const string PlayerPrefabPath = "Assets/_Project/Player/Prefabs/Player.prefab";
        public const string HorsePrefabPath = "Assets/_Project/Mounts/Horse/Prefabs/PF_Horse_Arabian.prefab";
        public const string GameplayCameraPrefabPath = "Assets/_Project/Camera/Prefabs/GameplayCamera.prefab";
        public const string CinemachineRigPrefabPath = "Assets/_Project/Camera/Prefabs/CM_ThirdPerson_Exploration.prefab";
        private const int EnvironmentLayer = 6;

        private static readonly string[] TerrainLayerPaths =
        {
            "Assets/_Project/Environment/Terrain/Layers/TL_Grass_Meadow.terrainlayer",
            "Assets/_Project/Environment/Terrain/Layers/TL_Dirt_Path.terrainlayer",
            "Assets/_Project/Environment/Terrain/Layers/TL_Moss_Damp.terrainlayer",
            "Assets/_Project/Environment/Terrain/Layers/TL_Rock_Slope.terrainlayer"
        };

        private static readonly float[] LayerDefaultSmoothness = { 0.14f, 0.12f, 0.18f, 0.20f };

        [MenuItem("Tools/PrototipoMove/Environment/Build 99_LookDev_FoliageGym Scene")]
        public static void BuildAllMenu()
        {
            string report = BuildAll();
            Debug.Log(report);
        }

        public static string BuildAll()
        {
            // 1. Configure shared Weather Terrain material (M_Terrain_URP.mat) with Height Blend + Weather shader
            Material terrainMat = ConfigureTerrainMaterialWeather();

            // 2. Fix MaskMap slots on the 4 existing Terrain Layers
            TerrainLayer[] layers = CleanAndLoadTerrainLayers(out List<string> cleanedLayerNotes);

            // 3. Generate the 3 semi-realistic opaque grass meshes, shared material, and prefabs
            GrassClumpMeshGenerator.GenerationSummary grassSummary = GrassClumpMeshGenerator.GenerateAll();

            // 4. Create lightweight Rain VFX particle assets (64x64 soft masks + URP Particles/Unlit materials)
            EnsureRainVfxAssets(out Material rainStreakMat, out Material rainSplashMat);

            // 5. Build 50x50m TerrainData for Look-Dev
            TerrainData terrainData = BuildLookDevTerrainData(layers);

            // 6. Assemble and save isolated 99_LookDev_FoliageGym.unity (never touches PrototipoMove.unity)
            BuildLookDevScene(terrainData, terrainMat, rainStreakMat, rainSplashMat);

            // Keep global wind and weather zeroed after build.
            WindPreviewTester.ResetWindGlobals();
            WeatherPreviewTester.ResetWeatherGlobals();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            return
                $"[LookDevFoliageGymBuilder] Complete!\n" +
                $"  Scene: {LookDevScenePath}\n" +
                $"  TerrainData: {LookDevTerrainDataPath} (50x50m, {layers.Length} layers, HeightBlend=ON, WeatherShader=ON, DetailDist=60m, Instanced=ON)\n" +
                $"  Grass Tris -> Short: {grassSummary.ShortTriangles}, Medium: {grassSummary.MediumTriangles}, Tall: {grassSummary.TallTriangles}\n" +
                $"  Cleaned Layers: {(cleanedLayerNotes.Count > 0 ? string.Join(", ", cleanedLayerNotes) : "None needed")}";
        }

        public static Material ConfigureTerrainMaterialWeather()
        {
            Shader weatherShader = AssetDatabase.LoadAssetAtPath<Shader>(WeatherTerrainShaderPath);
            if (weatherShader == null)
            {
                weatherShader = Shader.Find("PrototipoMove/Environment/TerrainLitWeather");
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(TerrainMaterialPath);
            if (mat == null)
            {
                mat = new Material(weatherShader);
                AssetDatabase.CreateAsset(mat, TerrainMaterialPath);
            }
            else if (weatherShader != null && mat.shader != weatherShader)
            {
                mat.shader = weatherShader;
            }

            mat.SetFloat("_EnableHeightBlend", 1.0f);
            mat.SetFloat("_HeightTransition", 0.08f);
            mat.SetFloat("_EnableInstancedPerPixelNormal", 1.0f);
            mat.EnableKeyword("_TERRAIN_BLEND_HEIGHT");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        public static TerrainLayer[] CleanAndLoadTerrainLayers(out List<string> cleanedNotes)
        {
            cleanedNotes = new List<string>();
            var layers = new TerrainLayer[TerrainLayerPaths.Length];

            for (int i = 0; i < TerrainLayerPaths.Length; i++)
            {
                TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(TerrainLayerPaths[i]);
                if (layer == null)
                {
                    throw new FileNotFoundException($"TerrainLayer not found at {TerrainLayerPaths[i]}");
                }

                // Remove incorrectly assigned MetallicSmoothness textures from the Terrain MaskMap slot.
                // Genuine packed MaskMaps (named *_MaskMap*) are preserved if already created.
                if (layer.maskMapTexture != null)
                {
                    string texName = layer.maskMapTexture.name;
                    bool isProperMaskMap = texName.IndexOf("MaskMap", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!isProperMaskMap)
                    {
                        cleanedNotes.Add($"{layer.name} (removed '{texName}')");
                        layer.maskMapTexture = null;
                    }
                }

                layer.metallic = 0.0f;
                layer.smoothness = LayerDefaultSmoothness[i];

                // Unity 6 URP 17: SmoothnessSource 1 = DiffuseAlpha (mirror-glossy 1.0 on opaque PNGs when MaskMap is null).
                // Set to 2 (Constant) so layers stay naturally matte until a real packed MaskMap (R/G/B/A) is assigned.
                var so = new SerializedObject(layer);
                SerializedProperty smoothnessSourceProp = so.FindProperty("m_SmoothnessSource");
                if (smoothnessSourceProp != null && smoothnessSourceProp.intValue != 2)
                {
                    smoothnessSourceProp.intValue = 2;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                EditorUtility.SetDirty(layer);
                layers[i] = layer;
            }

            return layers;
        }

        private static TerrainData BuildLookDevTerrainData(TerrainLayer[] layers)
        {
            const float sizeXZ = 50f;
            const float maxHeight = 6f;
            const int heightmapRes = 129;
            const int alphamapRes = 256;
            const int detailRes = 256;
            const int detailPerPatch = 16;

            TerrainData td = AssetDatabase.LoadAssetAtPath<TerrainData>(LookDevTerrainDataPath);
            if (td == null)
            {
                td = new TerrainData();
                // Must create the TerrainData asset BEFORE assigning terrainLayers, alphamaps, or detail layers,
                // otherwise Unity drops alpha map sub-assets on initial save.
                AssetDatabase.CreateAsset(td, LookDevTerrainDataPath);
            }

            td.heightmapResolution = heightmapRes;
            td.size = new Vector3(sizeXZ, maxHeight, sizeXZ);
            td.alphamapResolution = alphamapRes;
            td.baseMapResolution = 256;
            td.SetDetailResolution(detailRes, detailPerPatch);
            td.SetDetailScatterMode(DetailScatterMode.CoverageMode);
            td.terrainLayers = layers; // Strictly 4 layers -> 1 URP render pass!

            // --- 1. Sculpt gentle, natural medieval meadow terrain (no artificial circular hills/holes) ---
            float[,] heights = new float[heightmapRes, heightmapRes];
            for (int z = 0; z < heightmapRes; z++)
            {
                float nz = (float)z / (heightmapRes - 1);
                float wz = (nz - 0.5f) * sizeXZ;

                for (int x = 0; x < heightmapRes; x++)
                {
                    float nx = (float)x / (heightmapRes - 1);
                    float wx = (nx - 0.5f) * sizeXZ;

                    // Base elevation ~1.2m
                    float hMeters = 1.2f;

                    // Multi-octave organic rolling meadow (flatter near staging center for clean player/horse footing)
                    float centerDist = Mathf.Sqrt(wx * wx + wz * wz);
                    float centerFlatten = SmoothStepRange(4.0f, 13.0f, centerDist);
                    float rollBroad = (Mathf.PerlinNoise(nx * 2.1f + 3.1f, nz * 2.1f + 7.4f) - 0.5f) * 1.45f;
                    float rollDetail = (Mathf.PerlinNoise(nx * 4.8f + 15.7f, nz * 4.8f + 2.3f) - 0.5f) * 0.42f;
                    hMeters += (rollBroad + rollDetail) * centerFlatten;

                    // Gentle natural rise toward the far back corners (+Z) to frame the horizon organically
                    float backSlope = SmoothStepRange(6f, 24f, wz) * 1.15f;
                    hMeters += backSlope;

                    // Subtle worn depression along the curving dirt track
                    float pathDist = DistanceToDirtPath(wx, wz);
                    float pathGroove = SmoothStepRange(2.4f, 0.35f, pathDist);
                    hMeters -= pathGroove * 0.12f;

                    heights[z, x] = Mathf.Clamp01(hMeters / maxHeight);
                }
            }
            td.SetHeights(0, 0, heights);

            // --- 2. Paint Splatmap across the 4 Terrain Layers ---
            // [0]=Grass_Meadow, [1]=Dirt_Path, [2]=Moss_Damp, [3]=Rock_Slope (kept registered as 4th layer,
            // intentionally not painted with the legacy non-tileable UV-sheet T_Rock_Albedo until real 2K PBR rock arrives).
            float[,,] splat = new float[alphamapRes, alphamapRes, 4];
            for (int z = 0; z < alphamapRes; z++)
            {
                float nz = (float)z / (alphamapRes - 1);
                float wz = (nz - 0.5f) * sizeXZ;

                for (int x = 0; x < alphamapRes; x++)
                {
                    float nx = (float)x / (alphamapRes - 1);
                    float wx = (nx - 0.5f) * sizeXZ;

                    // Multi-frequency organic breakup so transitions never form geometric circles
                    float edgeNoise =
                        (Mathf.PerlinNoise(nx * 7.5f + 11.2f, nz * 7.5f + 4.7f) - 0.5f) * 1.15f +
                        (Mathf.PerlinNoise(nx * 16.0f + 2.9f, nz * 16.0f + 9.4f) - 0.5f) * 0.45f;

                    float pathDist = DistanceToDirtPath(wx, wz) + edgeNoise * 0.55f;
                    float dirtWeight = SmoothStepRange(2.2f, 0.70f, pathDist);

                    // Subtle organic damp moss patches broken up by FBM noise (no circular blobs)
                    float mossMacro = Mathf.PerlinNoise(nx * 3.4f + 19.3f, nz * 3.4f + 2.1f);
                    float mossMicro = Mathf.PerlinNoise(nx * 8.6f + 6.4f, nz * 8.6f + 14.8f);
                    float mossCombined = mossMacro * 0.68f + mossMicro * 0.32f;
                    float mossWeight = SmoothStepRange(0.58f, 0.80f, mossCombined) * 0.55f * (1.0f - dirtWeight);

                    float rockWeight = 0f;
                    float grassWeight = Mathf.Clamp01(1.0f - dirtWeight - mossWeight);

                    // Normalize weights
                    float sum = grassWeight + dirtWeight + mossWeight + rockWeight;
                    if (sum <= 0.0001f)
                    {
                        grassWeight = 1f;
                        sum = 1f;
                    }

                    splat[z, x, 0] = grassWeight / sum;
                    splat[z, x, 1] = dirtWeight / sum;
                    splat[z, x, 2] = mossWeight / sum;
                    splat[z, x, 3] = rockWeight / sum;
                }
            }
            td.SetAlphamaps(0, 0, splat);

            // --- 3. Configure GPU-Instanced Detail Prototypes (Short, Medium, Tall) ---
            GameObject shortPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GrassClumpMeshGenerator.ShortPrefabPath);
            GameObject mediumPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GrassClumpMeshGenerator.MediumPrefabPath);
            GameObject tallPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GrassClumpMeshGenerator.TallPrefabPath);

            td.detailPrototypes = new[]
            {
                CreateInstancedDetailPrototype(shortPrefab,  minW: 0.90f, maxW: 1.30f, minH: 0.85f, maxH: 1.18f, density: 2.6f, seed: 101, noiseSpread: 0.25f, alignToGround: 0.30f),
                CreateInstancedDetailPrototype(mediumPrefab, minW: 0.85f, maxW: 1.25f, minH: 0.85f, maxH: 1.22f, density: 1.9f, seed: 202, noiseSpread: 0.30f, alignToGround: 0.25f),
                CreateInstancedDetailPrototype(tallPrefab,   minW: 0.82f, maxW: 1.22f, minH: 0.85f, maxH: 1.25f, density: 0.95f, seed: 303, noiseSpread: 0.35f, alignToGround: 0.20f)
            };
            td.RefreshPrototypes();

            // --- 4. Paint Organic 3-Tier Grass Distribution (CoverageMode: 0..255 per cell) ---
            int[,] shortLayer = new int[detailRes, detailRes];
            int[,] mediumLayer = new int[detailRes, detailRes];
            int[,] tallLayer = new int[detailRes, detailRes];

            for (int z = 0; z < detailRes; z++)
            {
                float nz = (float)z / (detailRes - 1);

                for (int x = 0; x < detailRes; x++)
                {
                    float nx = (float)x / (detailRes - 1);

                    int ax = Mathf.Clamp(Mathf.RoundToInt(nx * (alphamapRes - 1)), 0, alphamapRes - 1);
                    int az = Mathf.Clamp(Mathf.RoundToInt(nz * (alphamapRes - 1)), 0, alphamapRes - 1);

                    float grassW = splat[az, ax, 0];
                    float dirtW = splat[az, ax, 1];
                    float mossW = splat[az, ax, 2];
                    float rockW = splat[az, ax, 3];

                    // Allow grass on meadow + moss, tapering cleanly at dirt path borders and off bare rocks.
                    float habitatMask = Mathf.Clamp01((grassW + mossW * 0.72f) * (1.0f - rockW * 1.4f) * (1.0f - dirtW * 1.25f));
                    if (habitatMask < 0.10f)
                    {
                        continue;
                    }

                    float patchNoise = Mathf.PerlinNoise(nx * 6.5f + 5.3f, nz * 6.5f + 13.7f);
                    float tallCluster = Mathf.PerlinNoise(nx * 4.2f + 29.1f, nz * 4.2f + 17.4f);

                    // Short grass: dense continuous ground cover (fills base & softens transitions)
                    float shortCoverage = habitatMask * Mathf.Lerp(0.45f, 1.0f, patchNoise);
                    shortLayer[z, x] = Mathf.Clamp(Mathf.RoundToInt(shortCoverage * 255f), 0, 255);

                    // Medium grass: primary readable medieval meadow silhouette
                    float medCoverage = habitatMask * Mathf.InverseLerp(0.16f, 0.85f, patchNoise);
                    mediumLayer[z, x] = Mathf.Clamp(Mathf.RoundToInt(medCoverage * 255f), 0, 255);

                    // Tall grass: organic clusters breaking uniformity (kept off the immediate path border)
                    float tallCoverage = Mathf.InverseLerp(0.52f, 0.84f, tallCluster) * Mathf.Clamp01(habitatMask - dirtW * 0.8f);
                    tallLayer[z, x] = tallCoverage > 0.10f ? Mathf.Clamp(Mathf.RoundToInt(tallCoverage * 255f), 0, 255) : 0;
                }
            }

            td.SetDetailLayer(0, 0, 0, shortLayer);
            td.SetDetailLayer(0, 0, 1, mediumLayer);
            td.SetDetailLayer(0, 0, 2, tallLayer);

            EditorUtility.SetDirty(td);
            AssetDatabase.SaveAssets();

            return td;
        }

        private static DetailPrototype CreateInstancedDetailPrototype(
            GameObject prefab,
            float minW,
            float maxW,
            float minH,
            float maxH,
            float density,
            int seed,
            float noiseSpread,
            float alignToGround)
        {
            return new DetailPrototype
            {
                prototype = prefab,
                usePrototypeMesh = true,
                useInstancing = true,
                renderMode = DetailRenderMode.VertexLit,
                minWidth = minW,
                maxWidth = maxW,
                minHeight = minH,
                maxHeight = maxH,
                noiseSeed = seed,
                noiseSpread = noiseSpread,
                holeEdgePadding = 0f,
                alignToGround = alignToGround,
                positionJitter = 0.85f,
                density = density,
                useDensityScaling = true,
                healthyColor = Color.white,
                dryColor = Color.white
            };
        }

        private static void BuildLookDevScene(
            TerrainData terrainData,
            Material terrainMat,
            Material rainStreakMat,
            Material rainSplashMat)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // --- RenderSettings matching PrototipoMove.unity ---
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.5f, 0.5f, 0.5f, 1f);
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 40f;
            RenderSettings.fogEndDistance = 110f;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1.0f;
            RenderSettings.ambientSkyColor = new Color(0.212f, 0.227f, 0.259f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.114f, 0.125f, 0.133f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.047f, 0.043f, 0.035f, 1f);
            RenderSettings.subtractiveShadowColor = new Color(0.42f, 0.478f, 0.627f, 1f);

            // --- Lighting Root (Matches PrototipoMove.unity Directional Light & Global Volume) ---
            var lightingRoot = new GameObject("--- LIGHTING ---");

            var dirLightGo = new GameObject("Directional Light");
            dirLightGo.transform.SetParent(lightingRoot.transform, false);
            dirLightGo.transform.position = new Vector3(0f, 3f, 0f);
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
            dirLight.shadowNearPlane = 0.2f;
            dirLightGo.AddComponent<UniversalAdditionalLightData>();
            RenderSettings.sun = dirLight;

            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile != null)
            {
                var volumeGo = new GameObject("Global Volume");
                volumeGo.transform.SetParent(lightingRoot.transform, false);
                Volume volume = volumeGo.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 0f;
                volume.weight = 1f;
                volume.sharedProfile = profile;
            }

            // --- Core Gameplay Context (Required by EVERY playable scene to activate Input, Camera, HUD & Pause) ---
            var coreRoot = new GameObject("--- CORE ---");
            var contextGo = new GameObject("_SceneContext");
            contextGo.transform.SetParent(coreRoot.transform, false);
            var sceneContext = contextGo.AddComponent<SceneContext>();
            var contextSo = new SerializedObject(sceneContext);
            SerializedProperty initialStateProp = contextSo.FindProperty("initialGameState");
            if (initialStateProp != null)
            {
                initialStateProp.enumValueIndex = (int)GameState.Gameplay;
                contextSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // --- Official GameplayCamera.prefab (ThirdPersonCamera + Config + Layer Cull Distances) ---
            var cameraRoot = new GameObject("--- CAMERA ---");
            GameObject camInstance = null;
            GameObject camPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GameplayCameraPrefabPath);
            if (camPrefab != null)
            {
                camInstance = (GameObject)PrefabUtility.InstantiatePrefab(camPrefab, scene);
                camInstance.name = "Main Camera";
                camInstance.transform.SetParent(cameraRoot.transform, true);
            }

            // --- 50x50m Terrain centered at (-25, 0, -25) on Layer 6 (Environment) for Camera & Player collision ---
            var envRoot = new GameObject("--- ENVIRONMENT ---");
            GameObject terrainGo = UnityEngine.Terrain.CreateTerrainGameObject(terrainData);
            terrainGo.name = "Terrain_LookDev_50x50";
            terrainGo.layer = EnvironmentLayer;
            terrainGo.transform.SetParent(envRoot.transform, false);
            terrainGo.transform.position = new Vector3(-25f, 0f, -25f);

            UnityEngine.Terrain terrain = terrainGo.GetComponent<UnityEngine.Terrain>();
            terrain.materialTemplate = terrainMat;
            terrain.drawInstanced = true;
            terrain.drawTreesAndFoliage = true;
            terrain.detailObjectDistance = 60f;
            terrain.detailObjectDensity = 1.0f;
            terrain.heightmapPixelError = 4f;
            terrain.basemapDistance = 150f;
            terrain.shadowCastingMode = ShadowCastingMode.On;
            terrain.Flush();

            // --- Scale & Palette Reference Characters (Playable Player + PF_Horse_Arabian) ---
            var gameplayRoot = new GameObject("--- GAMEPLAY ---");

            GameObject playerInstance = null;
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (playerPrefab != null)
            {
                playerInstance = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab, scene);
                playerInstance.transform.SetParent(gameplayRoot.transform, true);
                Vector3 playerPos = SampleTerrainPos(terrain, -1.1f, 0.8f);
                playerInstance.transform.position = playerPos;
                playerInstance.transform.rotation = Quaternion.Euler(0f, 0f, 0f);
            }

            GameObject horsePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HorsePrefabPath);
            if (horsePrefab != null)
            {
                var horseInstance = (GameObject)PrefabUtility.InstantiatePrefab(horsePrefab, scene);
                horseInstance.transform.SetParent(gameplayRoot.transform, true);
                Vector3 horsePos = SampleTerrainPos(terrain, 1.8f, 2.2f);
                horseInstance.transform.position = horsePos;
                horseInstance.transform.rotation = Quaternion.Euler(0f, 212f, 0f);
            }

            // Frame Main Camera + Cinemachine Rig cleanly behind Player now that terrain height is known.
            if (camInstance != null)
            {
                Vector3 camPos = SampleTerrainPos(terrain, -1.1f, -2.6f) + Vector3.up * 1.9f;
                camInstance.transform.position = camPos;
                camInstance.transform.rotation = Quaternion.Euler(10f, 0f, 0f);
            }

            GameObject cmRigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CinemachineRigPrefabPath);
            if (cmRigPrefab != null)
            {
                var cmRigInstance = (GameObject)PrefabUtility.InstantiatePrefab(cmRigPrefab, scene);
                cmRigInstance.name = "CM_ThirdPerson_Exploration";
                cmRigInstance.transform.SetParent(cameraRoot.transform, true);

                if (playerInstance != null)
                {
                    Transform pivot = playerInstance.transform.Find("CameraPivot") ?? playerInstance.transform;
                    var cmCam = cmRigInstance.GetComponent<CinemachineCamera>();
                    if (cmCam != null)
                    {
                        cmCam.Follow = pivot;
                        cmCam.LookAt = pivot;
                    }

                    var bridge = cmRigInstance.GetComponent<CinemachineCameraBridge>();
                    if (bridge != null)
                    {
                        var bridgeSo = new SerializedObject(bridge);
                        SerializedProperty overrideProp = bridgeSo.FindProperty("followTargetOverride");
                        if (overrideProp != null)
                        {
                            overrideProp.objectReferenceValue = playerInstance.transform;
                            bridgeSo.ApplyModifiedPropertiesWithoutUndo();
                        }
                    }
                }
            }

            // --- Reusable Weather & Wind Root (PF_RainVfxRig.prefab + Look-Dev Testers defaulted to Dry/OFF) ---
            var weatherRoot = new GameObject("--- WEATHER ---");
            GameObject rainRigPrefab = EnsureRainVfxRigPrefab(rainStreakMat, rainSplashMat);
            var rainRigInstance = (GameObject)PrefabUtility.InstantiatePrefab(rainRigPrefab, scene);
            rainRigInstance.transform.SetParent(weatherRoot.transform, false);
            var rainFollower = rainRigInstance.GetComponent<RainVfxFollower>();
            if (rainFollower != null)
            {
                var followerSo = new SerializedObject(rainFollower);
                SerializedProperty fallbackProp = followerSo.FindProperty("fallbackTarget");
                if (fallbackProp != null && camInstance != null)
                {
                    fallbackProp.objectReferenceValue = camInstance.transform;
                    followerSo.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            var weatherTesterGo = new GameObject("WeatherPreviewTester (LookDev Only - Default DRY)");
            weatherTesterGo.transform.SetParent(weatherRoot.transform, false);
            weatherTesterGo.transform.position = SampleTerrainPos(terrain, 0f, 0f);
            var weatherTester = weatherTesterGo.AddComponent<WeatherPreviewTester>();
            weatherTester.ConfigureReferences(dirLight, rainFollower);

            var windTesterGo = new GameObject("WindPreviewTester (LookDev Only - Default OFF)");
            windTesterGo.transform.SetParent(weatherRoot.transform, false);
            windTesterGo.transform.position = SampleTerrainPos(terrain, 0f, 0f);
            windTesterGo.AddComponent<WindPreviewTester>();

            EditorSceneManager.SaveScene(scene, LookDevScenePath);
        }

        private static GameObject EnsureRainVfxRigPrefab(Material streakMat, Material splashMat)
        {
            var rigGo = new GameObject("PF_RainVfxRig");
            rigGo.transform.position = new Vector3(0f, 11f, 2f);

            try
            {
                // 1. Rain Streaks ParticleSystem (tight camera box, stretched soft streaks)
                var streaksGo = new GameObject("PS_RainStreaks");
                streaksGo.transform.SetParent(rigGo.transform, false);
                var streaksPs = streaksGo.AddComponent<ParticleSystem>();

                var mainS = streaksPs.main;
                mainS.playOnAwake = false;
                mainS.loop = true;
                mainS.simulationSpace = ParticleSystemSimulationSpace.World;
                mainS.maxParticles = 380;
                mainS.startLifetime = new ParticleSystem.MinMaxCurve(0.68f, 0.95f);
                mainS.startSpeed = new ParticleSystem.MinMaxCurve(14.0f, 17.5f);
                mainS.startSize = new ParticleSystem.MinMaxCurve(0.030f, 0.046f);
                mainS.startColor = new Color(0.78f, 0.85f, 0.92f, 0.28f);
                mainS.gravityModifier = 0.25f;

                var emissionS = streaksPs.emission;
                emissionS.enabled = false;
                emissionS.rateOverTime = 0f;

                var shapeS = streaksPs.shape;
                shapeS.enabled = true;
                shapeS.shapeType = ParticleSystemShapeType.Box;
                shapeS.scale = new Vector3(14f, 1.5f, 14f);
                shapeS.rotation = new Vector3(90f, 0f, 0f); // Emit straight downward (-Y)

                var colorOverLifeS = streaksPs.colorOverLifetime;
                colorOverLifeS.enabled = true;
                var streakGrad = new Gradient();
                streakGrad.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[]
                    {
                        new GradientAlphaKey(0f, 0f),
                        new GradientAlphaKey(1f, 0.14f),
                        new GradientAlphaKey(0.85f, 0.82f),
                        new GradientAlphaKey(0f, 1f)
                    });
                colorOverLifeS.color = streakGrad;

                var rendererS = streaksGo.GetComponent<ParticleSystemRenderer>();
                rendererS.renderMode = ParticleSystemRenderMode.Stretch;
                rendererS.velocityScale = 0.042f;
                rendererS.lengthScale = 2.8f;
                rendererS.shadowCastingMode = ShadowCastingMode.Off;
                rendererS.receiveShadows = false;
                rendererS.sharedMaterial = streakMat;

                // 2. Ground Splash Puffs (zero physics collision overhead — follows terrain height)
                var splashGo = new GameObject("PS_RainSplashes");
                splashGo.transform.SetParent(rigGo.transform, false);
                var splashPs = splashGo.AddComponent<ParticleSystem>();

                var mainG = splashPs.main;
                mainG.playOnAwake = false;
                mainG.loop = true;
                mainG.simulationSpace = ParticleSystemSimulationSpace.World;
                mainG.maxParticles = 96;
                mainG.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.28f);
                mainG.startSpeed = new ParticleSystem.MinMaxCurve(0.12f, 0.38f);
                mainG.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.20f);
                mainG.startColor = new Color(0.80f, 0.86f, 0.92f, 0.24f);

                var emissionG = splashPs.emission;
                emissionG.enabled = false;
                emissionG.rateOverTime = 0f;

                var shapeG = splashPs.shape;
                shapeG.enabled = true;
                shapeG.shapeType = ParticleSystemShapeType.Box;
                shapeG.scale = new Vector3(11f, 0.1f, 11f);
                shapeG.rotation = new Vector3(-90f, 0f, 0f); // Slight upward puff

                var sizeOverLife = splashPs.sizeOverLifetime;
                sizeOverLife.enabled = true;
                sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.25f, 1f, 1.15f));

                var colorOverLife = splashPs.colorOverLifetime;
                colorOverLife.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
                colorOverLife.color = grad;

                var rendererG = splashGo.GetComponent<ParticleSystemRenderer>();
                rendererG.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
                rendererG.shadowCastingMode = ShadowCastingMode.Off;
                rendererG.receiveShadows = false;
                rendererG.sharedMaterial = splashMat;

                var follower = rigGo.AddComponent<RainVfxFollower>();
                follower.ConfigureReferences(streaksPs, splashPs, null);

                return PrefabUtility.SaveAsPrefabAsset(rigGo, RainRigPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rigGo);
            }
        }

        private static void EnsureRainVfxAssets(out Material streakMat, out Material splashMat)
        {
            if (!AssetDatabase.IsValidFolder(VfxFolder))
            {
                AssetDatabase.CreateFolder("Assets/_Project/Environment/Terrain", "VFX");
            }

            Texture2D streakTex = EnsureVfxMaskTexture(RainStreakTexPath, isStreak: true);
            Texture2D splashTex = EnsureVfxMaskTexture(RainSplashTexPath, isStreak: false);

            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            streakMat = CreateOrUpdateRainParticleMaterial(RainStreakMatPath, particleShader, streakTex, new Color(0.82f, 0.88f, 0.94f, 0.42f));
            splashMat = CreateOrUpdateRainParticleMaterial(RainSplashMatPath, particleShader, splashTex, new Color(0.82f, 0.88f, 0.94f, 0.35f));
        }

        private static Texture2D EnsureVfxMaskTexture(string assetPath, bool isStreak, bool forceRegenerate = false)
        {
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (existing != null && !forceRegenerate)
            {
                return existing;
            }

            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float alpha;
                    if (isStreak)
                    {
                        float dx = Mathf.Abs(u - 0.5f) * 2f;
                        float dy = Mathf.Abs(v - 0.5f) * 2f;
                        float radialX = Mathf.Clamp01(1f - dx);
                        float radialY = Mathf.Clamp01(1f - dy);
                        alpha = (radialX * radialX) * Mathf.Sqrt(radialY);
                    }
                    else
                    {
                        float dist = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                        float ring = Mathf.Exp(-Mathf.Pow((dist - 0.62f) * 5.2f, 2f));
                        float softFill = Mathf.Clamp01(1f - dist) * 0.35f;
                        alpha = Mathf.Clamp01(ring * 0.85f + softFill);
                    }

                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            string fullPath = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = true;
                importer.maxTextureSize = size;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Material CreateOrUpdateRainParticleMaterial(string matPath, Shader shader, Texture2D maskTex, Color tint)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (shader != null && mat.shader != shader)
            {
                mat.shader = shader;
            }

            // Transparent Alpha-Blended URP Particle setup
            mat.SetFloat("_Surface", 1f); // Transparent
            mat.SetFloat("_Blend", 0f);   // Alpha
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", (float)CullMode.Off);
            mat.SetColor("_BaseColor", tint);
            mat.SetTexture("_BaseMap", maskTex);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Vector3 SampleTerrainPos(UnityEngine.Terrain terrain, float worldX, float worldZ)
        {
            float y = terrain.SampleHeight(new Vector3(worldX, 0f, worldZ)) + terrain.transform.position.y;
            return new Vector3(worldX, y, worldZ);
        }

        private static float DistanceToDirtPath(float wx, float wz)
        {
            // Gentle S-curving medieval dirt track passing near (0, 0) so Player/Horse sit right at the grass/path edge.
            float pathCenterX = -2.2f + Mathf.Sin(wz * 0.14f) * 3.8f;
            return Mathf.Abs(wx - pathCenterX);
        }

        private static float SmoothStepRange(float edge0, float edge1, float x)
        {
            float denom = edge1 - edge0;
            if (Mathf.Abs(denom) < 1e-6f)
            {
                return x >= edge1 ? 1f : 0f;
            }

            float t = Mathf.Clamp01((x - edge0) / denom);
            return t * t * (3f - 2f * t);
        }
    }
}
