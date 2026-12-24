using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PrototipoMove.UI
{
    [RequireComponent(typeof(Canvas))]
    [RequireComponent(typeof(GraphicRaycaster))]
    [RequireComponent(typeof(CanvasGroup))]
    public class UIPanel : MonoBehaviour
    {
        [Header("Transição")]
        [SerializeField, Min(0f)] private float fadeDuration = 0.25f;

        [Header("Navegação (Teclado / Controle)")]
        [SerializeField] private GameObject defaultSelectedObject;

        public bool IsVisible { get; private set; }

        private Canvas _canvas;
        private GraphicRaycaster _raycaster;
        private CanvasGroup _canvasGroup;
        private Coroutine _fadeCoroutine;
        private bool _isCached;

        private void Awake()
        {
            EnsureComponentsCached();
            IsVisible = _canvas.enabled && _canvasGroup.alpha > 0.01f;
        }

        public void Show(GameObject overrideSelected = null, Action onComplete = null)
        {
            EnsureComponentsCached();
            StopActiveFade();

            IsVisible = true;
            _canvas.enabled = true;
            // Bloqueia cliques enquanto o painel ainda está surgindo
            SetInteractable(false);

            GameObject focusTarget = overrideSelected != null ? overrideSelected : defaultSelectedObject;

            if (!gameObject.activeInHierarchy || fadeDuration <= 0f)
            {
                _canvasGroup.alpha = 1f;
                SetInteractable(true);
                FocusObject(focusTarget);
                onComplete?.Invoke();
                return;
            }

            _fadeCoroutine = StartCoroutine(FadeRoutine(1f, () =>
            {
                SetInteractable(true);
                FocusObject(focusTarget);
                onComplete?.Invoke();
            }));
        }

        public void Hide(Action onComplete = null)
        {
            EnsureComponentsCached();
            StopActiveFade();

            IsVisible = false;
            // Trava cliques e raycasts imediatamente antes de começar o fade-out
            SetInteractable(false);

            if (!gameObject.activeInHierarchy || fadeDuration <= 0f)
            {
                _canvasGroup.alpha = 0f;
                _canvas.enabled = false;
                onComplete?.Invoke();
                return;
            }

            _fadeCoroutine = StartCoroutine(FadeRoutine(0f, () =>
            {
                _canvas.enabled = false;
                onComplete?.Invoke();
            }));
        }

        public void SetVisibleImmediate(bool visible, bool allowInteraction = true)
        {
            EnsureComponentsCached();
            StopActiveFade();

            IsVisible = visible;
            _canvas.enabled = visible;
            _canvasGroup.alpha = visible ? 1f : 0f;
            SetInteractable(visible && allowInteraction);
        }

        public void SetInteractable(bool interactable)
        {
            EnsureComponentsCached();
            _canvasGroup.interactable = interactable;
            _canvasGroup.blocksRaycasts = interactable;
            _raycaster.enabled = interactable;
        }

        public void FocusDefault()
        {
            FocusObject(defaultSelectedObject);
        }

        private IEnumerator FadeRoutine(float targetAlpha, Action onComplete)
        {
            float startAlpha = _canvasGroup.alpha;
            float distance = Mathf.Abs(targetAlpha - startAlpha);
            float duration = fadeDuration * distance;

            if (duration > 0.001f)
            {
                float elapsed = 0f;
                while (elapsed < duration)
                {
                    elapsed += Time.unscaledDeltaTime;
                    float t = Mathf.Clamp01(elapsed / duration);
                    _canvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, t);
                    yield return null;
                }
            }

            _canvasGroup.alpha = targetAlpha;
            _fadeCoroutine = null;
            onComplete?.Invoke();
        }

        private void FocusObject(GameObject target)
        {
            if (target == null || EventSystem.current == null)
                return;

            EventSystem.current.SetSelectedGameObject(null);
            EventSystem.current.SetSelectedGameObject(target);
        }

        private void StopActiveFade()
        {
            if (_fadeCoroutine != null)
            {
                StopCoroutine(_fadeCoroutine);
                _fadeCoroutine = null;
            }
        }

        private void EnsureComponentsCached()
        {
            if (_isCached)
                return;

            _canvas = GetComponent<Canvas>();
            _raycaster = GetComponent<GraphicRaycaster>();
            _canvasGroup = GetComponent<CanvasGroup>();
            _isCached = true;
        }
    }
}