using System.Collections;
using PrototipoMove.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PrototipoMove.UI.MainMenu
{
    public class MainMenuController : MonoBehaviour
    {
        [Header("Referências de UI")]
        [SerializeField] private Image fadeOverlay;
        [SerializeField] private UIPanel mainMenuPanel;

        [Header("Modais")]
        [SerializeField] private ConfirmationModal confirmationModal;

        [Header("Botões Principais")]
        [SerializeField] private Button playButton;
        [SerializeField] private Button optionsButton;
        [SerializeField] private Button creditsButton;
        [SerializeField] private Button quitButton;

        [Header("Navegação Inicial")]
        [SerializeField] private GameObject firstSelectedButton;

        [Header("Transições (segundos)")]
        [SerializeField, Min(0f)] private float fadeInDuration = 0.7f;
        [SerializeField, Min(0f)] private float quitFadeOutDuration = 0.35f;

        [Header("Textos do Modal de Saída")]
        [SerializeField] private string quitModalTitle = "SAIR DO JOGO";
        [SerializeField] private string quitModalMessage = "Deseja realmente encerrar o jogo?";
        [SerializeField] private string quitConfirmLabel = "SAIR";
        [SerializeField] private string quitCancelLabel = "CANCELAR";

        private bool _isQuitting;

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
            if (fadeOverlay != null && fadeInDuration > 0f)
            {
                float elapsed = 0f;
                while (elapsed < fadeInDuration)
                {
                    elapsed += Time.unscaledDeltaTime;
                    float t = Mathf.Clamp01(elapsed / fadeInDuration);
                    SetFadeAlpha(Mathf.Lerp(1f, 0f, t));
                    yield return null;
                }
            }

            if (fadeOverlay != null)
            {
                SetFadeAlpha(0f);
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
            Debug.Log("[MainMenuController] Botão 'JOGAR' clicado (conexão de cena reservada para a v6).");
        }

        private void OnOptionsClicked()
        {
            Debug.Log("[MainMenuController] Botão 'OPÇÕES' clicado (painel reservado para a v5).");
        }

        private void OnCreditsClicked()
        {
            Debug.Log("[MainMenuController] Botão 'CRÉDITOS' clicado (painel reservado para a v5).");
        }

        private void OnQuitClicked()
        {
            if (_isQuitting)
                return;

            if (confirmationModal == null)
            {
                Debug.LogWarning("[MainMenuController] ConfirmationModal não atribuído no Inspector. Encerrando diretamente.");
                _isQuitting = true;
                StartCoroutine(QuitApplicationRoutine());
                return;
            }

            if (mainMenuPanel != null)
                mainMenuPanel.SetInteractable(false);

            confirmationModal.Show(
                quitModalTitle,
                quitModalMessage,
                quitConfirmLabel,
                quitCancelLabel,
                HandleQuitConfirmed,
                HandleQuitCancelled,
                focusCancelByDefault: true,
                closeOnConfirm: false);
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
            if (_isQuitting)
                return;

            _isQuitting = true;
            StartCoroutine(QuitApplicationRoutine());
        }

        private IEnumerator QuitApplicationRoutine()
        {
            if (mainMenuPanel != null)
                mainMenuPanel.SetInteractable(false);

            if (fadeOverlay != null)
            {
                fadeOverlay.gameObject.SetActive(true);
                SetFadeAlpha(0f);

                if (quitFadeOutDuration > 0f)
                {
                    float elapsed = 0f;
                    while (elapsed < quitFadeOutDuration)
                    {
                        elapsed += Time.unscaledDeltaTime;
                        float t = Mathf.Clamp01(elapsed / quitFadeOutDuration);
                        SetFadeAlpha(Mathf.Lerp(0f, 1f, t));
                        yield return null;
                    }
                }

                SetFadeAlpha(1f);
            }

            GameCore.RequestQuit();
        }

        private void SetFadeAlpha(float alpha)
        {
            Color color = fadeOverlay.color;
            color.a = alpha;
            fadeOverlay.color = color;
        }
    }
}