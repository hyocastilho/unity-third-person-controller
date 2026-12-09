using System;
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
        public bool IsQuitting { get; private set; }

        /// <summary>
        /// Indica se a plataforma atual permite encerrar a aplicação via interface (PC/Editor).
        /// Consoles e WebGL seguem regras de certificação que proíbem botão de saída interno.
        /// </summary>
        public static bool CanQuitApplication
        {
            get
            {
#if UNITY_STANDALONE || UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        public event Action OnBeforeApplicationQuit;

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

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void InitializeSubsystems()
        {
            // Ordem determinística: primeiro o controle de FPS, depois as configurações que o utilizam
            FrameRate = GetComponent<FrameRateManager>();
            Settings = GetComponent<SettingsManager>();

            FrameRate.Initialize();
            Settings.Initialize(FrameRate);
        }

        /// <summary>
        /// Executa o encerramento limpo da aplicação, notificando subsistemas antes de fechar.
        /// </summary>
        public void QuitApplication()
        {
            if (IsQuitting)
                return;

            IsQuitting = true;

            try
            {
                OnBeforeApplicationQuit?.Invoke();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[GameCore] Erro durante OnBeforeApplicationQuit: {ex}");
            }

            ExecutePlatformQuit();
        }

        /// <summary>
        /// Ponto de entrada estático seguro para encerramento, mesmo se GameCore ainda não existir.
        /// </summary>
        public static void RequestQuit()
        {
            if (Instance != null)
            {
                Instance.QuitApplication();
                return;
            }

            ExecutePlatformQuit();
        }

        private static void ExecutePlatformQuit()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            AudioListener.pause = true;

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#elif UNITY_STANDALONE
            Application.Quit(0);
#endif
        }
    }
}