using UnityEngine;

namespace PrototipoMove.Core
{
    [RequireComponent(typeof(FrameRateManager))]
    [RequireComponent(typeof(SettingsManager))]
    public class GameCore : MonoBehaviour
    {
        public static GameCore Instance { get; private set; }

        public FrameRateManager FrameRate { get; private set; }
        public SettingsManager Settings { get; private set; }

        private void Awake()
        {
            // Barreira única contra duplicatas caso alguém instancie _Core manualmente
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            InitializeSubsystems();
        }

        private void InitializeSubsystems()
        {
            // Ordem determinística: primeiro o controle de FPS, depois as configurações que o utilizam
            FrameRate = GetComponent<FrameRateManager>();
            Settings = GetComponent<SettingsManager>();

            FrameRate.Initialize();
            Settings.Initialize(FrameRate);
        }
    }
}