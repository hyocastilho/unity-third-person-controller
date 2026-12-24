using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PrototipoMove.Environment.Editor
{
    /// <summary>
    /// Phase 5 definitive migration: removes obsolete Floor & Graybox assets,
    /// replaces Floor_Grass_Group in PrototipoMove.unity with the hybrid
    /// Unity Terrain + Instanced Foliage + LOD Rocks architecture.
    /// </summary>
    public static class EnvironmentFinalMigrator
    {
        private const string MainScenePath = "Assets/_Project/Scenes/PrototipoMove.unity";
        private const string PocScenePath = "Assets/_Project/Scenes/PrototipoMove_PoC.unity";
        private const string TerrainRoot = "Assets/_Project/Environment/Terrain";
        private const string OriginalRoot = "Assets/_Project/Environment/Terrain/Floor_Grass";
        private const string PocRoot = "Assets/_Project/Environment/Terrain/PoC";

        private const float TerrainSizeX = 160f;
        private const float TerrainSizeZ = 160f;
        private const float TerrainHeight = 36f;
        private const int HeightmapRes = 513;
        private const int AlphamapRes = 512;
        private const int DetailRes = 512;
        private const int DetailPatch = 16;
        private const int EnvironmentLayer = 6;

        [MenuItem("PrototipoMove/Environment/Migrate to Final Hybrid Terrain (Phase 5)")]
        public static void MigrateToFinal()
        {
            EnsureFolders();

            // 1. Generate definitive ground textures
            var grassAlbedo = CreateOrganicGroundTexture($"{TerrainRoot}/Textures/T_GrassGround_Albedo.png", 512,
                new Color(0.14f, 0.20f, 0.08f), new Color(0.24f, 0.30f, 0.12f), new Color(0.18f, 0.16f, 0.10f), 16f);
            var grassNormal = CreateMultiOctaveNormalTexture($"{TerrainRoot}/Textures/T_GrassGround_Normal.png", 512, 16f, 2.4f);

            var mossAlbedo = CreateOrganicGroundTexture($"{TerrainRoot}/Textures/T_MossGround_Albedo.png", 512,
                new Color(0.10f, 0.16f, 0.07f), new Color(0.19f, 0.25f, 0.10f), new Color(0.13f, 0.14f, 0.08f), 20f);
            var mossNormal = CreateMultiOctaveNormalTexture($"{TerrainRoot}/Textures/T_MossGround_Normal.png", 512, 20f, 2.8f);

            var dirtAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{OriginalRoot}/Textures/T_Floor_Dirt_Albedo.png");
            var dirtNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{OriginalRoot}/Textures/T_Floor_Dirt_Normal.png");
            var dirtMask = AssetDatabase.LoadAssetAtPath<Texture2D>($"{OriginalRoot}/Textures/T_Floor_Dirt_MetallicSmoothness.png");

            var rockAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{OriginalRoot}/Textures/T_Rock_Albedo.png");
            var rockNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{OriginalRoot}/Textures/T_Rock_Normal.png");
            var rockMask = AssetDatabase.LoadAssetAtPath<Texture2D>($"{OriginalRoot}/Textures/T_Rock_MetallicSmoothness.png");

            // 2. Create 4 definitive TerrainLayers
            var tlDirt = CreateTerrainLayer($"{TerrainRoot}/Layers/TL_Dirt_Path.terrainlayer",
                dirtAlbedo, dirtNormal, dirtMask, new Vector2(4.5f, 4.5f), new Color(0.92f, 0.89f, 0.85f), 0.12f);
            var tlGrass = CreateTerrainLayer($"{TerrainRoot}/Layers/TL_Grass_Meadow.terrainlayer",
                grassAlbedo, grassNormal, null, new Vector2(7f, 7f), Color.white, 0.14f);
            var tlMoss = CreateTerrainLayer($"{TerrainRoot}/Layers/TL_Moss_Damp.terrainlayer",
                mossAlbedo, mossNormal, null, new Vector2(5.5f, 5.5f), Color.white, 0.18f);
            var tlRock = CreateTerrainLayer($"{TerrainRoot}/Layers/TL_Rock_Slope.terrainlayer",
                rockAlbedo, rockNormal, rockMask, new Vector2(5f, 5f), new Color(0.55f, 0.53f, 0.50f), 0.22f);

            // 3. Materials
            var terrainMat = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
            AssetDatabase.CreateAsset(terrainMat, $"{TerrainRoot}/Materials/M_Terrain_URP.mat");

            var grassShader = Shader.Find("PrototipoMove/Environment/GrassFoliage");
            if (grassShader == null)
            {
                Debug.LogError("[EnvironmentFinalMigrator] Shader 'PrototipoMove/Environment/GrassFoliage' not found!");
                return;
            }
            var grassMat = new Material(grassShader) { enableInstancing = true };
            AssetDatabase.CreateAsset(grassMat, $"{TerrainRoot}/Materials/M_Grass_Foliage.mat");

            // 4. Foliage Meshes & Prefabs
            var grassMeshA = CreateGrassClumpMesh("SM_GrassClump_A", 14, 0.42f, 0.32f, 101);
            var grassMeshB = CreateGrassClumpMesh("SM_GrassClump_B", 18, 0.56f, 0.38f, 202);
            var grassMeshC = CreateGrassClumpMesh("SM_GrassClump_C", 10, 0.28f, 0.26f, 303);

            var grassPrefabs = new[]
            {
                CreateGrassDetailPrefab("PF_GrassClump_A", grassMeshA, grassMat),
                CreateGrassDetailPrefab("PF_GrassClump_B", grassMeshB, grassMat),
                CreateGrassDetailPrefab("PF_GrassClump_C", grassMeshC, grassMat),
            };

            // 5. Faceted Rock & Cliff Prefabs with LOD0/LOD1 + Colliders
            var rockMat = CreateRockMaterial();
            var rockBoulderLod0 = CreateCraggyRockMesh("SM_Boulder_LOD0", 2, 1.4f, 0.85f, 401);
            var rockBoulderLod1 = CreateCraggyRockMesh("SM_Boulder_LOD1", 1, 1.4f, 0.85f, 401);
            var cliffMassLod0 = CreateCraggyRockMesh("SM_CliffMass_LOD0", 2, 3.6f, 2.4f, 502);
            var cliffMassLod1 = CreateCraggyRockMesh("SM_CliffMass_LOD1", 1, 3.6f, 2.4f, 502);
            var smallRockLod0 = CreateCraggyRockMesh("SM_RockSmall_LOD0", 1, 0.65f, 0.42f, 603);

            var pfBoulder = CreateRockLodPrefab("PF_Boulder_LOD", rockBoulderLod0, rockBoulderLod1, rockMat, true);
            var pfCliff = CreateRockLodPrefab("PF_CliffMass_LOD", cliffMassLod0, cliffMassLod1, rockMat, true);
            var pfSmallRock = CreateRockLodPrefab("PF_RockSmall_LOD", smallRockLod0, null, rockMat, false);

            // 6. TerrainData
            var terrainData = new TerrainData
            {
                heightmapResolution = HeightmapRes,
                size = new Vector3(TerrainSizeX, TerrainHeight, TerrainSizeZ),
                alphamapResolution = AlphamapRes,
            };
            terrainData.SetDetailResolution(DetailRes, DetailPatch);
            terrainData.terrainLayers = new[] { tlDirt, tlGrass, tlMoss, tlRock };

            SculptHeights(terrainData);
            PaintSplatmap(terrainData);
            ConfigureAndPaintDetails(terrainData, grassPrefabs);

            AssetDatabase.CreateAsset(terrainData, $"{TerrainRoot}/Data/TD_PrototipoMove.asset");
            AssetDatabase.SaveAssets();

            // 7. Migrate PrototipoMove.unity
            Scene mainScene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            var envRoot = GameObject.Find("Environment");
            if (envRoot != null)
            {
                var oldFloor = envRoot.transform.Find("Floor");
                if (oldFloor != null)
                    Object.DestroyImmediate(oldFloor.gameObject);

                var oldFloorGroup = envRoot.transform.Find("Floor_Grass_Group");
                if (oldFloorGroup != null)
                    Object.DestroyImmediate(oldFloorGroup.gameObject);

                var existingTerrain = envRoot.transform.Find("Terrain_Main");
                if (existingTerrain != null)
                    Object.DestroyImmediate(existingTerrain.gameObject);

                var existingRocks = envRoot.transform.Find("Environment_Rocks");
                if (existingRocks != null)
                    Object.DestroyImmediate(existingRocks.gameObject);
            }

            var terrainGo = Terrain.CreateTerrainGameObject(terrainData);
            terrainGo.name = "Terrain_Main";
            terrainGo.layer = EnvironmentLayer;
            terrainGo.isStatic = true;
            terrainGo.transform.position = new Vector3(-TerrainSizeX * 0.5f, 0f, -TerrainSizeZ * 0.5f);
            if (envRoot != null)
                terrainGo.transform.SetParent(envRoot.transform, true);

            var terrainComp = terrainGo.GetComponent<Terrain>();
            terrainComp.materialTemplate = terrainMat;
            terrainComp.detailObjectDistance = 55f;
            terrainComp.detailObjectDensity = 1.0f;
            terrainComp.drawInstanced = true;
            terrainComp.shadowCastingMode = ShadowCastingMode.On;

            PlaceHybridRocksAndCliffs(terrainComp, envRoot != null ? envRoot.transform : null, pfCliff, pfBoulder, pfSmallRock);

            EditorSceneManager.MarkSceneDirty(mainScene);
            EditorSceneManager.SaveScene(mainScene);

            // 8. Remove obsolete Floor Graybox assets & temporary PoC folder/scene
            AssetDatabase.DeleteAsset("Assets/_Project/Environment/Graybox/Materials/M_Graybox_Floor.mat");
            AssetDatabase.DeleteAsset("Assets/_Project/Environment/Graybox/Textures/T_Graybox_Grid_Dark.png");
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(PocScenePath) != null)
                AssetDatabase.DeleteAsset(PocScenePath);
            if (AssetDatabase.IsValidFolder(PocRoot))
                AssetDatabase.DeleteAsset(PocRoot);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[EnvironmentFinalMigrator] Phase 5 migration complete in PrototipoMove.unity. Obsolete Floor & PoC assets removed.");
        }

        private static void EnsureFolders()
        {
            string[] dirs =
            {
                $"{TerrainRoot}/Data",
                $"{TerrainRoot}/Layers",
                $"{TerrainRoot}/Materials",
                $"{TerrainRoot}/Models",
                $"{TerrainRoot}/Textures",
                $"{TerrainRoot}/Prefabs",
                $"{TerrainRoot}/Foliage",
                $"{TerrainRoot}/Rocks",
            };
            foreach (var d in dirs)
            {
                if (!AssetDatabase.IsValidFolder(d))
                {
                    var parent = Path.GetDirectoryName(d)?.Replace('\\', '/');
                    var leaf = Path.GetFileName(d);
                    if (!string.IsNullOrEmpty(parent))
                        AssetDatabase.CreateFolder(parent, leaf);
                }
            }
        }

        private static void SculptHeights(TerrainData td)
        {
            int res = td.heightmapResolution;
            float[,] heights = new float[res, res];
            float halfX = TerrainSizeX * 0.5f;
            float halfZ = TerrainSizeZ * 0.5f;

            for (int z = 0; z < res; z++)
            {
                float wz = (z / (float)(res - 1)) * TerrainSizeZ - halfZ;
                for (int x = 0; x < res; x++)
                {
                    float wx = (x / (float)(res - 1)) * TerrainSizeX - halfX;

                    bool inCircuitCorridor = Mathf.Abs(wx) < 8.5f && wz > -23f && wz < 24f;
                    float distHorse = Vector2.Distance(new Vector2(wx, wz), new Vector2(3.85f, -14.2f));
                    float distStart = Vector2.Distance(new Vector2(wx, wz), new Vector2(0f, -18f));
                    float flatMask = 1f;

                    if (inCircuitCorridor) flatMask = 0f;
                    else if (distHorse < 6f) flatMask = 0f;
                    else if (distStart < 5.5f) flatMask = 0f;
                    else
                    {
                        float dCorr = Mathf.Max(0f, Mathf.Abs(wx) - 8.5f);
                        if (wz < -23f || wz > 24f) dCorr = Mathf.Max(dCorr, Mathf.Min(Mathf.Abs(wz + 23f), Mathf.Abs(wz - 24f)));
                        flatMask = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(dCorr / 6f));
                    }

                    float meadowRoll = (Mathf.PerlinNoise((wx + 90f) * 0.06f, (wz + 90f) * 0.06f) - 0.35f) * 1.6f;
                    meadowRoll = Mathf.Max(0f, meadowRoll) * flatMask;

                    float distFromCenter = Mathf.Max(Mathf.Abs(wx), Mathf.Abs(wz));
                    float ringT = Mathf.Clamp01((distFromCenter - 25f) / 48f);
                    float ringSmooth = ringT * ringT * (3f - 2f * ringT);

                    float warpX = wx + Mathf.PerlinNoise(wx * 0.02f, wz * 0.02f) * 14f;
                    float warpZ = wz + Mathf.PerlinNoise(wx * 0.02f + 50f, wz * 0.02f + 50f) * 14f;
                    float r1 = 1f - Mathf.Abs(Mathf.PerlinNoise(warpX * 0.022f + 10f, warpZ * 0.022f + 10f) * 2f - 1f);
                    float r2 = 1f - Mathf.Abs(Mathf.PerlinNoise(warpX * 0.055f + 80f, warpZ * 0.055f + 80f) * 2f - 1f);
                    float ridge = (r1 * r1) * 22f + (r2 * r2) * 7f;

                    float totalMeters = meadowRoll + (4f + ridge) * ringSmooth;
                    heights[z, x] = Mathf.Clamp01(totalMeters / TerrainHeight);
                }
            }
            td.SetHeights(0, 0, heights);
        }

        private static void PaintSplatmap(TerrainData td)
        {
            int res = td.alphamapResolution;
            float[,,] map = new float[res, res, 4];
            float halfX = TerrainSizeX * 0.5f;
            float halfZ = TerrainSizeZ * 0.5f;

            for (int z = 0; z < res; z++)
            {
                float nz = z / (float)(res - 1);
                float wz = nz * TerrainSizeZ - halfZ;
                for (int x = 0; x < res; x++)
                {
                    float nx = x / (float)(res - 1);
                    float wx = nx * TerrainSizeX - halfX;

                    float slope = td.GetSteepness(nx, nz);
                    float height = td.GetInterpolatedHeight(nx, nz);
                    float noise = Mathf.PerlinNoise((wx + 50f) * 0.09f, (wz + 50f) * 0.09f);

                    bool onMainPath = Mathf.Abs(wx) < 5.5f && wz > -21f && wz < 21f;
                    float distHorse = Vector2.Distance(new Vector2(wx, wz), new Vector2(3.85f, -14.2f));
                    float dirtWeight = onMainPath ? 0.88f : Mathf.Clamp01(1f - distHorse / 5.0f) * 0.85f;
                    if (!onMainPath && Mathf.Abs(wx) < 8.5f && wz > -22f && wz < 22f)
                        dirtWeight = Mathf.Max(dirtWeight, (1f - (Mathf.Abs(wx) - 5.5f) / 3f) * 0.55f * noise);

                    float rockWeight = Mathf.Clamp01((slope - 18f) / 12f) + Mathf.Clamp01((height - 15f) / 10f) * 0.5f;
                    rockWeight = Mathf.Clamp01(rockWeight);

                    float mossWeight = Mathf.Clamp01((noise - 0.42f) * 2.2f) * (1f - dirtWeight) * (1f - rockWeight) * 0.7f;
                    float grassWeight = Mathf.Max(0.05f, 1f - dirtWeight - rockWeight - mossWeight);

                    float sum = dirtWeight + grassWeight + mossWeight + rockWeight;
                    map[z, x, 0] = dirtWeight / sum;
                    map[z, x, 1] = grassWeight / sum;
                    map[z, x, 2] = mossWeight / sum;
                    map[z, x, 3] = rockWeight / sum;
                }
            }
            td.SetAlphamaps(0, 0, map);
        }

        private static void ConfigureAndPaintDetails(TerrainData td, GameObject[] grassPrefabs)
        {
            var prototypes = new DetailPrototype[grassPrefabs.Length];
            for (int i = 0; i < grassPrefabs.Length; i++)
            {
                prototypes[i] = new DetailPrototype
                {
                    prototype = grassPrefabs[i],
                    usePrototypeMesh = true,
                    useInstancing = true,
                    renderMode = DetailRenderMode.VertexLit,
                    minWidth = 0.85f,
                    maxWidth = 1.45f,
                    minHeight = 0.7f,
                    maxHeight = 1.35f,
                    noiseSpread = 0.35f,
                    healthyColor = new Color(0.45f, 0.52f, 0.25f),
                    dryColor = new Color(0.55f, 0.48f, 0.24f),
                };
            }
            td.detailPrototypes = prototypes;

            int res = td.detailResolution;
            float halfX = TerrainSizeX * 0.5f;
            float halfZ = TerrainSizeZ * 0.5f;

            for (int layer = 0; layer < prototypes.Length; layer++)
            {
                int[,] details = new int[res, res];
                for (int z = 0; z < res; z++)
                {
                    float wz = (z / (float)(res - 1)) * TerrainSizeZ - halfZ;
                    for (int x = 0; x < res; x++)
                    {
                        float wx = (x / (float)(res - 1)) * TerrainSizeX - halfX;

                        if (Mathf.Abs(wx) < 5.8f && wz > -21f && wz < 21f) continue;
                        if (Vector2.Distance(new Vector2(wx, wz), new Vector2(3.85f, -14.2f)) < 4.5f) continue;
                        if (Mathf.Max(Mathf.Abs(wx), Mathf.Abs(wz)) > 52f) continue;

                        float slope = td.GetSteepness(x / (float)(res - 1), z / (float)(res - 1));
                        if (slope > 24f) continue;

                        float n = Mathf.PerlinNoise((wx + layer * 41f) * 0.11f, (wz + layer * 67f) * 0.11f);
                        if (n > 0.36f)
                            details[z, x] = n > 0.70f ? 3 : (n > 0.52f ? 2 : 1);
                    }
                }
                td.SetDetailLayer(0, 0, layer, details);
            }
        }

        private static void PlaceHybridRocksAndCliffs(Terrain terrain, Transform envRoot,
            GameObject pfCliff, GameObject pfBoulder, GameObject pfSmallRock)
        {
            var container = new GameObject("Environment_Rocks");
            if (envRoot != null)
                container.transform.SetParent(envRoot, false);

            Vector3[] cliffSpots =
            {
                new Vector3(-36f, 0f, -24f), new Vector3(36f, 0f, -22f),
                new Vector3(-38f, 0f, 12f),  new Vector3(38f, 0f, 10f),
                new Vector3(-24f, 0f, 34f),  new Vector3(24f, 0f, 34f),
                new Vector3(0f, 0f, 40f),    new Vector3(-32f, 0f, 30f),
            };
            for (int i = 0; i < cliffSpots.Length; i++)
            {
                Vector3 p = cliffSpots[i];
                p.y = terrain.SampleHeight(p) + terrain.transform.position.y - 0.8f;
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(pfCliff, container.transform);
                inst.transform.position = p;
                inst.transform.rotation = Quaternion.Euler((i % 3) * 6f, i * 47f, ((i + 1) % 3) * 5f);
                inst.transform.localScale = new Vector3(1.2f + (i % 3) * 0.35f, 1.0f + (i % 2) * 0.4f, 1.2f + ((i + 1) % 3) * 0.3f);
            }

            Vector3[] boulderSpots =
            {
                new Vector3(-13f, 0f, -15f), new Vector3(14f, 0f, -11f),
                new Vector3(-16f, 0f, 4f),   new Vector3(15f, 0f, 9f),
                new Vector3(-24f, 0f, -18f), new Vector3(25f, 0f, -16f),
                new Vector3(-26f, 0f, 18f),  new Vector3(26f, 0f, 16f),
                new Vector3(-11f, 0f, 24f),  new Vector3(13f, 0f, 24f),
                new Vector3(-20f, 0f, -6f),  new Vector3(19f, 0f, -2f),
            };
            for (int i = 0; i < boulderSpots.Length; i++)
            {
                Vector3 p = boulderSpots[i];
                p.y = terrain.SampleHeight(p) + terrain.transform.position.y - 0.15f;
                var prefab = (i % 2 == 0) ? pfBoulder : pfSmallRock;
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, container.transform);
                inst.transform.position = p;
                inst.transform.rotation = Quaternion.Euler((i % 4) * 5f, i * 63f, (i % 3) * 4f);
                inst.transform.localScale = Vector3.one * (0.85f + (i % 3) * 0.25f);
            }
        }

        private static Mesh CreateGrassClumpMesh(string name, int blades, float height, float spread, int seed)
        {
            var rng = new System.Random(seed);
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            const int segs = 3;
            for (int b = 0; b < blades; b++)
            {
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float rad = (float)(rng.NextDouble() * spread);
                Vector3 basePos = new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
                float yaw = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float h = height * (0.65f + (float)rng.NextDouble() * 0.65f);
                float w = 0.032f + (float)rng.NextDouble() * 0.018f;
                float bend = 0.08f + (float)rng.NextDouble() * 0.16f;

                Vector3 right = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                Vector3 fwd = new Vector3(-right.z, 0f, right.x);

                int vStart = verts.Count;
                for (int s = 0; s <= segs; s++)
                {
                    float t = s / (float)segs;
                    float curW = w * (1f - t * 0.92f);
                    Vector3 center = basePos + Vector3.up * (h * t) + fwd * (bend * t * t);
                    verts.Add(center - right * curW);
                    verts.Add(center + right * curW);
                    normals.Add(Vector3.up);
                    normals.Add(Vector3.up);
                    uvs.Add(new Vector2(0f, t));
                    uvs.Add(new Vector2(1f, t));
                }

                for (int s = 0; s < segs; s++)
                {
                    int i0 = vStart + s * 2;
                    tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 1);
                    tris.Add(i0 + 1); tris.Add(i0 + 2); tris.Add(i0 + 3);
                }
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, $"{TerrainRoot}/Foliage/{name}.asset");
            return mesh;
        }

        private static Mesh CreateCraggyRockMesh(string name, int subdiv, float radiusXZ, float radiusY, int seed)
        {
            var mesh = new Mesh { name = name };
            var verts = new List<Vector3>();
            var tris = new List<int>();

            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            Vector3[] baseVerts =
            {
                new Vector3(-1,  t,  0), new Vector3( 1,  t,  0), new Vector3(-1, -t,  0), new Vector3( 1, -t,  0),
                new Vector3( 0, -1,  t), new Vector3( 0,  1,  t), new Vector3( 0, -1, -t), new Vector3( 0,  1, -t),
                new Vector3( t,  0, -1), new Vector3( t,  0,  1), new Vector3(-t,  0, -1), new Vector3(-t,  0,  1),
            };
            foreach (var v in baseVerts) verts.Add(v.normalized);

            int[] baseTris =
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
                1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
                4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
            };
            tris.AddRange(baseTris);

            for (int s = 0; s < subdiv; s++)
            {
                var nextTris = new List<int>();
                var midCache = new Dictionary<long, int>();
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    int ab = GetMidpoint(a, b, verts, midCache);
                    int bc = GetMidpoint(b, c, verts, midCache);
                    int ca = GetMidpoint(c, a, verts, midCache);
                    nextTris.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                tris = nextTris;
            }

            for (int i = 0; i < verts.Count; i++)
            {
                Vector3 d = verts[i];
                float n1 = Mathf.PerlinNoise(d.x * 1.4f + seed, d.z * 1.4f + d.y * 1.1f);
                float ridge = 1f - Mathf.Abs(n1 * 2f - 1f);
                float disp = 0.72f + ridge * 0.45f;
                Vector3 p = new Vector3(d.x * radiusXZ * disp, d.y * radiusY * disp, d.z * radiusXZ * disp);
                if (p.y < -radiusY * 0.45f) p.y = -radiusY * 0.45f;
                verts[i] = p;
            }

            var flatVerts = new List<Vector3>(tris.Count);
            var flatUvs = new List<Vector2>(tris.Count);
            var flatTris = new List<int>(tris.Count);
            for (int i = 0; i < tris.Count; i += 3)
            {
                Vector3 v0 = verts[tris[i]];
                Vector3 v1 = verts[tris[i + 1]];
                Vector3 v2 = verts[tris[i + 2]];
                Vector3 n = Vector3.Cross(v1 - v0, v2 - v0).normalized;

                flatVerts.Add(v0); flatVerts.Add(v1); flatVerts.Add(v2);
                flatUvs.Add(PlanarUV(v0, n)); flatUvs.Add(PlanarUV(v1, n)); flatUvs.Add(PlanarUV(v2, n));
                flatTris.Add(i); flatTris.Add(i + 1); flatTris.Add(i + 2);
            }

            mesh.SetVertices(flatVerts);
            mesh.SetUVs(0, flatUvs);
            mesh.SetTriangles(flatTris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, $"{TerrainRoot}/Rocks/{name}.asset");
            return mesh;
        }

        private static int GetMidpoint(int a, int b, List<Vector3> verts, Dictionary<long, int> cache)
        {
            long key = ((long)Mathf.Min(a, b) << 32) | (uint)Mathf.Max(a, b);
            if (cache.TryGetValue(key, out int idx)) return idx;
            Vector3 mid = ((verts[a] + verts[b]) * 0.5f).normalized;
            idx = verts.Count;
            verts.Add(mid);
            cache[key] = idx;
            return idx;
        }

        private static Vector2 PlanarUV(Vector3 p, Vector3 n)
        {
            Vector3 an = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
            if (an.y >= an.x && an.y >= an.z) return new Vector2(p.x, p.z) * 0.35f;
            if (an.x >= an.z) return new Vector2(p.z, p.y) * 0.35f;
            return new Vector2(p.x, p.y) * 0.35f;
        }

        private static Material CreateRockMaterial()
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { enableInstancing = true };
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{OriginalRoot}/Textures/T_Rock_Albedo.png"));
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{OriginalRoot}/Textures/T_Rock_Normal.png"));
            mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{OriginalRoot}/Textures/T_Rock_MetallicSmoothness.png"));
            mat.SetColor("_BaseColor", new Color(0.56f, 0.54f, 0.51f, 1f));
            mat.SetFloat("_BumpScale", 1.35f);
            mat.SetFloat("_Smoothness", 0.35f);
            mat.EnableKeyword("_NORMALMAP");
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            AssetDatabase.CreateAsset(mat, $"{TerrainRoot}/Materials/M_Rock_Craggy.mat");
            return mat;
        }

        private static GameObject CreateGrassDetailPrefab(string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.layer = EnvironmentLayer;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;

            string path = $"{TerrainRoot}/Prefabs/{name}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static GameObject CreateRockLodPrefab(string name, Mesh lod0, Mesh lod1, Material mat, bool addCollider)
        {
            var go = new GameObject(name);
            go.layer = EnvironmentLayer;
            go.isStatic = true;

            var child0 = new GameObject("LOD0");
            child0.layer = EnvironmentLayer;
            child0.isStatic = true;
            child0.transform.SetParent(go.transform, false);
            child0.AddComponent<MeshFilter>().sharedMesh = lod0;
            var mr0 = child0.AddComponent<MeshRenderer>();
            mr0.sharedMaterial = mat;

            var lods = new List<LOD>();
            if (lod1 != null)
            {
                var child1 = new GameObject("LOD1");
                child1.layer = EnvironmentLayer;
                child1.isStatic = true;
                child1.transform.SetParent(go.transform, false);
                child1.AddComponent<MeshFilter>().sharedMesh = lod1;
                var mr1 = child1.AddComponent<MeshRenderer>();
                mr1.sharedMaterial = mat;
                lods.Add(new LOD(0.18f, new Renderer[] { mr0 }));
                lods.Add(new LOD(0.025f, new Renderer[] { mr1 }));
            }
            else
            {
                lods.Add(new LOD(0.025f, new Renderer[] { mr0 }));
            }

            var lodGroup = go.AddComponent<LODGroup>();
            lodGroup.SetLODs(lods.ToArray());
            lodGroup.RecalculateBounds();

            if (addCollider)
            {
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = lod1 != null ? lod1 : lod0;
                mc.convex = true;
            }

            string path = $"{TerrainRoot}/Prefabs/{name}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static TerrainLayer CreateTerrainLayer(string path, Texture2D diffuse, Texture2D normal,
            Texture2D mask, Vector2 tileSize, Color tint, float smoothness)
        {
            var layer = new TerrainLayer
            {
                diffuseTexture = diffuse,
                normalMapTexture = normal,
                maskMapTexture = mask,
                tileSize = tileSize,
                diffuseRemapMax = tint,
                smoothness = smoothness,
                metallic = 0f,
            };
            AssetDatabase.CreateAsset(layer, path);
            return layer;
        }

        private static Texture2D CreateOrganicGroundTexture(string path, int size, Color cA, Color cB, Color cSoil, float freq)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    float n1 = SeamlessNoise(u * freq, v * freq, freq);
                    float n2 = SeamlessNoise(u * freq * 3f, v * freq * 3f, freq * 3f);
                    float n3 = SeamlessNoise(u * freq * 7f, v * freq * 7f, freq * 7f);
                    float blend = n1 * 0.5f + n2 * 0.35f + n3 * 0.15f;
                    Color c = Color.Lerp(cA, cB, blend);
                    if (n2 < 0.32f)
                        c = Color.Lerp(c, cSoil, (0.32f - n2) * 2.2f);
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Texture2D CreateMultiOctaveNormalTexture(string path, int size, float freq, float strength)
        {
            float[,] h = new float[size, size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    h[y, x] = SeamlessNoise(u * freq, v * freq, freq) * 0.5f
                            + SeamlessNoise(u * freq * 4f, v * freq * 4f, freq * 4f) * 0.35f
                            + SeamlessNoise(u * freq * 9f, v * freq * 9f, freq * 9f) * 0.15f;
                }

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;
                    float dx = (h[y, xp] - h[y, xm]) * strength;
                    float dy = (h[yp, x] - h[ym, x]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    tex.SetPixel(x, y, new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f));
                }
            }
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer != null)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static float SeamlessNoise(float x, float y, float period)
        {
            float u = x / period;
            float v = y / period;
            float n00 = Mathf.PerlinNoise(x, y);
            float n10 = Mathf.PerlinNoise(x - period, y);
            float n01 = Mathf.PerlinNoise(x, y - period);
            float n11 = Mathf.PerlinNoise(x - period, y - period);
            return Mathf.Lerp(Mathf.Lerp(n00, n10, u), Mathf.Lerp(n01, n11, u), v);
        }
    }
}
