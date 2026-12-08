using UnityEngine;

namespace PrototipoMove.Core
{
    public static class CoreBootstrapper
    {
        private const string CorePrefabResourcePath = "_Core";

        // Garante que o _Core exista antes do Awake() de qualquer cena (tanto na Build quanto no Editor)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void EnsureCoreExists()
        {
            if (GameCore.Instance != null)
                return;

            GameObject corePrefab = Resources.Load<GameObject>(CorePrefabResourcePath);
            if (corePrefab == null)
            {
                Debug.LogError($"[CoreBootstrapper] Prefab '{CorePrefabResourcePath}' não encontrado em nenhuma pasta Resources.");
                return;
            }

            GameObject coreInstance = Object.Instantiate(corePrefab);
            coreInstance.name = "_Core";
        }
    }
}