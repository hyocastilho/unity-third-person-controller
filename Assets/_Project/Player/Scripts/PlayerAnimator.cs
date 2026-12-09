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
        private float currentAnimSpeed = 1f;
        private float airborneTimer;

        private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
        private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
        private static readonly int AnimSpeedHash = Animator.StringToHash("AnimSpeed");

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            movement = GetComponent<PlayerMovement>();

            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }
        }

        private void Update()
        {
            if (animator == null || Time.deltaTime <= 0f) return;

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
