using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Interface entre a PlayerStateMachine e o Mecanim (3 Layers: Base, UpperBody, CombatAction).
    /// Controla pesos de camada e transições via CrossFadeInFixedTime sem conflitos de AnyState.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(PlayerMovement))]
    public class PlayerAnimator : MonoBehaviour
    {
        public const int BaseLayerIndex = 0;
        public const int UpperBodyLayerIndex = 1;
        public const int CombatActionLayerIndex = 2;

        public static readonly int LocomotionStateHash = Animator.StringToHash("Locomotion");
        public static readonly int IdleLookAroundStateHash = Animator.StringToHash("Idle_LookAround");
        public static readonly int IdleStateHash = Animator.StringToHash("Idle");
        public static readonly int JumpStateHash = Animator.StringToHash("Jump");
        public static readonly int DeathStateHash = Animator.StringToHash("Death");
        public static readonly int CollectObjectStateHash = Animator.StringToHash("Collect_Object");
        public static readonly int CollectObjectLoopStateHash = Animator.StringToHash("Collect_Object_Loop");
        public static readonly int CollectObjectExitStateHash = Animator.StringToHash("Collect_Object_Exit");
        public static readonly int EmptyStateHash = Animator.StringToHash("Empty");
        public static readonly int DrawSwordStateHash = Animator.StringToHash("DrawSword");
        public static readonly int SheatheSwordStateHash = Animator.StringToHash("SheatheSword");
        public static readonly int QuickAttackStateHash = Animator.StringToHash("QuickDrawAttack");
        public static readonly int ComboAttackStateHash = Animator.StringToHash("ComboAttack");

        private static readonly int AnimSpeedHash = Animator.StringToHash("AnimSpeed");
        private static readonly int MoveSpeedHash = Animator.StringToHash("MoveSpeed");

        [Header("Referências")]
        [SerializeField] private Animator animator;

        [Header("Velocidade e Blend")]
        [SerializeField] private float walkAnimSpeed = 1f;
        [SerializeField] private float sprintAnimSpeed = 1.12f;
        [SerializeField] private float speedBlendRate = 10f;
        [SerializeField] private float layerWeightBlendSpeed = 14f;
        [SerializeField, Min(0.01f)] private float accelDampTime = 0.12f;
        [SerializeField, Min(0.01f)] private float decelDampTime = 0.16f;

        [Header("Inatividade (Idle -> Look Around)")]
        [SerializeField, Min(2f)] private float inactivityLookAroundDelay = 7f;
        [SerializeField, Min(1f)] private float lookAroundClipDuration = 6.33f;

        public float InactivityLookAroundDelay => inactivityLookAroundDelay;
        public float LookAroundClipDuration => lookAroundClipDuration;

        private PlayerMovement _movement;
        private bool _drivenByStateMachine;
        private float _currentAnimSpeed = 1f;
        private float _lastNormalizedSpeed;
        private float _targetUpperWeight;
        private float _targetActionWeight;

        public Animator ActiveAnimator => animator;

        private void Awake()
        {
            _movement = GetComponent<PlayerMovement>();
            if (animator == null)
                animator = GetComponentInChildren<Animator>();
        }

        public void SetDrivenByStateMachine(bool driven) => _drivenByStateMachine = driven;

        public void SetAnimator(Animator newAnimator)
        {
            if (newAnimator != null)
                animator = newAnimator;
        }

        public void SetApplyRootMotion(bool enabled)
        {
            if (animator != null)
                animator.applyRootMotion = enabled;
        }

        public float GetBaseClipLength(int stateHash)
        {
            if (animator == null || animator.runtimeAnimatorController == null)
                return 0f;

            AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null && clips[i].name == "Collect_Object")
                    return clips[i].length;
            }
            return 0f;
        }

        public bool TryGetBaseStateNormalizedTime(int expectedStateHash, out float normalizedTime)
        {
            normalizedTime = 0f;
            if (animator == null || animator.IsInTransition(BaseLayerIndex))
                return false;

            AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(BaseLayerIndex);
            if (info.shortNameHash != expectedStateHash)
                return false;

            normalizedTime = info.normalizedTime;
            return true;
        }

        public void PlayLocomotion(bool isArmed)
        {
            if (animator == null) return;
            int targetHash = animator.HasState(BaseLayerIndex, LocomotionStateHash)
                ? LocomotionStateHash
                : IdleStateHash;
            animator.CrossFadeInFixedTime(targetHash, 0.12f, BaseLayerIndex);
        }

        public void PlayBaseState(int stateHash, float fadeDuration = 0.1f, float normalizedTimeOffset = 0f)
        {
            if (animator == null) return;
            if (animator.HasState(BaseLayerIndex, stateHash))
            {
                if (normalizedTimeOffset > 0f)
                {
                    float currentLen = animator.GetCurrentAnimatorStateInfo(BaseLayerIndex).length;
                    float normalizedFade = currentLen > 0.05f ? Mathf.Clamp01(fadeDuration / currentLen) : fadeDuration;
                    animator.CrossFade(stateHash, normalizedFade, BaseLayerIndex, normalizedTimeOffset);
                }
                else
                {
                    animator.CrossFadeInFixedTime(stateHash, fadeDuration, BaseLayerIndex);
                }
            }
        }

        public void PlayUpperBodyState(int stateHash, float fadeDuration = 0.08f, float normalizedTimeOffset = 0f)
        {
            if (animator == null) return;
            if (animator.layerCount > UpperBodyLayerIndex && animator.HasState(UpperBodyLayerIndex, stateHash))
            {
                _targetUpperWeight = 1f;
                animator.SetLayerWeight(UpperBodyLayerIndex, 1f);
                if (normalizedTimeOffset > 0f)
                    animator.CrossFade(stateHash, fadeDuration, UpperBodyLayerIndex, normalizedTimeOffset);
                else
                    animator.CrossFadeInFixedTime(stateHash, fadeDuration, UpperBodyLayerIndex);
            }
            else if (animator.HasState(BaseLayerIndex, stateHash))
            {
                if (normalizedTimeOffset > 0f)
                    animator.CrossFade(stateHash, fadeDuration, BaseLayerIndex, normalizedTimeOffset);
                else
                    animator.CrossFadeInFixedTime(stateHash, fadeDuration, BaseLayerIndex);
            }
        }

        public void ClearUpperBodyLayer()
        {
            _targetUpperWeight = 0f;
            if (animator != null && animator.layerCount > UpperBodyLayerIndex && animator.HasState(UpperBodyLayerIndex, EmptyStateHash))
            {
                animator.CrossFadeInFixedTime(EmptyStateHash, 0.12f, UpperBodyLayerIndex);
            }
        }

        public void PlayActionState(int stateHash, float fadeDuration = 0.06f, float normalizedTimeOffset = 0f)
        {
            if (animator == null) return;
            if (animator.layerCount > CombatActionLayerIndex && animator.HasState(CombatActionLayerIndex, stateHash))
            {
                _targetActionWeight = 1f;
                animator.SetLayerWeight(CombatActionLayerIndex, 1f);
                if (normalizedTimeOffset > 0f)
                    animator.CrossFade(stateHash, fadeDuration, CombatActionLayerIndex, normalizedTimeOffset);
                else
                    animator.CrossFadeInFixedTime(stateHash, fadeDuration, CombatActionLayerIndex);
            }
            else if (animator.HasState(BaseLayerIndex, stateHash))
            {
                if (normalizedTimeOffset > 0f)
                    animator.CrossFade(stateHash, fadeDuration, BaseLayerIndex, normalizedTimeOffset);
                else
                    animator.CrossFadeInFixedTime(stateHash, fadeDuration, BaseLayerIndex);
            }
        }

        public void ClearActionLayer()
        {
            _targetActionWeight = 0f;
            if (animator != null && animator.layerCount > CombatActionLayerIndex && animator.HasState(CombatActionLayerIndex, EmptyStateHash))
            {
                animator.CrossFadeInFixedTime(EmptyStateHash, 0.12f, CombatActionLayerIndex);
            }
        }

        public void ForceClearOverlayLayers()
        {
            _targetUpperWeight = 0f;
            _targetActionWeight = 0f;

            if (animator == null) return;

            if (animator.layerCount > UpperBodyLayerIndex)
            {
                animator.SetLayerWeight(UpperBodyLayerIndex, 0f);
                if (animator.HasState(UpperBodyLayerIndex, EmptyStateHash))
                    animator.Play(EmptyStateHash, UpperBodyLayerIndex, 0f);
            }

            if (animator.layerCount > CombatActionLayerIndex)
            {
                animator.SetLayerWeight(CombatActionLayerIndex, 0f);
                if (animator.HasState(CombatActionLayerIndex, EmptyStateHash))
                    animator.Play(EmptyStateHash, CombatActionLayerIndex, 0f);
            }
        }

        public void UpdateLocomotionParams(float normalizedSpeed, bool isArmed, bool isGrounded, bool isDead)
        {
            if (animator == null || Time.deltaTime <= 0f) return;

            float dampTime = normalizedSpeed >= _lastNormalizedSpeed ? accelDampTime : decelDampTime;
            _lastNormalizedSpeed = normalizedSpeed;
            animator.SetFloat(MoveSpeedHash, normalizedSpeed, dampTime, Time.deltaTime);

            float targetSpeed;
            if (_movement != null && _movement.IsSprinting)
            {
                targetSpeed = sprintAnimSpeed;
            }
            else if (normalizedSpeed > 0.05f && normalizedSpeed < 0.35f)
            {
                // Stride Speed Matching em velocidades reduzidas (ex: caminhando durante saque ou desacelerando)
                targetSpeed = Mathf.Lerp(0.78f, walkAnimSpeed, normalizedSpeed / 0.35f);
            }
            else
            {
                targetSpeed = walkAnimSpeed;
            }

            float blend = 1f - Mathf.Exp(-speedBlendRate * Time.deltaTime);
            _currentAnimSpeed = Mathf.Lerp(_currentAnimSpeed, targetSpeed, blend);
            animator.SetFloat(AnimSpeedHash, _currentAnimSpeed);

            BlendLayerWeight(UpperBodyLayerIndex, _targetUpperWeight);
            BlendLayerWeight(CombatActionLayerIndex, _targetActionWeight);
        }

        private void Update()
        {
            if (_drivenByStateMachine || animator == null || Time.deltaTime <= 0f)
                return;

            UpdateLocomotionParams(_movement.NormalizedSpeed, false, _movement.IsGroundedStable, false);
        }

        private void BlendLayerWeight(int layerIndex, float targetWeight)
        {
            if (animator.layerCount <= layerIndex)
                return;

            float current = animator.GetLayerWeight(layerIndex);
            if (Mathf.Approximately(current, targetWeight))
                return;

            float next = Mathf.MoveTowards(current, targetWeight, layerWeightBlendSpeed * Time.deltaTime);
            animator.SetLayerWeight(layerIndex, next);
        }
    }
}
