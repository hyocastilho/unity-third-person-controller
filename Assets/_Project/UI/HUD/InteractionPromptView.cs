using PrototipoMove.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PrototipoMove.UI
{
    /// <summary>
    /// Exibe o prompt de interação contextual ([E] Abrir / [E] Levantar) no HUD do Player
    /// escutando InteractionPromptRegistry de forma totalmente desacoplada.
    /// </summary>
    [DisallowMultipleComponent]
    public class InteractionPromptView : MonoBehaviour
    {
        [Header("Referências Opcionais (criadas automaticamente se vazias)")]
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private TMP_Text keyText;
        [SerializeField] private TMP_Text actionText;

        [Header("Animação")]
        [SerializeField, Min(1f)] private float fadeSpeed = 12f;

        private float _targetAlpha;
        private bool _isBuilt;

        private void Awake()
        {
            EnsureVisualHierarchy();
            SetImmediateHidden();
        }

        private void OnEnable()
        {
            EnsureVisualHierarchy();
            InteractionPromptRegistry.OnPromptChanged += HandlePromptChanged;
            HandlePromptChanged(
                InteractionPromptRegistry.IsVisible,
                InteractionPromptRegistry.KeyLabel,
                InteractionPromptRegistry.ActionText);
        }

        private void OnDisable()
        {
            InteractionPromptRegistry.OnPromptChanged -= HandlePromptChanged;
            SetImmediateHidden();
        }

        private void Update()
        {
            if (canvasGroup == null || Time.unscaledDeltaTime <= 0f)
                return;

            if (Mathf.Approximately(canvasGroup.alpha, _targetAlpha))
                return;

            float blend = 1f - Mathf.Exp(-fadeSpeed * Time.unscaledDeltaTime);
            canvasGroup.alpha = Mathf.Lerp(canvasGroup.alpha, _targetAlpha, blend);
            if (Mathf.Abs(canvasGroup.alpha - _targetAlpha) < 0.005f)
                canvasGroup.alpha = _targetAlpha;
        }

        private void HandlePromptChanged(bool visible, string key, string action)
        {
            EnsureVisualHierarchy();
            _targetAlpha = visible ? 1f : 0f;

            if (visible)
            {
                if (keyText != null)
                    keyText.text = key;
                if (actionText != null)
                    actionText.text = action;
            }
        }

        private void SetImmediateHidden()
        {
            _targetAlpha = 0f;
            if (canvasGroup != null)
                canvasGroup.alpha = 0f;
        }

        private void EnsureVisualHierarchy()
        {
            if (_isBuilt && canvasGroup != null && keyText != null && actionText != null)
                return;

            RectTransform rootRect = GetComponent<RectTransform>();
            if (rootRect == null)
                rootRect = gameObject.AddComponent<RectTransform>();

            rootRect.anchorMin = new Vector2(0.5f, 0.18f);
            rootRect.anchorMax = new Vector2(0.5f, 0.18f);
            rootRect.pivot = new Vector2(0.5f, 0.5f);
            rootRect.anchoredPosition = Vector2.zero;
            rootRect.sizeDelta = new Vector2(220f, 52f);

            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
                if (canvasGroup == null)
                    canvasGroup = gameObject.AddComponent<CanvasGroup>();
            }

            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            if (keyText != null && actionText != null)
            {
                _isBuilt = true;
                return;
            }

            // Fundo pill escuro translúcido
            Image bg = GetComponent<Image>();
            if (bg == null)
                bg = gameObject.AddComponent<Image>();
            bg.color = new Color(0.07f, 0.07f, 0.09f, 0.78f);
            bg.raycastTarget = false;

            // Badge da tecla [E]
            var badgeGo = new GameObject("KeyBadge", typeof(RectTransform), typeof(Image));
            badgeGo.layer = gameObject.layer;
            badgeGo.transform.SetParent(transform, false);
            RectTransform badgeRect = badgeGo.GetComponent<RectTransform>();
            badgeRect.anchorMin = new Vector2(0f, 0.5f);
            badgeRect.anchorMax = new Vector2(0f, 0.5f);
            badgeRect.pivot = new Vector2(0f, 0.5f);
            badgeRect.anchoredPosition = new Vector2(12f, 0f);
            badgeRect.sizeDelta = new Vector2(36f, 36f);

            Image badgeImg = badgeGo.GetComponent<Image>();
            badgeImg.color = new Color(0.84f, 0.72f, 0.42f, 0.95f);
            badgeImg.raycastTarget = false;

            var keyGo = new GameObject("KeyText", typeof(RectTransform), typeof(TextMeshProUGUI));
            keyGo.layer = gameObject.layer;
            keyGo.transform.SetParent(badgeGo.transform, false);
            RectTransform keyRect = keyGo.GetComponent<RectTransform>();
            keyRect.anchorMin = Vector2.zero;
            keyRect.anchorMax = Vector2.one;
            keyRect.offsetMin = Vector2.zero;
            keyRect.offsetMax = Vector2.zero;

            keyText = keyGo.GetComponent<TextMeshProUGUI>();
            keyText.text = "E";
            keyText.fontSize = 22f;
            keyText.fontStyle = FontStyles.Bold;
            keyText.alignment = TextAlignmentOptions.Center;
            keyText.color = new Color(0.08f, 0.08f, 0.1f, 1f);
            keyText.raycastTarget = false;

            // Texto de ação ("Abrir" / "Levantar")
            var actionGo = new GameObject("ActionText", typeof(RectTransform), typeof(TextMeshProUGUI));
            actionGo.layer = gameObject.layer;
            actionGo.transform.SetParent(transform, false);
            RectTransform actionRect = actionGo.GetComponent<RectTransform>();
            actionRect.anchorMin = new Vector2(0f, 0f);
            actionRect.anchorMax = new Vector2(1f, 1f);
            actionRect.offsetMin = new Vector2(60f, 0f);
            actionRect.offsetMax = new Vector2(-12f, 0f);

            actionText = actionGo.GetComponent<TextMeshProUGUI>();
            actionText.text = "Abrir";
            actionText.fontSize = 22f;
            actionText.fontStyle = FontStyles.Bold;
            actionText.alignment = TextAlignmentOptions.MidlineLeft;
            actionText.color = new Color(0.95f, 0.94f, 0.90f, 1f);
            actionText.raycastTarget = false;

            _isBuilt = true;
        }
    }
}
