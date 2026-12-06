using UnityEngine;
using UnityEngine.InputSystem;

namespace PrototipoMove.Player
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMovement : MonoBehaviour
    {
        [Header("Referências")]
        [SerializeField] private Transform cameraTransform;

        [Header("Configurações de Movimento")]
        [SerializeField] private float moveSpeed = 5f;
        [SerializeField] private float sprintSpeed = 8.5f;
        [SerializeField] private float rotationSpeed = 12f;
        [SerializeField] private float jumpHeight = 1.2f;
        [SerializeField] private float gravity = -22f;

        private CharacterController controller;
        private Vector3 verticalVelocity;

        public bool IsSprinting { get; private set; }

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
        }

        private void Update()
        {
            Vector3 moveDirection = GetMoveDirection();
            bool hasMoveInput = moveDirection.sqrMagnitude > 0.01f;

            IsSprinting = Keyboard.current != null
                && Keyboard.current.leftShiftKey.isPressed
                && hasMoveInput
                && controller.isGrounded;

            float currentSpeed = IsSprinting ? sprintSpeed : moveSpeed;

            HandleRotation(moveDirection);
            HandleGravityAndJump();

            Vector3 finalVelocity = (moveDirection * currentSpeed) + verticalVelocity;
            controller.Move(finalVelocity * Time.deltaTime);
        }

        private Vector3 GetMoveDirection()
        {
            // Se o teclado desconectar, apenas zera o input — a gravidade continua rodando normalmente
            if (Keyboard.current == null) return Vector3.zero;

            float x = 0f;
            float z = 0f;

            if (Keyboard.current.dKey.isPressed) x += 1f;
            if (Keyboard.current.aKey.isPressed) x -= 1f;
            if (Keyboard.current.wKey.isPressed) z += 1f;
            if (Keyboard.current.sKey.isPressed) z -= 1f;

            if (cameraTransform != null)
            {
                Vector3 camForward = cameraTransform.forward;
                Vector3 camRight = cameraTransform.right;
                camForward.y = 0f;
                camRight.y = 0f;
                camForward.Normalize();
                camRight.Normalize();

                return (camForward * z + camRight * x).normalized;
            }

            return new Vector3(x, 0f, z).normalized;
        }

        private void HandleRotation(Vector3 direction)
        {
            if (direction.sqrMagnitude <= 0.01f) return;

            Quaternion targetRotation = Quaternion.LookRotation(direction);
            float t = 1f - Mathf.Exp(-rotationSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, t);
        }

        private void HandleGravityAndJump()
        {
            // Evita "grudar" no teto se bater a cabeça durante um pulo
            if ((controller.collisionFlags & CollisionFlags.Above) != 0 && verticalVelocity.y > 0f)
            {
                verticalVelocity.y = 0f;
            }

            if (controller.isGrounded && verticalVelocity.y < 0f)
            {
                verticalVelocity.y = -2f;
            }

            // Mathf.Abs protege contra NaN caso alguém digite gravidade positiva no Inspector
            float gravityMagnitude = Mathf.Abs(gravity);

            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame && controller.isGrounded)
            {
                verticalVelocity.y = Mathf.Sqrt(jumpHeight * 2f * gravityMagnitude);
            }

            verticalVelocity.y -= gravityMagnitude * Time.deltaTime;
        }
    }
}