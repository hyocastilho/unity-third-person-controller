using System;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Splines;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace PrototipoMove.Environment.Water
{
    /// <summary>
    /// Generates a lightweight scenic flat ribbon Mesh along a Unity SplineContainer
    /// with dual UV layout tailored for the URP WaterStream shader:
    ///   - UV0: x = across-bank [0..1] (center speed mask), y = normalized length [0..1] (cap edge fade)
    ///   - UV1: x = lateral meters, y = continuous arc-length meters (distortion-free directional flow on curves)
    /// Purely visual: zero colliders, zero per-frame Update cost, ShadowCasting Off, OccludeeStatic-ready.
    /// </summary>
    [DefaultExecutionOrder(500)]
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SplineContainer))]
    [RequireComponent(typeof(MeshFilter))]
    [RequireComponent(typeof(MeshRenderer))]
    public sealed class SplineWaterRibbon : MonoBehaviour, IWaterSurfaceBody
    {
        [Serializable]
        private struct RibbonSample
        {
            public Vector3 localCenter;
            public float halfWidth;
        }

        [Header("Shared Global Water Behavior")]
        [SerializeField] private WaterGlobalConfig globalConfig;
        [SerializeField, Min(0.2f)] private float submersionDepth = 2.0f;

        [Header("Spline Selection")]
        [SerializeField, Min(0)] private int splineIndex;

        [Header("Ribbon Geometry")]
        [SerializeField, Min(0.25f)] private float width = 3.2f;
        [SerializeField] private AnimationCurve widthProfile = AnimationCurve.Constant(0f, 1f, 1f);
        [SerializeField, Range(0.25f, 4f)] private float segmentsPerMeter = 1.25f;
        [SerializeField, Range(1, 8)] private int widthSubdivisions = 4;
        [SerializeField] private float verticalOffset;
        [SerializeField] private bool flattenBankRoll = true;

        [Header("Flow UVs (UV1 Metric)")]
        [SerializeField, Min(0.05f)] private float uvLengthScale = 1.0f;
        [SerializeField, Min(0.05f)] private float uvWidthScale = 1.0f;
        [SerializeField] private bool reverseFlow;

        [Header("Baked Mesh (Recommended for Occlusion Culling)")]
        [SerializeField] private Mesh bakedMesh;

        [SerializeField, HideInInspector] private RibbonSample[] cachedSurfaceSamples;
        [SerializeField, HideInInspector] private Bounds cachedLocalBounds;

        private SplineContainer _splineContainer;
        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private Mesh _runtimeMesh;

        public WaterGlobalConfig GlobalConfig => globalConfig;
        public float LastLengthMeters { get; private set; }
        public int LastTriangleCount { get; private set; }
        public int LastVertexCount { get; private set; }
        public Mesh BakedMesh => bakedMesh;

        private void OnEnable()
        {
            CacheComponents();
            ApplyScenicRendererSettings();

#if UNITY_EDITOR
            Spline.Changed += OnSplineChanged;
#endif

            if (bakedMesh != null)
            {
                _meshFilter.sharedMesh = bakedMesh;
                UpdateStatsFromMesh(bakedMesh);
                if (cachedSurfaceSamples == null || cachedSurfaceSamples.Length < 2)
                {
                    RebuildSurfaceSamplesOnly();
                }
            }
            else
            {
                RebuildMesh();
            }

            WaterGlobalController.Register(this);
        }

        private void OnDisable()
        {
#if UNITY_EDITOR
            Spline.Changed -= OnSplineChanged;
#endif
            WaterGlobalController.Unregister(this);
        }

        private void LateUpdate()
        {
            WaterGlobalController.TickFrame();
        }

        public void ConfigureGlobalConfig(WaterGlobalConfig config, float streamSubmersionDepth = 2.0f)
        {
            globalConfig = config;
            submersionDepth = Mathf.Max(0.2f, streamSubmersionDepth);
        }

        public bool TrySampleWaterSurface(Vector3 worldPos, float lateralPadding, out float surfaceY, out float bottomY)
        {
            if (cachedSurfaceSamples == null || cachedSurfaceSamples.Length < 2)
            {
                surfaceY = 0f;
                bottomY = 0f;
                return false;
            }

            Vector3 localPos = transform.InverseTransformPoint(worldPos);

            // Fast O(1) AABB reject in XZ before testing spline segments
            if (localPos.x < cachedLocalBounds.min.x - lateralPadding || localPos.x > cachedLocalBounds.max.x + lateralPadding ||
                localPos.z < cachedLocalBounds.min.z - lateralPadding || localPos.z > cachedLocalBounds.max.z + lateralPadding)
            {
                surfaceY = 0f;
                bottomY = 0f;
                return false;
            }

            float bestDistSq = float.MaxValue;
            float bestHalfWidth = 0f;
            float bestLocalY = 0f;
            Vector2 p = new Vector2(localPos.x, localPos.z);

            for (int i = 0; i < cachedSurfaceSamples.Length - 1; i++)
            {
                RibbonSample sA = cachedSurfaceSamples[i];
                RibbonSample sB = cachedSurfaceSamples[i + 1];

                Vector2 a = new Vector2(sA.localCenter.x, sA.localCenter.z);
                Vector2 b = new Vector2(sB.localCenter.x, sB.localCenter.z);
                Vector2 ab = b - a;
                float lenSq = ab.sqrMagnitude;
                float t = lenSq > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq) : 0f;
                Vector2 proj = a + ab * t;
                float dSq = (p - proj).sqrMagnitude;

                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestHalfWidth = Mathf.Lerp(sA.halfWidth, sB.halfWidth, t);
                    bestLocalY = Mathf.Lerp(sA.localCenter.y, sB.localCenter.y, t);
                }
            }

            float allowedHalfWidth = bestHalfWidth + lateralPadding;
            if (bestDistSq <= allowedHalfWidth * allowedHalfWidth)
            {
                Vector3 surfaceWorld = transform.TransformPoint(new Vector3(localPos.x, bestLocalY, localPos.z));
                surfaceY = surfaceWorld.y;
                bottomY = surfaceY - submersionDepth;
                return true;
            }

            surfaceY = 0f;
            bottomY = 0f;
            return false;
        }

        private void OnDestroy()
        {
            if (_runtimeMesh != null)
            {
                if (Application.isPlaying)
                    Destroy(_runtimeMesh);
                else
                    DestroyImmediate(_runtimeMesh);
                _runtimeMesh = null;
            }
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            width = Mathf.Max(0.25f, width);
            segmentsPerMeter = Mathf.Clamp(segmentsPerMeter, 0.25f, 4f);
            widthSubdivisions = Mathf.Clamp(widthSubdivisions, 1, 8);
            uvLengthScale = Mathf.Max(0.05f, uvLengthScale);
            uvWidthScale = Mathf.Max(0.05f, uvWidthScale);

            if (widthProfile == null || widthProfile.length == 0)
            {
                widthProfile = AnimationCurve.Constant(0f, 1f, 1f);
            }

            EditorApplication.delayCall -= DelayedValidateRebuild;
            EditorApplication.delayCall += DelayedValidateRebuild;
        }

        private void DelayedValidateRebuild()
        {
            if (this == null || !isActiveAndEnabled) return;
            CacheComponents();
            ApplyScenicRendererSettings();
            RebuildMesh();
        }

        private void OnSplineChanged(Spline spline, int knotIndex, SplineModification modification)
        {
            if (this == null || !isActiveAndEnabled) return;
            CacheComponents();
            if (_splineContainer == null) return;

            var splines = _splineContainer.Splines;
            if (splines == null || splineIndex < 0 || splineIndex >= splines.Count) return;

            if (ReferenceEquals(splines[splineIndex], spline))
            {
                RebuildMesh();
            }
        }
