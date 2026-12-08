using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PrototipoMove.UI.MainMenu
{
    public class MainMenuController : MonoBehaviour
    {
        [Header("Referências de UI")]
        [SerializeField] private Image fadeOverlay;
        [SerializeField] private CanvasGroup menuCanvasGroup;

        [Header("Botões Principais")]
        [SerializeField] private Button playButton;
        [SerializeField] private Button optionsButton;
        [SerializeField] private Button creditsButton;
        [SerializeField] private Button quitButton;

        [Header("Navegação Inicial")]
        [SerializeField] private GameObject firstSelectedButton;

        [Header("Transição de Entrada (segundos)")]
        [SerializeField, Min(0f)] private float fadeInDuration = 0.7f;

        private void Awake()
        {
            // Garante cursor visível e destravado ao entrar no menu (padrão para jogos 3D)
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (menuCanvasGroup != null)
            {
                menuCanvasGroup.interactable = false;
                menuCanvasGroup.blocksRaycasts = false;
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

            if (menuCanvasGroup != null)
            {
                menuCanvasGroup.interactable = true;
                menuCanvasGroup.blocksRaycasts = true;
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
            Debug.Log("[MainMenuController] Botão 'SAIR' clicado (encerramento reservado para a v5).");
        }

        private void SetFadeAlpha(float alpha)
        {
            Color color = fadeOverlay.color;
            color.a = alpha;
            fadeOverlay.color = color;
        }
    }
}