using PrototipoMove.Core;
using UnityEngine;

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
        private InputManager inputManager;
        private GameStateManager gameStateManager;
        private bool isInputSubscribed;
        private bool jumpRequested;

        public bool IsSprinting { get; private set; }

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
        }

        private void OnEnable()
        {
            TrySubscribeInput();
        }

        private void Start()
        {
            TrySubscribeInput();
        }

        private void OnDisable()
        {
            UnsubscribeInput();
            jumpRequested = false;
            IsSprinting = false;
        }

        private void Update()
        {
            if (Time.deltaTime <= 0f || (gameStateManager != null && gameStateManager.CurrentState != GameState.Gameplay))
            {
                jumpRequested = false;
                IsSprinting = false;
                return;
            }

            Vector3 moveDirection = GetMoveDirection();
            bool hasMoveInput = moveDirection.sqrMagnitude > 0.01f;

            IsSprinting = inputManager != null
                && inputManager.IsSprintPressed
                && hasMoveInput
                && controller.isGrounded;

            float currentSpeed = IsSprinting ? sprintSpeed : moveSpeed;

            HandleRotation(moveDirection);
            HandleGravityAndJump();

            Vector3 finalVelocity = (moveDirection * currentSpeed) + verticalVelocity;
            controller.Move(finalVelocity * Time.deltaTime);
        }

        private void TrySubscribeInput()
        {
            if (isInputSubscribed || GameCore.Instance == null)
                return;

            inputManager = GameCore.Instance.Input;
            gameStateManager = GameCore.Instance.GameState;

            if (inputManager == null)
                return;

            inputManager.OnJumpPerformed += HandleJumpInput;
            isInputSubscribed = true;
        }

        private void UnsubscribeInput()
        {
            if (!isInputSubscribed)
                return;

            if (inputManager != null)
                inputManager.OnJumpPerformed -= HandleJumpInput;

            isInputSubscribed = false;
        }

        private void HandleJumpInput()
        {
            if (gameStateManager != null && gameStateManager.CurrentState != GameState.Gameplay)
                return;

            jumpRequested = true;
        }

        private Vector3 GetMoveDirection()
        {
            Vector2 moveInput = inputManager != null ? inputManager.MoveInput : Vector2.zero;
            if (moveInput.sqrMagnitude <= 0.0001f)
                return Vector3.zero;

            if (cameraTransform != null)
            {
                Vector3 camForward = cameraTransform.forward;
                Vector3 camRight = cameraTransform.right;
                camForward.y = 0f;
                camRight.y = 0f;
                camForward.Normalize();
                camRight.Normalize();

                Vector3 worldMove = camForward * moveInput.y + camRight * moveInput.x;
                return worldMove.sqrMagnitude > 1f ? worldMove.normalized : worldMove;
            }

            Vector3 rawMove = new Vector3(moveInput.x, 0f, moveInput.y);
            return rawMove.sqrMagnitude > 1f ? rawMove.normalized : rawMove;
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

            bool consumeJump = jumpRequested;
            jumpRequested = false;

            if (consumeJump && controller.isGrounded)
            {
                verticalVelocity.y = Mathf.Sqrt(jumpHeight * 2f * gravityMagnitude);
            }

            verticalVelocity.y -= gravityMagnitude * Time.deltaTime;
        }
    }
}
