using UnityEngine;

namespace PrototipoMove.Environment
{
    /// <summary>
    /// Simulação física Verlet / Position-Based Dynamics (PBD) para a corda de amarração (SM_Tether_Rope),
    /// conectando o osso da cabeçada do cavalo (headAnchor) à argola fixa do poste (postAnchor / ropeRoot).
    /// Suporta gravidade real, catenária natural, tensão, inércia de movimento e piso mínimo,
    /// com zero alocações de GC em runtime e passo fixo independente de framerate.
    /// </summary>
    [DisallowMultipleComponent]
    public class TetherRopeController : MonoBehaviour
    {
        [Header("Referências")]
        [Tooltip("Transform ancorado na tira inferior da cabeçada (filho do osso da mandíbula do cavalo).")]
        [SerializeField] private Transform headAnchor;

        [Tooltip("Transform opcional da argola do poste. Se vazio, usa a posição de repouso do último osso sob ropeRoot.")]
        [SerializeField] private Transform postAnchor;

        [Tooltip("Transform raiz estático dos ossos da corda (Rope_Post_Fixed) preso na argola do poste.")]
        [SerializeField] private Transform ropeRoot;

        [Tooltip("Sequência ordenada dos ossos ao longo da corda: índice 0 = argola do queixo, último = argola do poste.")]
        [SerializeField] private Transform[] ropeSegments;

        [Tooltip("Renderer opcional da corda usado para suspender atualizações quando fora da câmera.")]
        [SerializeField] private Renderer ropeRenderer;

        [Header("Simulação Física (Verlet / PBD)")]
        [Tooltip("Aceleração da gravidade aplicada às partículas livres da corda (m/s²).")]
        [SerializeField] private float gravity = -9.81f;

        [Tooltip("Amortecimento por passo fixo (0.90 = muito amortecida, 0.99 = balanço livre).")]
        [Range(0.80f, 0.995f)]
        [SerializeField] private float damping = 0.955f;

        [Tooltip("Multiplicador do comprimento de repouso (1.0 = folga modelada no FBX; >1.0 = mais folga).")]
        [Range(0.90f, 1.35f)]
        [SerializeField] private float slackMultiplier = 1.0f;

        [Tooltip("Número de iterações PBD por subpasso para rigidez e inextensibilidade da corda.")]
        [Range(4, 24)]
        [SerializeField] private int constraintIterations = 14;

        [Tooltip("Frequência de simulação fixa (Hz) para estabilidade independente de FPS.")]
        [Range(30f, 120f)]
        [SerializeField] private float simulationHz = 60f;

        [Tooltip("Raio físico mínimo acima do chão (Y = 0) para impedir penetração no terreno.")]
        [Min(0f)]
        [SerializeField] private float groundClearance = 0.02f;

        [Header("Alinhamento de Ossos")]
        [Range(0f, 1f)]
        [SerializeField] private float aimAlignmentWeight = 1.0f;

        private const int MaxSubstepsPerFrame = 4;
        private const int WarmupIterations = 24;

        private Vector3[] _restLocalPositions;
        private Quaternion[] _restLocalRotations;
        private Vector3[] _restDirectionsToNext;
        private float[] _segmentLengths;

        private Vector3[] _currWorldPos;
        private Vector3[] _prevWorldPos;

        private float _stepAccumulator;
        private bool _isInitialized;
        private bool _hasSimulatedOnce;

        private void Awake()
        {
            CacheRestPose();
        }

        private void OnEnable()
        {
            _hasSimulatedOnce = false;
            _stepAccumulator = 0f;
        }

        private void Start()
        {
            if (_isInitialized && headAnchor != null)
            {
                InitializeParticlesToEquilibrium();
                ApplyParticlesToBones();
                _hasSimulatedOnce = true;
            }
        }