#endif

        public void ConfigureParameters(
            float ribbonWidth,
            float lengthSegmentsPerMeter = 1.25f,
            int crossSubdivisions = 4,
            float yOffset = 0f,
            bool reverseFlowDirection = false)
        {
            width = Mathf.Max(0.25f, ribbonWidth);
            segmentsPerMeter = Mathf.Clamp(lengthSegmentsPerMeter, 0.25f, 4f);
            widthSubdivisions = Mathf.Clamp(crossSubdivisions, 1, 8);
            verticalOffset = yOffset;
            reverseFlow = reverseFlowDirection;
        }

        public void ApplyScenicRendererSettings()
        {
            CacheComponents();
            if (_meshRenderer == null) return;

            _meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _meshRenderer.receiveShadows = true;
            _meshRenderer.lightProbeUsage = LightProbeUsage.BlendProbes;
            _meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
            _meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            _meshRenderer.allowOcclusionWhenDynamic = true;
        }

        public void RebuildMesh()
        {
            CacheComponents();
            if (_splineContainer == null || _meshFilter == null) return;

            var splines = _splineContainer.Splines;
            if (splines == null || splines.Count == 0) return;

            int idx = Mathf.Clamp(splineIndex, 0, splines.Count - 1);
            Spline spline = splines[idx];
            if (spline == null || spline.Count < 2) return;

            float totalLength = spline.GetLength();
            if (totalLength < 0.05f) return;

            int lengthSteps = Mathf.Max(2, Mathf.CeilToInt(totalLength * segmentsPerMeter));
            int cols = widthSubdivisions + 1;
            int rows = lengthSteps + 1;

            int vertCount = rows * cols;
            int quadCount = lengthSteps * widthSubdivisions;
            int triIndexCount = quadCount * 6;

            var vertices = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var tangents = new Vector4[vertCount];
            var uv0 = new Vector2[vertCount];
            var uv1 = new Vector2[vertCount];
            var triangles = new int[triIndexCount];

            // Accumulate true chord arc-length along sampled points for distortion-free metric UV1.y
            var sampleCenters = new Vector3[rows];
            var sampleForwards = new Vector3[rows];
            var sampleRights = new Vector3[rows];
            var sampleUps = new Vector3[rows];
            var arcLengths = new float[rows];

            for (int r = 0; r < rows; r++)
            {
                float t = (float)r / lengthSteps;
                spline.Evaluate(t, out float3 pos, out float3 tangent, out float3 up);

                Vector3 localPos = (Vector3)pos + Vector3.up * verticalOffset;
                Vector3 fwd = ((Vector3)tangent).normalized;
                if (fwd.sqrMagnitude < 1e-6f)
                {
                    fwd = r > 0 ? sampleForwards[r - 1] : Vector3.forward;
                }

                Vector3 right;
                Vector3 surfUp;
                if (flattenBankRoll)
                {
                    // Keep water level laterally (no unrealistic banking on turns)
                    Vector3 horizFwd = new Vector3(fwd.x, 0f, fwd.z);
                    if (horizFwd.sqrMagnitude < 1e-5f)
                    {
                        right = r > 0 ? sampleRights[r - 1] : Vector3.right;
                    }
                    else
                    {
                        right = Vector3.Cross(Vector3.up, horizFwd.normalized).normalized;
                    }
                    surfUp = Vector3.Cross(fwd, right).normalized;
                    if (surfUp.y < 0f) surfUp = -surfUp;
                }
                else
                {
                    Vector3 upVec = ((Vector3)up).normalized;
                    if (upVec.sqrMagnitude < 1e-5f) upVec = Vector3.up;
                    right = Vector3.Cross(upVec, fwd).normalized;
                    surfUp = Vector3.Cross(fwd, right).normalized;
                }

                sampleCenters[r] = localPos;
                sampleForwards[r] = fwd;
                sampleRights[r] = right;
                sampleUps[r] = surfUp;

                if (r == 0)
                {
                    arcLengths[r] = 0f;
                }
                else
                {
                    arcLengths[r] = arcLengths[r - 1] + Vector3.Distance(sampleCenters[r - 1], sampleCenters[r]);
                }
            }

            float measuredLength = Mathf.Max(0.001f, arcLengths[rows - 1]);
            LastLengthMeters = measuredLength;

            cachedSurfaceSamples = new RibbonSample[rows];
            Bounds localBounds = new Bounds(sampleCenters[0], Vector3.zero);

            for (int r = 0; r < rows; r++)
            {
                float vNorm = arcLengths[r] / measuredLength;
                float profileMult = widthProfile != null && widthProfile.length > 0
                    ? Mathf.Max(0.05f, widthProfile.Evaluate(vNorm))
                    : 1f;
                float rowWidth = width * profileMult;
                float halfWidth = rowWidth * 0.5f;

                cachedSurfaceSamples[r] = new RibbonSample
                {
                    localCenter = sampleCenters[r],
                    halfWidth = halfWidth
                };
                localBounds.Encapsulate(sampleCenters[r] + new Vector3(halfWidth, 0.25f, halfWidth));
                localBounds.Encapsulate(sampleCenters[r] - new Vector3(halfWidth, submersionDepth, halfWidth));

                float vMetric = (reverseFlow ? (measuredLength - arcLengths[r]) : arcLengths[r]) * uvLengthScale;

                Vector3 center = sampleCenters[r];
                Vector3 right = sampleRights[r];
                Vector3 surfUp = sampleUps[r];
                Vector4 tang = new Vector4(right.x, right.y, right.z, 1f);

                for (int c = 0; c < cols; c++)
                {
                    float u = (float)c / widthSubdivisions;
                    float lateral = (u - 0.5f) * rowWidth;

                    int vIdx = r * cols + c;
                    vertices[vIdx] = center + right * lateral;
                    normals[vIdx] = surfUp;
                    tangents[vIdx] = tang;

                    // UV0: u=[0..1] across width (center speed mask), v=[0..1] along spline (start/end cap fade)
                    uv0[vIdx] = new Vector2(u, vNorm);

                    // UV1: metric coordinates following every curve without stretching
                    uv1[vIdx] = new Vector2(lateral * uvWidthScale, vMetric);
                }
            }

            cachedLocalBounds = localBounds;

            int ti = 0;
            for (int r = 0; r < lengthSteps; r++)
            {
                int rowA = r * cols;
                int rowB = (r + 1) * cols;
                for (int c = 0; c < widthSubdivisions; c++)
                {
                    int v00 = rowA + c;
                    int v01 = rowA + c + 1;
                    int v10 = rowB + c;
                    int v11 = rowB + c + 1;

                    // Front-facing upward winding (+Y normal -> matches Render Face = Front)
                    triangles[ti++] = v00;
                    triangles[ti++] = v10;
                    triangles[ti++] = v11;

                    triangles[ti++] = v00;
                    triangles[ti++] = v11;
                    triangles[ti++] = v01;
                }
            }

            Mesh targetMesh = GetOrCreateTargetMesh();
            targetMesh.Clear();
            targetMesh.indexFormat = vertCount > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            targetMesh.vertices = vertices;
            targetMesh.normals = normals;
            targetMesh.tangents = tangents;
            targetMesh.uv = uv0;
            targetMesh.uv2 = uv1;
            targetMesh.triangles = triangles;
            targetMesh.RecalculateBounds();

            _meshFilter.sharedMesh = targetMesh;
            UpdateStatsFromMesh(targetMesh);

#if UNITY_EDITOR
            if (bakedMesh != null && ReferenceEquals(targetMesh, bakedMesh))
            {
                EditorUtility.SetDirty(bakedMesh);
            }
#endif
        }

