using PrototipoMove.Core;
using PrototipoMove.Player;
using UnityEngine;

namespace PrototipoMove.Camera
{
    public class ThirdPersonCamera : MonoBehaviour
    {
        [Header("Alvo e Posição")]
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 tpcOffset = new Vector3(0f, 2.2f, -4.5f);
        [SerializeField] private Vector3 shoulderOffset = new Vector3(0.7f, 1.8f, -2.2f);
        [SerializeField] private float transitionSpeed = 6f;

        [Header("Controle de Rotação (Mouse / Controle)")]
        [SerializeField] private float mouseSensitivity = 0.15f;
        [SerializeField] private float gamepadSensitivity = 140f;
        [SerializeField] private float initialPitch = 0f;
        [SerializeField] private float minPitch = -30f;
        [SerializeField] private float maxPitch = 60f;
        [SerializeField] private float cursorLockDelay = 0.2f;

        [Header("Colisão da Câmera")]
        [SerializeField] private LayerMask collisionLayers;
        [SerializeField] private float cameraRadius = 0.35f;
        [SerializeField] private float minDistance = 0.75f; // Maior que o raio da cápsula (0.5) + Near (0.1)
        [SerializeField] private float tightSpaceLift = 0.6f; // Elevação extra quando espremida contra parede

        [Header("Camera Bob (Apenas Sprint)")]
        [SerializeField] private bool enableSprintBob = true;
        [SerializeField] private float sprintBobFrequency = 6.5f;   // Frequência do ciclo esquerdo-direito
        [SerializeField] private float sprintBobHorizontal = 0.09f; // Balanço lateral (esquerda/direita)
        [SerializeField] private float sprintBobVertical = 0.045f;  // Impacto vertical dos passos
        [SerializeField] private float sprintRollAngle = 1.2f;      // Leve inclinação da câmera (em graus)
        [SerializeField, Range(0f, 1f)] private float shoulderBobMultiplier = 0.45f; // Mais suave no Shoulder
        [SerializeField] private float bobSmoothSpeed = 8f;         // Suavidade ao iniciar e parar

        [Header("FOV Dinâmico (Sprint)")]
        [SerializeField] private bool enableSprintFov = true;
        [SerializeField] private float sprintFovBoost = 7f;
        [SerializeField] private float fovTransitionSpeed = 8f;

        private float yaw;
        private float pitch;
        private bool isShoulderMode;
        private Vector3 currentOffset;
        private float inputLockTimer;

        // Referências automáticas do Player, Core e Câmera
        private CharacterController targetController;
        private PlayerMovement targetMovement;
        private UnityEngine.Camera cam;
        private InputManager inputManager;
        private GameStateManager gameStateManager;
        private bool isCoreSubscribed;
        private float baseFov;
        private float bobTimer;
        private Vector3 currentBobOffset;
        private float currentBobRoll;

        private void OnEnable()
        {
            TrySubscribeCore();
        }

        private void Start()
        {
            TrySubscribeCore();

            currentOffset = tpcOffset;
            cam = GetComponent<UnityEngine.Camera>();

            if (cam != null)
            {
                baseFov = cam.fieldOfView;
            }

            if (target != null)
            {
                targetController = target.GetComponent<CharacterController>();
                targetMovement = target.GetComponent<PlayerMovement>();

                yaw = target.eulerAngles.y;
                pitch = Mathf.Clamp(initialPitch, minPitch, maxPitch);
                ApplyCameraTransform();
            }

            inputLockTimer = cursorLockDelay;
        }

        private void OnDisable()
        {
            UnsubscribeCore();
        }

        private void LateUpdate()
        {
            if (target == null || Time.deltaTime <= 0f)
                return;

            if (gameStateManager != null && gameStateManager.CurrentState != GameState.Gameplay)
                return;

            HandleCameraMode();
            HandleMouseLook();
            HandleCameraBob();
            HandleSprintFov();
            ApplyCameraTransform();
        }

        private void TrySubscribeCore()
        {
            if (isCoreSubscribed || GameCore.Instance == null)
                return;

            inputManager = GameCore.Instance.Input;
            gameStateManager = GameCore.Instance.GameState;

            if (inputManager != null)
                inputManager.OnToggleCameraPerformed += HandleToggleCameraInput;

            if (gameStateManager != null)
                gameStateManager.OnStateChanged += HandleGameStateChanged;

            isCoreSubscribed = true;
        }

        private void UnsubscribeCore()
        {
            if (!isCoreSubscribed)
                return;

            if (inputManager != null)
                inputManager.OnToggleCameraPerformed -= HandleToggleCameraInput;

            if (gameStateManager != null)
                gameStateManager.OnStateChanged -= HandleGameStateChanged;

            isCoreSubscribed = false;
        }

        private void HandleToggleCameraInput()
        {
            if (gameStateManager != null && gameStateManager.CurrentState != GameState.Gameplay)
                return;

            isShoulderMode = !isShoulderMode;
        }

        private void HandleGameStateChanged(GameState previous, GameState current)
        {
            if (current == GameState.Gameplay)
            {
                inputLockTimer = cursorLockDelay;
            }
        }

        private void HandleCameraMode()
        {
            Vector3 targetOffset = isShoulderMode ? shoulderOffset : tpcOffset;
            float t = 1f - Mathf.Exp(-transitionSpeed * Time.deltaTime);
            currentOffset = Vector3.Lerp(currentOffset, targetOffset, t);
        }

