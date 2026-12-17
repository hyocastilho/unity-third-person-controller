using System.Collections;
using PrototipoMove.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PrototipoMove.UI
{
    /// <summary>
    /// Tela de Game Over gerenciada pela UIStack, exibida após a animação de morte do Player.
    /// </summary>
    public class GameOverScreenController : UIScreen
    {
        [Header("Botões da Tela de Morte")]
        [SerializeField] private Button retryButton;
        [SerializeField] private Button mainMenuButton;
        [SerializeField] private Button quitButton;

        [Header("Cena de Menu Principal")]
        [SerializeField] private string mainMenuSceneName = "01_MainMenu";

        [Header("Modal — Sair do Jogo")]
        [SerializeField] private string quitModalTitle = "SAIR DO JOGO";
        [SerializeField] private string quitModalMessage = "Deseja realmente encerrar o jogo?";
        [SerializeField] private string quitConfirmLabel = "SAIR";
        [SerializeField] private string quitCancelLabel = "CANCELAR";

        private bool _isTransitioning;

        public override bool CanCloseOnCancel => false;

        private void OnEnable()
        {
            if (retryButton != null) retryButton.onClick.AddListener(HandleRetryClicked);
            if (mainMenuButton != null) mainMenuButton.onClick.AddListener(HandleMainMenuClicked);
            if (quitButton != null) quitButton.onClick.AddListener(HandleQuitClicked);
        }

        private void OnDisable()
        {
            if (retryButton != null) retryButton.onClick.RemoveListener(HandleRetryClicked);
            if (mainMenuButton != null) mainMenuButton.onClick.RemoveListener(HandleMainMenuClicked);
            if (quitButton != null) quitButton.onClick.RemoveListener(HandleQuitClicked);
        }

        public override void OnScreenInitialized(UIManager manager)
        {
            base.OnScreenInitialized(manager);

            if (quitButton != null && !GameCore.CanQuitApplication)
            {
                quitButton.gameObject.SetActive(false);
                ConfigureMainMenuNavigationWithoutQuit();
            }
        }

        public override void OnPush()
        {
            _isTransitioning = false;
            base.OnPush();
        }

        public override void OnResume(GameObject restoreFocusTarget)
        {
            _isTransitioning = false;
            base.OnResume(restoreFocusTarget);
        }

        private void HandleRetryClicked()
        {
            if (_isTransitioning)
                return;

            string activeSceneName = SceneManager.GetActiveScene().name;
            LoadTargetScene(activeSceneName);
        }

        private void HandleMainMenuClicked()
        {
            if (_isTransitioning)
                return;

            LoadTargetScene(mainMenuSceneName);
        }

        private void HandleQuitClicked()
        {
            if (_isTransitioning || OwnerManager == null)
                return;

            UIManager.TryPlaySound(UISoundId.Confirm);
            OwnerManager.ShowConfirmation(
                quitModalTitle,
                quitModalMessage,
                quitConfirmLabel,
                quitCancelLabel,
                onConfirm: ConfirmQuitApplication,
                focusCancelByDefault: true,
                closeOnConfirm: false);
        }

        private void ConfirmQuitApplication()
        {
            if (_isTransitioning)
                return;

            _isTransitioning = true;
            EnsurePanel();
            Panel.SetInteractable(false);
            GameCore.RequestQuit();
        }

        private void LoadTargetScene(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogWarning($"[GameOverScreenController] Cena '{sceneName}' não encontrada ou desabilitada nos Build Settings.");
                return;
            }

            _isTransitioning = true;
            UIManager.TryPlaySound(UISoundId.Confirm);
            EnsurePanel();
            Panel.SetInteractable(false);

            if (GameCore.Instance != null && GameCore.Instance.GameState != null)
            {
                GameCore.Instance.GameState.SetState(GameState.Loading);
            }

            StartCoroutine(LoadSceneRoutine(sceneName));
        }

        private IEnumerator LoadSceneRoutine(string sceneName)
        {
            AsyncOperation loadOperation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            if (loadOperation == null)
            {
                Debug.LogError($"[GameOverScreenController] Falha ao iniciar carregamento da cena '{sceneName}'.");
                _isTransitioning = false;
                if (GameCore.Instance != null && GameCore.Instance.GameState != null)
                    GameCore.Instance.GameState.SetState(GameState.GameOver, force: true);
                yield break;
            }

            while (!loadOperation.isDone)
                yield return null;
        }

        private void ConfigureMainMenuNavigationWithoutQuit()
        {
            if (mainMenuButton == null)
                return;

            Navigation menuNav = mainMenuButton.navigation;
            if (menuNav.mode == Navigation.Mode.Explicit)
            {
                menuNav.selectOnDown = retryButton;
                mainMenuButton.navigation = menuNav;
            }

            if (retryButton != null)
            {
                Navigation retryNav = retryButton.navigation;
                if (retryNav.mode == Navigation.Mode.Explicit)
                {
                    retryNav.selectOnUp = mainMenuButton;
                    retryButton.navigation = retryNav;
                }
            }
        }
    }
}