        private void LateUpdate()
        {
            if (!_isInitialized || headAnchor == null)
            {
                return;
            }

            // Guard explícito contra Pause / Time.deltaTime == 0 após o sync inicial.
            if (_hasSimulatedOnce && (Time.deltaTime <= 0f || Time.timeScale <= 0f))
            {
                return;
            }

            // Otimização offscreen: após o sync inicial, evita simulação quando fora do frustum.
            if (_hasSimulatedOnce && ropeRenderer != null && !ropeRenderer.isVisible)
            {
                return;
            }

            if (!_hasSimulatedOnce)
            {
                InitializeParticlesToEquilibrium();
                ApplyParticlesToBones();
                _hasSimulatedOnce = true;
                return;
            }

            StepSimulation(Time.deltaTime);
            ApplyParticlesToBones();
        }

        /// <summary>
        /// Permite vincular ou desvincular um cavalo em runtime (ex.: ao montar ou amarrar no poste).
        /// </summary>
        public void SetHeadAnchor(Transform newHeadAnchor)
        {
            headAnchor = newHeadAnchor;
            _hasSimulatedOnce = false;
            _stepAccumulator = 0f;

            if (_isInitialized && headAnchor != null)
            {
                InitializeParticlesToEquilibrium();
                ApplyParticlesToBones();
                _hasSimulatedOnce = true;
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
            _segmentLengths = new float[count - 1];
            _currWorldPos = new Vector3[count];
            _prevWorldPos = new Vector3[count];

            for (int i = 0; i < count; i++)
            {
                _restLocalPositions[i] = ropeSegments[i].localPosition;
                _restLocalRotations[i] = ropeSegments[i].localRotation;
            }

            for (int i = 0; i < count - 1; i++)
            {
                Vector3 localDir = _restLocalPositions[i + 1] - _restLocalPositions[i];
                _restDirectionsToNext[i] = localDir.sqrMagnitude > 1e-8f ? localDir.normalized : Vector3.down;

                Vector3 worldA = ropeRoot.TransformPoint(_restLocalPositions[i]);
                Vector3 worldB = ropeRoot.TransformPoint(_restLocalPositions[i + 1]);
                _segmentLengths[i] = Mathf.Max(0.01f, Vector3.Distance(worldA, worldB));
            }

            _isInitialized = true;
        }

        private Vector3 GetPostAnchorWorldPosition()
        {
            if (postAnchor != null)
            {
                return postAnchor.position;
            }

            return ropeRoot.TransformPoint(_restLocalPositions[_restLocalPositions.Length - 1]);
        }

        private void InitializeParticlesToEquilibrium()
        {
            int count = _currWorldPos.Length;
            Vector3 pHead = headAnchor.position;
            Vector3 pPost = GetPostAnchorWorldPosition();

            float totalRestLen = 0f;
            for (int i = 0; i < _segmentLengths.Length; i++)
            {
                totalRestLen += _segmentLengths[i] * slackMultiplier;
            }

            float chordLen = Vector3.Distance(pHead, pPost);
            float excess = Mathf.Max(0f, totalRestLen - chordLen);
            float initialSag = Mathf.Sqrt(excess * totalRestLen * 0.375f);

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / (count - 1);
                Vector3 p = Vector3.Lerp(pHead, pPost, t);
                p.y -= initialSag * Mathf.Sin(Mathf.PI * t);
                if (p.y < groundClearance)
                {
                    p.y = groundClearance;
                }

                _currWorldPos[i] = p;
                _prevWorldPos[i] = p;
            }

            // Relaxamento inicial para eliminar qualquer salto ou quique no 1º frame
            float dt = 1f / Mathf.Max(30f, simulationHz);
            for (int w = 0; w < WarmupIterations; w++)
            {
                IntegrateVerlet(dt);
                SolveConstraints(pHead, pPost);
            }

            // Zera velocidade residual após o warm-up
            for (int i = 0; i < count; i++)
            {
                _prevWorldPos[i] = _currWorldPos[i];
            }
        }

        private void StepSimulation(float deltaTime)
        {
            float fixedDt = 1f / Mathf.Max(30f, simulationHz);
            _stepAccumulator = Mathf.Min(_stepAccumulator + deltaTime, fixedDt * MaxSubstepsPerFrame);

            Vector3 pHead = headAnchor.position;
            Vector3 pPost = GetPostAnchorWorldPosition();

            int steps = 0;
            while (_stepAccumulator >= fixedDt && steps < MaxSubstepsPerFrame)
            {
                IntegrateVerlet(fixedDt);
                SolveConstraints(pHead, pPost);
                _stepAccumulator -= fixedDt;
                steps++;
            }

            // Garante que as extremidades acompanhem exatamente a pose animada no frame atual
            if (steps == 0)
            {
                SolveConstraints(pHead, pPost);
            }
        }

