using UnityEngine;

namespace PrototipoMove.Enemies
{
    /// <summary>
    /// Configuração de movimentação, alcance e combate para inimigos de teste na graybox.
    /// </summary>
    [CreateAssetMenu(fileName = "EnemyConfig", menuName = "PrototipoMove/Enemies/Enemy Config")]
    public class EnemyConfig : ScriptableObject
    {
        [Header("Movimentação")]
        [SerializeField, Min(0.1f)] private float moveSpeed = 3.5f;
        [SerializeField, Min(1f)] private float rotationSpeed = 10f;
        [SerializeField] private float gravity = -22f;

        [Header("Detecção e Alcance")]
        [SerializeField, Min(0.5f)] private float detectionRange = 6.5f;
        [SerializeField, Min(0.5f)] private float leashRange = 7f;
        [SerializeField, Min(0.5f)] private float attackRange = 1.9f;
        [SerializeField, Min(0f)] private float attackHitRangeBuffer = 0.55f;

        [Header("Combate")]
        [SerializeField, Min(1)] private int attackDamage = 15;
        [SerializeField, Min(0.2f)] private float attackCooldown = 1.8f;
        [SerializeField, Min(0.05f)] private float attackHitDelay = 0.55f;
        [SerializeField, Min(0.2f)] private float attackDuration = 1.35f;

        public float MoveSpeed => moveSpeed;
        public float RotationSpeed => rotationSpeed;
        public float Gravity => gravity;
        public float DetectionRange => detectionRange;
        public float LeashRange => leashRange;
        public float AttackRange => attackRange;
        public float AttackHitRangeBuffer => attackHitRangeBuffer;
        public int AttackDamage => attackDamage;
        public float AttackCooldown => attackCooldown;
        public float AttackHitDelay => attackHitDelay;
        public float AttackDuration => attackDuration;

        private void OnValidate()
        {
            if (attackDuration < attackHitDelay + 0.1f)
                attackDuration = attackHitDelay + 0.1f;

            if (leashRange < attackRange)
                leashRange = attackRange;
        }
    }
}
