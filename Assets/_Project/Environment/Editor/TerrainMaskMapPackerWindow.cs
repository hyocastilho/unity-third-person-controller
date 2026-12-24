using System.IO;
using UnityEditor;
using UnityEngine;

namespace PrototipoMove.Environment.Editor
{
    /// <summary>
    /// Packs standard PBR grayscale maps (Metallic, Ambient Occlusion, Height/Displacement, Roughness/Smoothness)
    /// into Unity URP Terrain MaskMap format:
    /// R = Metallic, G = Ambient Occlusion, B = Height, A = Smoothness.
    /// Automatically configures the exported PNG with sRGB disabled and optionally assigns it to a TerrainLayer.
    /// </summary>
    public sealed class TerrainMaskMapPackerWindow : EditorWindow
    {
        private enum OutputResolution
        {
            AutoFromInputs = 0,
            Size512 = 512,
            Size1024 = 1024,
            Size2048 = 2048,
            Size4096 = 4096
        }

        private const string DefaultOutputFolder = "Assets/_Project/Environment/Terrain/Textures";

        [SerializeField] private Texture2D metallicMap;
        [SerializeField] private float metallicFallback = 0.0f;

        [SerializeField] private Texture2D aoMap;
        [SerializeField] private float aoFallback = 1.0f;

        [SerializeField] private Texture2D heightMap;
        [SerializeField] private float heightFallback = 0.5f;

        [SerializeField] private Texture2D roughnessOrSmoothnessMap;
        [SerializeField] private float smoothnessFallback = 0.16f;
        [SerializeField] private bool invertRoughnessToSmoothness = true;

        [Header("Optional Wetness / Puddles (Baked into Smoothness A)")]
        [SerializeField] private bool enableWetPuddles = false;
        [SerializeField] private float puddleWaterLevel = 0.35f;
        [SerializeField] private float puddleEdgeSoftness = 0.12f;
        [SerializeField] private float puddleSmoothness = 0.92f;
        [SerializeField] private float dampRimSmoothnessBoost = 0.18f;

        [SerializeField] private TerrainLayer targetTerrainLayer;
        [SerializeField] private OutputResolution resolutionMode = OutputResolution.AutoFromInputs;
        [SerializeField] private string outputFolder = DefaultOutputFolder;
        [SerializeField] private string outputFileName = "T_TerrainLayer_MaskMap.png";

        private Vector2 _scrollPos;
        private string _statusMessage;
        private MessageType _statusType = MessageType.None;

        [MenuItem("Tools/PrototipoMove/Environment/Terrain MaskMap Packer")]
        public static void ShowWindow()
        {
            var window = GetWindow<TerrainMaskMapPackerWindow>("Terrain MaskMap Packer");
            window.minSize = new Vector2(440f, 520f);
            window.Show();
        }

