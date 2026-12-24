using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Sensor espacial zero-GC para detectar presença, distância e linha de visão de inimigos vivos.
    /// Alimenta o estado de contexto de combate (InCombat vs OutOfCombat) e a elegibilidade do QuickDrawAttack.
    /// </summary>
    public sealed class PlayerCombatSensor
    {
        private const int MaxDetectedColliders = 16;
        private const float ScanInterval = 0.10f;

        private readonly Transform _owner;
        private readonly PlayerCombatConfig _config;
        private readonly Collider[] _overlapBuffer = new Collider[MaxDetectedColliders];

        private float _scanTimer;
        private float _combatExitTimer;

        public bool IsInCombat { get; private set; }
        public Transform NearestEnemy { get; private set; }
        public float NearestEnemyDistance { get; private set; } = float.PositiveInfinity;
        public bool HasEnemyInQuickDrawRange { get; private set; }

        public PlayerCombatSensor(Transform owner, PlayerCombatConfig config)
        {
            _owner = owner;
            _config = config;
        }

        public void Tick(float deltaTime)
        {
            if (_owner == null || deltaTime <= 0f)
                return;

            _scanTimer -= deltaTime;
            if (_scanTimer <= 0f)
            {
                _scanTimer = ScanInterval;
                ScanEnemies();
            }

            if (NearestEnemy != null)
            {
                IsInCombat = true;
                _combatExitTimer = _config != null ? _config.combatExitDelay : 3.5f;
            }
            else if (IsInCombat)
            {
                _combatExitTimer -= deltaTime;
                if (_combatExitTimer <= 0f)
                {
                    IsInCombat = false;
                }
            }
        }

        public void RefreshNow()
        {
            _scanTimer = ScanInterval;
            ScanEnemies();
            if (NearestEnemy != null)
            {
                IsInCombat = true;
                _combatExitTimer = _config != null ? _config.combatExitDelay : 3.5f;
            }
        }

        private void ScanEnemies()
        {
            NearestEnemy = null;
            NearestEnemyDistance = float.PositiveInfinity;
            HasEnemyInQuickDrawRange = false;

            if (_owner == null)
                return;

            float awarenessRadius = _config != null ? _config.combatAwarenessRadius : 8.5f;
            float quickDrawRange = _config != null ? _config.quickDrawEngageRange : 3.8f;
            float maxHeightDiff = _config != null ? _config.maxVerticalEngageDiff : 1.6f;
            float eyeHeight = _config != null ? _config.sensorEyeHeight : 1.05f;
            LayerMask enemyMask = _config != null ? _config.enemyLayers : (LayerMask)(1 << 8);
            LayerMask obstacleMask = _config != null ? _config.obstacleLayers : (LayerMask)(1 << 6);

            Vector3 origin = _owner.position;
            int hitCount = Physics.OverlapSphereNonAlloc(
                origin,
                awarenessRadius,
                _overlapBuffer,
                enemyMask,
                QueryTriggerInteraction.Ignore);

            Transform bestTarget = null;
            float bestDist = float.PositiveInfinity;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null)
                    continue;

                IDamageable damageable = col.GetComponentInParent<IDamageable>();
                if (damageable == null || damageable.IsDead)
                    continue;

                Transform candidate = (damageable as Component)?.transform ?? col.transform;
                if (candidate == _owner || candidate.IsChildOf(_owner))
                    continue;

                float dist = CombatValidationUtility.HorizontalDistance(origin, candidate.position);
                if (dist >= bestDist)
                    continue;

                if (!CombatValidationUtility.HasLineOfSight(origin, candidate.position, maxHeightDiff, eyeHeight, obstacleMask))
                    continue;

                bestDist = dist;
                bestTarget = candidate;
            }

            NearestEnemy = bestTarget;
            NearestEnemyDistance = bestDist;
            HasEnemyInQuickDrawRange = bestTarget != null && bestDist <= quickDrawRange;
        }
    }
}