        private void HandleMouseLook()
        {
            if (inputManager == null || !Application.isFocused || Cursor.lockState != CursorLockMode.Locked)
                return;

            if (inputLockTimer > 0f)
            {
                inputLockTimer -= Time.unscaledDeltaTime;
                return;
            }

            Vector2 lookDelta = inputManager.LookInput;
            float sensitivity = inputManager.IsCurrentLookGamepad
                ? gamepadSensitivity * Time.unscaledDeltaTime
                : mouseSensitivity;

            yaw += lookDelta.x * sensitivity;
            pitch -= lookDelta.y * sensitivity;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }

        private void HandleCameraBob()
        {
            Vector3 targetBob = Vector3.zero;
            float targetRoll = 0f;

            if (enableSprintBob && targetController != null && targetController.isGrounded)
            {
                Vector3 horizontalVelocity = new Vector3(targetController.velocity.x, 0f, targetController.velocity.z);
                bool isMoving = horizontalVelocity.sqrMagnitude > 0.1f;
                bool isSprinting = targetMovement != null && targetMovement.IsSprinting;

                if (isMoving && isSprinting)
                {
                    float modeMultiplier = isShoulderMode ? shoulderBobMultiplier : 1f;

                    bobTimer += Time.deltaTime * sprintBobFrequency;

                    // Movimento em "8": 1 balanço lateral + inclinação para cada 2 impactos verticais
                    float sway = Mathf.Sin(bobTimer);
                    float bobX = sway * sprintBobHorizontal * modeMultiplier;
                    float bobY = Mathf.Abs(Mathf.Cos(bobTimer)) * sprintBobVertical * modeMultiplier;

                    targetBob = new Vector3(bobX, bobY, 0f);
                    targetRoll = -sway * sprintRollAngle * modeMultiplier;
                }
                else
                {
                    bobTimer = 0f;
                }
            }
            else
            {
                bobTimer = 0f;
            }

            float t = 1f - Mathf.Exp(-bobSmoothSpeed * Time.deltaTime);
            currentBobOffset = Vector3.Lerp(currentBobOffset, targetBob, t);
            currentBobRoll = Mathf.Lerp(currentBobRoll, targetRoll, t);
        }

        private void HandleSprintFov()
        {
            if (!enableSprintFov || cam == null) return;

            bool isSprinting = targetMovement != null && targetMovement.IsSprinting;
            float targetFov = isSprinting ? baseFov + sprintFovBoost : baseFov;

            float t = 1f - Mathf.Exp(-fovTransitionSpeed * Time.deltaTime);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, t);
        }

        private void ApplyCameraTransform()
        {
            Quaternion baseRotation = Quaternion.Euler(pitch, yaw, 0f);

            // 1. Proteção contra teto com 5cm de margem (origina no centro da cápsula para não colidir com o chão)
            float pivotBaseHeight = targetController != null ? targetController.center.y : 1f;
            Vector3 safeOrigin = target.position + Vector3.up * pivotBaseHeight;
            Vector3 desiredPivot = target.position + Vector3.up * currentOffset.y;
            Vector3 pivotDir = desiredPivot - safeOrigin;
            float pivotDist = pivotDir.magnitude;

            Vector3 finalPivot = desiredPivot;
            if (pivotDist > 0.001f)
            {
                Vector3 normalizedPivotDir = pivotDir / pivotDist;
                if (Physics.SphereCast(safeOrigin, cameraRadius, normalizedPivotDir, out RaycastHit ceilingHit, pivotDist, collisionLayers, QueryTriggerInteraction.Ignore))
                {
                    float safeCeilingDist = Mathf.Max(0f, ceilingHit.distance - 0.05f);
                    finalPivot = safeOrigin + normalizedPivotDir * safeCeilingDist;
                }
            }

            // 2. Colisão da câmera com paredes
            Vector3 planarOffset = new Vector3(currentOffset.x, 0f, currentOffset.z);
            Vector3 desiredPosition = finalPivot + baseRotation * planarOffset;

            Vector3 direction = desiredPosition - finalPivot;
            float maxDistance = direction.magnitude;

            Vector3 finalPosition = desiredPosition;
            float bobAttenuation = 1f;
            if (maxDistance > 0.001f)
            {
                Vector3 normalizedDir = direction / maxDistance;

                if (Physics.SphereCast(finalPivot, cameraRadius, normalizedDir, out RaycastHit hit, maxDistance, collisionLayers, QueryTriggerInteraction.Ignore))
                {
                    bobAttenuation = hit.distance <= minDistance
                        ? 0f
                        : Mathf.Clamp01((hit.distance - minDistance) / Mathf.Max(0.01f, maxDistance - minDistance));

                    if (hit.distance < minDistance)
                    {
                        float squeezeRatio = 1f - (hit.distance / minDistance);
                        float desiredLift = squeezeRatio * tightSpaceLift;

                        Vector3 basePos = finalPivot + normalizedDir * hit.distance;

                        if (Physics.SphereCast(basePos, cameraRadius, Vector3.up, out RaycastHit liftHit, desiredLift, collisionLayers, QueryTriggerInteraction.Ignore))
                        {
                            desiredLift = Mathf.Max(0f, liftHit.distance - 0.05f);
                        }

                        finalPosition = basePos + Vector3.up * desiredLift;
                    }
                    else
                    {
                        finalPosition = finalPivot + normalizedDir * hit.distance;
                    }
                }
            }

            // Aplica o balanço dos passos atenuado por proximidade de parede e a inclinação (Roll)
            Quaternion finalRotation = Quaternion.Euler(pitch, yaw, currentBobRoll * bobAttenuation);
            transform.position = finalPosition + (baseRotation * (currentBobOffset * bobAttenuation));
            transform.rotation = finalRotation;
        }
    }
}
