using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.Player
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMovement : MonoBehaviour, ICameraFollowTarget
    {
        private const float InputDeadzoneSqr = 0.0001f;
        private const float StopSnapThresholdSqr = 0.0009f;
        private const float TurnAroundDotThreshold = -0.25f; // ~105 graus de reversão

        [Header("Configuração de Dados")]
        [SerializeField] private PlayerMovementConfig config;

        [Header("Referências (opcional — usa Camera.main / CinemachineBrain se vazio)")]
        [SerializeField] private Transform cameraTransform;

        [Header("Velocidades Medievais (Fallback se Config vazio)")]
        [SerializeField, Min(0.5f)] private float moveSpeed = 2.15f;
        [SerializeField, Min(1f)] private float sprintSpeed = 5.15f;

        [Header("Inércia e Peso Corporal (SmoothDamp)")]
        [SerializeField, Range(0.05f, 0.8f)] private float accelerationTime = 0.24f;
        [SerializeField, Range(0.05f, 0.8f)] private float decelerationTime = 0.22f;
        [SerializeField, Range(0.08f, 0.9f)] private float turnAroundSmoothTime = 0.32f;
        [SerializeField, Range(0.1f, 1.5f)] private float airSmoothTime = 0.45f;
        [SerializeField, Range(0.05f, 0.8f)] private float startupRampDuration = 0.30f;
        [SerializeField] private AnimationCurve accelerationCurve = new AnimationCurve(
            new Keyframe(0f, 0.40f, 0f, 2.2f),
            new Keyframe(0.45f, 0.88f, 0.7f, 0.5f),
            new Keyframe(1f, 1f, 0f, 0f)
        );

        [Header("Rotação Suavizada")]
        [SerializeField, Range(0.04f, 0.5f)] private float rotationSmoothTimeWalk = 0.14f;
        [SerializeField, Range(0.06f, 0.6f)] private float rotationSmoothTimeSprint = 0.22f;

        [Header("Sincronia com BlendTree Locomotion")]
        [SerializeField, Range(0.1f, 0.8f)] private float walkBlendThreshold = 0.38f;

        [Header("Pulo e Gravidade")]
        [SerializeField, Min(0.1f)] private float jumpHeight = 1.2f;
        [SerializeField] private float gravity = -22f;
        [SerializeField, Min(0f)] private float coyoteTime = 0.10f;
        [SerializeField, Min(0f)] private float jumpBufferTime = 0.12f;

        private CharacterController controller;
        private PlayerVitals vitals;
        private PlayerMovementSensors sensors;
        private InputManager inputManager;
        private GameStateManager gameStateManager;

        private Vector3 currentHorizontalVelocity;
        private Vector3 horizontalSmoothVelocity;
        private Vector3 verticalVelocity;
        private float currentYawVelocity;
        private float startupRampTimer;

        private bool isInputSubscribed;
        private float coyoteTimer;
        private float jumpBufferTimer;
        private bool _drivenByStateMachine;
        private float _airborneGraceTimer;

        public bool IsSprinting { get; private set; }
        public float HorizontalSpeed => currentHorizontalVelocity.magnitude;
        public float VerticalSpeed => verticalVelocity.y;
        public bool IsAirborneFromJump { get; private set; }
        public bool IsGroundedStable => (sensors != null ? sensors.IsGrounded : (controller != null && controller.isGrounded))
            || (!IsAirborneFromJump && _airborneGraceTimer < 0.12f);
        public bool CanJump => coyoteTimer > 0f;

        /// <summary>
        /// Mapeia a velocidade real (m/s) exatamente para os thresholds do BlendTree Locomotion
        /// (0 -> Idle, walkBlendThreshold -> Walk, 1 -> Sprint), evitando foot sliding ao ajustar velocidades.
        /// </summary>
        public float NormalizedSpeed
        {
            get
            {
                float speed = HorizontalSpeed;
                if (speed <= 0.01f)
                    return 0f;

                if (speed <= moveSpeed)
                {
                    return moveSpeed > 0.01f
                        ? Mathf.Lerp(0f, walkBlendThreshold, speed / moveSpeed)
                        : 0f;
                }

                float sprintRange = Mathf.Max(0.01f, sprintSpeed - moveSpeed);
                float sprintT = Mathf.Clamp01((speed - moveSpeed) / sprintRange);
                return Mathf.Lerp(walkBlendThreshold, 1f, sprintT);
            }
        }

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
            horizontalSmoothVelocity = Vector3.zero;
            startupRampTimer = 0f;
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
                controller.Move(velocity * dt);
        }

        public void TickMovement(float dt, float speedMultiplier, bool allowRotation, bool allowSprint, Vector3 externalHorizontalVelocity = default)
        {
            if (dt <= 0f)
                return;

            sensors?.SampleSensors();
            Vector3 moveDirection = GetCameraRelativeMoveDirection();
            bool hasMoveInput = moveDirection.sqrMagnitude > InputDeadzoneSqr;
            bool groundedForMove = controller.isGrounded || (sensors != null && sensors.IsGrounded && !IsAirborneFromJump);

            IsSprinting = allowSprint
                && inputManager != null
                && inputManager.IsSprintPressed
                && hasMoveInput
                && groundedForMove;

            UpdateWeightedHorizontalVelocity(moveDirection, hasMoveInput, groundedForMove, speedMultiplier, dt);

            if (allowRotation && hasMoveInput)
                HandleWeightedRotation(moveDirection, dt);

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
            ResolveCameraTransform();
        }

        private void OnDisable()
        {
            UnsubscribeInput();
            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
            startupRampTimer = 0f;
            horizontalSmoothVelocity = Vector3.zero;
            currentYawVelocity = 0f;
            IsAirborneFromJump = false;
            IsSprinting = false;
        }

        private void Update()
        {
            if (_drivenByStateMachine || Time.deltaTime <= 0f)
                return;

            if (vitals != null && vitals.IsDead)
            {
                TickDeadGravity(Time.deltaTime);
                return;
            }

            if (gameStateManager != null && gameStateManager.CurrentState != GameState.Gameplay)
            {
                jumpBufferTimer = 0f;
                IsSprinting = false;
                return;
            }

            float dt = Time.deltaTime;
            Vector3 moveDirection = GetCameraRelativeMoveDirection();
            bool hasMoveInput = moveDirection.sqrMagnitude > InputDeadzoneSqr;
            bool isGrounded = controller.isGrounded;

            IsSprinting = inputManager != null
                && inputManager.IsSprintPressed
                && hasMoveInput
                && isGrounded;

            UpdateWeightedHorizontalVelocity(moveDirection, hasMoveInput, isGrounded, 1f, dt);

            if (hasMoveInput)
                HandleWeightedRotation(moveDirection, dt);

            UpdateVerticalPhysics(dt, consumeBufferedJump: true);
            controller.Move((currentHorizontalVelocity + verticalVelocity) * dt);
        }

        private void ApplyConfigIfAssigned()
        {
            if (config == null)
                return;

            moveSpeed = config.moveSpeed;
            sprintSpeed = config.sprintSpeed;
            accelerationTime = config.accelerationTime;
            decelerationTime = config.decelerationTime;
            turnAroundSmoothTime = config.turnAroundSmoothTime;
            airSmoothTime = config.airSmoothTime;
            startupRampDuration = config.startupRampDuration;
            if (config.accelerationCurve != null && config.accelerationCurve.length > 0)
                accelerationCurve = config.accelerationCurve;

            rotationSmoothTimeWalk = config.rotationSmoothTimeWalk;
            rotationSmoothTimeSprint = config.rotationSmoothTimeSprint;
            walkBlendThreshold = config.walkBlendThreshold;
            jumpHeight = config.jumpHeight;
            gravity = config.gravity;
            coyoteTime = config.coyoteTime;
            jumpBufferTime = config.jumpBufferTime;
        }

        private void UpdateWeightedHorizontalVelocity(
            Vector3 moveDirection,
            bool hasMoveInput,
            bool isGrounded,
            float speedMultiplier,
            float dt)
        {
            // Curva de arranque pesado ao sair do repouso (sensação de massa/armadura)
            if (hasMoveInput)
            {
                startupRampTimer = Mathf.Min(startupRampDuration, startupRampTimer + dt);
            }
            else if (currentHorizontalVelocity.sqrMagnitude < 0.04f)
            {
                startupRampTimer = 0f;
            }

            float rampNormalized = startupRampDuration > 0.001f
                ? Mathf.Clamp01(startupRampTimer / startupRampDuration)
                : 1f;
            float startupFactor = hasMoveInput && accelerationCurve != null
                ? Mathf.Clamp01(accelerationCurve.Evaluate(rampNormalized))
                : 1f;

            float baseSpeed = IsSprinting ? sprintSpeed : moveSpeed;
            Vector3 targetVelocity = hasMoveInput
                ? moveDirection * (baseSpeed * Mathf.Clamp01(speedMultiplier) * startupFactor)
                : Vector3.zero;

            float smoothTime;
            if (!isGrounded)
            {
                smoothTime = airSmoothTime;
            }
            else if (!hasMoveInput)
            {
                smoothTime = decelerationTime;
            }
            else
            {
                // Detecta reversão brusca (> ~105°) enquanto em movimento para dar inércia de "plantar o pé"
                bool isReversing = currentHorizontalVelocity.sqrMagnitude > 0.25f
                    && Vector3.Dot(currentHorizontalVelocity.normalized, moveDirection.normalized) < TurnAroundDotThreshold;

                smoothTime = isReversing ? turnAroundSmoothTime : accelerationTime;
            }

            currentHorizontalVelocity = Vector3.SmoothDamp(
                currentHorizontalVelocity,
                targetVelocity,
                ref horizontalSmoothVelocity,
                smoothTime,
                Mathf.Infinity,
                dt);

            if (!hasMoveInput && currentHorizontalVelocity.sqrMagnitude < StopSnapThresholdSqr)
            {
                currentHorizontalVelocity = Vector3.zero;
                horizontalSmoothVelocity = Vector3.zero;
            }
        }

        private void HandleWeightedRotation(Vector3 direction, float dt)
        {
            if (direction.sqrMagnitude <= 0.0025f)
                return;

            float targetYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            float smoothTime = IsSprinting ? rotationSmoothTimeSprint : rotationSmoothTimeWalk;

            float smoothedYaw = Mathf.SmoothDampAngle(
                transform.eulerAngles.y,
                targetYaw,
                ref currentYawVelocity,
                smoothTime,
                Mathf.Infinity,
                dt);

            transform.rotation = Quaternion.Euler(0f, smoothedYaw, 0f);
        }

        private Vector3 GetCameraRelativeMoveDirection()
        {
            Vector2 moveInput = inputManager != null ? inputManager.MoveInput : Vector2.zero;
            if (moveInput.sqrMagnitude <= InputDeadzoneSqr)
                return Vector3.zero;

            Transform cam = ResolveCameraTransform();
            if (cam == null)
            {
                Vector3 raw = new Vector3(moveInput.x, 0f, moveInput.y);
                return raw.sqrMagnitude > 1f ? raw.normalized : raw;
            }

            // Projeção segura no plano XZ (compatível com CinemachineBrain na Main Camera)
            Vector3 camForward = Vector3.ProjectOnPlane(cam.forward, Vector3.up);
            if (camForward.sqrMagnitude < 0.001f)
                camForward = Vector3.ProjectOnPlane(cam.up, Vector3.up);
            camForward.Normalize();

            Vector3 camRight = Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized;

            Vector3 worldMove = camForward * moveInput.y + camRight * moveInput.x;
            return worldMove.sqrMagnitude > 1f ? worldMove.normalized : worldMove;
        }

        private Transform ResolveCameraTransform()
        {
            if (cameraTransform != null)
                return cameraTransform;

            UnityEngine.Camera mainCam = UnityEngine.Camera.main;
            if (mainCam != null)
                cameraTransform = mainCam.transform;

            return cameraTransform;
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

        private void UpdateVerticalPhysics(float dt, bool consumeBufferedJump)
        {
            if ((controller.collisionFlags & CollisionFlags.Above) != 0 && verticalVelocity.y > 0f)
                verticalVelocity.y = 0f;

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
