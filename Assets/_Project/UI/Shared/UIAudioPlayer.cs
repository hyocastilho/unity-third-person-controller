using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.UI
{
    /// <summary>
    /// Reprodutor 2D persistente para SFX de UI no UIRoot (_Core).
    /// Usa PlayOneShot sem alocação de GC, imune a Time.timeScale == 0,
    /// sem cortes secos em trocas de cena e bloqueado contra loops infinitos.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    public class UIAudioPlayer : MonoBehaviour
    {
        private const int SoundCount = 5;

        [SerializeField] private UIAudioConfig config;
        [SerializeField] private AudioSource audioSource;

        private readonly float[] _lastPlayedUnscaledTime = new float[SoundCount];
        private bool _isConfigured;

        private void Awake()
        {
            ResetCooldownTimers();
            EnsureConfigured();
        }

        public void Initialize()
        {
            EnsureConfigured();
        }

        public void Play(UISoundId soundId)
        {
            if (!isActiveAndEnabled || config == null)
                return;

            if (GameCore.Instance != null && GameCore.Instance.IsQuitting)
                return;

            int index = (int)soundId;
            if ((uint)index >= SoundCount)
                return;

            if (!config.TryGetSound(soundId, out AudioClip clip, out float volume, out float cooldown))
                return;

            float now = Time.unscaledTime;
            if (now - _lastPlayedUnscaledTime[index] < cooldown)
                return;

            EnsureConfigured();
            if (audioSource == null || !audioSource.enabled)
                return;

            _lastPlayedUnscaledTime[index] = now;
            audioSource.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        private void ResetCooldownTimers()
        {
            for (int i = 0; i < _lastPlayedUnscaledTime.Length; i++)
            {
                _lastPlayedUnscaledTime[i] = -999f;
            }
        }

        private void EnsureConfigured()
        {
            if (_isConfigured && audioSource != null)
                return;

            if (audioSource == null)
                audioSource = GetComponent<AudioSource>();

            if (audioSource == null)
                return;

            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f;
            audioSource.dopplerLevel = 0f;
            audioSource.pitch = 1f;
            audioSource.volume = 1f;
            audioSource.ignoreListenerPause = true;
            _isConfigured = true;
        }
    }
}
