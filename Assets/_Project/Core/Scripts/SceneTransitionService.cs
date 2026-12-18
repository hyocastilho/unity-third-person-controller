using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PrototipoMove.Core
{
    /// <summary>
    /// Serviço global enxuto de transição de cenas no _Core (fade-out -> LoadSceneAsync -> fade-in).
    /// Cria o overlay preto leve sob demanda (zero custo na 00_Intro e zero overdraw fora de transição),
    /// unificando travas anti-dupla-transição e eliminando cortes secos entre fases e menus.
    /// </summary>
    [DisallowMultipleComponent]
    public class SceneTransitionService : MonoBehaviour
    {
        [Header("Durações Padrão (segundos)")]
        [SerializeField, Min(0f)] private float defaultFadeOutDuration = 0.35f;
        [SerializeField, Min(0f)] private float defaultFadeInDuration = 0.35f;
        [SerializeField] private Color fadeColor = Color.black;
        [SerializeField] private int overlaySortingOrder = 999;

        private GameStateManager _gameState;
        private Canvas _overlayCanvas;
        private Image _overlayImage;
        private bool _isTransitioning;

        public bool IsTransitioning => _isTransitioning;

        public void Initialize(GameStateManager gameState)
        {
            _gameState = gameState;
        }

        /// <summary>
        /// Inicia transição assíncrona segura para a cena alvo com cortina de fade-out e fade-in.
        /// Retorna false se já houver transição em andamento ou se a cena não estiver nos Build Settings.
        /// </summary>
        public bool TransitionToScene(
            string sceneName,
            float fadeOutDuration = -1f,
            float fadeInDuration = -1f,
            GameState fallbackStateOnError = GameState.MainMenu)
        {
            if (_isTransitioning)
                return false;

            if (string.IsNullOrWhiteSpace(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogWarning($"[SceneTransitionService] Cena '{sceneName}' não encontrada ou desabilitada nos Build Settings.");
                return false;
            }

            float resolvedFadeOut = fadeOutDuration >= 0f ? fadeOutDuration : defaultFadeOutDuration;
            float resolvedFadeIn = fadeInDuration >= 0f ? fadeInDuration : defaultFadeInDuration;

            _isTransitioning = true;
            StartCoroutine(TransitionRoutine(sceneName, resolvedFadeOut, resolvedFadeIn, fallbackStateOnError));
            return true;
        }

        private IEnumerator TransitionRoutine(
            string sceneName,
            float fadeOutDuration,
            float fadeInDuration,
            GameState fallbackStateOnError)
        {
            EnsureOverlay();

            if (_gameState != null)
                _gameState.SetState(GameState.Loading);

            if (_overlayCanvas != null)
                _overlayCanvas.enabled = true;

            yield return FadeRoutine(0f, 1f, fadeOutDuration);

            AsyncOperation loadOp = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            if (loadOp == null)
            {
                Debug.LogError($"[SceneTransitionService] Falha ao iniciar carregamento da cena '{sceneName}'.");
                yield return FadeRoutine(1f, 0f, Mathf.Min(0.2f, fadeInDuration));
                if (_overlayCanvas != null)
                    _overlayCanvas.enabled = false;

                _isTransitioning = false;
                if (_gameState != null)
                    _gameState.SetState(fallbackStateOnError, force: true);
                yield break;
            }

            while (!loadOp.isDone)
                yield return null;

            // Aguarda 1 frame para o SceneContext da nova cena aplicar seu estado inicial antes do fade-in
            yield return null;

            yield return FadeRoutine(1f, 0f, fadeInDuration);

            if (_overlayCanvas != null)
                _overlayCanvas.enabled = false;

            _isTransitioning = false;
        }

        private IEnumerator FadeRoutine(float startAlpha, float endAlpha, float duration)
        {
            SetOverlayAlpha(startAlpha);

            if (duration > 0f)
            {
                float elapsed = 0f;
                while (elapsed < duration)
                {
                    elapsed += Time.unscaledDeltaTime;
                    float t = Mathf.Clamp01(elapsed / duration);
                    SetOverlayAlpha(Mathf.Lerp(startAlpha, endAlpha, t));
                    yield return null;
                }
            }

            SetOverlayAlpha(endAlpha);
        }

        private void EnsureOverlay()
        {
            if (_overlayCanvas != null && _overlayImage != null)
                return;

            var overlayGo = new GameObject("SceneTransitionOverlay");
            overlayGo.layer = 5; // UI
            overlayGo.transform.SetParent(transform, false);

            _overlayCanvas = overlayGo.AddComponent<Canvas>();
            _overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _overlayCanvas.sortingOrder = overlaySortingOrder;
            _overlayCanvas.enabled = false;

            var imgGo = new GameObject("FadeCurtain");
            imgGo.layer = 5;
            imgGo.transform.SetParent(overlayGo.transform, false);

            RectTransform rect = imgGo.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            _overlayImage = imgGo.AddComponent<Image>();
            _overlayImage.color = new Color(fadeColor.r, fadeColor.g, fadeColor.b, 0f);
            _overlayImage.raycastTarget = false;
        }

        private void SetOverlayAlpha(float alpha)
        {
            if (_overlayImage == null)
                return;

            Color c = fadeColor;
            c.a = alpha;
            _overlayImage.color = c;
        }
    }
}
