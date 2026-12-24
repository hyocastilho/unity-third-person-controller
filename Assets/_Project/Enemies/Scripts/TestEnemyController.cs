using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.Enemies
{
    /// <summary>
    /// Controlador de inimigo integrado ao GameState e IDamageable,
    /// com espaçamento corporal anti-atravessamento (Personal Space) e reação física a golpes (Hit Stagger / Knockback).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class TestEnemyController : MonoBehaviour, IDamageable
    {
        private enum EnemyState
        {
            Idle,
            Chase,
            Attack,
            Stagger,
            ReturnHome,
            Dead
        }

        [Header("Configuração e Referências")]
        [SerializeField] private EnemyConfig config;
        [SerializeField] private Animator animator;
        [SerializeField, Min(1)] private int maxHealth = 100;

        [Header("Espaçamento Corporal e Impacto")]
        [SerializeField, Min(0.85f)] private float minCombatSeparation = 1.25f;
        [SerializeField, Min(0.75f)] private float hardBodySeparation = 1.05f;
        [SerializeField, Min(0.05f)] private float hitStaggerDuration = 0.28f;
        [SerializeField, Min(0f)] private float hitKnockbackSpeed = 3.4f;

        private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int IdleStateHash = Animator.StringToHash("Idle");
        private static readonly int DeathStateHash = Animator.StringToHash("Death");

        private CharacterController _controller;
        private Vector3 _homePosition;
        private Quaternion _homeRotation;
        private Vector3 _verticalVelocity;
        private Vector3 _knockbackVelocity;
        private EnemyState _state = EnemyState.Idle;
        private int _currentHealth;
        private float _attackCooldownTimer;
        private float _attackTimer;
        private float _staggerTimer;
        private float _deathTimer;
        private float _timeSinceLastSight;
        private bool _hasDealtDamageThisSwing;

        public bool IsDead => _currentHealth <= 0;

        private void Awake()
        {
            _currentHealth = maxHealth;
            _controller = GetComponent<CharacterController>();
            if (animator == null)
                animator = GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.applyRootMotion = false;
                animator.fireEvents = false;
            }
        }

        private void Start()
        {
            _homePosition = transform.position;
            _homeRotation = transform.rotation;
        }

        public void ApplyDamage(int amount)
        {
            if (amount <= 0 || IsDead)
                return;

            _currentHealth = Mathf.Max(0, _currentHealth - amount);
            if (_currentHealth <= 0)
            {
                _state = EnemyState.Dead;
                _deathTimer = 0f;
                SetMovingAnim(false);
                if (_controller != null)
                    _controller.enabled = false;

                if (animator != null)
                {
                    animator.ResetTrigger(AttackHash);
                    if (animator.HasState(0, DeathStateHash))
                        animator.CrossFadeInFixedTime(DeathStateHash, 0.1f, 0);
                }
                return;
            }

            // Hit Stagger + Knockback para feedback imediato de impacto
            _state = EnemyState.Stagger;
            _staggerTimer = hitStaggerDuration;
            _hasDealtDamageThisSwing = true;
            _attackCooldownTimer = Mathf.Max(_attackCooldownTimer, 0.45f);

            if (animator != null)
            {
                animator.ResetTrigger(AttackHash);
                animator.SetBool(IsMovingHash, false);
                if (animator.HasState(0, IdleStateHash))
                    animator.CrossFadeInFixedTime(IdleStateHash, 0.1f, 0);
            }

            IPlayerVitalsProvider player = ActivePlayerRegistry.Current;
            if (player != null)
            {
                Vector3 away = transform.position - player.Transform.position;
                away.y = 0f;
                _knockbackVelocity = (away.sqrMagnitude > 0.001f ? away.normalized : -transform.forward) * hitKnockbackSpeed;
            }
            else
            {
                _knockbackVelocity = -transform.forward * hitKnockbackSpeed;
            }
        }

        private void Update()
        {
            if (Time.deltaTime <= 0f || config == null)
                return;

            if (IsDead)
            {
                if (config.DeathDespawnDelay > 0f)
                {
                    _deathTimer += Time.deltaTime;
                    if (_deathTimer >= config.DeathDespawnDelay)
                        gameObject.SetActive(false);
                }
                return;
            }

            GameCore core = GameCore.Instance;
            if (core != null && core.GameState != null && core.GameState.CurrentState != GameState.Gameplay)
            {
                SetMovingAnim(false);
                return;
            }

            // Garante que a malha filha nunca acumule offset local fora do CharacterController
            if (animator != null && animator.transform != transform)
            {
                Vector3 localPos = animator.transform.localPosition;
                if (localPos.x != 0f || localPos.z != 0f)
                    animator.transform.localPosition = new Vector3(0f, localPos.y, 0f);
            }

            _attackCooldownTimer = Mathf.Max(0f, _attackCooldownTimer - Time.deltaTime);

            IPlayerVitalsProvider target = ActivePlayerRegistry.Current;
            Vector3 horizontalMove = EvaluateStateAndMovement(target);

            ApplyGravity();
            _controller.Move((horizontalMove + _verticalVelocity) * Time.deltaTime);

            bool animMoving = _state != EnemyState.Stagger && _state != EnemyState.Attack && horizontalMove.sqrMagnitude > 0.04f;
            SetMovingAnim(animMoving);
        }

        private Vector3 EvaluateStateAndMovement(IPlayerVitalsProvider target)
        {
            if (_state == EnemyState.Stagger)
            {
                _staggerTimer -= Time.deltaTime;
                _knockbackVelocity = Vector3.Lerp(_knockbackVelocity, Vector3.zero, 1f - Mathf.Exp(-10f * Time.deltaTime));
                if (_staggerTimer <= 0f)
                {
                    _state = (target != null && !target.IsDead) ? EnemyState.Chase : EnemyState.ReturnHome;
                }
                return _knockbackVelocity;
            }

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
            Vector3 dirToTarget = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : transform.forward;
            RotateTowardsDirection(dirToTarget);

            float stopDist = Mathf.Max(minCombatSeparation, config.AttackRange * 0.85f);

            if (distToTarget <= config.AttackRange)
            {
                if (HasSightToTarget(target, config.MaxAttackHeightDiff) && _attackCooldownTimer <= 0f)
                {
                    BeginAttack();
                }
                return Vector3.zero;
            }

            if (distToTarget <= stopDist)
                return Vector3.zero;

            return dirToTarget * config.MoveSpeed;
        }

        private Vector3 UpdateAttackState(IPlayerVitalsProvider target)
        {
            _attackTimer += Time.deltaTime;

            if (target != null && !target.IsDead)
            {
                Vector3 toTarget = target.Transform.position - transform.position;
                toTarget.y = 0f;
                if (_attackTimer < config.AttackHitDelay)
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
            return CombatValidationUtility.HasLineOfSight(
                transform.position,
                target.Transform.position,
                maxHeightDiff,
                config.LosHeightOffset,
                config.ObstacleLayers);
        }
    }
}
