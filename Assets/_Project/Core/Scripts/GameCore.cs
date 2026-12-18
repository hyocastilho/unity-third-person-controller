using System;
using UnityEngine;

namespace PrototipoMove.Core
{
    [RequireComponent(typeof(FrameRateManager))]
    [RequireComponent(typeof(SettingsManager))]
    [RequireComponent(typeof(InputManager))]
    [RequireComponent(typeof(GameStateManager))]
    public class GameCore : MonoBehaviour
    {
        public static GameCore Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        public FrameRateManager FrameRate { get; private set; }
        public SettingsManager Settings { get; private set; }
        public InputManager Input { get; private set; }
        public GameStateManager GameState { get; private set; }
        public IUIService UI { get; private set; }
        public SceneTransitionService SceneTransition { get; private set; }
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

            Time.timeScale = 1f;
            AudioListener.pause = false;

            InitializeSubsystems();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void InitializeSubsystems()
        {
            // Ordem determinística: FPS, configurações, Input, GameState, Transição Global e UI persistente
            FrameRate = GetComponent<FrameRateManager>();
            Settings = GetComponent<SettingsManager>();
            Input = GetComponent<InputManager>();
            GameState = GetComponent<GameStateManager>();
            SceneTransition = GetComponent<SceneTransitionService>();
            if (SceneTransition == null)
                SceneTransition = gameObject.AddComponent<SceneTransitionService>();
            UI = GetComponentInChildren<IUIService>(true);

            FrameRate.Initialize();
            Settings.Initialize(FrameRate);
            Input.Initialize();
            GameState.Initialize(Input);
            SceneTransition.Initialize(GameState);

            if (UI != null)
                UI.Initialize(GameState, Input);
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