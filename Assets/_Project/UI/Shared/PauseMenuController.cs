using System;
using System.Collections;
using PrototipoMove.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PrototipoMove.UI
{
    /// <summary>
    /// Controla o menu de pausa global (cacheado no UIRoot), com retorno ao Menu Principal e saída.
    /// </summary>
    public class PauseMenuController : UIScreen
    {
        [Header("Botões do Pause")]
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button optionsButton;
        [SerializeField] private Button mainMenuButton;
        [SerializeField] private Button quitButton;

        [Header("Cena de Destino")]
        [SerializeField] private string mainMenuSceneName = "01_MainMenu";

        [Header("Modal — Voltar ao Menu Principal")]
        [SerializeField] private string mainMenuModalTitle = "VOLTAR AO MENU";
        [SerializeField] private string mainMenuModalMessage = "Deseja retornar ao menu principal? O progresso não salvo será perdido.";
        [SerializeField] private string mainMenuConfirmLabel = "VOLTAR";
        [SerializeField] private string mainMenuCancelLabel = "CANCELAR";

        [Header("Modal — Sair do Jogo")]
        [SerializeField] private string quitModalTitle = "SAIR DO JOGO";
        [SerializeField] private string quitModalMessage = "Deseja realmente encerrar o jogo?";
        [SerializeField] private string quitConfirmLabel = "SAIR";
        [SerializeField] private string quitCancelLabel = "CANCELAR";

        private bool _isTransitioning;

        private void OnEnable()
        {
            if (resumeButton != null) resumeButton.onClick.AddListener(HandleResumeClicked);
            if (optionsButton != null) optionsButton.onClick.AddListener(HandleOptionsClicked);
            if (mainMenuButton != null) mainMenuButton.onClick.AddListener(HandleMainMenuClicked);
            if (quitButton != null) quitButton.onClick.AddListener(HandleQuitClicked);
        }

        private void OnDisable()
        {
            if (resumeButton != null) resumeButton.onClick.RemoveListener(HandleResumeClicked);
            if (optionsButton != null) optionsButton.onClick.RemoveListener(HandleOptionsClicked);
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
            UIManager.TryPlaySound(UISoundId.PauseOpen);
        }

        public override void OnPop(Action onHidden = null)
        {
            if (!_isTransitioning)
                UIManager.TryPlaySound(UISoundId.PauseClose);

            base.OnPop(onHidden);
        }

        public override void OnResume(GameObject restoreFocusTarget)
        {
            _isTransitioning = false;
            base.OnResume(restoreFocusTarget);
        }

        private void HandleResumeClicked()
        {
            if (_isTransitioning)
                return;

            OwnerManager?.Pop();
        }

        private void HandleOptionsClicked()
        {
            if (_isTransitioning)
                return;

            UIManager.TryPlaySound(UISoundId.Confirm);
            Debug.Log("[PauseMenuController] Botão 'OPÇÕES' clicado (painel reservado para a v5).");
        }

        private void HandleMainMenuClicked()
        {
            if (_isTransitioning || OwnerManager == null)
                return;

            UIManager.TryPlaySound(UISoundId.Confirm);
            OwnerManager.ShowConfirmation(
                mainMenuModalTitle,
                mainMenuModalMessage,
                mainMenuConfirmLabel,
                mainMenuCancelLabel,
                onConfirm: ConfirmReturnToMainMenu,
                focusCancelByDefault: true,
                closeOnConfirm: true);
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

        private void ConfirmReturnToMainMenu()
        {
            if (_isTransitioning)
                return;

            if (string.IsNullOrWhiteSpace(mainMenuSceneName) || !Application.CanStreamedLevelBeLoaded(mainMenuSceneName))
            {
                Debug.LogWarning($"[PauseMenuController] Cena '{mainMenuSceneName}' não encontrada ou desabilitada nos Build Settings.");
                return;
            }

            _isTransitioning = true;
            EnsurePanel();
            Panel.SetInteractable(false);

            if (GameCore.Instance != null && GameCore.Instance.GameState != null)
                GameCore.Instance.GameState.SetState(GameState.Loading);

            StartCoroutine(LoadMainMenuRoutine());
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

        private IEnumerator LoadMainMenuRoutine()
        {
            AsyncOperation loadOperation = SceneManager.LoadSceneAsync(mainMenuSceneName, LoadSceneMode.Single);
            if (loadOperation == null)
            {
                Debug.LogError($"[PauseMenuController] Falha ao iniciar carregamento da cena '{mainMenuSceneName}'.");
                _isTransitioning = false;
                if (GameCore.Instance != null && GameCore.Instance.GameState != null)
                    GameCore.Instance.GameState.SetState(GameState.Gameplay, force: true);
                yield break;
            }

            while (!loadOperation.isDone)
                yield return null;
        }

        private void ConfigureMainMenuNavigationWithoutQuit()
        {
            if (mainMenuButton == null)
                return;

            Navigation nav = mainMenuButton.navigation;
            if (nav.mode == Navigation.Mode.Explicit)
            {
                nav.selectOnDown = resumeButton;
                mainMenuButton.navigation = nav;
            }

            if (resumeButton != null)
            {
                Navigation resumeNav = resumeButton.navigation;
                if (resumeNav.mode == Navigation.Mode.Explicit)
                {
                    resumeNav.selectOnUp = mainMenuButton;
                    resumeButton.navigation = resumeNav;
                }
            }
        }
    }
}
