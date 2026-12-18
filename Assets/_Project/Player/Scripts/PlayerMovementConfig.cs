using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Configuração desacoplada (ScriptableObject) dos parâmetros de locomoção, pulo e game feel do Player.
    /// Compartilhada entre todas as fases via Player.prefab.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultPlayerMovementConfig", menuName = "PrototipoMove/Player/Movement Config")]
    public class PlayerMovementConfig : ScriptableObject
    {
        [Header("Movimento Base")]
        [Min(0.1f)] public float moveSpeed = 5f;
        [Min(0.1f)] public float sprintSpeed = 8.5f;
        [Min(0.1f)] public float rotationSpeed = 12f;

        [Header("Pulo e Gravidade")]
        [Min(0.1f)] public float jumpHeight = 1.2f;
        public float gravity = -22f;

        [Header("Game Feel")]
        [Min(1f)] public float groundAcceleration = 16f;
        [Min(1f)] public float groundDeceleration = 20f;
        [Min(1f)] public float airAcceleration = 8f;
        [Min(0f)] public float coyoteTime = 0.10f;
        [Min(0f)] public float jumpBufferTime = 0.12f;
    }
}
