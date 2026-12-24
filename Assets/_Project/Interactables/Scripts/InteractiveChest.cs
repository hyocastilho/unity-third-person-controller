using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.Interactables
{
    /// <summary>
    /// Baú interativo: cria automaticamente um pivô de dobradiça na aresta traseira inferior da tampa ('Top'),
    /// rotaciona suavemente em 45 graus sem atravessar o corpo do baú e permanece aberto permanentemente.
    /// </summary>
    [DisallowMultipleComponent]
    public class InteractiveChest : MonoBehaviour, IInteractable
    {
        [Header("Referência da Tampa")]
        [Tooltip("Transform da tampa do baú (auto-resolvido para o filho 'Top' se vazio).")]
        [SerializeField] private Transform lidMesh;
        [Tooltip("Se true, cria um pivô de dobradiça na aresta traseira inferior da tampa usando os bounds da malha.")]
        [SerializeField] private bool autoCreateRearHingePivot = true;

        [Header("Abertura")]
        [Tooltip("Rotação local alvo da tampa ao abrir (45 graus no eixo da dobradiça).")]
        [SerializeField] private Vector3 openLocalEulerDelta = new Vector3(-45f, 0f, 0f);
        [SerializeField, Min(0.5f)] private float openSpeed = 4.5f;

        [Header("Posicionamento do Jogador")]
        [Tooltip("Distância frontal (em metros) onde o jogador para de frente para o fecho antes de agachar.")]
        [SerializeField, Min(0.4f)] private float frontStandDistance = 0.85f;

        [Header("Prompt de UI")]
        [SerializeField] private string keyLabel = "E";
        [SerializeField] private string openPromptText = "Abrir";

        private Transform _hingePivot;
        private Quaternion _closedLocalRotation;
        private Quaternion _openLocalRotation;
        private bool _isOpened;
        private bool _isAnimatingLid;

        public string InteractionKeyLabel => keyLabel;
        public string PromptText => openPromptText;
        public Transform InteractionTransform => transform;
        public bool CanInteract => !_isOpened;
        public bool IsOpened => _isOpened;

        private void Awake()
        {
            int interactableLayer = LayerMask.NameToLayer("Interactable");
            if (interactableLayer >= 0 && gameObject.layer != interactableLayer)
                gameObject.layer = interactableLayer;

            SetupLidHinge();
        }

        private void Update()
        {
            if (!_isAnimatingLid || _hingePivot == null)
                return;

            float t = 1f - Mathf.Exp(-openSpeed * Time.deltaTime);
            _hingePivot.localRotation = Quaternion.Slerp(_hingePivot.localRotation, _openLocalRotation, t);

            if (Quaternion.Angle(_hingePivot.localRotation, _openLocalRotation) <= 0.25f)
            {
                _hingePivot.localRotation = _openLocalRotation;
                _isAnimatingLid = false;
            }
        }

        public Vector3 GetInteractionStandPosition()
        {
            // +Z do baú é a frente (lado do fecho/Padlock); posiciona o jogador exatamente em frente em metros reais
            Vector3 worldForward = transform.forward;
            worldForward.y = 0f;
            if (worldForward.sqrMagnitude < 0.0001f)
                worldForward = Vector3.forward;
            else
                worldForward.Normalize();

            return transform.position + worldForward * frontStandDistance;
        }

        public void BeginInteraction(Transform interactor)
        {
            if (_isOpened)
                return;

            _isOpened = true;

            if (_hingePivot == null)
                SetupLidHinge();

            if (_hingePivot != null)
                _isAnimatingLid = true;
        }

        public void EndInteraction(Transform interactor)
        {
            // Conforme regra de design: após aberto, o baú permanece aberto permanentemente.
        }

        private void SetupLidHinge()
        {
            if (lidMesh == null)
                lidMesh = FindLidTransform();

            if (lidMesh == null)
                return;

            if (!autoCreateRearHingePivot)
            {
                _hingePivot = lidMesh;
                _closedLocalRotation = _hingePivot.localRotation;
                _openLocalRotation = _closedLocalRotation * Quaternion.Euler(openLocalEulerDelta);
                return;
            }

            // Calcula a linha exata da dobradiça traseira inferior no espaço de mundo usando os bounds do Renderer/Mesh
            Vector3 hingeWorldPos = lidMesh.position;
            MeshFilter mf = lidMesh.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds localBounds = mf.sharedMesh.bounds;
                // Aresta traseira (-Z) e base inferior (min.y) da tampa no espaço local da malha
                Vector3 rearBottomLocal = new Vector3(localBounds.center.x, localBounds.min.y, localBounds.min.z);
                hingeWorldPos = lidMesh.TransformPoint(rearBottomLocal);
            }

            var hingeGo = new GameObject("LidHingePivot");
            hingeGo.layer = gameObject.layer;
            _hingePivot = hingeGo.transform;
            _hingePivot.SetParent(lidMesh.parent, false);
            _hingePivot.position = hingeWorldPos;
            _hingePivot.rotation = lidMesh.rotation;
            _hingePivot.localScale = Vector3.one;

            // Re-parenta a tampa sob o pivô preservando posição/rotação/escala mundiais exatas
            lidMesh.SetParent(_hingePivot, true);

            _closedLocalRotation = _hingePivot.localRotation;
            _openLocalRotation = _closedLocalRotation * Quaternion.Euler(openLocalEulerDelta);
        }

        private Transform FindLidTransform()
        {
            Transform found = transform.Find("Top");
            if (found != null)
                return found;

            Transform[] children = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].name == "Top")
                    return children[i];
            }

            return null;
        }
    }
}
