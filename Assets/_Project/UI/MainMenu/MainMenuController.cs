using System.Collections;
using PrototipoMove.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PrototipoMove.UI.MainMenu
{
    public class MainMenuController : MonoBehaviour
    {
        [Header("Referências de UI")]
        [SerializeField] private Image fadeOverlay;
        [SerializeField] private UIPanel mainMenuPanel;

        [Header("Botões Principais")]
        [SerializeField] private Button playButton;
        [SerializeField] private Button optionsButton;
        [SerializeField] private Button creditsButton;
        [SerializeField] private Button quitButton;

        [Header("Navegação Inicial")]
        [SerializeField] private GameObject firstSelectedButton;

        [Header("Cena de Destino")]
        [SerializeField] private string playSceneName = "PrototipoMove";

        [Header("Transições (segundos)")]
        [SerializeField, Min(0f)] private float fadeInDuration = 0.7f;
        [SerializeField, Min(0f)] private float playFadeOutDuration = 0.45f;
        [SerializeField, Min(0f)] private float quitFadeOutDuration = 0.35f;

        [Header("Textos do Modal de Saída")]
        [SerializeField] private string quitModalTitle = "SAIR DO JOGO";
        [SerializeField] private string quitModalMessage = "Deseja realmente encerrar o jogo?";
        [SerializeField] private string quitConfirmLabel = "SAIR";
        [SerializeField] private string quitCancelLabel = "CANCELAR";

        private bool _isTransitioning;

        private void Awake()
        {
            // Garante cursor visível e destravado ao entrar no menu (padrão para jogos 3D)
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (quitButton != null && !GameCore.CanQuitApplication)
            {
                quitButton.gameObject.SetActive(false);
            }

            if (mainMenuPanel != null)
            {
                mainMenuPanel.SetInteractable(false);
            }

            if (fadeOverlay != null)
            {
                fadeOverlay.gameObject.SetActive(true);
                SetFadeAlpha(1f);
            }
        }

        private void OnEnable()
        {
            if (playButton != null) playButton.onClick.AddListener(OnPlayClicked);
            if (optionsButton != null) optionsButton.onClick.AddListener(OnOptionsClicked);
            if (creditsButton != null) creditsButton.onClick.AddListener(OnCreditsClicked);
            if (quitButton != null) quitButton.onClick.AddListener(OnQuitClicked);
        }

        private void OnDisable()
        {
            if (playButton != null) playButton.onClick.RemoveListener(OnPlayClicked);
            if (optionsButton != null) optionsButton.onClick.RemoveListener(OnOptionsClicked);
            if (creditsButton != null) creditsButton.onClick.RemoveListener(OnCreditsClicked);
            if (quitButton != null) quitButton.onClick.RemoveListener(OnQuitClicked);
        }

        private void Start()
        {
            StartCoroutine(InitializeMenuRoutine());
        }

        private IEnumerator InitializeMenuRoutine()
        {
            yield return FadeOverlayRoutine(1f, 0f, fadeInDuration);

            if (fadeOverlay != null)
            {
                // Desativa o objeto após zerar o alpha para eliminar overdraw transparente na GPU
                fadeOverlay.gameObject.SetActive(false);
            }

            if (mainMenuPanel != null)
            {
                mainMenuPanel.SetInteractable(true);
            }

            if (firstSelectedButton != null && EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(firstSelectedButton);
            }
        }

        private void OnPlayClicked()
        {
            if (_isTransitioning)
                return;

            if (string.IsNullOrWhiteSpace(playSceneName) || !Application.CanStreamedLevelBeLoaded(playSceneName))
            {
                Debug.LogWarning($"[MainMenuController] Cena '{playSceneName}' não encontrada ou desabilitada nos Build Settings.");
                return;
            }

            _isTransitioning = true;
            UIManager.TryPlaySound(UISoundId.Confirm);
            StartCoroutine(LoadPlaySceneRoutine());
        }

        private IEnumerator LoadPlaySceneRoutine()
        {
            if (GameCore.Instance != null && GameCore.Instance.GameState != null)
                GameCore.Instance.GameState.SetState(GameState.Loading);

            if (mainMenuPanel != null)
                mainMenuPanel.SetInteractable(false);

            if (fadeOverlay != null)
            {
                fadeOverlay.gameObject.SetActive(true);
                yield return FadeOverlayRoutine(0f, 1f, playFadeOutDuration);
            }

            AsyncOperation loadOperation = SceneManager.LoadSceneAsync(playSceneName, LoadSceneMode.Single);
            if (loadOperation == null)
            {
                Debug.LogError($"[MainMenuController] Falha ao iniciar carregamento da cena '{playSceneName}'.");
                _isTransitioning = false;

                if (GameCore.Instance != null && GameCore.Instance.GameState != null)
                    GameCore.Instance.GameState.SetState(GameState.MainMenu, force: true);

                if (fadeOverlay != null)
                {
                    SetFadeAlpha(0f);
                    fadeOverlay.gameObject.SetActive(false);
                }

                if (mainMenuPanel != null)
                    mainMenuPanel.SetInteractable(true);

                if (playButton != null && EventSystem.current != null)
                {
                    EventSystem.current.SetSelectedGameObject(null);
                    EventSystem.current.SetSelectedGameObject(playButton.gameObject);
                }

                yield break;
            }

            while (!loadOperation.isDone)
                yield return null;
        }

        private void OnOptionsClicked()
        {
            if (_isTransitioning)
                return;

            UIManager.TryPlaySound(UISoundId.Confirm);
            Debug.Log("[MainMenuController] Botão 'OPÇÕES' clicado (painel reservado para a v5).");
        }

        private void OnCreditsClicked()
        {
            if (_isTransitioning)
                return;

            UIManager.TryPlaySound(UISoundId.Confirm);
            Debug.Log("[MainMenuController] Botão 'CRÉDITOS' clicado (painel reservado para a v5).");
        }

        private void OnQuitClicked()
        {
            if (_isTransitioning)
                return;

            UIManager.TryPlaySound(UISoundId.Confirm);

            UIManager ui = GameCore.Instance != null ? GameCore.Instance.UI : null;
            if (ui == null)
            {
                Debug.LogWarning("[MainMenuController] UIManager global indisponível. Encerrando diretamente.");
                _isTransitioning = true;
                StartCoroutine(QuitApplicationRoutine());
                return;
            }

            if (mainMenuPanel != null)
                mainMenuPanel.SetInteractable(false);

            ConfirmationModal modal = ui.ShowConfirmation(
                quitModalTitle,
                quitModalMessage,
                quitConfirmLabel,
                quitCancelLabel,
                HandleQuitConfirmed,
                HandleQuitCancelled,
                focusCancelByDefault: true,
                closeOnConfirm: false);

            if (modal == null)
            {
                if (mainMenuPanel != null)
                    mainMenuPanel.SetInteractable(true);
            }
        }

        private void HandleQuitCancelled()
        {
            if (mainMenuPanel != null)
                mainMenuPanel.SetInteractable(true);

            if (quitButton != null && EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
                EventSystem.current.SetSelectedGameObject(quitButton.gameObject);
            }
        }

        private void HandleQuitConfirmed()
        {
            if (_isTransitioning)
                return;

            _isTransitioning = true;
            StartCoroutine(QuitApplicationRoutine());
        }

        private IEnumerator QuitApplicationRoutine()
        {
            if (mainMenuPanel != null)
                mainMenuPanel.SetInteractable(false);

            if (fadeOverlay != null)
            {
                fadeOverlay.gameObject.SetActive(true);
                yield return FadeOverlayRoutine(0f, 1f, quitFadeOutDuration);
            }

            GameCore.RequestQuit();
        }

        private IEnumerator FadeOverlayRoutine(float startAlpha, float endAlpha, float duration)
        {
            if (fadeOverlay == null)
                yield break;

            SetFadeAlpha(startAlpha);

            if (duration > 0f)
            {
                float elapsed = 0f;
                while (elapsed < duration)
                {
                    elapsed += Time.unscaledDeltaTime;
                    float t = Mathf.Clamp01(elapsed / duration);
                    SetFadeAlpha(Mathf.Lerp(startAlpha, endAlpha, t));
                    yield return null;
                }
            }

            SetFadeAlpha(endAlpha);
        }

        private void SetFadeAlpha(float alpha)
        {
            Color color = fadeOverlay.color;
            color.a = alpha;
            fadeOverlay.color = color;
        }
    }
}