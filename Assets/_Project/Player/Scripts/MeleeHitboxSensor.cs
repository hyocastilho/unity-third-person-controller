using System.Collections.Generic;
using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Sensor de colisão de espada com varredura temporal (Swept Hit Detection) zero-GC.
    /// Interpola múltiplos pontos ao longo da lâmina (BladeBase -> BladeTip) entre o frame anterior
    /// e o atual via SphereCastNonAlloc, garantindo no máximo 1 acerto por IDamageable por golpe
    /// e respeitando obstrução por paredes (Layer 6: Environment).
    /// </summary>
    [DisallowMultipleComponent]
    public class MeleeHitboxSensor : MonoBehaviour
    {
        private const int MaxHitsBuffer = 16;
        private const int BladeSubSamples = 4;

        [Header("Marcadores da Lâmina")]
        [SerializeField] private Transform bladeBase;
        [SerializeField] private Transform bladeTip;

        [Header("Configuração de Detecção")]
        [SerializeField, Min(0.01f)] private float sweepRadius = 0.08f;
        [SerializeField] private LayerMask targetLayers = 1 << 8; // Layer 8: Enemy
        [SerializeField] private LayerMask obstructionLayers = 1 << 6; // Layer 6: Environment
        [SerializeField, Min(1)] private int baseDamage = 25;

        private readonly RaycastHit[] _hitBuffer = new RaycastHit[MaxHitsBuffer];
        private readonly Collider[] _overlapBuffer = new Collider[MaxHitsBuffer];
        private readonly HashSet<IDamageable> _hitTargetsThisSwing = new HashSet<IDamageable>(8);
        private readonly Vector3[] _prevSamplePoints = new Vector3[BladeSubSamples];

        private bool _isSwinging;
        private bool _hasPreviousFrame;

        public void BeginSwing()
        {
            _hitTargetsThisSwing.Clear();
            _isSwinging = true;
            _hasPreviousFrame = false;
            EnsureBladeMarkers();
            if (bladeBase == null || bladeTip == null)
                return;

            SampleBladePoints(_prevSamplePoints);
            _hasPreviousFrame = true;
            EvaluateOverlapAtCurrentBlade();
        }

        public void EndSwing()
        {
            if (_isSwinging && _hasPreviousFrame && bladeBase != null && bladeTip != null)
            {
                SweepBlade();
            }

            _isSwinging = false;
            _hasPreviousFrame = false;
            _hitTargetsThisSwing.Clear();
        }

        private void FixedUpdate()
        {
            if (!_isSwinging || bladeBase == null || bladeTip == null)
                return;

            if (!_hasPreviousFrame)
            {
                SampleBladePoints(_prevSamplePoints);
                _hasPreviousFrame = true;
                EvaluateOverlapAtCurrentBlade();
                return;
            }

            SweepBlade();
        }

        private void SweepBlade()
        {
            Vector3 basePos = bladeBase.position;
            Vector3 tipPos = bladeTip.position;

            for (int i = 0; i < BladeSubSamples; i++)
            {
                float t = i / (float)(BladeSubSamples - 1);
                Vector3 currentPt = Vector3.Lerp(basePos, tipPos, t);
                Vector3 prevPt = _prevSamplePoints[i];
                Vector3 delta = currentPt - prevPt;
                float dist = delta.magnitude;

                if (dist > 0.001f)
                {
                    int hitCount = Physics.SphereCastNonAlloc(
                        prevPt,
                        sweepRadius,
                        delta / dist,
                        _hitBuffer,
                        dist,
                        targetLayers,
                        QueryTriggerInteraction.Ignore);

                    for (int h = 0; h < hitCount; h++)
                    {
                        RaycastHit hit = _hitBuffer[h];
                        Collider col = hit.collider;
                        if (col == null) continue;

                        // Quando há sobreposição inicial (distance == 0), PhysX retorna hit.point == Vector3.zero.
                        Vector3 hitPoint = hit.distance > 0.0001f ? hit.point : col.ClosestPoint(currentPt);
                        TryRegisterHit(col, basePos, hitPoint);
                    }
                }
                else
                {
                    int overlapCount = Physics.OverlapSphereNonAlloc(
                        currentPt,
                        sweepRadius,
                        _overlapBuffer,
                        targetLayers,
                        QueryTriggerInteraction.Ignore);

                    for (int h = 0; h < overlapCount; h++)
                    {
                        Collider col = _overlapBuffer[h];
                        if (col == null) continue;
                        TryRegisterHit(col, basePos, col.ClosestPoint(currentPt));
                    }
                }

                _prevSamplePoints[i] = currentPt;
            }
        }

        private void EvaluateOverlapAtCurrentBlade()
        {
            Vector3 basePos = bladeBase.position;
            Vector3 tipPos = bladeTip.position;

            int overlapCount = Physics.OverlapCapsuleNonAlloc(
                basePos,
                tipPos,
                sweepRadius,
                _overlapBuffer,
                targetLayers,
                QueryTriggerInteraction.Ignore);

            for (int h = 0; h < overlapCount; h++)
            {
                Collider col = _overlapBuffer[h];
                if (col == null) continue;
                TryRegisterHit(col, basePos, col.ClosestPoint(tipPos));
            }
        }

        private void TryRegisterHit(Collider col, Vector3 basePos, Vector3 hitPoint)
        {
            IDamageable damageable = col.GetComponentInParent<IDamageable>();
            if (damageable == null || damageable.IsDead || _hitTargetsThisSwing.Contains(damageable))
                return;

            // Impede atravessar paredes (Layer 6: Environment)
            if (Physics.Linecast(basePos, hitPoint, obstructionLayers, QueryTriggerInteraction.Ignore))
                return;

            _hitTargetsThisSwing.Add(damageable);
            damageable.ApplyDamage(baseDamage);
        }

        private void SampleBladePoints(Vector3[] destination)
        {
            if (bladeBase == null || bladeTip == null) return;
            Vector3 b = bladeBase.position;
            Vector3 t = bladeTip.position;
            for (int i = 0; i < BladeSubSamples; i++)
                destination[i] = Vector3.Lerp(b, t, i / (float)(BladeSubSamples - 1));
        }

        private void EnsureBladeMarkers()
        {
            if (bladeBase == null)
                bladeBase = transform.Find("BladeBase");
            if (bladeTip == null)
                bladeTip = transform.Find("BladeTip");
        }

        private void OnDrawGizmosSelected()
        {
            if (bladeBase == null || bladeTip == null) return;
            Gizmos.color = _isSwinging ? Color.red : Color.yellow;
            Gizmos.DrawLine(bladeBase.position, bladeTip.position);
            Gizmos.DrawWireSphere(bladeBase.position, sweepRadius);
            Gizmos.DrawWireSphere(bladeTip.position, sweepRadius);
        }
    }
}
