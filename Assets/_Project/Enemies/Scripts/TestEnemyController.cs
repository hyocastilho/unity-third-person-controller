using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.Enemies
{
    /// <summary>
    /// Controlador enxuto de inimigo de teste (Idle, Chase, Attack, ReturnHome) integrado ao GameState e IDamageable.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class TestEnemyController : MonoBehaviour
    {
        private enum EnemyState
        {
            Idle,
            Chase,
            Attack,
            ReturnHome
        }

        [Header("Configuração e Referências")]
        [SerializeField] private EnemyConfig config;
        [SerializeField] private Animator animator;

        private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
        private static readonly int AttackHash = Animator.StringToHash("Attack");

        private CharacterController _controller;
        private Vector3 _homePosition;
        private Quaternion _homeRotation;
        private Vector3 _verticalVelocity;
        private EnemyState _state = EnemyState.Idle;
        private float _attackCooldownTimer;
        private float _attackTimer;
        private float _timeSinceLastSight;
        private bool _hasDealtDamageThisSwing;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (animator == null)
                animator = GetComponentInChildren<Animator>();
        }

        private void Start()
        {
            _homePosition = transform.position;
            _homeRotation = transform.rotation;
        }

        private void Update()
        {
            if (Time.deltaTime <= 0f || config == null)
                return;

            GameCore core = GameCore.Instance;
            if (core != null && core.GameState != null && core.GameState.CurrentState != GameState.Gameplay)
            {
                SetMovingAnim(false);
                return;
            }

            _attackCooldownTimer = Mathf.Max(0f, _attackCooldownTimer - Time.deltaTime);

            IPlayerVitalsProvider target = ActivePlayerRegistry.Current;
            Vector3 horizontalMove = EvaluateStateAndMovement(target);

            ApplyGravity();
            _controller.Move((horizontalMove + _verticalVelocity) * Time.deltaTime);
            SetMovingAnim(horizontalMove.sqrMagnitude > 0.01f);
        }

        private Vector3 EvaluateStateAndMovement(IPlayerVitalsProvider target)
        {
            if (_state == EnemyState.Attack)
                return UpdateAttackState(target);

            if (target == null || target.IsDead)
                return UpdateReturnOrIdle(allowReengage: false, target: null);

            float distToTarget = CombatValidationUtility.HorizontalDistance(transform.position, target.Transform.position);
            float distFromHome = CombatValidationUtility.HorizontalDistance(transform.position, _homePosition);

            if (distFromHome > config.LeashRange && _state != EnemyState.Idle)
            {
                _state = EnemyState.ReturnHome;
            }

            switch (_state)
            {
                case EnemyState.ReturnHome:
                {
                    bool canReengage = distToTarget <= config.DetectionRange
                                       && distFromHome <= config.LeashRange * 0.7f
                                       && HasSightToTarget(target, config.MaxDetectionHeightDiff);
                    return UpdateReturnOrIdle(allowReengage: canReengage, target: target);
                }

                case EnemyState.Idle:
                {
                    if (distToTarget <= config.DetectionRange
                        && distFromHome <= config.LeashRange
                        && HasSightToTarget(target, config.MaxDetectionHeightDiff))
                    {
                        _timeSinceLastSight = 0f;
                        _state = EnemyState.Chase;
                        return UpdateChaseState(target, distToTarget);
                    }

                    RotateTowards(_homeRotation);
                    return Vector3.zero;
                }

                case EnemyState.Chase:
                default:
                    return UpdateChaseState(target, distToTarget);
            }
        }

        private Vector3 UpdateChaseState(IPlayerVitalsProvider target, float distToTarget)
        {
            bool hasSight = HasSightToTarget(target, config.MaxDetectionHeightDiff);
            if (hasSight)
                _timeSinceLastSight = 0f;
            else
                _timeSinceLastSight += Time.deltaTime;

            if (_timeSinceLastSight >= config.LoseSightTimeout)
            {
                _state = EnemyState.ReturnHome;
                return Vector3.zero;
            }

            Vector3 toTarget = target.Transform.position - transform.position;
            toTarget.y = 0f;

            if (distToTarget <= config.AttackRange)
            {
                RotateTowardsDirection(toTarget);

                if (HasSightToTarget(target, config.MaxAttackHeightDiff))
                {
                    if (_attackCooldownTimer <= 0f)
                        BeginAttack();
                }

                return Vector3.zero;
            }

            if (toTarget.sqrMagnitude <= 0.0001f)
                return Vector3.zero;

            Vector3 moveDir = toTarget.normalized;
            RotateTowardsDirection(moveDir);
            return moveDir * config.MoveSpeed;
        }

        private Vector3 UpdateAttackState(IPlayerVitalsProvider target)
        {
            _attackTimer += Time.deltaTime;

            if (target != null && !target.IsDead)
            {
                Vector3 toTarget = target.Transform.position - transform.position;
                toTarget.y = 0f;
                RotateTowardsDirection(toTarget);

                if (!_hasDealtDamageThisSwing && _attackTimer >= config.AttackHitDelay)
                {
                    _hasDealtDamageThisSwing = true;
                    if (CombatValidationUtility.CanConnectMeleeHit(
                            transform,
                            target.Transform.position,
                            config.AttackRange + config.AttackHitRangeBuffer,
                            config.MaxAttackHeightDiff,
                            config.AttackHitHalfAngle,
                            config.LosHeightOffset,
                            config.MeleeObstructionRadius,
                            config.ObstacleLayers))
                    {
                        target.ApplyDamage(config.AttackDamage);
                    }
                }
            }

            if (_attackTimer >= config.AttackDuration)
            {
                _attackCooldownTimer = config.AttackCooldown;
                bool canKeepChasing = target != null && !target.IsDead && HasSightToTarget(target, config.MaxDetectionHeightDiff);
                _state = canKeepChasing ? EnemyState.Chase : EnemyState.ReturnHome;
            }

            return Vector3.zero;
        }

        private Vector3 UpdateReturnOrIdle(bool allowReengage, IPlayerVitalsProvider target)
        {
            if (allowReengage && target != null)
            {
                _timeSinceLastSight = 0f;
                _state = EnemyState.Chase;
                return UpdateChaseState(target, CombatValidationUtility.HorizontalDistance(transform.position, target.Transform.position));
            }

            Vector3 toHome = _homePosition - transform.position;
            toHome.y = 0f;

            if (toHome.sqrMagnitude > 0.0625f)
            {
                _state = EnemyState.ReturnHome;
                Vector3 dir = toHome.normalized;
                RotateTowardsDirection(dir);
                return dir * config.MoveSpeed;
            }

            _state = EnemyState.Idle;
            RotateTowards(_homeRotation);
            return Vector3.zero;
        }

        private void BeginAttack()
        {
            _state = EnemyState.Attack;
            _attackTimer = 0f;
            _hasDealtDamageThisSwing = false;

            if (animator != null)
                animator.SetTrigger(AttackHash);
        }

        private void ApplyGravity()
        {
            if (_controller.isGrounded && _verticalVelocity.y < 0f)
                _verticalVelocity.y = -2f;

            _verticalVelocity.y -= Mathf.Abs(config.Gravity) * Time.deltaTime;
        }

        private void RotateTowardsDirection(Vector3 direction)
        {
            if (direction.sqrMagnitude <= 0.0001f)
                return;

            RotateTowards(Quaternion.LookRotation(direction));
        }

        private void RotateTowards(Quaternion targetRotation)
        {
            float t = 1f - Mathf.Exp(-config.RotationSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, t);
        }

        private void SetMovingAnim(bool isMoving)
        {
            if (animator != null)
                animator.SetBool(IsMovingHash, isMoving);
        }

        private bool HasSightToTarget(IPlayerVitalsProvider target, float maxHeightDiff)
        {
            if (target == null || config == null)
                return false;

            return CombatValidationUtility.HasLineOfSight(
                transform.position,
                target.Transform.position,
                maxHeightDiff,
                config.LosHeightOffset,
                config.ObstacleLayers);
        }
    }
}
