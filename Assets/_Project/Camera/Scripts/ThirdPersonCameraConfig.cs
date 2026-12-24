using UnityEngine;

namespace PrototipoMove.Camera
{
    /// <summary>
    /// Configuração desacoplada (ScriptableObject) de enquadramento, sensibilidade, colisão,
    /// suavização de terreno, camera bob e FOV dinâmico da ThirdPersonCamera.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultThirdPersonCameraConfig", menuName = "PrototipoMove/Camera/Third Person Camera Config")]
    public class ThirdPersonCameraConfig : ScriptableObject
    {
        [Header("Offsets e Transição")]
        public Vector3 tpcOffset = new Vector3(0f, 1.9f, -3.2f);
        public Vector3 shoulderOffset = new Vector3(0.65f, 1.7f, -2.5f);
        [Min(0.1f)] public float transitionSpeed = 6f;

        [Header("Controle de Rotação (Mouse / Controle)")]
        [Min(0.01f)] public float mouseSensitivity = 0.15f;
        [Min(1f)] public float gamepadSensitivity = 140f;
        public float initialPitch = 0f;
        public float minPitch = -30f;
        public float maxPitch = 60f;
        [Min(0f)] public float cursorLockDelay = 0.2f;

        [Header("Colisão da Câmera")]
        public LayerMask collisionLayers = 1 << 6; // Layer 6: Environment
        [Min(0.05f)] public float cameraRadius = 0.25f;
        [Min(0f)] public float collisionBuffer = 0.08f;
        [Min(1f)] public float collisionReturnSpeed = 8f;
        [Min(0.2f)] public float minDistance = 0.75f;
        [Min(0f)] public float tightSpaceLift = 0.6f;

        [Header("Suavização Vertical (Escadas / Terreno)")]
        [Min(0f)] public float verticalSmoothTimeGrounded = 0.14f;
        [Min(0f)] public float verticalSmoothTimeAirborne = 0.05f;

        [Header("Camera Bob (Apenas Sprint)")]
        public bool enableSprintBob = true;
        [Min(0.1f)] public float sprintBobFrequency = 6.5f;
        [Min(0f)] public float sprintBobHorizontal = 0.09f;
        [Min(0f)] public float sprintBobVertical = 0.045f;
        [Min(0f)] public float sprintRollAngle = 1.2f;
        [Range(0f, 1f)] public float shoulderBobMultiplier = 0.45f;
        [Min(0.1f)] public float bobSmoothSpeed = 8f;

        [Header("FOV Dinâmico (Sprint)")]
        public bool enableSprintFov = true;
        public float sprintFovBoost = 5f;
        [Min(0.1f)] public float fovTransitionSpeed = 8f;
    }
}
