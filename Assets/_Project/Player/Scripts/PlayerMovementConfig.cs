using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Configuração desacoplada (ScriptableObject) dos parâmetros de locomoção medieval,
    /// inércia/peso, rotação, pulo e sincronia de animação do Player.
    /// Compartilhada entre todas as fases via Player.prefab.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultPlayerMovementConfig", menuName = "PrototipoMove/Player/Movement Config")]
    public class PlayerMovementConfig : ScriptableObject
    {
        [Header("Velocidades Medievais (m/s — Escala 1:1)")]
        [Tooltip("Passo firme/exploratório de cavaleiro equipado (referência AAA: 1.9 a 2.3 m/s).")]
        [Min(0.5f)] public float moveSpeed = 2.15f;

        [Tooltip("Corrida pesada/sustentada com armadura (referência AAA: 4.8 a 5.5 m/s).")]
        [Min(1f)] public float sprintSpeed = 5.15f;

        [Header("Inércia e Peso Corporal (SmoothDamp)")]
        [Tooltip("Tempo aproximado para embalar saindo do repouso.")]
        [Range(0.05f, 0.8f)] public float accelerationTime = 0.24f;

        [Tooltip("Tempo aproximado de frenagem ao soltar o movimento (sensação de massa).")]
        [Range(0.05f, 0.8f)] public float decelerationTime = 0.22f;

        [Tooltip("Tempo de suavização ao inverter bruscamente a direção (> 105°).")]
        [Range(0.08f, 0.9f)] public float turnAroundSmoothTime = 0.32f;

        [Tooltip("Tempo de resposta do controle horizontal no ar.")]
        [Range(0.1f, 1.5f)] public float airSmoothTime = 0.45f;

        [Tooltip("Duração da curva inicial de arranque pesado (segundos).")]
        [Range(0.05f, 0.8f)] public float startupRampDuration = 0.30f;

        [Tooltip("Curva de arrancada: começa baixa para dar peso ao primeiro passo de armadura.")]
        public AnimationCurve accelerationCurve = new AnimationCurve(
            new Keyframe(0f, 0.40f, 0f, 2.2f),
            new Keyframe(0.45f, 0.88f, 0.7f, 0.5f),
            new Keyframe(1f, 1f, 0f, 0f)
        );

        [Header("Rotação com Massa (SmoothDampAngle)")]
        [Tooltip("Suavização de rotação durante caminhada.")]
        [Range(0.04f, 0.5f)] public float rotationSmoothTimeWalk = 0.14f;

        [Tooltip("Suavização de rotação durante sprint (maior = curvas mais abertas e pesadas).")]
        [Range(0.06f, 0.6f)] public float rotationSmoothTimeSprint = 0.22f;

        [Header("Sincronia com Animator (BlendTree Locomotion)")]
        [Tooltip("Threshold do clipe Walk no BlendTree Locomotion (Player_AC.controller = 0.38).")]
        [Range(0.1f, 0.8f)] public float walkBlendThreshold = 0.38f;

        [Header("Pulo e Gravidade")]
        [Min(0.1f)] public float jumpHeight = 1.2f;
        public float gravity = -22f;
        [Min(0f)] public float coyoteTime = 0.10f;
        [Min(0f)] public float jumpBufferTime = 0.12f;
    }
}