        private void OnGUI()
        {
            _scrollPos = EditorGUILayout.BeginScrollView(_scrollPos);

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("URP Terrain MaskMap Packer", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Channel Packing (Unity URP Terrain Lit):\n" +
                "  R = Metallic  |  G = Ambient Occlusion  |  B = Height (Height Blend)  |  A = Smoothness\n" +
                "Drag standard 2K PBR maps (Poly Haven / AmbientCG). Non-readable source textures are handled automatically.",
                MessageType.Info);

            EditorGUILayout.Space(8);
            DrawChannelField("R — Metallic (Optional)", ref metallicMap, ref metallicFallback, "Fallback Metallic");
            DrawChannelField("G — Ambient Occlusion (AO)", ref aoMap, ref aoFallback, "Fallback AO");
            DrawChannelField("B — Height / Displacement", ref heightMap, ref heightFallback, "Fallback Height");

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("A — Roughness / Smoothness", EditorStyles.boldLabel);
            roughnessOrSmoothnessMap = (Texture2D)EditorGUILayout.ObjectField(
                "Texture (Roughness or Smoothness)", roughnessOrSmoothnessMap, typeof(Texture2D), false);
            invertRoughnessToSmoothness = EditorGUILayout.ToggleLeft(
                "Invert Roughness -> Smoothness (Recommended for Poly Haven / AmbientCG)",
                invertRoughnessToSmoothness);

            if (roughnessOrSmoothnessMap == null)
            {
                smoothnessFallback = EditorGUILayout.Slider("Fallback Smoothness (0=Matte, 1=Gloss)", smoothnessFallback, 0f, 1f);
            }
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(6);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            enableWetPuddles = EditorGUILayout.ToggleLeft(
                "Wetness / Puddles in Low Height Cavities (Optional — Wet Road / Rain Effect)",
                enableWetPuddles,
                EditorStyles.boldLabel);
            if (enableWetPuddles)
            {
                EditorGUILayout.HelpBox(
                    "Elevates Smoothness (Channel A) where the Height Map (Channel B) sits below Water Level, " +
                    "creating sky-reflecting wet road / puddle pools with zero extra GPU shader cost.",
                    MessageType.None);
                puddleWaterLevel = EditorGUILayout.Slider("Puddle Water Level (Height)", puddleWaterLevel, 0.05f, 0.85f);
                puddleEdgeSoftness = EditorGUILayout.Slider("Wet Rim Transition", puddleEdgeSoftness, 0.02f, 0.35f);
                puddleSmoothness = EditorGUILayout.Slider("Puddle Water Smoothness", puddleSmoothness, 0.70f, 0.98f);
                dampRimSmoothnessBoost = EditorGUILayout.Slider("Damp Rim Smoothness Boost", dampRimSmoothnessBoost, 0f, 0.45f);
            }
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Output & TerrainLayer Assignment", EditorStyles.boldLabel);

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUI.BeginChangeCheck();
            targetTerrainLayer = (TerrainLayer)EditorGUILayout.ObjectField(
                new GUIContent("Target TerrainLayer (Optional)", "If assigned, the packed MaskMap will be plugged into this TerrainLayer automatically."),
                targetTerrainLayer, typeof(TerrainLayer), false);
            if (EditorGUI.EndChangeCheck() && targetTerrainLayer != null)
            {
                string cleanName = targetTerrainLayer.name.Replace("TL_", string.Empty);
                outputFileName = $"T_{cleanName}_MaskMap.png";
            }

            resolutionMode = (OutputResolution)EditorGUILayout.EnumPopup("Output Resolution", resolutionMode);

            EditorGUILayout.BeginHorizontal();
            outputFolder = EditorGUILayout.TextField("Output Folder", outputFolder);
            if (GUILayout.Button("...", GUILayout.Width(32f)))
            {
                string selected = EditorUtility.OpenFolderPanel("Select MaskMap Output Folder", outputFolder, "");
                if (!string.IsNullOrEmpty(selected))
                {
                    string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                    string fullSelected = Path.GetFullPath(selected);
                    if (fullSelected.StartsWith(projectRoot))
                    {
                        outputFolder = fullSelected.Substring(projectRoot.Length + 1).Replace('\\', '/');
                    }
                    else
                    {
                        SetStatus("Output folder must be inside the Unity project's Assets/ folder.", MessageType.Warning);
                    }
                }
            }
            EditorGUILayout.EndHorizontal();

            outputFileName = EditorGUILayout.TextField("File Name (.png)", outputFileName);
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(10);

            GUI.enabled = !string.IsNullOrWhiteSpace(outputFolder) && !string.IsNullOrWhiteSpace(outputFileName);
            if (GUILayout.Button("Pack & Export MaskMap PNG (sRGB Off)", GUILayout.Height(36f)))
            {
                PackAndExport();
            }
            GUI.enabled = true;

            if (!string.IsNullOrEmpty(_statusMessage))
            {
                EditorGUILayout.Space(6);
                EditorGUILayout.HelpBox(_statusMessage, _statusType);
            }

            EditorGUILayout.EndScrollView();
        }

