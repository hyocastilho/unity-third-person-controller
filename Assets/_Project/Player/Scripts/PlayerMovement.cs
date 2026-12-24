using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.Player
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMovement : MonoBehaviour, ICameraFollowTarget
    {
        [Header("Configuração de Dados")]
        [SerializeField] private PlayerMovementConfig config;

        [Header("Referências")]
        [SerializeField] private Transform cameraTransform;

        [Header("Fallback Local (usado apenas se Config estiver vazio)")]
        [SerializeField] private float moveSpeed = 5f;
        [SerializeField] private float sprintSpeed = 8.5f;
        [SerializeField] private float rotationSpeed = 12f;
        [SerializeField] private float jumpHeight = 1.2f;
        [SerializeField] private float gravity = -22f;

        [Header("Game Feel")]
        [SerializeField, Min(1f)] private float groundAcceleration = 16f;
        [SerializeField, Min(1f)] private float groundDeceleration = 20f;
        [SerializeField, Min(1f)] private float airAcceleration = 8f;
        [SerializeField, Min(0f)] private float coyoteTime = 0.10f;
        [SerializeField, Min(0f)] private float jumpBufferTime = 0.12f;

        private CharacterController controller;
        private PlayerVitals vitals;
        private PlayerMovementSensors sensors;
        private Vector3 currentHorizontalVelocity;
        private Vector3 verticalVelocity;
        private InputManager inputManager;
        private GameStateManager gameStateManager;
        private bool isInputSubscribed;
        private float coyoteTimer;
        private float jumpBufferTimer;

        private bool _drivenByStateMachine;
        private float _airborneGraceTimer;

        public bool IsSprinting { get; private set; }
        public float HorizontalSpeed => currentHorizontalVelocity.magnitude;
        public float NormalizedSpeed => sprintSpeed > 0.01f ? Mathf.Clamp01(HorizontalSpeed / sprintSpeed) : 0f;
        public float VerticalSpeed => verticalVelocity.y;
        public bool IsAirborneFromJump { get; private set; }
        public bool IsGroundedStable => (sensors != null ? sensors.IsGrounded : (controller != null && controller.isGrounded))
            || (!IsAirborneFromJump && _airborneGraceTimer < 0.12f);
        public bool CanJump => coyoteTimer > 0f;

        public void SetDrivenByStateMachine(bool driven)
        {
            _drivenByStateMachine = driven;
        }

        public void ExecuteJump()
        {
            float gravityMagnitude = Mathf.Abs(gravity);
            verticalVelocity.y = Mathf.Sqrt(jumpHeight * 2f * gravityMagnitude);
            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
            IsAirborneFromJump = true;
            _airborneGraceTimer = 1f;
        }

        public void TickDeadGravity(float dt)
        {
            currentHorizontalVelocity = Vector3.zero;
            IsSprinting = false;
            if (!controller.isGrounded)
            {
                verticalVelocity.y -= Mathf.Abs(gravity) * dt;
                controller.Move(verticalVelocity * dt);
            }
        }

        public void AddExternalHorizontalImpulse(Vector3 velocity, float dt)
        {
            if (controller != null && controller.enabled)
            {
                controller.Move(velocity * dt);
            }
        }

        public void TickMovement(float dt, float speedMultiplier, bool allowRotation, bool allowSprint, Vector3 externalHorizontalVelocity = default)
        {
            sensors?.SampleSensors();
            Vector3 moveDirection = GetMoveDirection();
            bool hasMoveInput = moveDirection.sqrMagnitude > 0.0001f;
            bool groundedForMove = controller.isGrounded || (sensors != null && sensors.IsGrounded && !IsAirborneFromJump);

            IsSprinting = allowSprint
                && inputManager != null
                && inputManager.IsSprintPressed
                && hasMoveInput
                && groundedForMove;

            float baseSpeed = IsSprinting ? sprintSpeed : moveSpeed;
            Vector3 targetHorizontalVelocity = moveDirection * (baseSpeed * Mathf.Clamp01(speedMultiplier));

            float accelRate = groundedForMove
                ? (hasMoveInput ? groundAcceleration : groundDeceleration)
                : airAcceleration;

            float blend = 1f - Mathf.Exp(-accelRate * dt);
            currentHorizontalVelocity = Vector3.Lerp(currentHorizontalVelocity, targetHorizontalVelocity, blend);

            if (!hasMoveInput && currentHorizontalVelocity.sqrMagnitude < 0.0004f)
                currentHorizontalVelocity = Vector3.zero;

            if (allowRotation)
                HandleRotation(moveDirection, dt);

            UpdateVerticalPhysics(dt, consumeBufferedJump: false);
            controller.Move((currentHorizontalVelocity + externalHorizontalVelocity + verticalVelocity) * dt);
        }

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            vitals = GetComponent<PlayerVitals>();
            sensors = GetComponent<PlayerMovementSensors>();
            ApplyConfigIfAssigned();
        }

        private void OnEnable()
        {
            TrySubscribeInput();
        }

        private void Start()
        {
            TrySubscribeInput();
            if (cameraTransform == null && UnityEngine.Camera.main != null)
                cameraTransform = UnityEngine.Camera.main.transform;
        }

        private void ApplyConfigIfAssigned()
        {
            if (config == null)
                return;

            moveSpeed = config.moveSpeed;
            sprintSpeed = config.sprintSpeed;
            rotationSpeed = config.rotationSpeed;
            jumpHeight = config.jumpHeight;
            gravity = config.gravity;
            groundAcceleration = config.groundAcceleration;
            groundDeceleration = config.groundDeceleration;
            airAcceleration = config.airAcceleration;
            coyoteTime = config.coyoteTime;
            jumpBufferTime = config.jumpBufferTime;
        }

        private void OnDisable()
        {
            UnsubscribeInput();
            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
            IsAirborneFromJump = false;
            IsSprinting = false;
        }

        private void Update()
        {
            if (_drivenByStateMachine || Time.deltaTime <= 0f)
                return;

            if (vitals != null && vitals.IsDead)
            {
                currentHorizontalVelocity = Vector3.zero;
                jumpBufferTimer = 0f;
                coyoteTimer = 0f;
                IsAirborneFromJump = false;
                IsSprinting = false;

                if (!controller.isGrounded)
                {
                    float gravityMagnitude = Mathf.Abs(gravity);
                    verticalVelocity.y -= gravityMagnitude * Time.deltaTime;
                    controller.Move(verticalVelocity * Time.deltaTime);
                }

                return;
            }

            if (gameStateManager != null && gameStateManager.CurrentState != GameState.Gameplay)
            {
                jumpBufferTimer = 0f;
                IsSprinting = false;
                return;
            }

            Vector3 moveDirection = GetMoveDirection();
            bool hasMoveInput = moveDirection.sqrMagnitude > 0.0001f;

            IsSprinting = inputManager != null
                && inputManager.IsSprintPressed
                && hasMoveInput
                && controller.isGrounded;

            float targetSpeed = IsSprinting ? sprintSpeed : moveSpeed;
            Vector3 targetHorizontalVelocity = moveDirection * targetSpeed;

            float accelRate = controller.isGrounded
                ? (hasMoveInput ? groundAcceleration : groundDeceleration)
                : airAcceleration;

            float blend = 1f - Mathf.Exp(-accelRate * Time.deltaTime);
            currentHorizontalVelocity = Vector3.Lerp(currentHorizontalVelocity, targetHorizontalVelocity, blend);

            if (!hasMoveInput && currentHorizontalVelocity.sqrMagnitude < 0.0004f)
            {
                currentHorizontalVelocity = Vector3.zero;
            }

            HandleRotation(moveDirection, Time.deltaTime);
            HandleGravityAndJump();

            Vector3 finalVelocity = currentHorizontalVelocity + verticalVelocity;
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
            if (_drivenByStateMachine)
                return;

            if (gameStateManager != null && gameStateManager.CurrentState != GameState.Gameplay)
                return;

            jumpBufferTimer = jumpBufferTime;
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

        private void HandleRotation(Vector3 direction, float dt)
        {
            if (direction.sqrMagnitude <= 0.01f) return;

            Quaternion targetRotation = Quaternion.LookRotation(direction);
            float t = 1f - Mathf.Exp(-rotationSpeed * dt);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, t);
        }

        private void HandleGravityAndJump()
        {
            UpdateVerticalPhysics(Time.deltaTime, consumeBufferedJump: true);
        }

        private void UpdateVerticalPhysics(float dt, bool consumeBufferedJump)
        {
            if ((controller.collisionFlags & CollisionFlags.Above) != 0 && verticalVelocity.y > 0f)
            {
                verticalVelocity.y = 0f;
            }

            bool isGroundedNow = controller.isGrounded
                || (sensors != null && sensors.IsGrounded && !IsAirborneFromJump && verticalVelocity.y <= 0f);

            if (isGroundedNow)
            {
                coyoteTimer = coyoteTime;
                _airborneGraceTimer = 0f;

                if (verticalVelocity.y <= 0f)
                    IsAirborneFromJump = false;

                if (verticalVelocity.y < 0f)
                    verticalVelocity.y = -2f;
            }
            else
            {
                coyoteTimer = Mathf.Max(0f, coyoteTimer - dt);
                _airborneGraceTimer += dt;
            }

            float gravityMagnitude = Mathf.Abs(gravity);

            if (consumeBufferedJump && jumpBufferTimer > 0f && coyoteTimer > 0f)
            {
                verticalVelocity.y = Mathf.Sqrt(jumpHeight * 2f * gravityMagnitude);
                jumpBufferTimer = 0f;
                coyoteTimer = 0f;
                IsAirborneFromJump = true;
            }
            else if (jumpBufferTimer > 0f)
            {
                jumpBufferTimer = Mathf.Max(0f, jumpBufferTimer - dt);
            }

            verticalVelocity.y -= gravityMagnitude * dt;
        }
    }
}
