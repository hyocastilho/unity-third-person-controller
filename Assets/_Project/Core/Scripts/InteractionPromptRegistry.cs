using System;

namespace PrototipoMove.Core
{
    /// <summary>
    /// Canal estático leve entre o sensor/estado de interação do Player e o HUD de prompt ([E] Abrir / Levantar),
    /// evitando acoplamento direto entre PrototipoMove.Player e PrototipoMove.UI.
    /// </summary>
    public static class InteractionPromptRegistry
    {
        public static bool IsVisible { get; private set; }
        public static string KeyLabel { get; private set; } = string.Empty;
        public static string ActionText { get; private set; } = string.Empty;

        public static event Action<bool, string, string> OnPromptChanged;

        public static void Show(string keyLabel, string actionText)
        {
            string safeKey = string.IsNullOrEmpty(keyLabel) ? "E" : keyLabel;
            string safeText = actionText ?? string.Empty;

            if (IsVisible && KeyLabel == safeKey && ActionText == safeText)
                return;

            IsVisible = true;
            KeyLabel = safeKey;
            ActionText = safeText;
            OnPromptChanged?.Invoke(true, KeyLabel, ActionText);
        }

        public static void Clear()
        {
            if (!IsVisible)
                return;

            IsVisible = false;
            KeyLabel = string.Empty;
            ActionText = string.Empty;
            OnPromptChanged?.Invoke(false, string.Empty, string.Empty);
        }
    }
}
