using UnityEngine;

namespace PrototipoMove.UI
{
    public enum UISoundId
    {
        Hover = 0,
        Confirm = 1,
        Cancel = 2,
        PauseOpen = 3,
        PauseClose = 4
    }

    /// <summary>
    /// Configuração desacoplada (ScriptableObject) dos efeitos sonoros compartilhados de UI
    /// (Main Menu, Pause Menu, ConfirmationModal e GameOverScreen).
    /// </summary>
    [CreateAssetMenu(fileName = "UIAudioConfig", menuName = "PrototipoMove/UI/UI Audio Config")]
    public class UIAudioConfig : ScriptableObject
    {
        [Header("Volume Global de UI")]
        [SerializeField, Range(0f, 1f)] private float masterVolume = 1f;

        [Header("Navegação (Hover / Seleção)")]
        [SerializeField] private AudioClip hoverClip;
        [SerializeField, Range(0f, 1f)] private float hoverVolume = 0.65f;
        [SerializeField, Min(0f)] private float hoverCooldown = 0.045f;

        [Header("Ações de Botão e Modal")]
        [SerializeField] private AudioClip confirmClip;
        [SerializeField, Range(0f, 1f)] private float confirmVolume = 0.90f;

        [SerializeField] private AudioClip cancelClip;
        [SerializeField, Range(0f, 1f)] private float cancelVolume = 0.85f;

        [Header("Menu de Pausa")]
        [SerializeField] private AudioClip pauseOpenClip;
        [SerializeField, Range(0f, 1f)] private float pauseOpenVolume = 0.90f;

        [SerializeField] private AudioClip pauseCloseClip;
        [SerializeField, Range(0f, 1f)] private float pauseCloseVolume = 0.85f;

        [Header("Anti-Duplicação (Tempo Real / Unscaled)")]
        [SerializeField, Min(0f)] private float actionCooldown = 0.03f;

        public bool TryGetSound(UISoundId soundId, out AudioClip clip, out float volume, out float cooldown)
        {
            switch (soundId)
            {
                case UISoundId.Hover:
                    clip = hoverClip;
                    volume = hoverVolume * masterVolume;
                    cooldown = hoverCooldown;
                    return clip != null && volume > 0.0001f;

                case UISoundId.Confirm:
                    clip = confirmClip;
                    volume = confirmVolume * masterVolume;
                    cooldown = actionCooldown;
                    return clip != null && volume > 0.0001f;

                case UISoundId.Cancel:
                    clip = cancelClip;
                    volume = cancelVolume * masterVolume;
                    cooldown = actionCooldown;
                    return clip != null && volume > 0.0001f;

                case UISoundId.PauseOpen:
                    clip = pauseOpenClip;
                    volume = pauseOpenVolume * masterVolume;
                    cooldown = actionCooldown;
                    return clip != null && volume > 0.0001f;

                case UISoundId.PauseClose:
                    clip = pauseCloseClip;
                    volume = pauseCloseVolume * masterVolume;
                    cooldown = actionCooldown;
                    return clip != null && volume > 0.0001f;

                default:
                    clip = null;
                    volume = 0f;
                    cooldown = 0f;
                    return false;
            }
        }
    }
}
