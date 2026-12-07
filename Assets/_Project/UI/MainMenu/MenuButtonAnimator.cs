using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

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

    private Button _button;
    private RectTransform _rectTransform;
    private RectTransform _labelRect;
    private RectTransform _accentRect;

    private Vector2 _initialLabelPos;
    private bool _isHovered;
    private bool _isSelected;
    private bool _isPressed;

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
        _isHovered = false;
        _isSelected = false;
        _isPressed = false;
        ResetVisualStateImmediate();
    }

    private void Update()
    {
        bool isActive = _button.interactable && (_isHovered || _isSelected);

        float targetScale = 1f;
        if (_button.interactable)
        {
            if (_isPressed)
                targetScale = pressedScale;
            else if (isActive)
                targetScale = hoverScale;
        }

        float targetGlowAlpha = 0f;
        if (_button.interactable)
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

        _rectTransform.localScale = Vector3.Lerp(
            _rectTransform.localScale,
            new Vector3(targetScale, targetScale, 1f),
            blend
        );

        if (glowOverlay != null)
            SetImageAlpha(glowOverlay, Mathf.Lerp(glowOverlay.color.a, targetGlowAlpha, blend));

        if (accentBar != null)
        {
            SetImageAlpha(accentBar, Mathf.Lerp(accentBar.color.a, targetAccentAlpha, blend));

            Vector3 currentBarScale = _accentRect.localScale;
            currentBarScale.y = Mathf.Lerp(currentBarScale.y, targetAccentScaleY, blend);
            _accentRect.localScale = currentBarScale;
        }

        if (label != null)
        {
            label.color = Color.Lerp(label.color, targetTextColor, blend);

            Vector2 targetPos = _initialLabelPos + new Vector2(targetLabelOffsetX, 0f);
            _labelRect.anchoredPosition = Vector2.Lerp(_labelRect.anchoredPosition, targetPos, blend);
        }
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!_button.interactable)
            return;

        _isHovered = true;

        // Sincroniza foco do EventSystem para evitar dois botões acesos ao mesmo tempo (mouse + teclado)
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(gameObject);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _isHovered = false;
        _isPressed = false;

        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject)
            EventSystem.current.SetSelectedGameObject(null);
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (!_button.interactable || eventData.button != PointerEventData.InputButton.Left)
            return;

        _isPressed = true;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        _isPressed = false;
    }

    public void OnSelect(BaseEventData eventData)
    {
        if (!_button.interactable)
            return;

        _isSelected = true;
    }

    public void OnDeselect(BaseEventData eventData)
    {
        _isSelected = false;
        _isPressed = false;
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

    private static void SetImageAlpha(Image image, float alpha)
    {
        Color c = image.color;
        c.a = alpha;
        image.color = c;
    }
}