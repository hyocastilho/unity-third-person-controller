using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrototipoMove.Environment.Editor
{
    /// <summary>
    /// Deterministic geological rock generator for PrototipoMove (Unity 6 URP 17):
    ///   1. Generates seamless 1024x1024 PBR rock textures (Albedo, Normal, MaskMap R=Met G=AO B=Height A=Smooth)
    ///      replacing the legacy non-tileable black-background UV sheet while preserving asset GUIDs.
    ///   2. Sculpts realistic fractured rock meshes (SM_RockSmall, SM_Boulder LOD0/1, SM_CliffMass LOD0/1)
    ///      using smooth-min 3D cleavage planes (TrimDynamic style), sedimentary strata, ridged fissures,
    ///      area-weighted smooth normals, and baked Laplacian curvature/AO vertex colors.
    ///   3. Configures M_Rock_Craggy.mat with S_Rock_Triplanar_Weather.shader (Triplanar PBR + Moss + Rain).
    /// </summary>
    public static class RockMeshAndTextureGenerator
    {
        public const string RocksFolder = "Assets/_Project/Environment/Terrain/Rocks";
        public const string TexturesFolder = "Assets/_Project/Environment/Terrain/Textures";
        public const string MaterialPath = "Assets/_Project/Environment/Terrain/Materials/M_Rock_Craggy.mat";
        public const string ShaderPath = "Assets/_Project/Environment/Terrain/Shaders/S_Rock_Triplanar_Weather.shader";
        public const string RockTerrainLayerPath = "Assets/_Project/Environment/Terrain/Layers/TL_Rock_Slope.terrainlayer";

        public const string AlbedoTexPath = TexturesFolder + "/T_Rock_Albedo.png";
        public const string NormalTexPath = TexturesFolder + "/T_Rock_Normal.png";
        public const string MaskTexPath = TexturesFolder + "/T_Rock_MetallicSmoothness.png";

        public const string RockSmallLod0Path = RocksFolder + "/SM_RockSmall_LOD0.asset";
        public const string BoulderLod0Path = RocksFolder + "/SM_Boulder_LOD0.asset";
        public const string BoulderLod1Path = RocksFolder + "/SM_Boulder_LOD1.asset";
        public const string CliffLod0Path = RocksFolder + "/SM_CliffMass_LOD0.asset";
        public const string CliffLod1Path = RocksFolder + "/SM_CliffMass_LOD1.asset";

        public const string RockSmallPrefabPath = "Assets/_Project/Environment/Terrain/Prefabs/PF_RockSmall_LOD.prefab";
        public const string BoulderPrefabPath = "Assets/_Project/Environment/Terrain/Prefabs/PF_Boulder_LOD.prefab";
        public const string CliffPrefabPath = "Assets/_Project/Environment/Terrain/Prefabs/PF_CliffMass_LOD.prefab";

        private readonly struct CleavagePlane
        {
            public readonly Vector3 Normal;
            public readonly float Distance;

            public CleavagePlane(Vector3 normal, float distance)
            {
                Normal = normal.normalized;
                Distance = distance;
            }
        }

        private readonly struct RockArchetype
        {
            public readonly string Name;
            public readonly int Seed;
            public readonly Vector3 TargetSize;
            public readonly Vector3 TargetCenter;
            public readonly Vector3 Anisotropy;
            public readonly int PlaneCount;
            public readonly float PlaneSoftness;
            public readonly float StrataStrength;
            public readonly float StrataFrequency;
            public readonly float RidgeStrength;
            public readonly float MacroNoiseStrength;
            public readonly float BaseFlattenY;
            public readonly float BaseSpread;

            public RockArchetype(
                string name, int seed, Vector3 targetSize, Vector3 targetCenter, Vector3 anisotropy,
                int planeCount, float planeSoftness, float strataStrength, float strataFrequency,
                float ridgeStrength, float macroNoiseStrength, float baseFlattenY, float baseSpread)
            {
                Name = name;
                Seed = seed;
                TargetSize = targetSize;
                TargetCenter = targetCenter;
                Anisotropy = anisotropy;
                PlaneCount = planeCount;
                PlaneSoftness = planeSoftness;
                StrataStrength = strataStrength;
                StrataFrequency = strataFrequency;
                RidgeStrength = ridgeStrength;
                MacroNoiseStrength = macroNoiseStrength;
                BaseFlattenY = baseFlattenY;
                BaseSpread = baseSpread;
            }
        }

        // Preserve approximate world footprints of existing prefabs so none of the 20 placed rocks float or clip.
        private static readonly RockArchetype RockSmallSpec = new RockArchetype(
            name: "SM_RockSmall",
            seed: 41017,
            targetSize: new Vector3(1.36f, 0.78f, 1.48f),
            targetCenter: new Vector3(-0.02f, 0.20f, 0.0f),
            anisotropy: new Vector3(1.12f, 0.68f, 1.18f),
            planeCount: 12,
            planeSoftness: 0.075f,
            strataStrength: 0.045f,
            strataFrequency: 3.8f,
            ridgeStrength: 0.11f,
            macroNoiseStrength: 0.16f,
            baseFlattenY: -0.26f,
            baseSpread: 0.24f);

        private static readonly RockArchetype BoulderSpec = new RockArchetype(
            name: "SM_Boulder",
            seed: 52081,
            targetSize: new Vector3(2.95f, 1.68f, 3.15f),
            targetCenter: new Vector3(0.0f, 0.42f, 0.0f),
            anisotropy: new Vector3(1.15f, 0.74f, 1.20f),
            planeCount: 15,
            planeSoftness: 0.068f,
            strataStrength: 0.075f,
            strataFrequency: 4.6f,
            ridgeStrength: 0.135f,
            macroNoiseStrength: 0.19f,
            baseFlattenY: -0.25f,
            baseSpread: 0.28f);

        private static readonly RockArchetype CliffMassSpec = new RockArchetype(
            name: "SM_CliffMass",
            seed: 63149,
            targetSize: new Vector3(8.10f, 4.55f, 8.20f),
            targetCenter: new Vector3(-0.15f, 1.10f, 0.0f),
            anisotropy: new Vector3(1.20f, 0.78f, 1.12f),
            planeCount: 18,
            planeSoftness: 0.062f,
            strataStrength: 0.115f,
            strataFrequency: 5.8f,
            ridgeStrength: 0.15f,
            macroNoiseStrength: 0.21f,
            baseFlattenY: -0.24f,
            baseSpread: 0.34f);

        [MenuItem("Tools/PrototipoMove/Environment/Rebuild Geological Rocks & PBR Textures")]
        public static void RebuildAllMenu()
        {
            string report = RebuildAll();
            Debug.Log(report);
        }

        public static string RebuildAll()
        {
            // 1. Generate seamless 1024x1024 PBR rock textures in-place (preserving GUIDs)
            GenerateSeamlessPbrRockTextures(1024);

            // 2. Configure M_Rock_Craggy.mat to use S_Rock_Triplanar_Weather.shader
            Material rockMat = ConfigureRockMaterial();

            // 3. Also refresh TL_Rock_Slope.terrainlayer so it benefits from the new seamless rock textures
            ConfigureRockTerrainLayer();

            // 4. Sculpt realistic fractured rock meshes (shared vertices, smooth normals, baked curvature/AO)
            Mesh smallLod0 = SaveMeshInPlace(BuildGeologicalRockMesh(RockSmallSpec, frequency: 6, "SM_RockSmall_LOD0"), RockSmallLod0Path);
            Mesh boulderLod0 = SaveMeshInPlace(BuildGeologicalRockMesh(BoulderSpec, frequency: 9, "SM_Boulder_LOD0"), BoulderLod0Path);
            Mesh boulderLod1 = SaveMeshInPlace(BuildGeologicalRockMesh(BoulderSpec, frequency: 4, "SM_Boulder_LOD1"), BoulderLod1Path);
            Mesh cliffLod0 = SaveMeshInPlace(BuildGeologicalRockMesh(CliffMassSpec, frequency: 11, "SM_CliffMass_LOD0"), CliffLod0Path);
            Mesh cliffLod1 = SaveMeshInPlace(BuildGeologicalRockMesh(CliffMassSpec, frequency: 4, "SM_CliffMass_LOD1"), CliffLod1Path);

            // 5. Refresh prefab LODGroup bounds & MeshCollider convex hulls
            RefreshRockPrefab(RockSmallPrefabPath, rockMat, smallLod0, null, isSmall: true);
            RefreshRockPrefab(BoulderPrefabPath, rockMat, boulderLod0, boulderLod1, isSmall: false);
            RefreshRockPrefab(CliffPrefabPath, rockMat, cliffLod0, cliffLod1, isSmall: false);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            return
                $"[RockMeshAndTextureGenerator] Complete!\n" +
                $"  Textures: 1024x1024 seamless PBR (Albedo, Normal, MaskMap) generated in-place.\n" +
                $"  Material: {MaterialPath} -> {rockMat.shader.name}\n" +
                $"  SM_RockSmall_LOD0: {smallLod0.vertexCount} verts / {smallLod0.triangles.Length / 3} tris\n" +
                $"  SM_Boulder:   LOD0={boulderLod0.triangles.Length / 3} tris, LOD1={boulderLod1.triangles.Length / 3} tris\n" +
                $"  SM_CliffMass: LOD0={cliffLod0.triangles.Length / 3} tris, LOD1={cliffLod1.triangles.Length / 3} tris";
        }

        // ====================================================================
        // 1. Seamless 1024x1024 PBR Rock Texture Generator (Albedo + Normal + MaskMap)
        //    Uses multi-level domain-warped sedimentary strata + ridged multifractal
        //    fractures + crystalline mineral grain (zero artificial polygonal Voronoi grid).
        // ====================================================================
        private static void GenerateSeamlessPbrRockTextures(int size)
        {
            float[] heightField = new float[size * size];
            float[] creviceField = new float[size * size];
            float[] macroField = new float[size * size];
            float[] lichenField = new float[size * size];
            float[] grainField = new float[size * size];

            float minH = float.MaxValue;
            float maxH = float.MinValue;

            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    int idx = y * size + x;

                    // 2-stage domain warp creates authentic flowing geological rock bands & chipped faces
                    float warp1X = (PeriodicFbm(u + 0.17f, v + 0.43f, baseFreq: 3, octaves: 4, seed: 101) - 0.5f) * 0.26f;
                    float warp1Y = (PeriodicFbm(u + 0.61f, v + 0.23f, baseFreq: 3, octaves: 4, seed: 202) - 0.5f) * 0.26f;
                    float wu1 = Frac(u + warp1X);
                    float wv1 = Frac(v + warp1Y);

                    float warp2X = (PeriodicFbm(wu1, wv1, baseFreq: 6, octaves: 3, seed: 303) - 0.5f) * 0.09f;
                    float warp2Y = (PeriodicFbm(wu1 + 0.37f, wv1 + 0.53f, baseFreq: 6, octaves: 3, seed: 404) - 0.5f) * 0.09f;
                    float wu = Frac(wu1 + warp2X);
                    float wv = Frac(wv1 + warp2Y);

                    // Sedimentary / slate horizontal-biased rock strata + broad chipped terraces
                    float strataRaw = PeriodicFbm(wu, Frac(wv * 3.0f), baseFreq: 3, octaves: 5, seed: 307);
                    // Subtle terrace stepping for natural rock fracture ledges
                    float strataStepped = strataRaw + Mathf.Sin(strataRaw * Mathf.PI * 6f) * 0.045f;

                    // Ridged multifractal for sharp natural rock edges and irregular linear fissures
                    float ridgeBroad = PeriodicRidgedFbm(wu, wv, baseFreq: 4, octaves: 5, seed: 409);
                    float ridgeFine = PeriodicRidgedFbm(Frac(u + warp2X * 0.6f), Frac(v + warp2Y * 0.6f), baseFreq: 12, octaves: 4, seed: 509);

                    // Natural sparse fracture seams carved by deep inverted ridges (non-polygonal!)
                    float fissureNoise = PeriodicRidgedFbm(wu, Frac(wv * 1.5f), baseFreq: 4, octaves: 4, seed: 719);
                    float deepFissure = SmoothStep(0.76f, 0.96f, fissureNoise);
                    float fineFissure = SmoothStep(0.80f, 0.97f, ridgeFine) * 0.55f;
                    float crevice = Mathf.Clamp01(deepFissure * 0.85f + fineFissure * 0.50f);

                    // High-frequency granite/mineral crystalline grain
                    float microGrain = PeriodicFbm(u, v, baseFreq: 32, octaves: 4, seed: 521);
                    float sparkleGrain = PeriodicValueNoise2D(u, v, period: 128, seed: 887);

                    // Combined geological heightfield
                    float h = strataStepped * 0.42f
                            + ridgeBroad * 0.34f
                            + ridgeFine * 0.14f
                            + microGrain * 0.10f
                            + sparkleGrain * 0.03f
                            - crevice * 0.28f;

                    heightField[idx] = h;
                    creviceField[idx] = crevice;
                    macroField[idx] = PeriodicFbm(wu1, wv1, baseFreq: 3, octaves: 4, seed: 613);
                    lichenField[idx] = PeriodicFbm(u + 0.25f, v + 0.71f, baseFreq: 5, octaves: 4, seed: 941);
                    grainField[idx] = microGrain * 0.65f + sparkleGrain * 0.35f;

                    if (h < minH) minH = h;
                    if (h > maxH) maxH = h;
                }
            }

            float invRange = 1.0f / Mathf.Max(maxH - minH, 1e-4f);
            for (int i = 0; i < heightField.Length; i++)
            {
                heightField[i] = Mathf.Clamp01((heightField[i] - minH) * invRange);
            }

            var albedoPx = new Color32[size * size];
            var normalPx = new Color32[size * size];
            var maskPx = new Color32[size * size];

            // Natural weathered medieval granite / slate palette
            Color deepCrevice = new Color(0.15f, 0.145f, 0.135f, 1f);
            Color darkSlate = new Color(0.28f, 0.285f, 0.278f, 1f);
            Color warmGranite = new Color(0.42f, 0.405f, 0.372f, 1f);
            Color ironStain = new Color(0.40f, 0.335f, 0.255f, 1f);
            Color paleLichen = new Color(0.44f, 0.455f, 0.395f, 1f);
            Color ridgeEdge = new Color(0.55f, 0.535f, 0.495f, 1f);

            const float normalStrength = 5.4f;

            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;

                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;
                    int idx = y * size + x;

                    float h = heightField[idx];
                    float crevice = creviceField[idx];
                    float macro = macroField[idx];
                    float lichen = lichenField[idx];
                    float grain = grainField[idx];

                    // Sobel 3x3 normal from wrapped heightfield
                    float tl = heightField[yp * size + xm];
                    float t  = heightField[yp * size + x];
                    float tr = heightField[yp * size + xp];
                    float l  = heightField[y  * size + xm];
                    float r  = heightField[y  * size + xp];
                    float bl = heightField[ym * size + xm];
                    float b  = heightField[ym * size + x];
                    float br = heightField[ym * size + xp];

                    float dX = (tr + 2f * r + br) - (tl + 2f * l + bl);
                    float dY = (tl + 2f * t + tr) - (bl + 2f * b + br);

                    Vector3 n = new Vector3(-dX * normalStrength, -dY * normalStrength, 1.0f).normalized;
                    normalPx[idx] = new Color32(
                        FloatToByte(n.x * 0.5f + 0.5f),
                        FloatToByte(n.y * 0.5f + 0.5f),
                        FloatToByte(n.z * 0.5f + 0.5f),
                        255);

                    // Layered geological stone coloration
                    Color baseStone = Color.Lerp(darkSlate, warmGranite, SmoothStep(0.24f, 0.78f, macro));
                    float oxideMask = SmoothStep(0.55f, 0.84f, macro) * SmoothStep(0.25f, 0.70f, h);
                    baseStone = Color.Lerp(baseStone, ironStain, oxideMask * 0.28f);

                    // Subtle weathered lichen patches on exposed stone
                    float lichenMask = SmoothStep(0.64f, 0.85f, lichen) * SmoothStep(0.35f, 0.75f, h) * (1.0f - crevice);
                    baseStone = Color.Lerp(baseStone, paleLichen, lichenMask * 0.34f);

                    // Weathered highlight along raised rock ridges + crystalline granite speckle
                    baseStone = Color.Lerp(baseStone, ridgeEdge, SmoothStep(0.60f, 0.96f, h) * 0.44f);
                    float speckle = Mathf.Lerp(0.84f, 1.16f, grain);
                    baseStone.r *= speckle;
                    baseStone.g *= speckle;
                    baseStone.b *= speckle;

                    // Natural darkening in fissures & low cavities
                    baseStone = Color.Lerp(baseStone, deepCrevice, Mathf.Clamp01(crevice * 0.78f + (1f - h) * 0.28f));

                    albedoPx[idx] = new Color32(
                        FloatToByte(baseStone.r),
                        FloatToByte(baseStone.g),
                        FloatToByte(baseStone.b),
                        255);

                    // MaskMap: R=Metallic(0), G=AO, B=Height, A=Smoothness (natural matte stone 0.06..0.28)
                    float ao = Mathf.Clamp01(1.0f - crevice * 0.58f - (1.0f - h) * 0.26f);
                    float smooth = Mathf.Clamp01(Mathf.Lerp(0.06f, 0.26f, h * (1.0f - crevice * 0.70f)) + (grain - 0.5f) * 0.08f);
                    maskPx[idx] = new Color32(0, FloatToByte(ao), FloatToByte(h), FloatToByte(smooth));
                }
            }

            WriteTexturePng(AlbedoTexPath, size, albedoPx, isNormal: false, isSRGB: true);
            WriteTexturePng(NormalTexPath, size, normalPx, isNormal: true, isSRGB: false);
            WriteTexturePng(MaskTexPath, size, maskPx, isNormal: false, isSRGB: false);
        }

        private static void WriteTexturePng(string assetPath, int size, Color32[] pixels, bool isNormal, bool isSRGB)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, !isSRGB);
            try
            {
                tex.SetPixels32(pixels);
                tex.Apply(false, false);

                string fullPath = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), assetPath);
                Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
                File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter imp)
            {
                imp.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                imp.sRGBTexture = isSRGB;
                imp.alphaSource = TextureImporterAlphaSource.FromInput;
                imp.alphaIsTransparency = false;
                imp.wrapMode = TextureWrapMode.Repeat;
                imp.filterMode = FilterMode.Trilinear;
                imp.anisoLevel = 8;
                imp.mipmapEnabled = true;
                imp.maxTextureSize = size;
                imp.textureCompression = TextureImporterCompression.CompressedHQ;
                imp.SaveAndReimport();
            }
        }

        private static Material ConfigureRockMaterial()
        {
            Shader rockShader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (rockShader == null)
            {
                rockShader = Shader.Find("PrototipoMove/Environment/RockTriplanarWeather");
            }
            if (rockShader == null)
            {
                throw new FileNotFoundException($"Rock shader not found at {ShaderPath}");
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                mat = new Material(rockShader);
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }
            else if (mat.shader != rockShader)
            {
                mat.shader = rockShader;
            }

            Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(AlbedoTexPath);
            Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>(NormalTexPath);
            Texture2D mask = AssetDatabase.LoadAssetAtPath<Texture2D>(MaskTexPath);

            mat.SetTexture("_BaseMap", albedo);
            mat.SetTexture("_BumpMap", normal);
            mat.SetTexture("_MaskMap", mask);
            mat.SetColor("_BaseColor", new Color(0.90f, 0.88f, 0.84f, 1f));
            mat.SetFloat("_TriplanarScale", 0.26f);
            mat.SetFloat("_DetailScale", 0.08f);
            mat.SetFloat("_BumpScale", 1.55f);
            mat.SetFloat("_SmoothnessScale", 0.85f);
            mat.SetFloat("_TriplanarSharpness", 5.0f);

            mat.SetColor("_EdgeWearColor", new Color(0.95f, 0.92f, 0.86f, 1f));
            mat.SetFloat("_EdgeWearStrength", 0.42f);
            mat.SetFloat("_CreviceAOStrength", 0.76f);
            mat.SetFloat("_GroundBlendStrength", 0.45f);
            mat.SetColor("_GroundTint", new Color(0.18f, 0.16f, 0.12f, 1f));

            mat.SetColor("_MossColor", new Color(0.145f, 0.175f, 0.082f, 1f));
            mat.SetFloat("_MossAmount", 0.62f);
            mat.SetFloat("_MossSlopeMin", 0.62f);
            mat.SetFloat("_MossSlopeSharpness", 0.16f);
            mat.SetFloat("_MossNoiseScale", 0.34f);
            mat.SetFloat("_MossSmoothness", 0.14f);

            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void ConfigureRockTerrainLayer()
        {
            TerrainLayer rockLayer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(RockTerrainLayerPath);
            if (rockLayer == null) return;

            rockLayer.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(AlbedoTexPath);
            rockLayer.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(NormalTexPath);
            rockLayer.maskMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(MaskTexPath);
            rockLayer.diffuseRemapMax = new Vector4(0.92f, 0.90f, 0.86f, 1f);
            rockLayer.tileSize = new Vector2(5.5f, 5.5f);
            rockLayer.metallic = 0f;
            rockLayer.smoothness = 0.20f;
            EditorUtility.SetDirty(rockLayer);
        }

        // ====================================================================
        // 2. Geological Fractured Rock Mesh Builder (Geodesic + Smooth-Min Planes + Strata)
        // ====================================================================
        private static Mesh BuildGeologicalRockMesh(RockArchetype spec, int frequency, string meshName)
        {
            BuildGeodesicSphere(frequency, out Vector3[] unitVerts, out int[] triangles);

            var rng = new System.Random(spec.Seed);

            // Generate deterministic cleavage planes around the rock (TrimDynamic-style geological facets)
            var planes = new CleavagePlane[spec.PlaneCount];
            const float goldenAngle = 2.39996323f;
            for (int i = 0; i < spec.PlaneCount; i++)
            {
                // Fibonacci hemisphere-biased distribution with jitter so faces look naturally sheared
                float y = Mathf.Lerp(-0.45f, 0.95f, (i + 0.5f) / spec.PlaneCount) + NextRange(rng, -0.18f, 0.18f);
                y = Mathf.Clamp(y, -0.85f, 0.98f);
                float r = Mathf.Sqrt(Mathf.Max(0.01f, 1f - y * y));
                float theta = i * goldenAngle + NextRange(rng, -0.55f, 0.55f);

                Vector3 n = new Vector3(Mathf.Cos(theta) * r, y, Mathf.Sin(theta) * r).normalized;
                // Slightly shallower distance on top & some side planes creates flat ledges and angular shoulders
                float dist = NextRange(rng, 0.58f, 0.86f);
                if (y > 0.65f) dist *= NextRange(rng, 0.80f, 0.95f);
                planes[i] = new CleavagePlane(n, dist);
            }

            // Secondary asymmetry lobes (breaks spherical silhouette into real boulder/cliff massing)
            Vector3 lobeA = new Vector3(NextRange(rng, 0.22f, 0.42f), NextRange(rng, -0.10f, 0.14f), NextRange(rng, -0.25f, 0.25f));
            Vector3 lobeB = new Vector3(NextRange(rng, -0.40f, -0.18f), NextRange(rng, -0.15f, 0.10f), NextRange(rng, -0.35f, 0.35f));

            // Tilted sedimentary strata axis
            Vector3 strataDir = new Vector3(NextRange(rng, -0.28f, 0.28f), 1.0f, NextRange(rng, -0.28f, 0.28f)).normalized;
            float seedOffX = NextRange(rng, 1f, 50f);
            float seedOffY = NextRange(rng, 1f, 50f);
            float seedOffZ = NextRange(rng, 1f, 50f);

            int vCount = unitVerts.Length;
            var sculpted = new Vector3[vCount];
            var uvs = new Vector2[vCount];

            for (int i = 0; i < vCount; i++)
            {
                Vector3 dir = unitVerts[i];

                // Start with elongated geological volume + secondary massing lobes
                Vector3 p = new Vector3(
                    dir.x * spec.Anisotropy.x,
                    dir.y * spec.Anisotropy.y,
                    dir.z * spec.Anisotropy.z);

                float lobeFactor =
                    Mathf.Exp(-Vector3.SqrMagnitude(dir - lobeA.normalized) * 2.2f) * 0.26f +
                    Mathf.Exp(-Vector3.SqrMagnitude(dir - lobeB.normalized) * 2.6f) * 0.20f;
                p *= (1.0f + lobeFactor);

                // Ray-march analytical smooth-min intersection with cleavage planes!
                // Finds radial distance r along dir where smooth-min(planeSignedDist) == 0.
                float maxR = p.magnitude;
                float sliceR = EvaluateSmoothPolyhedronRadius(dir, planes, maxR, spec.PlaneSoftness);
                p = dir * sliceR;

                // Apply anisotropy after plane slicing so rock retains realistic block proportions
                p = new Vector3(
                    p.x * spec.Anisotropy.x,
                    p.y * spec.Anisotropy.y,
                    p.z * spec.Anisotropy.z);

                // Grounded base: flatten bottom & slightly flare base footprint so rocks seat firmly in terrain
                if (p.y < spec.BaseFlattenY)
                {
                    float below = spec.BaseFlattenY - p.y;
                    p.y = spec.BaseFlattenY - below * 0.28f;
                }
                float lowMask = SmoothStep(0.15f, -0.45f, dir.y);
                p.x *= 1.0f + lowMask * spec.BaseSpread;
                p.z *= 1.0f + lowMask * spec.BaseSpread;

                // Geological strata ledges (tilted step waves)
                float strataCoord = Vector3.Dot(p, strataDir) * spec.StrataFrequency + seedOffY * 0.1f;
                float strataWave = Mathf.Sin(strataCoord * Mathf.PI * 2f) * 0.5f
                                 + Mathf.Sin(strataCoord * Mathf.PI * 4f + 0.9f) * 0.25f;
                float strataLedge = strataWave * spec.StrataStrength * (1.0f - Mathf.Abs(dir.y) * 0.65f);

                // Multi-octave 3D FBM + ridged fissures
                Vector3 nPos = p * 1.45f + new Vector3(seedOffX, seedOffY, seedOffZ);
                float fbm = Fbm3D(nPos, 3) - 0.5f;
                float ridge = 1.0f - Mathf.Abs(Fbm3D(nPos * 2.15f + new Vector3(7.3f, 3.1f, 11.9f), 2) * 2.0f - 1.0f);
                ridge = ridge * ridge - 0.35f;

                float radialDisp = fbm * spec.MacroNoiseStrength + ridge * spec.RidgeStrength + strataLedge;
                p += dir * radialDisp;

                sculpted[i] = p;

                // Clean spherical fallback UVs (shader uses World-Space Triplanar so UVs never stretch)
                float u = 0.5f + Mathf.Atan2(dir.z, dir.x) / (2f * Mathf.PI);
                float v = 0.5f - Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) / Mathf.PI;
                uvs[i] = new Vector2(u, v);
            }

            // Fit sculpted rock cleanly to target archetype bounds & pivot center
            FitToTargetBounds(sculpted, spec.TargetSize, spec.TargetCenter);

            // Compute area-weighted smooth normals (zero flat-shaded triangular facets!)
            Vector3[] normals = ComputeAreaWeightedNormals(sculpted, triangles);

            // Bake Laplacian curvature (R = Edge Wear), Crevice AO (G), and Base Grounding (B) into Vertex Colors
            Color[] colors = BakeGeologicalVertexColors(sculpted, normals, triangles);

            var mesh = new Mesh
            {
                name = meshName,
                indexFormat = IndexFormat.UInt16
            };
            mesh.SetVertices(sculpted);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            mesh.Optimize();
            return mesh;
        }

        private static float EvaluateSmoothPolyhedronRadius(Vector3 dir, CleavagePlane[] planes, float initialR, float k)
        {
            // Smooth-min of ray intersections r_i = dist_i / dot(dir, n_i) for planes facing dir
            float r = initialR;
            for (int i = 0; i < planes.Length; i++)
            {
                float denom = Vector3.Dot(dir, planes[i].Normal);
                if (denom > 0.12f)
                {
                    float planeR = planes[i].Distance / denom;
                    r = SmoothMin(r, planeR, k);
                }
            }
            return Mathf.Clamp(r, 0.30f, initialR);
        }

        private static float SmoothMin(float a, float b, float k)
        {
            float h = Mathf.Clamp01(0.5f + 0.5f * (b - a) / Mathf.Max(k, 1e-4f));
            return Mathf.Lerp(b, a, h) - k * h * (1.0f - h);
        }

        private static void FitToTargetBounds(Vector3[] verts, Vector3 targetSize, Vector3 targetCenter)
        {
            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            for (int i = 0; i < verts.Length; i++)
            {
                min = Vector3.Min(min, verts[i]);
                max = Vector3.Max(max, verts[i]);
            }

            Vector3 currentSize = max - min;
            Vector3 currentCenter = (min + max) * 0.5f;

            Vector3 scale = new Vector3(
                targetSize.x / Mathf.Max(currentSize.x, 1e-4f),
                targetSize.y / Mathf.Max(currentSize.y, 1e-4f),
                targetSize.z / Mathf.Max(currentSize.z, 1e-4f));

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 local = verts[i] - currentCenter;
                verts[i] = new Vector3(local.x * scale.x, local.y * scale.y, local.z * scale.z) + targetCenter;
            }
        }

        private static Vector3[] ComputeAreaWeightedNormals(Vector3[] verts, int[] tris)
        {
            var normals = new Vector3[verts.Length];
            for (int i = 0; i < tris.Length; i += 3)
            {
                int i0 = tris[i];
                int i1 = tris[i + 1];
                int i2 = tris[i + 2];

                Vector3 e1 = verts[i1] - verts[i0];
                Vector3 e2 = verts[i2] - verts[i0];
                Vector3 faceNormalArea = Vector3.Cross(e1, e2); // magnitude = 2 * triangle area

                normals[i0] += faceNormalArea;
                normals[i1] += faceNormalArea;
                normals[i2] += faceNormalArea;
            }

            for (int i = 0; i < normals.Length; i++)
            {
                normals[i] = normals[i].sqrMagnitude > 1e-8f ? normals[i].normalized : Vector3.up;
            }
            return normals;
        }

        private static Color[] BakeGeologicalVertexColors(Vector3[] verts, Vector3[] normals, int[] tris)
        {
            int n = verts.Length;
            var neighborSum = new Vector3[n];
            var neighborCount = new int[n];

            float minY = float.MaxValue;
            float maxY = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                if (verts[i].y < minY) minY = verts[i].y;
                if (verts[i].y > maxY) maxY = verts[i].y;
            }
            float heightSpan = Mathf.Max(maxY - minY, 1e-4f);

            for (int i = 0; i < tris.Length; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                AccumulateEdge(a, b, verts, neighborSum, neighborCount);
                AccumulateEdge(b, c, verts, neighborSum, neighborCount);
                AccumulateEdge(c, a, verts, neighborSum, neighborCount);
            }

            var colors = new Color[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 avgPos = neighborCount[i] > 0 ? neighborSum[i] / neighborCount[i] : verts[i];
                Vector3 laplacian = verts[i] - avgPos;
                // Positive projection along outward normal -> convex ridge/edge; negative -> concave crevice!
                float signedCurv = Vector3.Dot(laplacian, normals[i]) / (heightSpan * 0.045f);

                float edgeWear = Mathf.Clamp01(SmoothStep(0.05f, 0.85f, signedCurv));
                float creviceAO = Mathf.Clamp01(0.74f + signedCurv * 0.42f);

                float normY = Mathf.Clamp01((verts[i].y - minY) / heightSpan);
                float baseGround = SmoothStep(0.0f, 0.36f, normY);
                // Slightly darken underside normals too
                creviceAO *= Mathf.Lerp(0.65f, 1.0f, Mathf.Clamp01(normals[i].y * 0.5f + 0.5f));

                colors[i] = new Color(edgeWear, Mathf.Clamp01(creviceAO), baseGround, 1.0f);
            }

            return colors;
        }

        private static void AccumulateEdge(int u, int v, Vector3[] verts, Vector3[] sum, int[] count)
        {
            sum[u] += verts[v];
            count[u]++;
            sum[v] += verts[u];
            count[v]++;
        }

        // Exact geodesic sphere with arbitrary frequency F -> 20*F^2 triangles, shared vertices!
        private static void BuildGeodesicSphere(int frequency, out Vector3[] vertices, out int[] triangles)
        {
            float phi = (1.0f + Mathf.Sqrt(5.0f)) * 0.5f;
            Vector3[] icoVerts =
            {
                new Vector3(-1,  phi, 0).normalized,
                new Vector3( 1,  phi, 0).normalized,
                new Vector3(-1, -phi, 0).normalized,
                new Vector3( 1, -phi, 0).normalized,
                new Vector3( 0, -1,  phi).normalized,
                new Vector3( 0,  1,  phi).normalized,
                new Vector3( 0, -1, -phi).normalized,
                new Vector3( 0,  1, -phi).normalized,
                new Vector3( phi, 0, -1).normalized,
                new Vector3( phi, 0,  1).normalized,
                new Vector3(-phi, 0, -1).normalized,
                new Vector3(-phi, 0,  1).normalized
            };

            int[,] icoFaces =
            {
                {0,11,5},{0,5,1},{0,1,7},{0,7,10},{0,10,11},
                {1,5,9},{5,11,4},{11,10,2},{10,7,6},{7,1,8},
                {3,9,4},{3,4,2},{3,2,6},{3,6,8},{3,8,9},
                {4,9,5},{2,4,11},{6,2,10},{8,6,7},{9,8,1}
            };

            var vertList = new List<Vector3>(10 * frequency * frequency + 2);
            var triList = new List<int>(20 * frequency * frequency * 3);
            var dedup = new Dictionary<long, int>(10 * frequency * frequency + 16);

            int GetOrAddVertex(Vector3 unitPos)
            {
                Vector3 n = unitPos.normalized;
                long kx = Mathf.RoundToInt(n.x * 10000f);
                long ky = Mathf.RoundToInt(n.y * 10000f);
                long kz = Mathf.RoundToInt(n.z * 10000f);
                long key = (kx + 20000L) | ((ky + 20000L) << 18) | ((kz + 20000L) << 36);
                if (dedup.TryGetValue(key, out int existing))
                {
                    return existing;
                }
                int idx = vertList.Count;
                vertList.Add(n);
                dedup[key] = idx;
                return idx;
            }

            int[,] grid = new int[frequency + 1, frequency + 1];
            for (int f = 0; f < 20; f++)
            {
                Vector3 v0 = icoVerts[icoFaces[f, 0]];
                Vector3 v1 = icoVerts[icoFaces[f, 1]];
                Vector3 v2 = icoVerts[icoFaces[f, 2]];

                for (int i = 0; i <= frequency; i++)
                {
                    for (int j = 0; j <= frequency - i; j++)
                    {
                        float a = (float)i / frequency;
                        float b = (float)j / frequency;
                        float c = 1.0f - a - b;
                        Vector3 p = (v0 * c + v1 * a + v2 * b).normalized;
                        grid[i, j] = GetOrAddVertex(p);
                    }
                }

                for (int i = 0; i < frequency; i++)
                {
                    for (int j = 0; j < frequency - i; j++)
                    {
                        int p00 = grid[i, j];
                        int p10 = grid[i + 1, j];
                        int p01 = grid[i, j + 1];

                        triList.Add(p00);
                        triList.Add(p10);
                        triList.Add(p01);

                        if (i + j < frequency - 1)
                        {
                            int p11 = grid[i + 1, j + 1];
                            triList.Add(p10);
                            triList.Add(p11);
                            triList.Add(p01);
                        }
                    }
                }
            }

            vertices = vertList.ToArray();
            triangles = triList.ToArray();
        }

        private static Mesh SaveMeshInPlace(Mesh generated, string assetPath)
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null)
            {
                string savedName = generated.name;
                EditorUtility.CopySerialized(generated, existing);
                existing.name = savedName;
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(generated);
                return existing;
            }

            AssetDatabase.CreateAsset(generated, assetPath);
            return generated;
        }

        private static void RefreshRockPrefab(string prefabPath, Material rockMat, Mesh lod0Mesh, Mesh lod1Mesh, bool isSmall)
        {
            using (var scope = new PrefabUtility.EditPrefabContentsScope(prefabPath))
            {
                GameObject root = scope.prefabContentsRoot;

                Transform lod0Tf = root.transform.Find("LOD0");
                if (lod0Tf != null)
                {
                    if (lod0Tf.TryGetComponent<MeshFilter>(out var mf0)) mf0.sharedMesh = lod0Mesh;
                    if (lod0Tf.TryGetComponent<MeshRenderer>(out var mr0))
                    {
                        mr0.sharedMaterial = rockMat;
                        mr0.shadowCastingMode = isSmall ? ShadowCastingMode.Off : ShadowCastingMode.On;
                        mr0.receiveShadows = true;
                    }
                }

                Transform lod1Tf = root.transform.Find("LOD1");
                if (lod1Tf != null && lod1Mesh != null)
                {
                    if (lod1Tf.TryGetComponent<MeshFilter>(out var mf1)) mf1.sharedMesh = lod1Mesh;
                    if (lod1Tf.TryGetComponent<MeshRenderer>(out var mr1))
                    {
                        mr1.sharedMaterial = rockMat;
                        mr1.shadowCastingMode = ShadowCastingMode.On;
                        mr1.receiveShadows = true;
                    }
                }

                if (root.TryGetComponent<MeshCollider>(out var mc) && lod1Mesh != null)
                {
                    mc.sharedMesh = null;
                    mc.sharedMesh = lod1Mesh;
                    mc.convex = true;
                }

                if (root.TryGetComponent<LODGroup>(out var lodGroup))
                {
                    lodGroup.fadeMode = LODFadeMode.CrossFade;
                    lodGroup.animateCrossFading = true;

                    Renderer mr0 = lod0Tf != null ? lod0Tf.GetComponent<Renderer>() : null;
                    Renderer mr1 = lod1Tf != null ? lod1Tf.GetComponent<Renderer>() : null;

                    if (mr0 != null && mr1 != null)
                    {
                        var lods = new[]
                        {
                            new LOD(0.11f, new[] { mr0 }),
                            new LOD(0.018f, new[] { mr1 })
                        };
                        lodGroup.SetLODs(lods);
                    }
                    else if (mr0 != null)
                    {
                        var lods = new[]
                        {
                            new LOD(0.02f, new[] { mr0 })
                        };
                        lodGroup.SetLODs(lods);
                    }

                    lodGroup.RecalculateBounds();
                }
            }
        }

        // ====================================================================
        // Deterministic Periodic 2D & 3D Noise Helpers
        // ====================================================================
        private static Vector2[] GenerateCellPoints(int seed, int gridN)
        {
            var rng = new System.Random(seed);
            var pts = new Vector2[gridN * gridN];
            for (int y = 0; y < gridN; y++)
            {
                for (int x = 0; x < gridN; x++)
                {
                    pts[y * gridN + x] = new Vector2(
                        x + 0.14f + (float)rng.NextDouble() * 0.72f,
                        y + 0.14f + (float)rng.NextDouble() * 0.72f);
                }
            }
            return pts;
        }

        private static float PeriodicWorleyEdge(float u, float v, Vector2[] cellPoints, int gridN)
        {
            float px = u * gridN;
            float py = v * gridN;
            int cx = Mathf.FloorToInt(px);
            int cy = Mathf.FloorToInt(py);

            float f1 = 100f;
            float f2 = 100f;

            for (int dy = -1; dy <= 1; dy++)
            {
                int ny = cy + dy;
                int wy = ((ny % gridN) + gridN) % gridN;
                float oy = (ny - wy);

                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = cx + dx;
                    int wx = ((nx % gridN) + gridN) % gridN;
                    float ox = (nx - wx);

                    Vector2 pt = cellPoints[wy * gridN + wx];
                    float ddx = (pt.x + ox) - px;
                    float ddy = (pt.y + oy) - py;
                    float dist = Mathf.Sqrt(ddx * ddx + ddy * ddy);

                    if (dist < f1)
                    {
                        f2 = f1;
                        f1 = dist;
                    }
                    else if (dist < f2)
                    {
                        f2 = dist;
                    }
                }
            }

            return f2 - f1;
        }

        private static float PeriodicFbm(float u, float v, int baseFreq, int octaves, int seed)
        {
            float sum = 0f;
            float amp = 0.5f;
            float norm = 0f;
            int freq = baseFreq;

            for (int o = 0; o < octaves; o++)
            {
                sum += PeriodicValueNoise2D(u, v, freq, seed + o * 73) * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2;
            }
            return sum / Mathf.Max(norm, 1e-4f);
        }

        private static float PeriodicRidgedFbm(float u, float v, int baseFreq, int octaves, int seed)
        {
            float sum = 0f;
            float amp = 0.5f;
            float norm = 0f;
            int freq = baseFreq;

            for (int o = 0; o < octaves; o++)
            {
                float n = PeriodicValueNoise2D(u, v, freq, seed + o * 97);
                float r = 1.0f - Mathf.Abs(n * 2.0f - 1.0f);
                sum += (r * r) * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2;
            }
            return sum / Mathf.Max(norm, 1e-4f);
        }

        private static float PeriodicValueNoise2D(float u, float v, int period, int seed)
        {
            float x = u * period;
            float y = v * period;
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);
            float fx = x - ix;
            float fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);

            int x0 = ((ix % period) + period) % period;
            int x1 = (x0 + 1) % period;
            int y0 = ((iy % period) + period) % period;
            int y1 = (y0 + 1) % period;

            float a = Hash2(x0, y0, seed);
            float b = Hash2(x1, y0, seed);
            float c = Hash2(x0, y1, seed);
            float d = Hash2(x1, y1, seed);

            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        private static float Fbm3D(Vector3 p, int octaves)
        {
            float sum = 0f;
            float amp = 0.5f;
            float norm = 0f;
            float freq = 1f;
            for (int o = 0; o < octaves; o++)
            {
                sum += ValueNoise3D(p * freq) * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2.07f;
            }
            return sum / Mathf.Max(norm, 1e-4f);
        }

        private static float ValueNoise3D(Vector3 p)
        {
            int ix = Mathf.FloorToInt(p.x);
            int iy = Mathf.FloorToInt(p.y);
            int iz = Mathf.FloorToInt(p.z);
            float fx = p.x - ix;
            float fy = p.y - iy;
            float fz = p.z - iz;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            fz = fz * fz * (3f - 2f * fz);

            float c000 = Hash3(ix,     iy,     iz);
            float c100 = Hash3(ix + 1, iy,     iz);
            float c010 = Hash3(ix,     iy + 1, iz);
            float c110 = Hash3(ix + 1, iy + 1, iz);
            float c001 = Hash3(ix,     iy,     iz + 1);
            float c101 = Hash3(ix + 1, iy,     iz + 1);
            float c011 = Hash3(ix,     iy + 1, iz + 1);
            float c111 = Hash3(ix + 1, iy + 1, iz + 1);

            float x00 = Mathf.Lerp(c000, c100, fx);
            float x10 = Mathf.Lerp(c010, c110, fx);
            float x01 = Mathf.Lerp(c001, c101, fx);
            float x11 = Mathf.Lerp(c011, c111, fx);
            return Mathf.Lerp(Mathf.Lerp(x00, x10, fy), Mathf.Lerp(x01, x11, fy), fz);
        }

        private static float Hash2(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0x00FFFFFFu) / 16777215f;
            }
        }

        private static float Hash3(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + z * 2246822519u);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0x00FFFFFFu) / 16777215f;
            }
        }

        private static float Frac(float v) => v - Mathf.Floor(v);

        private static float SmoothStep(float e0, float e1, float x)
        {
            float d = e1 - e0;
            if (Mathf.Abs(d) < 1e-6f) return x >= e1 ? 1f : 0f;
            float t = Mathf.Clamp01((x - e0) / d);
            return t * t * (3f - 2f * t);
        }

        private static float NextRange(System.Random rng, float min, float max)
            => min + (float)rng.NextDouble() * (max - min);

        private static byte FloatToByte(float v)
            => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
    }
}
