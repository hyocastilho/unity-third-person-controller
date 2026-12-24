using UnityEngine;

namespace PrototipoMove.Core
{
    /// <summary>
    /// Controla dinamicamente a metade/extensão móvel da corda de amarração (SM_Tether_Rope)
    /// para acompanhar o osso da cabeça/queixo do cavalo durante animações (ex.: Horse_Idle),
    /// mantendo o nó na argola do poste fixo. Zero alocações de GC em runtime.
    /// </summary>
    [DisallowMultipleComponent]
    public class TetherRopeController : MonoBehaviour
    {
        [Header("Referências")]
        [Tooltip("Transform ancorado na tira inferior da cabeçada (filho do osso da mandíbula do cavalo).")]
        [SerializeField] private Transform headAnchor;

        [Tooltip("Transform raiz estático dos ossos da corda (Rope_Post_Fixed) preso na argola do poste.")]
        [SerializeField] private Transform ropeRoot;

        [Tooltip("Sequência ordenada dos ossos ao longo da corda: índice 0 = argola do queixo, último = argola do poste.")]
        [SerializeField] private Transform[] ropeSegments;

        [Tooltip("Renderer opcional da corda usado para suspender atualizações quando fora da câmera.")]
        [SerializeField] private Renderer ropeRenderer;

        [Header("Curva de Atenuação (Cabeça → Poste)")]
        [Tooltip("Fator de acompanhamento por osso (1 = preso ao queixo, 0 = 100% fixo no poste).")]
        [SerializeField] private float[] followWeights =
        {
            1.00f, 0.85f, 0.69f, 0.53f, 0.38f, 0.25f, 0.14f, 0.05f, 0.00f
        };

        [Range(0f, 1f)]
        [SerializeField] private float aimAlignmentWeight = 0.85f;

        private Vector3[] _restLocalPositions;
        private Quaternion[] _restLocalRotations;
        private Vector3[] _restDirectionsToNext;
        private bool _isInitialized;
        private bool _hasSyncedOnce;

        private void Awake()
        {
            CacheRestPose();
        }

        private void OnEnable()
        {
            _hasSyncedOnce = false;
        }

        private void Start()
        {
            if (_isInitialized)
            {
                UpdateRopePose();
                _hasSyncedOnce = true;
            }
        }

        private void LateUpdate()
        {
            if (!_isInitialized || headAnchor == null)
            {
                return;
            }

            // Guard explícito contra Pause / Time.deltaTime == 0 após o primeiro sync visual.
            if (_hasSyncedOnce && (Time.deltaTime <= 0f || Time.timeScale <= 0f))
            {
                return;
            }

            // Otimização offscreen: após o sync inicial, evita trabalho quando fora do frustum da câmera.
            if (_hasSyncedOnce && ropeRenderer != null && !ropeRenderer.isVisible)
            {
                return;
            }

            UpdateRopePose();
            _hasSyncedOnce = true;
        }

        /// <summary>
        /// Permite vincular ou desvincular um cavalo em runtime (ex.: ao montar ou amarrar no poste).
        /// </summary>
        public void SetHeadAnchor(Transform newHeadAnchor)
        {
            headAnchor = newHeadAnchor;
            _hasSyncedOnce = false;
            if (_isInitialized && headAnchor != null)
            {
                UpdateRopePose();
                _hasSyncedOnce = true;
            }
        }

        private void CacheRestPose()
        {
            if (ropeRoot == null || ropeSegments == null || ropeSegments.Length < 2)
            {
                _isInitialized = false;
                return;
            }

            int count = ropeSegments.Length;
            for (int i = 0; i < count; i++)
            {
                if (ropeSegments[i] == null)
                {
                    _isInitialized = false;
                    return;
                }
            }

            if (ropeRenderer == null)
            {
                ropeRenderer = GetComponentInChildren<SkinnedMeshRenderer>();
            }

            _restLocalPositions = new Vector3[count];
            _restLocalRotations = new Quaternion[count];
            _restDirectionsToNext = new Vector3[count - 1];

            for (int i = 0; i < count; i++)
            {
                _restLocalPositions[i] = ropeSegments[i].localPosition;
                _restLocalRotations[i] = ropeSegments[i].localRotation;
            }

            for (int i = 0; i < count - 1; i++)
            {
                Vector3 dir = _restLocalPositions[i + 1] - _restLocalPositions[i];
                _restDirectionsToNext[i] = dir.sqrMagnitude > 1e-8f ? dir.normalized : Vector3.down;
            }

            _isInitialized = true;
        }

        private void UpdateRopePose()
        {
            int count = ropeSegments.Length;
            Vector3 anchorLocal = ropeRoot.InverseTransformPoint(headAnchor.position);
            Vector3 delta = anchorLocal - _restLocalPositions[0];

            for (int i = 0; i < count; i++)
            {
                float weight = GetWeight(i, count);
                if (weight > 0f)
                {
                    ropeSegments[i].localPosition = _restLocalPositions[i] + delta * weight;
                }
                else
                {
                    ropeSegments[i].localPosition = _restLocalPositions[i];
                }
            }

            if (aimAlignmentWeight <= 0f)
            {
                return;
            }

            for (int i = 0; i < count - 1; i++)
            {
                Vector3 currentDir = ropeSegments[i + 1].localPosition - ropeSegments[i].localPosition;
                if (currentDir.sqrMagnitude <= 1e-8f)
                {
                    continue;
                }

                Quaternion deltaRot = Quaternion.FromToRotation(_restDirectionsToNext[i], currentDir.normalized);
                Quaternion targetRot = deltaRot * _restLocalRotations[i];
                ropeSegments[i].localRotation = Quaternion.Slerp(_restLocalRotations[i], targetRot, aimAlignmentWeight);
            }
        }

        private float GetWeight(int index, int count)
        {
            if (followWeights != null && index < followWeights.Length)
            {
                return Mathf.Clamp01(followWeights[index]);
            }

            if (count <= 1)
            {
                return 0f;
            }

            float t = (float)index / (count - 1);
            return Mathf.Pow(1f - t, 1.35f);
        }
    }
}