        private void IntegrateVerlet(float dt)
        {
            int count = _currWorldPos.Length;
            float dtSq = dt * dt;
            Vector3 gravStep = new Vector3(0f, gravity * dtSq, 0f);

            for (int i = 1; i < count - 1; i++)
            {
                Vector3 current = _currWorldPos[i];
                Vector3 velocity = (current - _prevWorldPos[i]) * damping;
                _prevWorldPos[i] = current;
                _currWorldPos[i] = current + velocity + gravStep;
            }
        }

        private void SolveConstraints(Vector3 pHead, Vector3 pPost)
        {
            int count = _currWorldPos.Length;
            int last = count - 1;

            for (int iter = 0; iter < constraintIterations; iter++)
            {
                _currWorldPos[0] = pHead;
                _currWorldPos[last] = pPost;

                // Alterna direção da varredura para convergência simétrica sem viés
                bool forward = (iter & 1) == 0;
                if (forward)
                {
                    for (int i = 0; i < last; i++)
                    {
                        EnforceDistanceConstraint(i, i + 1, _segmentLengths[i] * slackMultiplier, i == 0, (i + 1) == last);
                    }
                }
                else
                {
                    for (int i = last - 1; i >= 0; i--)
                    {
                        EnforceDistanceConstraint(i, i + 1, _segmentLengths[i] * slackMultiplier, i == 0, (i + 1) == last);
                    }
                }

                // Piso mínimo para evitar atravessar o chão
                for (int i = 1; i < last; i++)
                {
                    if (_currWorldPos[i].y < groundClearance)
                    {
                        Vector3 p = _currWorldPos[i];
                        p.y = groundClearance;
                        _currWorldPos[i] = p;
                    }
                }
            }

            _currWorldPos[0] = pHead;
            _currWorldPos[last] = pPost;
        }

        private void EnforceDistanceConstraint(int idxA, int idxB, float restLen, bool pinA, bool pinB)
        {
            Vector3 delta = _currWorldPos[idxB] - _currWorldPos[idxA];
            float dist = delta.magnitude;
            if (dist < 1e-6f)
            {
                return;
            }

            float diff = (dist - restLen) / dist;
            if (pinA && pinB)
            {
                return;
            }

            if (pinA)
            {
                _currWorldPos[idxB] -= delta * diff;
            }
            else if (pinB)
            {
                _currWorldPos[idxA] += delta * diff;
            }
            else
            {
                Vector3 corr = delta * (0.5f * diff);
                _currWorldPos[idxA] += corr;
                _currWorldPos[idxB] -= corr;
            }
        }

        private void ApplyParticlesToBones()
        {
            int count = ropeSegments.Length;
            for (int i = 0; i < count; i++)
            {
                ropeSegments[i].localPosition = ropeRoot.InverseTransformPoint(_currWorldPos[i]);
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
                ropeSegments[i].localRotation = aimAlignmentWeight >= 0.999f
                    ? targetRot
                    : Quaternion.Slerp(_restLocalRotations[i], targetRot, aimAlignmentWeight);
            }

            // Último osso mantém orientação consistente com o segmento adjacente
            int last = count - 1;
            Vector3 lastDir = ropeSegments[last].localPosition - ropeSegments[last - 1].localPosition;
            if (lastDir.sqrMagnitude > 1e-8f)
            {
                Quaternion deltaRot = Quaternion.FromToRotation(_restDirectionsToNext[last - 1], lastDir.normalized);
                Quaternion targetRot = deltaRot * _restLocalRotations[last];
                ropeSegments[last].localRotation = aimAlignmentWeight >= 0.999f
                    ? targetRot
                    : Quaternion.Slerp(_restLocalRotations[last], targetRot, aimAlignmentWeight);
            }
        }
    }
}
