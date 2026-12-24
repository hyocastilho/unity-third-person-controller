using System;
using System.Collections.Generic;
using UnityEngine;

namespace PrototipoMove.UI
{
    /// <summary>
    /// Catálogo central de prefabs de UI com metadados de pré-aquecimento (cache/pool) e ordenação.
    /// </summary>
    [CreateAssetMenu(fileName = "UIScreenRegistry", menuName = "PrototipoMove/UI/Screen Registry")]
    public class UIScreenRegistry : ScriptableObject
    {
        [Serializable]
        public struct ScreenEntry
        {
            public UIScreen prefab;
            public bool prewarmOnBoot;
            public bool overrideSortingOrder;
            public int sortingOrder;
        }

        [SerializeField] private List<ScreenEntry> screens = new List<ScreenEntry>();

        public IReadOnlyList<ScreenEntry> Screens => screens;

        public bool TryGetEntry(Type screenType, out ScreenEntry foundEntry)
        {
            if (screenType != null)
            {
                for (int i = 0; i < screens.Count; i++)
                {
                    ScreenEntry entry = screens[i];
                    if (entry.prefab != null && entry.prefab.GetType() == screenType)
                    {
                        foundEntry = entry;
                        return true;
                    }
                }

                for (int i = 0; i < screens.Count; i++)
                {
                    ScreenEntry entry = screens[i];
                    if (entry.prefab != null && screenType.IsAssignableFrom(entry.prefab.GetType()))
                    {
                        foundEntry = entry;
                        return true;
                    }
                }
            }

            foundEntry = default;
            return false;
        }
    }
}
