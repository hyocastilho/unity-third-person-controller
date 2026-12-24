using System.Collections.Generic;
using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Sensor de colisão de espada com varredura em LateUpdate (pós-Animator) + fallback de arco frontal zero-GC.
    /// Interpola múltiplos pontos ao longo da lâmina (BladeBase -> BladeTip) entre o frame anterior
    /// e o atual via SphereCastNonAlloc/OverlapCapsuleNonAlloc, garantindo no máximo 1 acerto por IDamageable por golpe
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
        [SerializeField, Min(0.01f)] private float sweepRadius = 0.18f;
        [SerializeField] private LayerMask targetLayers = 1 << 8; // Layer 8: Enemy
        [SerializeField] private LayerMask obstructionLayers = 1 << 6; // Layer 6: Environment
        [SerializeField, Min(1)] private int baseDamage = 25;

        [Header("Arco Frontal Complementar (AA Reliability)")]
        [SerializeField, Min(0.5f)] private float meleeArcReach = 2.25f;
        [SerializeField, Range(15f, 120f)] private float meleeArcHalfAngle = 65f;
        [SerializeField, Min(0.2f)] private float maxVerticalHitDiff = 1.45f;
        [SerializeField, Min(0.1f)] private float losHeightOffset = 1.05f;
        [SerializeField, Min(0f)] private float obstructionRadius = 0.12f;

        private readonly RaycastHit[] _hitBuffer = new RaycastHit[MaxHitsBuffer];
        private readonly Collider[] _overlapBuffer = new Collider[MaxHitsBuffer];
        private readonly HashSet<IDamageable> _hitTargetsThisSwing = new HashSet<IDamageable>(8);
        private readonly Vector3[] _prevSamplePoints = new Vector3[BladeSubSamples];

        private Transform _attackerRoot;
        private bool _isSwinging;
        private bool _hasPreviousFrame;

        public void BeginSwing(Transform attackerRoot = null)
        {
            _attackerRoot = attackerRoot != null ? attackerRoot : transform.root;
            _hitTargetsThisSwing.Clear();
            _isSwinging = true;
            _hasPreviousFrame = false;
            EnsureBladeMarkers();

            if (bladeBase != null && bladeTip != null)
            {
                SampleBladePoints(_prevSamplePoints);
                _hasPreviousFrame = true;
                EvaluateOverlapAtCurrentBlade();
            }

            EvaluateFrontalArcFallback();
        }

        public void EndSwing()
        {
            if (_isSwinging)
            {
                if (_hasPreviousFrame && bladeBase != null && bladeTip != null)
                    SweepBlade();
                EvaluateFrontalArcFallback();
            }

            _isSwinging = false;
            _hasPreviousFrame = false;
            _hitTargetsThisSwing.Clear();
        }

        private void LateUpdate()
        {
            if (!_isSwinging)
                return;

            if (bladeBase != null && bladeTip != null)
            {
                if (!_hasPreviousFrame)
                {
                    SampleBladePoints(_prevSamplePoints);
                    _hasPreviousFrame = true;
                    EvaluateOverlapAtCurrentBlade();
                }
                else
                {
                    EvaluateOverlapAtCurrentBlade();
                    SweepBlade();
                }
            }

            EvaluateFrontalArcFallback();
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

                        Vector3 hitPoint = hit.distance > 0.0001f ? hit.point : col.bounds.ClosestPoint(currentPt);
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
                        TryRegisterHit(col, basePos, col.bounds.ClosestPoint(currentPt));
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
                TryRegisterHit(col, basePos, col.bounds.ClosestPoint(tipPos));
            }
        }

        private void EvaluateFrontalArcFallback()
        {
            if (_attackerRoot == null)
                return;

            Vector3 origin = _attackerRoot.position;
            int count = Physics.OverlapSphereNonAlloc(
                origin,
                meleeArcReach,
                _overlapBuffer,
                targetLayers,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null)
                    continue;

                IDamageable damageable = col.GetComponentInParent<IDamageable>();
                if (damageable == null || damageable.IsDead || _hitTargetsThisSwing.Contains(damageable))
                    continue;

                Transform targetTransform = (damageable as Component)?.transform ?? col.transform;
                if (targetTransform == _attackerRoot || targetTransform.IsChildOf(_attackerRoot))
                    continue;

                if (CombatValidationUtility.CanConnectMeleeHit(
                        _attackerRoot,
                        targetTransform.position,
                        meleeArcReach,
                        maxVerticalHitDiff,
                        meleeArcHalfAngle,
                        losHeightOffset,
                        obstructionRadius,
                        obstructionLayers))
                {
                    _hitTargetsThisSwing.Add(damageable);
                    damageable.ApplyDamage(baseDamage);
                }
            }
        }

        private void TryRegisterHit(Collider col, Vector3 basePos, Vector3 hitPoint)
        {
            IDamageable damageable = col.GetComponentInParent<IDamageable>();
            if (damageable == null || damageable.IsDead || _hitTargetsThisSwing.Contains(damageable))
                return;

            if (_attackerRoot != null)
            {
                Transform targetTransform = (damageable as Component)?.transform ?? col.transform;
                if (targetTransform == _attackerRoot || targetTransform.IsChildOf(_attackerRoot))
                    return;
            }

            // Impede atravessar paredes (Layer 6: Environment)
            Vector3 losOrigin = _attackerRoot != null ? _attackerRoot.position + Vector3.up * losHeightOffset : basePos;
            if (Physics.Linecast(losOrigin, hitPoint, obstructionLayers, QueryTriggerInteraction.Ignore))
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