        private static void DrawChannelField(string title, ref Texture2D tex, ref float fallbackValue, string fallbackLabel)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            tex = (Texture2D)EditorGUILayout.ObjectField("Texture", tex, typeof(Texture2D), false);
            if (tex == null)
            {
                fallbackValue = EditorGUILayout.Slider(fallbackLabel, fallbackValue, 0f, 1f);
            }
            EditorGUILayout.EndVertical();
            EditorGUILayout.Space(3);
        }

        private void PackAndExport()
        {
            if (!outputFolder.StartsWith("Assets"))
            {
                SetStatus("Output folder must start with 'Assets/'.", MessageType.Error);
                return;
            }

            string fileName = outputFileName.Trim();
            if (!fileName.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase))
            {
                fileName += ".png";
                outputFileName = fileName;
            }

            ResolveOutputDimensions(out int width, out int height);

            Color32[] metPixels = ReadChannelPixels(metallicMap, width, height);
            Color32[] aoPixels = ReadChannelPixels(aoMap, width, height);
            Color32[] heightPixels = ReadChannelPixels(heightMap, width, height);
            Color32[] roughPixels = ReadChannelPixels(roughnessOrSmoothnessMap, width, height);

            byte metDefault = FloatToByte(metallicFallback);
            byte aoDefault = FloatToByte(aoFallback);
            byte heightDefault = FloatToByte(heightFallback);
            byte smoothDefault = FloatToByte(smoothnessFallback);

            int totalPixels = width * height;
            Color32[] packed = new Color32[totalPixels];

            for (int i = 0; i < totalPixels; i++)
            {
                byte r = metPixels != null ? metPixels[i].r : metDefault;
                byte g = aoPixels != null ? aoPixels[i].g : aoDefault;
                byte b = heightPixels != null ? heightPixels[i].r : heightDefault;

                byte a;
                if (roughPixels != null)
                {
                    byte src = roughPixels[i].r;
                    a = invertRoughnessToSmoothness ? (byte)(255 - src) : src;
                }
                else
                {
                    a = smoothDefault;
                }

                if (enableWetPuddles)
                {
                    float hNorm = b / 255f;
                    float sNorm = a / 255f;
                    float soft = Mathf.Max(puddleEdgeSoftness, 0.005f);

                    // 1.0 deep inside puddle cavity -> 0.0 on higher ground.
                    float puddleT = 1f - Mathf.Clamp01((hNorm - (puddleWaterLevel - soft * 0.5f)) / soft);
                    puddleT = puddleT * puddleT * (3f - 2f * puddleT);

                    // Damp soil rim slightly above the water line.
                    float dampT = 1f - Mathf.Clamp01((hNorm - puddleWaterLevel) / (soft * 2.2f));
                    dampT = dampT * dampT * (3f - 2f * dampT);

                    float dampSmooth = Mathf.Clamp01(sNorm + dampT * dampRimSmoothnessBoost);
                    float finalSmooth = Mathf.Lerp(dampSmooth, puddleSmoothness, puddleT);
                    a = FloatToByte(finalSmooth);
                }

                packed[i] = new Color32(r, g, b, a);
            }

