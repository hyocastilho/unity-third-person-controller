using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Sensores físicos zero-GC para movimentação (solo, rampa, escadas e obstáculos frontais).
    /// Complementa CharacterController.isGrounded com SphereCastNonAlloc e RaycastNonAlloc.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMovementSensors : MonoBehaviour
    {
        private const int BufferSize = 4;

        [Header("Camadas de Colisão")]
        [SerializeField] private LayerMask environmentLayers = 1 << 6; // Layer 6: Environment

        [Header("Detecção de Solo e Rampa")]
        [SerializeField, Min(0.05f)] private float groundCheckExtraDistance = 0.16f;
        [SerializeField, Range(0.5f, 0.98f)] private float groundRadiusScale = 0.85f;

        [Header("Detecção de Obstáculos Frontais (Degrau / Barreira)")]
        [SerializeField, Min(0.1f)] private float lowObstacleHeight = 0.35f;
        [SerializeField, Min(0.5f)] private float highObstacleHeight = 1.25f;
        [SerializeField, Min(0.2f)] private float forwardProbeDistance = 0.85f;

        private CharacterController _controller;
        private readonly RaycastHit[] _groundHits = new RaycastHit[BufferSize];
        private readonly RaycastHit[] _obstacleHits = new RaycastHit[BufferSize];

        public bool IsGrounded { get; private set; }
        public Vector3 GroundNormal { get; private set; } = Vector3.up;
        public float SlopeAngle { get; private set; }
        public float GroundDistance { get; private set; }
        public bool IsOnSteepSlope => IsGrounded && _controller != null && SlopeAngle > _controller.slopeLimit;

        public bool HasLowObstacleAhead { get; private set; }
        public bool HasHighObstacleAhead { get; private set; }
        public bool CanVaultObstacleAhead => HasLowObstacleAhead && !HasHighObstacleAhead;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
        }

        public void SampleSensors()
        {
            if (_controller == null) return;
            SampleGround();
            SampleForwardObstacles();
        }

        private void SampleGround()
        {
            float radius = Mathf.Max(0.1f, _controller.radius * groundRadiusScale);
            Vector3 origin = transform.position + Vector3.up * (radius + 0.12f);
            float castDist = 0.12f + groundCheckExtraDistance;

            int count = Physics.SphereCastNonAlloc(
                origin, radius, Vector3.down, _groundHits, castDist,
                environmentLayers, QueryTriggerInteraction.Ignore);

            if (count > 0)
            {
                RaycastHit closest = _groundHits[0];
                for (int i = 1; i < count; i++)
                {
                    if (_groundHits[i].distance < closest.distance)
                        closest = _groundHits[i];
                }

                IsGrounded = true;
                GroundNormal = closest.normal;
                SlopeAngle = Vector3.Angle(Vector3.up, closest.normal);
                GroundDistance = Mathf.Max(0f, closest.distance - 0.12f);
            }
            else
            {
                IsGrounded = _controller.isGrounded;
                GroundNormal = Vector3.up;
                SlopeAngle = 0f;
                GroundDistance = castDist;
            }
        }

        private void SampleForwardObstacles()
        {
            Vector3 fwd = transform.forward;
            Vector3 lowOrigin = transform.position + Vector3.up * lowObstacleHeight;
            Vector3 highOrigin = transform.position + Vector3.up * highObstacleHeight;

            HasLowObstacleAhead = Physics.RaycastNonAlloc(
                lowOrigin, fwd, _obstacleHits, forwardProbeDistance,
                environmentLayers, QueryTriggerInteraction.Ignore) > 0;

            HasHighObstacleAhead = Physics.RaycastNonAlloc(
                highOrigin, fwd, _obstacleHits, forwardProbeDistance,
                environmentLayers, QueryTriggerInteraction.Ignore) > 0;
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 fwd = transform.forward;
            Gizmos.color = IsGrounded ? Color.green : Color.red;
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.15f, 0.28f);

            Gizmos.color = HasLowObstacleAhead ? Color.yellow : Color.cyan;
            Gizmos.DrawRay(transform.position + Vector3.up * lowObstacleHeight, fwd * forwardProbeDistance);

            Gizmos.color = HasHighObstacleAhead ? Color.red : Color.cyan;
            Gizmos.DrawRay(transform.position + Vector3.up * highObstacleHeight, fwd * forwardProbeDistance);
        }
    }
}
