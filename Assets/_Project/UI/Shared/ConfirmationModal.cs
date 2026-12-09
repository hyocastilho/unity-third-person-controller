using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace PrototipoMove.UI
{
    [RequireComponent(typeof(UIPanel))]
    public class ConfirmationModal : MonoBehaviour, ICancelHandler
    {
        [Header("Referências do Modal")]
        [SerializeField] private RectTransform dialogCard;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text messageText;
        [SerializeField] private UnityEngine.UI.Button confirmButton;
        [SerializeField] private UnityEngine.UI.Button cancelButton;
        [SerializeField] private TMP_Text confirmButtonLabel;
        [SerializeField] private TMP_Text cancelButtonLabel;

        [Header("Animação do Card")]
        [SerializeField, Range(0.8f, 1f)] private float closedCardScale = 0.94f;
        [SerializeField, Min(0.01f)] private float cardAnimDuration = 0.2f;

        public bool IsOpen { get; private set; }

        private UIPanel _panel;
        private Action _onConfirm;
        private Action _onCancel;
        private bool _closeOnConfirm = true;
        private bool _isTransitioning;
        private Coroutine _cardAnimCoroutine;

        private void Awake()
        {
            _panel = GetComponent<UIPanel>();
            HideImmediate();
        }

        private void OnEnable()
        {
            if (confirmButton != null)
                confirmButton.onClick.AddListener(HandleConfirmClicked);

            if (cancelButton != null)
                cancelButton.onClick.AddListener(HandleCancelClicked);
        }

        private void OnDisable()
        {
            if (confirmButton != null)
                confirmButton.onClick.RemoveListener(HandleConfirmClicked);

            if (cancelButton != null)
                cancelButton.onClick.RemoveListener(HandleCancelClicked);

            StopCardAnimation();
        }

        public void Show(
            string title,
            string message,
            string confirmLabel,
            string cancelLabel,
            Action onConfirm,
            Action onCancel = null,
            bool focusCancelByDefault = true,
            bool closeOnConfirm = true)
        {
            if (IsOpen)
                return;

            _onConfirm = onConfirm;
            _onCancel = onCancel;
            _closeOnConfirm = closeOnConfirm;
            IsOpen = true;
            _isTransitioning = false;

            if (titleText != null)
                titleText.text = title;

            if (messageText != null)
                messageText.text = message;

            if (confirmButtonLabel != null)
                confirmButtonLabel.text = confirmLabel;

            if (cancelButtonLabel != null)
                cancelButtonLabel.text = cancelLabel;

            GameObject defaultFocus = focusCancelByDefault
                ? (cancelButton != null ? cancelButton.gameObject : null)
                : (confirmButton != null ? confirmButton.gameObject : null);

            StartCardScaleAnimation(closedCardScale, 1f);
            _panel.Show(defaultFocus);
        }

        public void HideImmediate()
        {
            StopCardAnimation();
            IsOpen = false;
            _isTransitioning = false;
            _onConfirm = null;
            _onCancel = null;

            if (_panel != null)
                _panel.SetVisibleImmediate(false, false);

            if (dialogCard != null)
                dialogCard.localScale = Vector3.one;
        }

        public void OnCancel(BaseEventData eventData)
        {
            HandleCancelClicked();
        }

        private void HandleConfirmClicked()
        {
            if (!IsOpen || _isTransitioning)
                return;

            _isTransitioning = true;
            IsOpen = false;

            Action callback = _onConfirm;
            _onConfirm = null;
            _onCancel = null;

            if (_closeOnConfirm)
            {
                StartCardScaleAnimation(1f, closedCardScale);
                _panel.Hide(() =>
                {
                    _isTransitioning = false;
                    callback?.Invoke();
                });
            }
            else
            {
                _panel.SetInteractable(false);
                _isTransitioning = false;
                callback?.Invoke();
            }
        }

        private void HandleCancelClicked()
        {
            if (!IsOpen || _isTransitioning)
                return;

            _isTransitioning = true;
            IsOpen = false;

            Action callback = _onCancel;
            _onConfirm = null;
            _onCancel = null;

            StartCardScaleAnimation(1f, closedCardScale);
            _panel.Hide(() =>
            {
                _isTransitioning = false;
                callback?.Invoke();
            });
        }

        private void StartCardScaleAnimation(float fromScale, float toScale)
        {
            if (dialogCard == null || !gameObject.activeInHierarchy)
                return;

            StopCardAnimation();
            _cardAnimCoroutine = StartCoroutine(AnimateCardScaleRoutine(fromScale, toScale));
        }

        private void StopCardAnimation()
        {
            if (_cardAnimCoroutine != null)
            {
                StopCoroutine(_cardAnimCoroutine);
                _cardAnimCoroutine = null;
            }
        }

        private IEnumerator AnimateCardScaleRoutine(float fromScale, float toScale)
        {
            float elapsed = 0f;
            dialogCard.localScale = new Vector3(fromScale, fromScale, 1f);

            while (elapsed < cardAnimDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / cardAnimDuration);
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                float current = Mathf.Lerp(fromScale, toScale, eased);
                dialogCard.localScale = new Vector3(current, current, 1f);
                yield return null;
            }

            dialogCard.localScale = new Vector3(toScale, toScale, 1f);
            _cardAnimCoroutine = null;
        }
    }
}