#if UNITY_EDITOR
        /// <summary>
        /// Saves or updates a persistent Mesh asset on disk so Static Occlusion Culling
        /// and GPU Resident Drawer can operate without runtime mesh regeneration.
        /// Also marks the GameObject as OccludeeStatic (never OccluderStatic, since water is transparent).
        /// </summary>
        public Mesh SaveBakedMeshAsset(string assetPath)
        {
            if (string.IsNullOrWhiteSpace(assetPath))
                throw new ArgumentException("Asset path cannot be empty.", nameof(assetPath));

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing == null)
            {
                existing = new Mesh { name = System.IO.Path.GetFileNameWithoutExtension(assetPath) };
                AssetDatabase.CreateAsset(existing, assetPath);
            }

            bakedMesh = existing;
            RebuildMesh();
            MarkWaterOcclusionFlags();

            EditorUtility.SetDirty(bakedMesh);
            EditorUtility.SetDirty(this);
            AssetDatabase.SaveAssets();
            return bakedMesh;
        }

        public void MarkWaterOcclusionFlags()
        {
            StaticEditorFlags flags = GameObjectUtility.GetStaticEditorFlags(gameObject);
#pragma warning disable CS0618
            flags |= StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic;
            flags &= ~StaticEditorFlags.OccluderStatic;
#pragma warning restore CS0618
            GameObjectUtility.SetStaticEditorFlags(gameObject, flags);
            EditorUtility.SetDirty(gameObject);
        }
