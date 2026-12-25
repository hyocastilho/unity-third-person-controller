using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PrototipoMove.Environment.Editor
{
    /// <summary>
    /// Editor utility to safely convert static rock GameObjects in the Hierarchy into TerrainData TreeInstances,
    /// registering missing prefabs in TreePrototypes and backing up/disabling original scene objects for validation.
    /// Includes upfront diagnostics for Unity Terrain TreeInstance limitations (Y-only rotation, uniform XZ widthScale,
    /// and TerrainCollider primitive-only collider support).
    /// </summary>
    public sealed class RockHierarchyToTerrainTreesWindow : EditorWindow
    {
        private const string DefaultRocksContainerPath = "Environment/Rocks";
        private const string BackupContainerName = "Rocks_ConvertedBackup (Disabled)";

        [SerializeField] private UnityEngine.Terrain targetTerrain;
        [SerializeField] private Transform rocksParent;

        [Header("Migration Filter")]
        [SerializeField] private bool includeSmallRocks = true;
        [SerializeField] private bool includeBoulders = false;
        [SerializeField] private bool includeCliffMasses = false;
        [SerializeField] private bool includeOtherPrefabs = false;

        [Header("Safety & Visual Options")]
        [Tooltip("Sets Terrain.treeBillboardDistance >= treeDistance so rocks never turn into broken 2D billboards.")]
        [SerializeField] private bool disableRockBillboards = true;
        [Tooltip("Moves converted GameObjects into a disabled backup container instead of deleting them.")]
        [SerializeField] private bool deactivateAndBackupOriginals = true;
        [Tooltip("Only converts active GameObjects under Rocks Parent.")]
        [SerializeField] private bool activeObjectsOnly = true;

        private Vector2 _scroll;
        private string _statusMessage;
        private MessageType _statusType = MessageType.None;

        [MenuItem("Tools/PrototipoMove/Environment/Convert Rocks to Terrain Trees")]
        public static void ShowWindow()
        {
            var win = GetWindow<RockHierarchyToTerrainTreesWindow>("Rocks -> Terrain Trees");
            win.minSize = new Vector2(480f, 560f);
            win.AutoAssignSceneReferences();
            win.Show();
        }

        private void OnEnable()
        {
            AutoAssignSceneReferences();
        }

        private void AutoAssignSceneReferences()
        {
            if (targetTerrain == null)
            {
                targetTerrain = UnityEngine.Object.FindAnyObjectByType<UnityEngine.Terrain>();
            }

            if (rocksParent == null)
            {
                GameObject found = GameObject.Find(DefaultRocksContainerPath);
                if (found != null)
                {
                    rocksParent = found.transform;
                }
            }
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Convert Hierarchy Rocks -> Terrain TreeInstances", EditorStyles.boldLabel);

            EditorGUILayout.HelpBox(
                "Arquitetura recomendada (Unity 6 URP + GPU Resident Drawer):\n" +
                "• Pedras pequenas / scatter sem colisor (PF_RockSmall_LOD): ideais para Paint Trees.\n" +
                "• Boulders / Penhascos grandes com inclinação X/Z, escala não-uniforme ou MeshCollider: " +
                "melhor manter como GameObjects estáticos (GPU Resident Drawer já faz batching instanciado).",
                MessageType.Info);

            EditorGUILayout.Space(6);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Scene Targets", EditorStyles.boldLabel);
            targetTerrain = (UnityEngine.Terrain)EditorGUILayout.ObjectField("Target Terrain", targetTerrain, typeof(UnityEngine.Terrain), true);
            rocksParent = (Transform)EditorGUILayout.ObjectField("Rocks Parent", rocksParent, typeof(Transform), true);
            if (GUILayout.Button("Auto-Detect Scene References", GUILayout.Height(22f)))
            {
                AutoAssignSceneReferences();
            }
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(6);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Which Prefabs to Migrate", EditorStyles.boldLabel);
            includeSmallRocks = EditorGUILayout.ToggleLeft("PF_RockSmall_LOD (Recommended — no MeshCollider)", includeSmallRocks);
            includeBoulders = EditorGUILayout.ToggleLeft("PF_Boulder_LOD (Warning: uses MeshCollider & X/Z tilt)", includeBoulders);
            includeCliffMasses = EditorGUILayout.ToggleLeft("PF_CliffMass_LOD (Warning: non-uniform X/Z scale & MeshCollider)", includeCliffMasses);
            includeOtherPrefabs = EditorGUILayout.ToggleLeft("Other Prefab Instances under Rocks Parent", includeOtherPrefabs);
            activeObjectsOnly = EditorGUILayout.ToggleLeft("Active GameObjects Only", activeObjectsOnly);
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(6);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Conversion Options", EditorStyles.boldLabel);
            disableRockBillboards = EditorGUILayout.ToggleLeft("Keep Full 3D LODs (Set treeBillboardDistance = treeDistance)", disableRockBillboards);
            deactivateAndBackupOriginals = EditorGUILayout.ToggleLeft("Deactivate & Move Originals to Backup Group (Reversible)", deactivateAndBackupOriginals);
            EditorGUILayout.EndVertical();

            // Live pre-flight audit of selected rocks
            List<Transform> candidates = CollectCandidateRocks(out int tiltXZCount, out int nonUniformXZCount, out int meshColliderCount, out int outOfBoundsCount);

            EditorGUILayout.Space(6);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField($"Pre-Flight Analysis ({candidates.Count} rocks selected)", EditorStyles.boldLabel);

            if (candidates.Count == 0)
            {
                EditorGUILayout.LabelField("No matching prefab instances found under Rocks Parent.", EditorStyles.miniLabel);
            }
            else
            {
                if (tiltXZCount > 0)
                {
                    EditorGUILayout.HelpBox(
                        $"{tiltXZCount} pedra(s) têm rotação em X/Z. TreeInstance suporta apenas rotação Y (Yaw); " +
                        "a inclinação X/Z será zerada.",
                        MessageType.Warning);
                }

                if (nonUniformXZCount > 0)
                {
                    EditorGUILayout.HelpBox(
                        $"{nonUniformXZCount} pedra(s) têm escala X ≠ Z. TreeInstance usa um único widthScale " +
                        "(será usada a média (X + Z) / 2).",
                        MessageType.Warning);
                }

                if (meshColliderCount > 0)
                {
                    EditorGUILayout.HelpBox(
                        $"{meshColliderCount} pedra(s) usam MeshCollider. O TerrainCollider da Unity IGNORA MeshCollider em TreePrototypes " +
                        "(apenas CapsuleCollider/BoxCollider/SphereCollider funcionam em árvores do Terrain). " +
                        "Sem um colisor primitivo no prefab, o jogador atravessará essas pedras!",
                        MessageType.Error);
                }

                if (outOfBoundsCount > 0)
                {
                    EditorGUILayout.HelpBox(
                        $"{outOfBoundsCount} pedra(s) estão fora dos limites XZ do Terrain e serão ignoradas.",
                        MessageType.Warning);
                }
            }
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(8);

            GUI.enabled = targetTerrain != null && targetTerrain.terrainData != null && rocksParent != null && candidates.Count > 0;
            if (GUILayout.Button($"Convert {candidates.Count} Rock(s) to Terrain TreeInstances", GUILayout.Height(36f)))
            {
                ConvertRocks(candidates);
            }
            GUI.enabled = true;

            EditorGUILayout.Space(4);
            GUI.enabled = targetTerrain != null && targetTerrain.terrainData != null && rocksParent != null;
            if (GUILayout.Button("Revert: Restore Backup GameObjects & Clear Rock TreeInstances", GUILayout.Height(28f)))
            {
                RevertBackup();
            }
            GUI.enabled = true;

            if (!string.IsNullOrEmpty(_statusMessage))
            {
                EditorGUILayout.Space(8);
                EditorGUILayout.HelpBox(_statusMessage, _statusType);
            }

            EditorGUILayout.EndScrollView();
        }

        private List<Transform> CollectCandidateRocks(
            out int tiltXZCount,
            out int nonUniformXZCount,
            out int meshColliderCount,
            out int outOfBoundsCount)
        {
            tiltXZCount = 0;
            nonUniformXZCount = 0;
            meshColliderCount = 0;
            outOfBoundsCount = 0;

            var list = new List<Transform>();
            if (rocksParent == null) return list;

            Vector3 tPos = targetTerrain != null ? targetTerrain.transform.position : Vector3.zero;
            Vector3 tSize = targetTerrain != null && targetTerrain.terrainData != null ? targetTerrain.terrainData.size : Vector3.one;

            for (int i = 0; i < rocksParent.childCount; i++)
            {
                Transform child = rocksParent.GetChild(i);
                if (child.name == BackupContainerName) continue;
                if (activeObjectsOnly && !child.gameObject.activeSelf) continue;

                GameObject prefabAsset = PrefabUtility.GetCorrespondingObjectFromSource(child.gameObject);
                if (prefabAsset == null) continue;

                if (!MatchesFilter(prefabAsset.name)) continue;

                if (targetTerrain != null && targetTerrain.terrainData != null)
                {
                    Vector3 rel = child.position - tPos;
                    if (rel.x < 0f || rel.x > tSize.x || rel.z < 0f || rel.z > tSize.z)
                    {
                        outOfBoundsCount++;
                        continue;
                    }
                }

                list.Add(child);

                Vector3 euler = child.eulerAngles;
                if (Mathf.Abs(Mathf.DeltaAngle(0f, euler.x)) > 0.5f || Mathf.Abs(Mathf.DeltaAngle(0f, euler.z)) > 0.5f)
                {
                    tiltXZCount++;
                }

                Vector3 scale = child.lossyScale;
                if (Mathf.Abs(scale.x - scale.z) > 0.02f)
                {
                    nonUniformXZCount++;
                }

                bool hasMeshCol = prefabAsset.GetComponentInChildren<MeshCollider>(true) != null;
                bool hasPrimitiveCol =
                    prefabAsset.GetComponentInChildren<CapsuleCollider>(true) != null ||
                    prefabAsset.GetComponentInChildren<SphereCollider>(true) != null ||
                    prefabAsset.GetComponentInChildren<BoxCollider>(true) != null;
                if (hasMeshCol && !hasPrimitiveCol)
                {
                    meshColliderCount++;
                }
            }

            return list;
        }

        private bool MatchesFilter(string prefabName)
        {
            if (prefabName.IndexOf("RockSmall", StringComparison.OrdinalIgnoreCase) >= 0) return includeSmallRocks;
            if (prefabName.IndexOf("Boulder", StringComparison.OrdinalIgnoreCase) >= 0) return includeBoulders;
            if (prefabName.IndexOf("Cliff", StringComparison.OrdinalIgnoreCase) >= 0) return includeCliffMasses;
            return includeOtherPrefabs;
        }

        private void ConvertRocks(List<Transform> candidates)
        {
            TerrainData td = targetTerrain.terrainData;
            Undo.RegisterCompleteObjectUndo(td, "Convert Rocks to Terrain TreeInstances");
            Undo.RecordObject(targetTerrain, "Update Terrain Tree Settings");

            // 1. Register all required prefabs in TerrainData.treePrototypes without duplicates
            var prototypeList = new List<TreePrototype>(td.treePrototypes);
            var prefabToProtoIndex = new Dictionary<GameObject, int>();

            for (int i = 0; i < prototypeList.Count; i++)
            {
                if (prototypeList[i].prefab != null && !prefabToProtoIndex.ContainsKey(prototypeList[i].prefab))
                {
                    prefabToProtoIndex[prototypeList[i].prefab] = i;
                }
            }

            int addedPrototypes = 0;
            foreach (Transform rock in candidates)
            {
                GameObject prefabAsset = PrefabUtility.GetCorrespondingObjectFromSource(rock.gameObject);
                if (prefabAsset == null) continue;

                if (!prefabToProtoIndex.ContainsKey(prefabAsset))
                {
                    int newIdx = prototypeList.Count;
                    prototypeList.Add(new TreePrototype
                    {
                        prefab = prefabAsset,
                        bendFactor = 0f,
                        navMeshLod = 0
                    });
                    prefabToProtoIndex[prefabAsset] = newIdx;
                    addedPrototypes++;
                }
            }

            td.treePrototypes = prototypeList.ToArray();
            td.RefreshPrototypes();

            // 2. Convert each rock Transform to a normalized TreeInstance
            Vector3 terrainPos = targetTerrain.transform.position;
            Vector3 terrainSize = td.size;
            var instances = new List<TreeInstance>(td.treeInstances);

            Transform backupRoot = null;
            if (deactivateAndBackupOriginals)
            {
                backupRoot = rocksParent.Find(BackupContainerName);
                if (backupRoot == null)
                {
                    var go = new GameObject(BackupContainerName);
                    Undo.RegisterCreatedObjectUndo(go, "Create Rocks Backup Container");
                    go.transform.SetParent(rocksParent, false);
                    go.SetActive(false);
                    backupRoot = go.transform;
                }
            }

            int converted = 0;
            foreach (Transform rock in candidates)
            {
                GameObject prefabAsset = PrefabUtility.GetCorrespondingObjectFromSource(rock.gameObject);
                if (prefabAsset == null || !prefabToProtoIndex.TryGetValue(prefabAsset, out int protoIndex))
                {
                    continue;
                }

                Vector3 rel = rock.position - terrainPos;
                Vector3 normalizedPos = new Vector3(
                    Mathf.Clamp01(rel.x / terrainSize.x),
                    rel.y / terrainSize.y,
                    Mathf.Clamp01(rel.z / terrainSize.z));

                Vector3 scale = rock.lossyScale;
                float widthScale = Mathf.Max(0.05f, (scale.x + scale.z) * 0.5f);
                float heightScale = Mathf.Max(0.05f, scale.y);

                // TreeInstance.rotation is Yaw in radians around Y axis.
                float yawRadians = rock.eulerAngles.y * Mathf.Deg2Rad;

                instances.Add(new TreeInstance
                {
                    position = normalizedPos,
                    widthScale = widthScale,
                    heightScale = heightScale,
                    rotation = yawRadians,
                    color = Color.white,
                    lightmapColor = Color.white,
                    prototypeIndex = protoIndex
                });

                if (deactivateAndBackupOriginals && backupRoot != null)
                {
                    Undo.SetTransformParent(rock, backupRoot, "Move Rock to Backup");
                    Undo.RecordObject(rock.gameObject, "Disable Original Rock");
                    rock.gameObject.SetActive(false);
                }

                converted++;
            }

            td.SetTreeInstances(instances.ToArray(), snapToHeightmap: false);

            if (disableRockBillboards)
            {
                targetTerrain.drawTreesAndFoliage = true;
                targetTerrain.treeBillboardDistance = Mathf.Max(targetTerrain.treeBillboardDistance, targetTerrain.treeDistance);
                targetTerrain.treeMaximumFullLODCount = Mathf.Max(targetTerrain.treeMaximumFullLODCount, instances.Count + 64);
            }

            targetTerrain.Flush();
            EditorUtility.SetDirty(td);
            EditorUtility.SetDirty(targetTerrain);
            EditorSceneManager.MarkSceneDirty(targetTerrain.gameObject.scene);

            SetStatus(
                $"Converted {converted} rock(s) to TreeInstances (registered {addedPrototypes} new TreePrototype(s)).\n" +
                $"Total TreeInstances on '{td.name}': {td.treeInstanceCount}.\n" +
                "Remember to save the scene (Ctrl+S) after validating FPS and collisions!",
                MessageType.Info);
        }

        private void RevertBackup()
        {
            Transform backupRoot = rocksParent != null ? rocksParent.Find(BackupContainerName) : null;
            if (backupRoot == null)
            {
                SetStatus("No backup container found to revert.", MessageType.Warning);
                return;
            }

            TerrainData td = targetTerrain.terrainData;
            Undo.RegisterCompleteObjectUndo(td, "Revert Rock TreeInstances");

            var restoredPrefabs = new HashSet<GameObject>();
            var children = new List<Transform>();
            for (int i = 0; i < backupRoot.childCount; i++)
            {
                children.Add(backupRoot.GetChild(i));
            }

            foreach (Transform rock in children)
            {
                GameObject prefabAsset = PrefabUtility.GetCorrespondingObjectFromSource(rock.gameObject);
                if (prefabAsset != null) restoredPrefabs.Add(prefabAsset);

                Undo.SetTransformParent(rock, rocksParent, "Restore Rock");
                Undo.RecordObject(rock.gameObject, "Re-enable Rock");
                rock.gameObject.SetActive(true);
            }

            Undo.DestroyObjectImmediate(backupRoot.gameObject);

            // Remove TreeInstances belonging to the restored rock prefabs
            var protoIndicesToRemove = new HashSet<int>();
            TreePrototype[] protos = td.treePrototypes;
            for (int i = 0; i < protos.Length; i++)
            {
                if (protos[i].prefab != null && restoredPrefabs.Contains(protos[i].prefab))
                {
                    protoIndicesToRemove.Add(i);
                }
            }

            TreeInstance[] kept = td.treeInstances
                .Where(inst => !protoIndicesToRemove.Contains(inst.prototypeIndex))
                .ToArray();

            td.SetTreeInstances(kept, snapToHeightmap: false);
            targetTerrain.Flush();
            EditorUtility.SetDirty(td);
            EditorSceneManager.MarkSceneDirty(targetTerrain.gameObject.scene);

            SetStatus($"Restored {children.Count} original rock GameObject(s) and cleared their TreeInstances.", MessageType.Info);
        }

        private void SetStatus(string msg, MessageType type)
        {
            _statusMessage = msg;
            _statusType = type;
            Repaint();
        }
    }
}
