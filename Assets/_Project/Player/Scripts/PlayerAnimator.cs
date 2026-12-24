using UnityEngine;

namespace PrototipoMove.Player
{
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(PlayerMovement))]
    public class PlayerAnimator : MonoBehaviour
    {
        [Header("Referências")]
        [SerializeField] private Animator animator;

        [Header("Velocidade da Animação")]
        [SerializeField] private float walkAnimSpeed = 1f;
        [SerializeField] private float sprintAnimSpeed = 1.4f;
        [SerializeField] private float speedBlendRate = 10f;

        [Header("Estabilização de Estado")]
        [SerializeField, Min(0f)] private float airborneGraceTime = 0.12f;

        private CharacterController controller;
        private PlayerMovement movement;
        private PlayerVitals vitals;
        private float currentAnimSpeed = 1f;
        private float airborneTimer;

        private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
        private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
        private static readonly int AnimSpeedHash = Animator.StringToHash("AnimSpeed");
        private static readonly int IsDeadHash = Animator.StringToHash("IsDead");
        private static readonly int IsWeaponDrawnHash = Animator.StringToHash("IsWeaponDrawn");
        private static readonly int DrawSwordHash = Animator.StringToHash("DrawSword");
        private static readonly int QuickDrawAttackHash = Animator.StringToHash("QuickDrawAttack");

        public void SetAnimator(Animator newAnimator)
        {
            if (newAnimator != null)
                animator = newAnimator;
        }

        public void SetWeaponDrawn(bool isDrawn)
        {
            if (animator != null)
                animator.SetBool(IsWeaponDrawnHash, isDrawn);
        }

        public void TriggerDrawSword()
        {
            if (animator != null)
                animator.SetTrigger(DrawSwordHash);
        }

        public void TriggerQuickDrawAttack()
        {
            if (animator != null)
                animator.SetTrigger(QuickDrawAttackHash);
        }

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            movement = GetComponent<PlayerMovement>();
            vitals = GetComponent<PlayerVitals>();

            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }
        }

        private void Update()
        {
            if (animator == null || Time.deltaTime <= 0f) return;

            bool isDead = vitals != null && vitals.IsDead;
            animator.SetBool(IsDeadHash, isDead);

            if (isDead)
            {
                animator.SetBool(IsMovingHash, false);
                animator.SetBool(IsGroundedHash, controller.isGrounded);
                return;
            }

            if (controller.isGrounded)
            {
                airborneTimer = 0f;
            }
            else
            {
                airborneTimer += Time.deltaTime;
            }

            bool animGrounded = controller.isGrounded || (!movement.IsAirborneFromJump && airborneTimer < airborneGraceTime);
            bool isMoving = movement.HorizontalSpeed > 0.1f;

            float targetAnimSpeed = movement.IsSprinting ? sprintAnimSpeed : walkAnimSpeed;
            float blend = 1f - Mathf.Exp(-speedBlendRate * Time.deltaTime);
            currentAnimSpeed = Mathf.Lerp(currentAnimSpeed, targetAnimSpeed, blend);

            animator.SetBool(IsMovingHash, isMoving);
            animator.SetBool(IsGroundedHash, animGrounded);
            animator.SetFloat(AnimSpeedHash, currentAnimSpeed);
        }
    }
}
