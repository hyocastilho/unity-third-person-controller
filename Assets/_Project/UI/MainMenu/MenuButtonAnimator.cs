using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PrototipoMove.UI.MainMenu
{
    [RequireComponent(typeof(Button))]
    public class MenuButtonAnimator : MonoBehaviour,
        IPointerEnterHandler,
        IPointerExitHandler,
        IPointerDownHandler,
        IPointerUpHandler,
        ISelectHandler,
        IDeselectHandler
    {
        [Header("Referências Internas do Botão")]
        [SerializeField] private Image glowOverlay;
        [SerializeField] private Image accentBar;
        [SerializeField] private TMP_Text label;

        [Header("Configuração de Brilho e Cores")]
        [SerializeField, Range(0f, 1f)] private float hoverGlowAlpha = 0.22f;
        [SerializeField, Range(0f, 1f)] private float pressedGlowAlpha = 0.38f;
        [SerializeField] private Color normalTextColor = new Color(0.90f, 0.93f, 0.95f, 1f);
        [SerializeField] private Color highlightedTextColor = Color.white;

        [Header("Animação de Escala e Deslocamento")]
        [SerializeField] private float hoverScale = 1.03f;
        [SerializeField] private float pressedScale = 0.98f;
        [SerializeField] private float labelHoverOffsetX = 10f;
        [SerializeField, Min(1f)] private float transitionSpeed = 16f;

        private const float SnapThreshold = 0.001f;

        private Button _button;
        private RectTransform _rectTransform;
        private RectTransform _labelRect;
        private RectTransform _accentRect;

        private Vector2 _initialLabelPos;
        private bool _isSelected;
        private bool _isPressed;
        private bool _isAnimating;
        private bool _isPointerHoverSelecting;

        private void Awake()
        {
            _button = GetComponent<Button>();
            _rectTransform = GetComponent<RectTransform>();

            if (label != null)
            {
                _labelRect = label.rectTransform;
                _initialLabelPos = _labelRect.anchoredPosition;
            }

            if (accentBar != null)
                _accentRect = accentBar.rectTransform;

            ResetVisualStateImmediate();
        }

        private void OnEnable()
        {
            ResetVisualStateImmediate();
        }

        private void OnDisable()
        {
            _isSelected = false;
            _isPressed = false;
            _isAnimating = false;
            _isPointerHoverSelecting = false;
            ResetVisualStateImmediate();
        }

        private void Update()
        {
            // IsInteractable() respeita também o CanvasGroup pai (diferente de _button.interactable)
            bool isInteractable = _button.IsInteractable();

            if (!isInteractable && (_isSelected || _isPressed))
            {
                _isSelected = false;
                _isPressed = false;
                _isAnimating = true;
            }

            // Em repouso, interrompe o Update para não sujar o Canvas
            if (!_isAnimating)
                return;

            // Fonte Única de Verdade: apenas o foco do EventSystem define o estado ativo
            bool isActive = isInteractable && _isSelected;

            float targetScale = 1f;
            if (isInteractable)
            {
                if (_isPressed)
                    targetScale = pressedScale;
                else if (isActive)
                    targetScale = hoverScale;
            }

            float targetGlowAlpha = 0f;
            if (isInteractable)
            {
                if (_isPressed)
                    targetGlowAlpha = pressedGlowAlpha;
                else if (isActive)
                    targetGlowAlpha = hoverGlowAlpha;
            }

            float targetAccentAlpha = isActive ? 1f : 0f;
            float targetAccentScaleY = isActive ? 1f : 0f;
            float targetLabelOffsetX = isActive ? labelHoverOffsetX : 0f;
            Color targetTextColor = isActive ? highlightedTextColor : normalTextColor;

            // Amortecimento exponencial independente de framerate e de Time.timeScale
            float blend = 1f - Mathf.Exp(-transitionSpeed * Time.unscaledDeltaTime);
            bool stillMoving = false;

            // Escala do botão
            Vector3 desiredScale = new Vector3(targetScale, targetScale, 1f);
            Vector3 nextScale = Vector3.Lerp(_rectTransform.localScale, desiredScale, blend);
            if (Mathf.Abs(nextScale.x - targetScale) <= SnapThreshold)
                nextScale = desiredScale;
            else
                stillMoving = true;
            _rectTransform.localScale = nextScale;

            // Brilho interno (GlowOverlay)
            if (glowOverlay != null)
            {
                float nextGlow = Mathf.Lerp(glowOverlay.color.a, targetGlowAlpha, blend);
                if (Mathf.Abs(nextGlow - targetGlowAlpha) <= SnapThreshold)
                    nextGlow = targetGlowAlpha;
                else
                    stillMoving = true;
                SetImageAlpha(glowOverlay, nextGlow);
            }

            // Barra lateral (AccentBar)
            if (accentBar != null)
            {
                float nextAccentAlpha = Mathf.Lerp(accentBar.color.a, targetAccentAlpha, blend);
                if (Mathf.Abs(nextAccentAlpha - targetAccentAlpha) <= SnapThreshold)
                    nextAccentAlpha = targetAccentAlpha;
                else
                    stillMoving = true;
                SetImageAlpha(accentBar, nextAccentAlpha);

                Vector3 currentBarScale = _accentRect.localScale;
                float nextBarY = Mathf.Lerp(currentBarScale.y, targetAccentScaleY, blend);
                if (Mathf.Abs(nextBarY - targetAccentScaleY) <= SnapThreshold)
                    nextBarY = targetAccentScaleY;
                else
                    stillMoving = true;
                currentBarScale.y = nextBarY;
                _accentRect.localScale = currentBarScale;
            }

            // Cor e deslocamento do texto (Label)
            if (label != null)
            {
                Color nextColor = Color.Lerp(label.color, targetTextColor, blend);
                if (IsColorClose(nextColor, targetTextColor))
                    nextColor = targetTextColor;
                else
                    stillMoving = true;
                label.color = nextColor;

                Vector2 targetPos = _initialLabelPos + new Vector2(targetLabelOffsetX, 0f);
                Vector2 nextPos = Vector2.Lerp(_labelRect.anchoredPosition, targetPos, blend);
                if ((nextPos - targetPos).sqrMagnitude <= 0.01f)
                    nextPos = targetPos;
                else
                    stillMoving = true;
                _labelRect.anchoredPosition = nextPos;
            }

            _isAnimating = stillMoving;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!_button.IsInteractable())
                return;

            // Transfere o foco único do EventSystem para este botão
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != gameObject)
            {
                _isPointerHoverSelecting = true;
                try
                {
                    EventSystem.current.SetSelectedGameObject(gameObject);
                }
                finally
                {
                    _isPointerHoverSelecting = false;
                }
            }
            else if (!_isSelected)
            {
                _isSelected = true;
                _isAnimating = true;
                UIManager.TryPlaySound(UISoundId.Hover);
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            // Não zera o EventSystem para manter a navegação de teclado/controle viva
            if (_isPressed)
            {
                _isPressed = false;
                _isAnimating = true;
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!_button.IsInteractable() || eventData.button != PointerEventData.InputButton.Left)
                return;

            _isPressed = true;
            _isAnimating = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (_isPressed)
            {
                _isPressed = false;
                _isAnimating = true;
            }
        }

        public void OnSelect(BaseEventData eventData)
        {
            if (!_button.IsInteractable())
                return;

            bool wasAlreadySelected = _isSelected;
            _isSelected = true;
            _isAnimating = true;

            // Toca Hover apenas em navegação real do usuário (mouse ou teclado/controle via AxisEventData),
            // ignorando SetSelectedGameObject programático na abertura/restauração de foco de telas e modais.
            if (!wasAlreadySelected && (_isPointerHoverSelecting || eventData is AxisEventData))
            {
                UIManager.TryPlaySound(UISoundId.Hover);
            }
        }

        public void OnDeselect(BaseEventData eventData)
        {
            _isSelected = false;
            _isPressed = false;
            _isAnimating = true;
        }

        private void ResetVisualStateImmediate()
        {
            if (_rectTransform != null)
                _rectTransform.localScale = Vector3.one;

            if (glowOverlay != null)
                SetImageAlpha(glowOverlay, 0f);

            if (accentBar != null)
            {
                SetImageAlpha(accentBar, 0f);
                _accentRect.localScale = new Vector3(1f, 0f, 1f);
            }

            if (label != null)
            {
                label.color = normalTextColor;
                _labelRect.anchoredPosition = _initialLabelPos;
            }
        }

        private static bool IsColorClose(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) <= SnapThreshold
                && Mathf.Abs(a.g - b.g) <= SnapThreshold
                && Mathf.Abs(a.b - b.b) <= SnapThreshold
                && Mathf.Abs(a.a - b.a) <= SnapThreshold;
        }

        private static void SetImageAlpha(Image image, float alpha)
        {
            Color c = image.color;
            c.a = alpha;
            image.color = c;
        }
    }
}