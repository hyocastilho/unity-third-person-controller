using System;

namespace PrototipoMove.Core
{
    /// <summary>
    /// Contrato mínimo de serviços de UI exposto ao Core e módulos de gameplay (Interactables, etc.),
    /// eliminando dependência direta de PrototipoMove.Core para PrototipoMove.UI.
    /// </summary>
    public interface IUIService
    {
        void Initialize(GameStateManager gameState, InputManager input);

        bool ShowConfirmationDialog(
            string title,
            string message,
            string confirmLabel,
            string cancelLabel,
            Action onConfirm,
            Action onCancel = null,
            bool focusCancelByDefault = true,
            bool closeOnConfirm = true,
            bool closeOnCancel = true);
    }
}
