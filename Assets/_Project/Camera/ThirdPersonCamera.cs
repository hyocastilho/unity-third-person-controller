using UnityEngine;
using UnityEngine.InputSystem;

namespace PrototipoMove.Camera
{
    public class ThirdPersonCamera : MonoBehaviour
    {
        [Header("Alvo e Posição")]
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 tpcOffset = new Vector3(0f, 1.2f, -4.5f);
        [SerializeField] private Vector3 shoulderOffset = new Vector3(0.7f, 0.5f, -2.0f);
        [SerializeField] private float transitionSpeed = 10f;

        [Header("Controle do Mouse")]
        [SerializeField] private float mouseSensitivity = 0.15f;
        [SerializeField] private float initialPitch = 0f;
        [SerializeField] private float minPitch = -30f;
        [SerializeField] private float maxPitch = 60f;
        [SerializeField] private float cursorLockDelay = 0.2f;

        [Header("Colisão da Câmera")]
        [SerializeField] private LayerMask collisionLayers;
        [SerializeField] private float cameraRadius = 0.35f;
        [SerializeField] private float minDistance = 0.75f; // Maior que o raio da cápsula (0.5) + Near (0.1)
        [SerializeField] private float tightSpaceLift = 0.6f; // Elevação extra quando espremida contra parede

        private float yaw;
        private float pitch;
        private bool isShoulderMode;
        private bool isManuallyUnlocked;
        private Vector3 currentOffset;
        private float inputLockTimer;

        private void Start()
        {
            currentOffset = tpcOffset;

            if (target != null)
            {
                yaw = target.eulerAngles.y;
                pitch = Mathf.Clamp(initialPitch, minPitch, maxPitch);
                ApplyCameraTransform();
            }

            SetCursorLock(true);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus && !isManuallyUnlocked)
            {
                SetCursorLock(true);
            }
        }

        private void LateUpdate()
        {
            if (target == null) return;

            HandleCursorToggle();
            HandleCameraMode();
            HandleMouseLook();
            ApplyCameraTransform();
        }

        private void HandleCursorToggle()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                isManuallyUnlocked = true;
                SetCursorLock(false);
            }
            else if (Mouse.current != null && Cursor.lockState != CursorLockMode.Locked && Mouse.current.leftButton.wasPressedThisFrame)
            {
                isManuallyUnlocked = false;
                SetCursorLock(true);
            }
        }

        private void HandleCameraMode()
        {
            if (Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame)
            {
                isShoulderMode = !isShoulderMode;
            }

            Vector3 targetOffset = isShoulderMode ? shoulderOffset : tpcOffset;
            float t = 1f - Mathf.Exp(-transitionSpeed * Time.deltaTime);
            currentOffset = Vector3.Lerp(currentOffset, targetOffset, t);
        }

        private void HandleMouseLook()
        {
            if (Mouse.current == null || !Application.isFocused || Cursor.lockState != CursorLockMode.Locked)
                return;

            if (inputLockTimer > 0f)
            {
                inputLockTimer -= Time.unscaledDeltaTime;
                return;
            }

            Vector2 mouseDelta = Mouse.current.delta.ReadValue();
            yaw += mouseDelta.x * mouseSensitivity;
            pitch -= mouseDelta.y * mouseSensitivity;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }

        private void ApplyCameraTransform()
        {
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);

            // 1. Proteção contra teto com 5cm de margem
            Vector3 safeOrigin = target.position;
            Vector3 desiredPivot = safeOrigin + Vector3.up * currentOffset.y;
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
            Vector3 desiredPosition = finalPivot + rotation * planarOffset;

            Vector3 direction = desiredPosition - finalPivot;
            float maxDistance = direction.magnitude;

            Vector3 finalPosition = desiredPosition;
            if (maxDistance > 0.001f)
            {
                Vector3 normalizedDir = direction / maxDistance;

                if (Physics.SphereCast(finalPivot, cameraRadius, normalizedDir, out RaycastHit hit, maxDistance, collisionLayers, QueryTriggerInteraction.Ignore))
                {
                    if (hit.distance < minDistance)
                    {
                        // Espaço muito estreito: mantém na parede e sobe a câmera para não entrar na cápsula
                        float squeezeRatio = 1f - (hit.distance / minDistance);
                        float desiredLift = squeezeRatio * tightSpaceLift;

                        Vector3 basePos = finalPivot + normalizedDir * hit.distance;

                        // Verifica se há teto acima antes de subir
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

            transform.position = finalPosition;
            transform.rotation = rotation;
        }

        private void SetCursorLock(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;

            if (locked)
            {
                inputLockTimer = cursorLockDelay;
            }
        }
    }
}