#endif

        private Mesh GetOrCreateTargetMesh()
        {
            if (bakedMesh != null)
            {
                return bakedMesh;
            }

            if (_runtimeMesh == null)
            {
                _runtimeMesh = new Mesh
                {
                    name = $"{gameObject.name}_RibbonRuntime",
                    hideFlags = HideFlags.DontSave
                };
            }
            return _runtimeMesh;
        }

        private void UpdateStatsFromMesh(Mesh mesh)
        {
            if (mesh == null)
            {
                LastVertexCount = 0;
                LastTriangleCount = 0;
                return;
            }

            LastVertexCount = mesh.vertexCount;
            LastTriangleCount = (int)(mesh.GetIndexCount(0) / 3);
        }

        private void RebuildSurfaceSamplesOnly()
        {
            CacheComponents();
            if (_splineContainer == null) return;
            var splines = _splineContainer.Splines;
            if (splines == null || splines.Count == 0) return;

            int idx = Mathf.Clamp(splineIndex, 0, splines.Count - 1);
            Spline spline = splines[idx];
            if (spline == null || spline.Count < 2) return;

            float totalLength = spline.GetLength();
            if (totalLength < 0.05f) return;

            int lengthSteps = Mathf.Max(2, Mathf.CeilToInt(totalLength * segmentsPerMeter));
            int rows = lengthSteps + 1;
            cachedSurfaceSamples = new RibbonSample[rows];
            Bounds localBounds = default;

            for (int r = 0; r < rows; r++)
            {
                float t = (float)r / lengthSteps;
                spline.Evaluate(t, out float3 pos, out _, out _);
                Vector3 localPos = (Vector3)pos + Vector3.up * verticalOffset;

                float profileMult = widthProfile != null && widthProfile.length > 0
                    ? Mathf.Max(0.05f, widthProfile.Evaluate(t))
                    : 1f;
                float halfW = width * profileMult * 0.5f;

                cachedSurfaceSamples[r] = new RibbonSample
                {
                    localCenter = localPos,
                    halfWidth = halfW
                };

                if (r == 0)
                    localBounds = new Bounds(localPos, Vector3.zero);
                localBounds.Encapsulate(localPos + new Vector3(halfW, 0.25f, halfW));
                localBounds.Encapsulate(localPos - new Vector3(halfW, submersionDepth, halfW));
            }
            cachedLocalBounds = localBounds;
        }

        private void CacheComponents()
        {
            if (_splineContainer == null) _splineContainer = GetComponent<SplineContainer>();
            if (_meshFilter == null) _meshFilter = GetComponent<MeshFilter>();
            if (_meshRenderer == null) _meshRenderer = GetComponent<MeshRenderer>();
        }
    }
}
