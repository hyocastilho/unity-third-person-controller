using UnityEngine;

namespace PrototipoMove.Core
{
    public class FrameRateManager : MonoBehaviour
    {
        public static FrameRateManager Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        [Header("Configuração de FPS")]
        [SerializeField] private bool useVSync = false;
        [SerializeField] private int targetFPS = 60; // Valores padrão controlados pelo GameSettingsConfig (30 ou 60)

        public void Initialize()
        {
            Instance = this;
            ApplyFrameRateSettings();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void SetFrameRateSettings(bool enableVSync, int fps)
        {
            useVSync = enableVSync;
            targetFPS = fps;
            ApplyFrameRateSettings();
        }

        public void ApplyFrameRateSettings()
        {
            if (useVSync)
            {
                QualitySettings.vSyncCount = 1;
            }
            else
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = targetFPS;
            }
        }
    }
}