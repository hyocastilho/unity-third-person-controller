using UnityEngine;

namespace PrototipoMove.Core
{
    /// <summary>
    /// Contrato genérico e desacoplado para objetos interativos do mundo (baús, alavancas, NPCs, montarias).
    /// </summary>
    public interface IInteractable
    {
        string InteractionKeyLabel { get; }
        string PromptText { get; }
        Transform InteractionTransform { get; }
        bool CanInteract { get; }

        Vector3 GetInteractionStandPosition();
        void BeginInteraction(Transform interactor);
        void EndInteraction(Transform interactor);
    }
}
