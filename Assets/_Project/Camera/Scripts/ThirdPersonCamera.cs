using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.Camera
{
    public class ThirdPersonCamera : MonoBehaviour
    {
        [Header("Configuração de Dados")]
        [SerializeField] private ThirdPersonCameraConfig config;

        [Header("Alvo e Posição")]
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 tpcOffset = new Vector3(0f, 1.9f, -3.2f);
        [SerializeField] private Vector3 shoulderOffset = new Vector3(0.65f, 1.7f, -2.5f);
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
        [SerializeField, Min(0f)] private float collisionBuffer = 0.08f;
        [SerializeField, Min(1f)] private float collisionReturnSpeed = 8f;
        [SerializeField] private float minDistance = 0.75f; // Maior que o raio da cápsula + Near
        [SerializeField] private float tightSpaceLift = 0.6f; // Elevação extra quando espremida contra parede

        [Header("Suavização Vertical (Escadas / Terreno)")]
        [SerializeField, Min(0f)] private float verticalSmoothTimeGrounded = 0.14f;
        [SerializeField, Min(0f)] private float verticalSmoothTimeAirborne = 0.05f;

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
        [SerializeField] private float sprintFovBoost = 5f;
        [SerializeField] private float fovTransitionSpeed = 8f;

        private float yaw;
        private float pitch;
        private bool isShoulderMode;
        private Vector3 currentOffset;
        private float inputLockTimer;

        // Suavização vertical independente e estado de colisão (zero alocações por frame)
        private float smoothedTargetY;
        private float verticalVelocityY;
        private float currentCollisionDistance;
        private bool hasInitializedCollisionDistance;
        private readonly Collider[] overlapBuffer = new Collider[8];

        // Referências automáticas do Player, Core e Câmera
        private CharacterController targetController;
        private ICameraFollowTarget targetMovement;
        private UnityEngine.Camera cam;
        private InputManager inputManager;
        private GameStateManager gameStateManager;
        private bool isCoreSubscribed;
        private float baseFov;
        private float bobTimer;
        private Vector3 currentBobOffset;
        private float currentBobRoll;

        private void Awake()
        {
            ApplyConfigIfAssigned();
        }

        private void OnEnable()
        {
            TrySubscribeCore();
        }

        private void Start()
        {
            TrySubscribeCore();
            ApplyConfigIfAssigned();

            currentOffset = tpcOffset;
            cam = GetComponent<UnityEngine.Camera>();

            if (cam != null)
            {
                baseFov = cam.fieldOfView;
                if (GetComponent<CameraLayerCullDistances>() == null)
                    gameObject.AddComponent<CameraLayerCullDistances>();
            }

            if (target == null && ActivePlayerRegistry.Current != null)
            {
                target = ActivePlayerRegistry.Current.Transform;
            }

            if (target != null)
            {
                targetController = target.GetComponent<CharacterController>();
                targetMovement = target.GetComponent<ICameraFollowTarget>();

                yaw = target.eulerAngles.y;
                pitch = Mathf.Clamp(initialPitch, minPitch, maxPitch);
                smoothedTargetY = target.position.y;
                verticalVelocityY = 0f;
                hasInitializedCollisionDistance = false;

                ApplyCameraTransform();
            }

            inputLockTimer = cursorLockDelay;
        }

        private void OnDisable()
        {
            UnsubscribeCore();
        }

        private void ApplyConfigIfAssigned()
        {
            if (config == null)
                return;

            tpcOffset = config.tpcOffset;
            shoulderOffset = config.shoulderOffset;
            transitionSpeed = config.transitionSpeed;
            mouseSensitivity = config.mouseSensitivity;
            gamepadSensitivity = config.gamepadSensitivity;
            initialPitch = config.initialPitch;
            minPitch = config.minPitch;
            maxPitch = config.maxPitch;
            cursorLockDelay = config.cursorLockDelay;
            collisionLayers = config.collisionLayers;
            cameraRadius = config.cameraRadius;
            collisionBuffer = config.collisionBuffer;
            collisionReturnSpeed = config.collisionReturnSpeed;
            minDistance = config.minDistance;
            tightSpaceLift = config.tightSpaceLift;
            verticalSmoothTimeGrounded = config.verticalSmoothTimeGrounded;
            verticalSmoothTimeAirborne = config.verticalSmoothTimeAirborne;
            enableSprintBob = config.enableSprintBob;
            sprintBobFrequency = config.sprintBobFrequency;
            sprintBobHorizontal = config.sprintBobHorizontal;
            sprintBobVertical = config.sprintBobVertical;
            sprintRollAngle = config.sprintRollAngle;
            shoulderBobMultiplier = config.shoulderBobMultiplier;
            bobSmoothSpeed = config.bobSmoothSpeed;
            enableSprintFov = config.enableSprintFov;
            sprintFovBoost = config.sprintFovBoost;
            fovTransitionSpeed = config.fovTransitionSpeed;
        }

        private void LateUpdate()
        {
            if (target == null || Time.deltaTime <= 0f)
                return;

            if (gameStateManager != null && gameStateManager.CurrentState != GameState.Gameplay)
                return;

            HandleCameraMode();
            HandleMouseLook();
            UpdateVerticalSmoothing();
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
            float settingsMultiplier = 1f;
            bool invertY = false;

            if (GameCore.Instance != null &&
                GameCore.Instance.Settings != null &&
                GameCore.Instance.Settings.CurrentSettings != null)
            {
                settingsMultiplier = Mathf.Max(0.05f, GameCore.Instance.Settings.CurrentSettings.cameraSensitivity);
                invertY = GameCore.Instance.Settings.CurrentSettings.invertYAxis;
            }

            float sensitivity = (inputManager.IsCurrentLookGamepad
                ? gamepadSensitivity * Time.unscaledDeltaTime
                : mouseSensitivity) * settingsMultiplier;

            yaw += lookDelta.x * sensitivity;
            float pitchDelta = lookDelta.y * sensitivity;
            pitch += invertY ? pitchDelta : -pitchDelta;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }

        private void UpdateVerticalSmoothing()
        {
            float smoothTime = (targetController != null && targetController.isGrounded)
                ? verticalSmoothTimeGrounded
                : verticalSmoothTimeAirborne;

            smoothedTargetY = smoothTime > 0.001f
                ? Mathf.SmoothDamp(smoothedTargetY, target.position.y, ref verticalVelocityY, smoothTime, Mathf.Infinity, Time.deltaTime)
                : target.position.y;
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
            float effectiveRadius = cameraRadius + collisionBuffer;

            // Etapa A — Origem garantidamente segura dentro do volume da cápsula do Player
            float capsuleCenterY = targetController != null ? targetController.center.y : 1f;
            Vector3 safeOrigin = target.position + Vector3.up * capsuleCenterY;

            // Etapa B — Pivot vertical suavizado protegido contra teto com margem de segurança
            Vector3 desiredPivot = new Vector3(target.position.x, smoothedTargetY + currentOffset.y, target.position.z);
            Vector3 pivotDir = desiredPivot - safeOrigin;
            float pivotDist = pivotDir.magnitude;

            Vector3 finalPivot = desiredPivot;
            if (pivotDist > 0.001f)
            {
                Vector3 normalizedPivotDir = pivotDir / pivotDist;
                if (Physics.SphereCast(safeOrigin, effectiveRadius, normalizedPivotDir, out RaycastHit ceilingHit, pivotDist, collisionLayers, QueryTriggerInteraction.Ignore))
                {
                    float safeCeilingDist = Mathf.Max(0f, ceilingHit.distance - 0.05f);
                    finalPivot = safeOrigin + normalizedPivotDir * safeCeilingDist;
                }
            }

            // Etapa C — Colisão com paredes/teto + suavização assimétrica (aproxima imediato, afasta suave)
            Vector3 planarOffset = new Vector3(currentOffset.x, 0f, currentOffset.z);
            Vector3 desiredPosition = finalPivot + baseRotation * planarOffset;

            Vector3 direction = desiredPosition - finalPivot;
            float maxDistance = direction.magnitude;

            float targetDistance = maxDistance;
            bool hasWallHit = false;
            Vector3 normalizedDir = maxDistance > 0.001f ? direction / maxDistance : -transform.forward;

            if (maxDistance > 0.001f)
            {
                if (Physics.SphereCast(finalPivot, effectiveRadius, normalizedDir, out RaycastHit hit, maxDistance, collisionLayers, QueryTriggerInteraction.Ignore))
                {
                    hasWallHit = true;
                    targetDistance = hit.distance;
                }
            }

            if (!hasInitializedCollisionDistance)
            {
                currentCollisionDistance = targetDistance;
                hasInitializedCollisionDistance = true;
            }
            else if (targetDistance < currentCollisionDistance)
            {
                // Puxa imediatamente ao colidir para eliminar clipping
                currentCollisionDistance = targetDistance;
            }
            else
            {
                float returnT = 1f - Mathf.Exp(-collisionReturnSpeed * Time.deltaTime);
                currentCollisionDistance = Mathf.Lerp(currentCollisionDistance, targetDistance, returnT);
            }

            currentCollisionDistance = Mathf.Min(currentCollisionDistance, maxDistance);

            Vector3 finalPosition = desiredPosition;
            float bobAttenuation = 1f;
            if (maxDistance > 0.001f && (hasWallHit || currentCollisionDistance < maxDistance - 0.01f))
            {
                bobAttenuation = currentCollisionDistance <= minDistance
                    ? 0f
                    : Mathf.Clamp01((currentCollisionDistance - minDistance) / Mathf.Max(0.01f, maxDistance - minDistance));

                if (currentCollisionDistance < minDistance)
                {
                    float squeezeRatio = 1f - (currentCollisionDistance / minDistance);
                    float desiredLift = squeezeRatio * tightSpaceLift;
                    Vector3 basePos = finalPivot + normalizedDir * currentCollisionDistance;

                    if (Physics.SphereCast(basePos, effectiveRadius, Vector3.up, out RaycastHit liftHit, desiredLift, collisionLayers, QueryTriggerInteraction.Ignore))
                    {
                        desiredLift = Mathf.Max(0f, liftHit.distance - 0.05f);
                    }

                    finalPosition = basePos + Vector3.up * desiredLift;
                }
                else
                {
                    finalPosition = finalPivot + normalizedDir * currentCollisionDistance;
                }
            }

            // Etapa D — Validação final anti-penetração (evita atravessar teto/quina ao pular no túnel)
            Vector3 candidatePos = finalPosition + (baseRotation * (currentBobOffset * bobAttenuation));
            candidatePos = ResolveFinalPenetration(candidatePos, safeOrigin, effectiveRadius);

            Quaternion finalRotation = Quaternion.Euler(pitch, yaw, currentBobRoll * bobAttenuation);
            transform.position = candidatePos;
            transform.rotation = finalRotation;
        }

        private Vector3 ResolveFinalPenetration(Vector3 candidatePos, Vector3 safeOrigin, float effectiveRadius)
        {
            int count = Physics.OverlapSphereNonAlloc(candidatePos, effectiveRadius, overlapBuffer, collisionLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider col = overlapBuffer[i];
                if (col == null)
                    continue;

                bool supportsClosestPoint = col is BoxCollider
                    || col is SphereCollider
                    || col is CapsuleCollider
                    || (col is MeshCollider mc && mc.convex);

                if (!supportsClosestPoint)
                    continue;

                Vector3 closest = col.ClosestPoint(candidatePos);
                Vector3 away = candidatePos - closest;
                float distSq = away.sqrMagnitude;

                if (distSq < 0.000001f)
                {
                    Vector3 toSafe = safeOrigin - candidatePos;
                    if (toSafe.sqrMagnitude > 0.000001f)
                        candidatePos += toSafe.normalized * (effectiveRadius + 0.02f);
                }
                else if (distSq < effectiveRadius * effectiveRadius)
                {
                    float dist = Mathf.Sqrt(distSq);
                    candidatePos += (away / dist) * ((effectiveRadius + 0.01f) - dist);
                }
            }

            Vector3 toCam = candidatePos - safeOrigin;
            float toCamDist = toCam.magnitude;
            if (toCamDist > 0.001f)
            {
                Vector3 toCamDir = toCam / toCamDist;
                if (Physics.SphereCast(safeOrigin, cameraRadius, toCamDir, out RaycastHit finalCheckHit, toCamDist, collisionLayers, QueryTriggerInteraction.Ignore))
                {
                    candidatePos = safeOrigin + toCamDir * Mathf.Max(0f, finalCheckHit.distance - 0.02f);
                }
            }

            return candidatePos;
        }
    }
}
