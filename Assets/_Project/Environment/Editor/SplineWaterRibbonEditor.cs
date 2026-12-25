using System.IO;
using PrototipoMove.Environment.Water;
using UnityEditor;
using UnityEngine;

namespace PrototipoMove.Environment.Editor
{
    [CustomEditor(typeof(SplineWaterRibbon))]
    public sealed class SplineWaterRibbonEditor : UnityEditor.Editor
    {
        private const string DefaultMeshesFolder = "Assets/_Project/Environment/Water/Meshes";
        private const string DefaultStreamMaterialPath = "Assets/_Project/Environment/Water/Materials/M_Water_Stream.mat";
        private const string DefaultGlobalConfigPath = "Assets/_Project/Environment/Water/Data/WaterGlobalConfig.asset";

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var ribbon = (SplineWaterRibbon)target;

            EditorGUILayout.Space(8f);
            EditorGUILayout.HelpBox(
                $"Ribbon Stats: {ribbon.LastLengthMeters:F1} m | {ribbon.LastVertexCount} verts | {ribbon.LastTriangleCount} tris\n" +
                "UV0: x = across bank [0..1], y = normalized [0..1] (cap fade)\n" +
                "UV1: metric world-scale flow along spline curves",
                MessageType.Info);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Rebuild Ribbon Mesh"))
            {
                ribbon.ApplyScenicRendererSettings();
                ribbon.RebuildMesh();
            }

            if (GUILayout.Button("Bake Mesh Asset (Occlusion Ready)"))
            {
                Directory.CreateDirectory(DefaultMeshesFolder);
                string defaultName = $"SM_WaterRibbon_{ribbon.gameObject.name}.asset";
                string path = ribbon.BakedMesh != null
                    ? AssetDatabase.GetAssetPath(ribbon.BakedMesh)
                    : Path.Combine(DefaultMeshesFolder, defaultName).Replace("\\", "/");

                if (string.IsNullOrEmpty(path))
                    path = Path.Combine(DefaultMeshesFolder, defaultName).Replace("\\", "/");

                ribbon.SaveBakedMeshAsset(path);
                Debug.Log($"[SplineWaterRibbon] Baked persistent mesh asset to {path} and set OccludeeStatic.");
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Assign Medieval Stream Material"))
            {
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(DefaultStreamMaterialPath);
                if (mat != null)
                {
                    var renderer = ribbon.GetComponent<MeshRenderer>();
                    if (renderer != null)
                    {
                        Undo.RecordObject(renderer, "Assign M_Water_Stream");
                        renderer.sharedMaterial = mat;
                        ribbon.ApplyScenicRendererSettings();
                        EditorUtility.SetDirty(renderer);
                    }
                }
                else
                {
                    Debug.LogWarning($"[SplineWaterRibbon] Material not found at {DefaultStreamMaterialPath}");
                }
            }

            if (GUILayout.Button("Assign Shared WaterGlobalConfig"))
            {
                WaterGlobalConfig cfg = AssetDatabase.LoadAssetAtPath<WaterGlobalConfig>(DefaultGlobalConfigPath);
                if (cfg != null)
                {
                    Undo.RecordObject(ribbon, "Assign WaterGlobalConfig");
                    ribbon.ConfigureGlobalConfig(cfg);
                    EditorUtility.SetDirty(ribbon);
                }
                else
                {
                    Debug.LogWarning($"[SplineWaterRibbon] WaterGlobalConfig not found at {DefaultGlobalConfigPath}");
                }
            }
            EditorGUILayout.EndHorizontal();
        }
    }
}