            Texture2D outputTex = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
            try
            {
                outputTex.SetPixels32(packed);
                outputTex.Apply(false, false);

                string fullFolder = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), outputFolder);
                Directory.CreateDirectory(fullFolder);

                string assetPath = Path.Combine(outputFolder, fileName).Replace('\\', '/');
                string diskPath = Path.Combine(fullFolder, fileName);

                byte[] pngBytes = outputTex.EncodeToPNG();
                File.WriteAllBytes(diskPath, pngBytes);

                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

                if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
                {
                    importer.textureType = TextureImporterType.Default;
                    importer.sRGBTexture = false;
                    importer.alphaSource = TextureImporterAlphaSource.FromInput;
                    importer.alphaIsTransparency = false;
                    importer.mipmapEnabled = true;
                    importer.wrapMode = TextureWrapMode.Repeat;
                    importer.anisoLevel = 8;
                    importer.maxTextureSize = Mathf.Max(width, height);
                    importer.textureCompression = TextureImporterCompression.CompressedHQ;
                    importer.SaveAndReimport();
                }

                Texture2D importedAsset = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
                if (targetTerrainLayer != null && importedAsset != null)
                {
                    Undo.RecordObject(targetTerrainLayer, "Assign Packed MaskMap to TerrainLayer");
                    targetTerrainLayer.maskMapTexture = importedAsset;
                    EditorUtility.SetDirty(targetTerrainLayer);
                    AssetDatabase.SaveAssets();
                }

                if (importedAsset != null)
                {
                    EditorGUIUtility.PingObject(importedAsset);
                }

                string assignNote = targetTerrainLayer != null
                    ? $"\nAssigned to TerrainLayer '{targetTerrainLayer.name}'."
                    : string.Empty;

                SetStatus($"Exported {width}x{height} MaskMap (sRGB OFF) to:\n{assetPath}{assignNote}", MessageType.Info);
            }
            finally
            {
                DestroyImmediate(outputTex);
            }
        }

        private void ResolveOutputDimensions(out int width, out int height)
        {
            if (resolutionMode != OutputResolution.AutoFromInputs)
            {
                int size = (int)resolutionMode;
                width = size;
                height = size;
                return;
            }

            width = 0;
            height = 0;
            ConsiderTextureSize(metallicMap, ref width, ref height);
            ConsiderTextureSize(aoMap, ref width, ref height);
            ConsiderTextureSize(heightMap, ref width, ref height);
            ConsiderTextureSize(roughnessOrSmoothnessMap, ref width, ref height);

            if (width <= 0 || height <= 0)
            {
                width = 2048;
                height = 2048;
            }
        }

        private static void ConsiderTextureSize(Texture2D tex, ref int maxWidth, ref int maxHeight)
        {
            if (tex == null)
            {
                return;
            }

            maxWidth = Mathf.Max(maxWidth, tex.width);
            maxHeight = Mathf.Max(maxHeight, tex.height);
        }

        /// <summary>
        /// Reads raw numerical channel values from any Texture2D (even non-readable compressed assets)
        /// without applying unintended gamma conversion if the source PBR map was imported with sRGB enabled.
        /// </summary>
        private static Color32[] ReadChannelPixels(Texture2D source, int targetWidth, int targetHeight)
        {
            if (source == null)
            {
                return null;
            }

            RenderTextureReadWrite readWrite = source.isDataSRGB
                ? RenderTextureReadWrite.sRGB
                : RenderTextureReadWrite.Linear;

            RenderTexture rt = RenderTexture.GetTemporary(
                targetWidth, targetHeight, 0, RenderTextureFormat.ARGB32, readWrite);

            RenderTexture prevActive = RenderTexture.active;
            Texture2D tempReadable = new Texture2D(targetWidth, targetHeight, TextureFormat.RGBA32, false, !source.isDataSRGB);

            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                tempReadable.ReadPixels(new Rect(0, 0, targetWidth, targetHeight), 0, 0, false);
                tempReadable.Apply(false, false);
                return tempReadable.GetPixels32();
            }
            finally
            {
                RenderTexture.active = prevActive;
                RenderTexture.ReleaseTemporary(rt);
                DestroyImmediate(tempReadable);
            }
        }

        private static byte FloatToByte(float value)
        {
            return (byte)Mathf.Clamp(Mathf.RoundToInt(value * 255f), 0, 255);
        }

        private void SetStatus(string msg, MessageType type)
        {
            _statusMessage = msg;
            _statusType = type;
            Repaint();
        }
    }
}
