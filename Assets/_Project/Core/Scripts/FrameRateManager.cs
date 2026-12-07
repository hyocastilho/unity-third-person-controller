using UnityEngine;

namespace PrototipoMove.Core
{
    public class FrameRateManager : MonoBehaviour
    {
        public static FrameRateManager Instance { get; private set; }

        [Header("Configuração de FPS")]
        [SerializeField] private bool useVSync = false;
        [SerializeField] private int targetFPS = 60; // Use -1 para ilimitado

        private void Awake()
        {
            // Padrão Singleton: garante que só exista um _Core vivo no jogo
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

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