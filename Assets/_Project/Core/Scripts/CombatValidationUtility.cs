using UnityEngine;

namespace PrototipoMove.Core
{
    /// <summary>
    /// Utilitário global e reutilizável para validação geométrica 3D de linha de visão, desnível vertical e contato melee sem alocações de GC.
    /// </summary>
    public static class CombatValidationUtility
    {
        public static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        public static bool IsWithinHeightDiff(Vector3 a, Vector3 b, float maxHeightDiff)
        {
            return Mathf.Abs(a.y - b.y) <= maxHeightDiff;
        }

        public static bool HasUnobstructedPath(
            Vector3 originPosition,
            Vector3 targetPosition,
            float heightOffset,
            float obstructionRadius,
            LayerMask obstacleLayers)
        {
            if (obstacleLayers.value == 0)
                return true;

            Vector3 start = originPosition + Vector3.up * heightOffset;
            Vector3 end = targetPosition + Vector3.up * heightOffset;

            if (Physics.Linecast(start, end, obstacleLayers, QueryTriggerInteraction.Ignore))
                return false;

            Vector3 delta = end - start;
            float distance = delta.magnitude;

            if (obstructionRadius > 0f && distance > obstructionRadius * 2f)
            {
                if (Physics.SphereCast(
                        start,
                        obstructionRadius,
                        delta / distance,
                        out _,
                        distance - obstructionRadius,
                        obstacleLayers,
                        QueryTriggerInteraction.Ignore))
                {
                    return false;
                }
            }

            return true;
        }

        public static bool HasLineOfSight(
            Vector3 originPosition,
            Vector3 targetPosition,
            float maxHeightDiff,
            float heightOffset,
            LayerMask obstacleLayers)
        {
            return IsWithinHeightDiff(originPosition, targetPosition, maxHeightDiff)
                   && HasUnobstructedPath(originPosition, targetPosition, heightOffset, 0f, obstacleLayers);
        }

        public static bool CanConnectMeleeHit(
            Transform attacker,
            Vector3 targetPosition,
            float maxHorizontalRange,
            float maxHeightDiff,
            float hitHalfAngle,
            float heightOffset,
            float obstructionRadius,
            LayerMask obstacleLayers)
        {
            if (attacker == null)
                return false;

            if (!IsWithinHeightDiff(attacker.position, targetPosition, maxHeightDiff))
                return false;

            if (HorizontalDistance(attacker.position, targetPosition) > maxHorizontalRange)
                return false;

            Vector3 toTarget = targetPosition - attacker.position;
            toTarget.y = 0f;

            Vector3 forward = attacker.forward;
            forward.y = 0f;

            if (toTarget.sqrMagnitude > 0.0001f && forward.sqrMagnitude > 0.0001f)
            {
                if (Vector3.Angle(forward, toTarget) > hitHalfAngle)
                    return false;
            }

            return HasUnobstructedPath(attacker.position, targetPosition, heightOffset, obstructionRadius, obstacleLayers);
        }
    }
}
