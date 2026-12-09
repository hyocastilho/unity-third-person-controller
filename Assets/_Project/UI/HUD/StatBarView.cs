using System.Collections;
using TMPro;
using UnityEngine;

namespace PrototipoMove.UI
{
    /// <summary>
    /// View pura de barra de atributo (HP / Armadura).
    /// Atualiza preenchimento por âncoras (sem LayoutGroup) e texto numérico sem alocação de string (GC-free).
    /// </summary>
    public class StatBarView : MonoBehaviour
    {
        [Header("Referências Visuais")]
        [SerializeField] private RectTransform fillRect;
        [SerializeField] private TMP_Text valueText;

        [Header("Animação")]
        [SerializeField, Min(0f)] private float fillSmoothSpeed = 14f;

        private float _currentNormalized = 1f;
        private float _targetNormalized = 1f;
        private int _displayedCurrent = -1;
        private int _displayedMax = -1;
        private Coroutine _fillCoroutine;

        private void OnDisable()
        {
            StopFillCoroutine();
            _currentNormalized = _targetNormalized;
            ApplyFillAnchor(_currentNormalized);
        }

        public void SetValue(int current, int max, bool immediate = false)
        {
            int safeMax = Mathf.Max(0, max);
            int safeCurrent = Mathf.Clamp(current, 0, safeMax);

            _targetNormalized = safeMax > 0 ? Mathf.Clamp01((float)safeCurrent / safeMax) : 0f;

            if (safeCurrent != _displayedCurrent || safeMax != _displayedMax)
            {
                _displayedCurrent = safeCurrent;
                _displayedMax = safeMax;

                if (valueText != null)
                {
                    valueText.SetText("{0} / {1}", safeCurrent, safeMax);
                }
            }

            if (immediate || !gameObject.activeInHierarchy || fillSmoothSpeed <= 0f)
            {
                StopFillCoroutine();
                _currentNormalized = _targetNormalized;
                ApplyFillAnchor(_currentNormalized);
                return;
            }

            if (_fillCoroutine == null)
            {
                _fillCoroutine = StartCoroutine(AnimateFillRoutine());
            }
        }

        private IEnumerator AnimateFillRoutine()
        {
            while (Mathf.Abs(_currentNormalized - _targetNormalized) > 0.0005f)
            {
                float dt = Time.deltaTime;
                if (dt > 0f)
                {
                    float blend = 1f - Mathf.Exp(-fillSmoothSpeed * dt);
                    _currentNormalized = Mathf.Lerp(_currentNormalized, _targetNormalized, blend);
                    ApplyFillAnchor(_currentNormalized);
                }

                yield return null;
            }

            _currentNormalized = _targetNormalized;
            ApplyFillAnchor(_currentNormalized);
            _fillCoroutine = null;
        }

        private void ApplyFillAnchor(float normalized)
        {
            if (fillRect == null)
                return;

            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = new Vector2(Mathf.Clamp01(normalized), 1f);
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
        }

        private void StopFillCoroutine()
        {
            if (_fillCoroutine != null)
            {
                StopCoroutine(_fillCoroutine);
                _fillCoroutine = null;
            }
        }
    }
}
