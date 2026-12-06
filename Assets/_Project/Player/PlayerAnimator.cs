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

        private CharacterController controller;
        private PlayerMovement movement;
        private float currentAnimSpeed = 1f;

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
            if (animator == null) return;

            Vector3 horizontalVelocity = new Vector3(controller.velocity.x, 0f, controller.velocity.z);
            bool isMoving = horizontalVelocity.sqrMagnitude > 0.01f;

            float targetAnimSpeed = movement.IsSprinting ? sprintAnimSpeed : walkAnimSpeed;
            currentAnimSpeed = Mathf.Lerp(currentAnimSpeed, targetAnimSpeed, speedBlendRate * Time.deltaTime);

            animator.SetBool(IsMovingHash, isMoving);
            animator.SetBool(IsGroundedHash, controller.isGrounded);
            animator.SetFloat(AnimSpeedHash, currentAnimSpeed);
        }
    }
}