using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PrototipoMove.Environment.Editor
{
    /// <summary>
    /// Deterministic generator for semi-realistic opaque grass clump meshes (Short, Medium, Tall)
    /// and their shared-material instanced prefabs for Unity 6 URP 17.
    ///
    /// Vertex Color Contract (consumed by WindCommon.hlsl & S_Grass_Foliage.shader):
    ///   R = Bend weight / normalized height along blade (0 root -> 1 tip)
    ///   G = Deterministic per-blade phase variation (0..1)
    ///   B = Baked Ambient Occlusion (darker in clump core/root -> brighter at outer tips)
    ///   A = Species wind flexibility (Short stiffer -> Tall more flexible)
    /// </summary>
    public static class GrassClumpMeshGenerator
    {
        public const string FoliageFolder = "Assets/_Project/Environment/Terrain/Foliage";
        public const string PrefabsFolder = "Assets/_Project/Environment/Terrain/Prefabs";
        public const string MaterialPath = "Assets/_Project/Environment/Terrain/Materials/M_Grass_Foliage.mat";
        public const string ShaderPath = "Assets/_Project/Environment/Terrain/Shaders/S_Grass_Foliage.shader";

        public const string ShortMeshPath = FoliageFolder + "/SM_GrassClump_Short.asset";
        public const string MediumMeshPath = FoliageFolder + "/SM_GrassClump_Medium.asset";
        public const string TallMeshPath = FoliageFolder + "/SM_GrassClump_Tall.asset";

        public const string ShortPrefabPath = PrefabsFolder + "/PF_GrassClump_Short.prefab";
        public const string MediumPrefabPath = PrefabsFolder + "/PF_GrassClump_Medium.prefab";
        public const string TallPrefabPath = PrefabsFolder + "/PF_GrassClump_Tall.prefab";

        private const int FoliageLayer = 6;

        public readonly struct ClumpSpec
        {
            public readonly string Name;
            public readonly string MeshPath;
            public readonly string PrefabPath;
            public readonly int Seed;
            public readonly int BladeCount;
            public readonly int VerticalSegments; // Number of height steps (last step tapers to a tip triangle)
            public readonly float ClumpRadius;
            public readonly float MinHeight;
            public readonly float MaxHeight;
            public readonly float MinWidth;
            public readonly float MaxWidth;
            public readonly float MinArch;
            public readonly float MaxArch;
            public readonly float SpeciesFlexibility;

            public ClumpSpec(
                string name,
                string meshPath,
                string prefabPath,
                int seed,
                int bladeCount,
                int verticalSegments,
                float clumpRadius,
                float minHeight,
                float maxHeight,
                float minWidth,
                float maxWidth,
                float minArch,
                float maxArch,
                float speciesFlexibility)
            {
                Name = name;
                MeshPath = meshPath;
                PrefabPath = prefabPath;
                Seed = seed;
                BladeCount = bladeCount;
                VerticalSegments = verticalSegments;
                ClumpRadius = clumpRadius;
                MinHeight = minHeight;
                MaxHeight = maxHeight;
                MinWidth = minWidth;
                MaxWidth = maxWidth;
                MinArch = minArch;
                MaxArch = maxArch;
                SpeciesFlexibility = speciesFlexibility;
            }
        }

        public readonly struct GenerationSummary
        {
            public readonly int ShortTriangles;
            public readonly int MediumTriangles;
            public readonly int TallTriangles;

            public GenerationSummary(int shortTris, int mediumTris, int tallTris)
            {
                ShortTriangles = shortTris;
                MediumTriangles = mediumTris;
                TallTriangles = tallTris;
            }
        }

        // Triangle counts per blade = (VerticalSegments - 1) * 2 + 1:
        //   Short:  9 blades * 5 tris (3 segs) = 45 tris  (target ~40-50)
        //   Medium: 12 blades * 5 tris (3 segs) = 60 tris (target ~55-70)
        //   Tall:   11 blades * 7 tris (4 segs) = 77 tris (target ~65-85)
        private static readonly ClumpSpec ShortSpec = new ClumpSpec(
            name: "SM_GrassClump_Short",
            meshPath: ShortMeshPath,
            prefabPath: ShortPrefabPath,
            seed: 11047,
            bladeCount: 9,
            verticalSegments: 3,
            clumpRadius: 0.19f,
            minHeight: 0.14f,
            maxHeight: 0.24f,
            minWidth: 0.032f,
            maxWidth: 0.048f,
            minArch: 0.24f,
            maxArch: 0.48f,
            speciesFlexibility: 0.62f);

        private static readonly ClumpSpec MediumSpec = new ClumpSpec(
            name: "SM_GrassClump_Medium",
            meshPath: MediumMeshPath,
            prefabPath: MediumPrefabPath,
            seed: 22189,
            bladeCount: 12,
            verticalSegments: 3,
            clumpRadius: 0.24f,
            minHeight: 0.25f,
            maxHeight: 0.44f,
            minWidth: 0.028f,
            maxWidth: 0.043f,
            minArch: 0.28f,
            maxArch: 0.56f,
            speciesFlexibility: 0.84f);

        private static readonly ClumpSpec TallSpec = new ClumpSpec(
            name: "SM_GrassClump_Tall",
            meshPath: TallMeshPath,
            prefabPath: TallPrefabPath,
            seed: 33409,
            bladeCount: 11,
            verticalSegments: 4,
            clumpRadius: 0.27f,
            minHeight: 0.42f,
            maxHeight: 0.70f,
            minWidth: 0.024f,
            maxWidth: 0.038f,
            minArch: 0.34f,
            maxArch: 0.68f,
            speciesFlexibility: 1.00f);

        [MenuItem("Tools/PrototipoMove/Environment/Generate Grass Clump Meshes & Prefabs")]
        public static void GenerateAllMenu()
        {
            GenerationSummary summary = GenerateAll();
            Debug.Log(
                $"[GrassClumpMeshGenerator] Generated opaque semi-realistic grass kit: " +
                $"Short={summary.ShortTriangles} tris, Medium={summary.MediumTriangles} tris, Tall={summary.TallTriangles} tris.");
        }

        public static GenerationSummary GenerateAll()
        {
            EnsureFolder(FoliageFolder);
            EnsureFolder(PrefabsFolder);

            Material sharedMat = ConfigureSharedMaterial();

            Mesh shortMesh = GenerateAndSaveMesh(ShortSpec, out int shortTris);
            Mesh mediumMesh = GenerateAndSaveMesh(MediumSpec, out int mediumTris);
            Mesh tallMesh = GenerateAndSaveMesh(TallSpec, out int tallTris);

            CreateOrUpdatePrefab(ShortSpec.PrefabPath, "PF_GrassClump_Short", shortMesh, sharedMat);
            CreateOrUpdatePrefab(MediumSpec.PrefabPath, "PF_GrassClump_Medium", mediumMesh, sharedMat);
            CreateOrUpdatePrefab(TallSpec.PrefabPath, "PF_GrassClump_Tall", tallMesh, sharedMat);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            return new GenerationSummary(shortTris, mediumTris, tallTris);
        }

        public static Material ConfigureSharedMaterial()
        {
            Shader grassShader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (grassShader == null)
            {
                grassShader = Shader.Find("PrototipoMove/Environment/GrassFoliage");
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                EnsureFolder(Path.GetDirectoryName(MaterialPath));
                mat = new Material(grassShader);
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }
            else if (grassShader != null && mat.shader != grassShader)
            {
                mat.shader = grassShader;
            }

            // Opaque by default: zero alpha-clip overdraw, full Early-Z preservation.
            mat.SetFloat("_AlphaClip", 0f);
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.SetFloat("_Cutoff", 0.5f);
            mat.SetFloat("_Smoothness", 0.15f);

            // Medieval earthy/desaturated meadow palette (avoids saturated neon green).
            mat.SetColor("_RootColor", new Color(0.072f, 0.082f, 0.044f, 1f));
            mat.SetColor("_MidColor", new Color(0.145f, 0.172f, 0.080f, 1f));
            mat.SetColor("_TipColor", new Color(0.242f, 0.250f, 0.122f, 1f));
            mat.SetColor("_DryColor", new Color(0.285f, 0.232f, 0.124f, 1f));
            mat.SetFloat("_DryPatchScale", 0.085f);
            mat.SetFloat("_DryPatchAmount", 0.48f);
            mat.SetFloat("_RootAOStrength", 0.76f);

            mat.SetFloat("_Translucency", 0.34f);
            mat.SetColor("_TranslucencyColor", new Color(0.52f, 0.54f, 0.22f, 1f));

            mat.SetFloat("_WindMultiplier", 1.0f);
            mat.SetFloat("_FadeStartDistance", 45.0f);
            mat.SetFloat("_FadeEndDistance", 60.0f);

            mat.SetVector("_TerrainBounds", new Vector4(-25f, -25f, 50f, 50f));
            mat.SetFloat("_TerrainTintStrength", 0.0f);
            mat.SetFloat("_TerrainTintHeight", 0.45f);

            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Mesh GenerateAndSaveMesh(ClumpSpec spec, out int triangleCount)
        {
            Mesh generated = BuildClumpMesh(spec);
            triangleCount = generated.triangles.Length / 3;

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(spec.MeshPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(generated, existing);
                existing.name = spec.Name;
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(generated);
                return existing;
            }

            AssetDatabase.CreateAsset(generated, spec.MeshPath);
            return generated;
        }

        private static Mesh BuildClumpMesh(ClumpSpec spec)
        {
            var rng = new System.Random(spec.Seed);

            var vertices = new List<Vector3>(spec.BladeCount * (spec.VerticalSegments * 2 + 1));
            var normals = new List<Vector3>(spec.BladeCount * (spec.VerticalSegments * 2 + 1));
            var uvs = new List<Vector2>(spec.BladeCount * (spec.VerticalSegments * 2 + 1));
            var colors = new List<Color>(spec.BladeCount * (spec.VerticalSegments * 2 + 1));
            var indices = new List<int>(spec.BladeCount * ((spec.VerticalSegments - 1) * 2 + 1) * 3);

            float avgHeight = 0.5f * (spec.MinHeight + spec.MaxHeight);
            // Hemisphere projection center slightly below the tuft root gives continuous volumetric lighting.
            Vector3 hemiCenter = new Vector3(0f, -0.22f * avgHeight, 0f);

            // Golden-angle spiral distribution breaks up symmetry and prevents "X" card silhouettes.
            const float goldenAngle = 2.39996323f;

            for (int b = 0; b < spec.BladeCount; b++)
            {
                float radialFrac = Mathf.Sqrt((b + 0.35f) / spec.BladeCount);
                float angle = b * goldenAngle + NextRange(rng, -0.32f, 0.32f);
                float radius = radialFrac * spec.ClumpRadius * NextRange(rng, 0.78f, 1.08f);

                Vector3 rootPos = new Vector3(
                    Mathf.Cos(angle) * radius,
                    -0.015f, // Sink root 1.5 cm into terrain so slopes never show floating bases.
                    Mathf.Sin(angle) * radius);

                // Outer blades bend more outward from clump center; inner blades stand slightly taller.
                float leanYaw = angle + NextRange(rng, -0.45f, 0.45f);
                Vector3 outwardDir = new Vector3(Mathf.Cos(leanYaw), 0f, Mathf.Sin(leanYaw));
                Vector3 sideDir = new Vector3(-outwardDir.z, 0f, outwardDir.x);

                float heightFactor = Mathf.Lerp(1.06f, 0.84f, radialFrac * 0.75f);
                float bladeHeight = NextRange(rng, spec.MinHeight, spec.MaxHeight) * heightFactor;
                float bladeWidth = NextRange(rng, spec.MinWidth, spec.MaxWidth);
                float archAmount = NextRange(rng, spec.MinArch, spec.MaxArch) * Mathf.Lerp(0.75f, 1.25f, radialFrac);
                float lateralCurve = NextRange(rng, -0.07f, 0.07f) * bladeHeight;
                float twistTotalRad = NextRange(rng, -0.55f, 0.55f);

                float bladePhase = (float)rng.NextDouble();
                float bladeFlex = Mathf.Clamp01(spec.SpeciesFlexibility * NextRange(rng, 0.90f, 1.05f));

                int baseVertexIndex = vertices.Count;
                int segs = spec.VerticalSegments;

                // Build paired left/right rows for steps 0 .. segs-1, then a tapered tip vertex at step = segs.
                for (int s = 0; s < segs; s++)
                {
                    float t = (float)s / segs;
                    Vector3 spine = EvaluateBladeSpine(rootPos, outwardDir, sideDir, bladeHeight, archAmount, lateralCurve, t);

                    // Organic width profile: slightly wider at lower-mid blade, gracefully tapering toward tip.
                    float widthProfile = Mathf.Sin(Mathf.Clamp01(t * 0.78f + 0.22f) * Mathf.PI * 0.5f) * (1.0f - t * 0.78f);
                    float halfW = bladeWidth * 0.5f * Mathf.Max(widthProfile, 0.14f);

                    // Twist the ribbon around its spine so blades catch sunlight at natural angles.
                    float twist = twistTotalRad * t;
                    Vector3 twistedSide = (sideDir * Mathf.Cos(twist) + outwardDir * Mathf.Sin(twist)).normalized;

                    Vector3 leftPos = spine - twistedSide * halfW;
                    Vector3 rightPos = spine + twistedSide * halfW;

                    // Pre-baked root AO: darkest inside the clump base, brighter near outer edge and upper blade.
                    float ao = Mathf.Clamp01(0.20f + 0.68f * Mathf.Pow(t, 0.72f) + 0.16f * radialFrac);
                    Color vColor = new Color(t, bladePhase, ao, bladeFlex);

                    vertices.Add(leftPos);
                    vertices.Add(rightPos);

                    normals.Add(ComputeHemisphereNormal(leftPos, hemiCenter));
                    normals.Add(ComputeHemisphereNormal(rightPos, hemiCenter));

                    uvs.Add(new Vector2(0f, t));
                    uvs.Add(new Vector2(1f, t));

                    colors.Add(vColor);
                    colors.Add(vColor);
                }

                // Tapered tip vertex (t = 1.0).
                Vector3 tipPos = EvaluateBladeSpine(rootPos, outwardDir, sideDir, bladeHeight, archAmount, lateralCurve, 1.0f);
                float tipAO = Mathf.Clamp01(0.88f + 0.12f * radialFrac);
                Color tipColor = new Color(1.0f, bladePhase, tipAO, bladeFlex);

                vertices.Add(tipPos);
                normals.Add(ComputeHemisphereNormal(tipPos, hemiCenter));
                uvs.Add(new Vector2(0.5f, 1.0f));
                colors.Add(tipColor);

                // Quads for lower segments.
                for (int s = 0; s < segs - 1; s++)
                {
                    int row0 = baseVertexIndex + s * 2;
                    int row1 = baseVertexIndex + (s + 1) * 2;

                    indices.Add(row0);
                    indices.Add(row1);
                    indices.Add(row0 + 1);

                    indices.Add(row0 + 1);
                    indices.Add(row1);
                    indices.Add(row1 + 1);
                }

                // Tapered tip triangle.
                int lastRow = baseVertexIndex + (segs - 1) * 2;
                int tipIndex = baseVertexIndex + segs * 2;
                indices.Add(lastRow);
                indices.Add(tipIndex);
                indices.Add(lastRow + 1);
            }

            var mesh = new Mesh
            {
                name = spec.Name,
                indexFormat = IndexFormat.UInt16
            };

            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateBounds();
            mesh.Optimize();

            return mesh;
        }

        private static Vector3 EvaluateBladeSpine(
            Vector3 rootPos,
            Vector3 outwardDir,
            Vector3 sideDir,
            float height,
            float archAmount,
            float lateralCurve,
            float t)
        {
            // Parabolic arch: vertical at the soil root, gracefully curving outward and drooping slightly at the tip.
            float forwardDist = height * archAmount * (t * t);
            float verticalPos = height * (t - 0.20f * archAmount * t * t * t);
            float lateralOffset = lateralCurve * Mathf.Sin(t * Mathf.PI * 0.85f);

            return rootPos
                + Vector3.up * verticalPos
                + outwardDir * forwardDist
                + sideDir * lateralOffset;
        }

        private static Vector3 ComputeHemisphereNormal(Vector3 vertexPos, Vector3 hemiCenter)
        {
            Vector3 dir = (vertexPos - hemiCenter).normalized;
            return Vector3.Lerp(dir, Vector3.up, 0.30f).normalized;
        }

        private static void CreateOrUpdatePrefab(string prefabPath, string name, Mesh mesh, Material sharedMat)
        {
            var go = new GameObject(name)
            {
                layer = FoliageLayer
            };

            try
            {
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;

                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = sharedMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;
                mr.lightProbeUsage = LightProbeUsage.BlendProbes;
                mr.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                mr.motionVectorGenerationMode = MotionVectorGenerationMode.Object;

                PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static float NextRange(System.Random rng, float min, float max)
        {
            return min + (float)rng.NextDouble() * (max - min);
        }

        private static void EnsureFolder(string folderPath)
        {
            if (string.IsNullOrEmpty(folderPath) || AssetDatabase.IsValidFolder(folderPath))
            {
                return;
            }

            string parent = Path.GetDirectoryName(folderPath)?.Replace('\\', '/');
            string leaf = Path.GetFileName(folderPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }

            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
