using System;
using UnityEngine;

namespace PrototipoMove.Player
{
    [Serializable]
    public struct ComboStepConfig
    {
        [Tooltip("Nome exato do estado na CombatAction Layer (permite múltiplos clipes futuros ou estágios no mesmo clipe).")]
        public string stateName;

        [Tooltip("Duração deste golpe no combo (segundos).")]
        [Min(0.15f)] public float duration;

        [Tooltip("Offset normalizado inicial (0..1) quando inicia este estado (ignorado se continuar o mesmo estado).")]
        [Range(0f, 1f)] public float normalizedStart;

        [Tooltip("Se true e o golpe anterior usou o mesmo stateName, continua a animação sem reiniciar nem cortar.")]
        public bool continueSameStateContinuously;

        [Tooltip("Início da janela de dano (fração 0..1 da duração deste golpe).")]
        [Range(0f, 1f)] public float hitWindowStartRatio;

        [Tooltip("Fim da janela de dano (fração 0..1 da duração deste golpe).")]
        [Range(0f, 1f)] public float hitWindowEndRatio;

        [Tooltip("A partir de qual fração (0..1) um novo clique enfileira o próximo golpe.")]
        [Range(0f, 1f)] public float comboBufferStartRatio;

        [Tooltip("Impulso frontal leve aplicado durante o início deste golpe (m/s).")]
        [Min(0f)] public float forwardStepSpeed;

        [Tooltip("Tempo de crossfade ao entrar neste estado (segundos).")]
        [Min(0.01f)] public float fadeDuration;
    }

    /// <summary>
    /// Configuração de combate, sensor de engajamento, combo escalável e equipamento de espada do Player.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultPlayerCombatConfig", menuName = "PrototipoMove/Player/Combat Config")]
    public class PlayerCombatConfig : ScriptableObject
    {
        [Header("Prefabs de Arma e Bainha")]
        public GameObject weaponPrefab;
        public GameObject scabbardPrefab;
        public bool hideWeaponWhenSheathed = true;
        public bool showScabbardOnHip = false;

        [Header("Tempos e Cooldowns (segundos)")]
        [Min(0.1f)] public float drawSwordCooldown = 0.75f;
        [Min(0.1f)] public float quickDrawAttackCooldown = 0.90f;
        [Min(0f)] public float drawEquipFallbackDelay = 0.22f;
        [Min(0f)] public float sheatheFallbackDelay = 0.25f;
        [Min(0f)] public float quickAttackEquipFallbackDelay = 0.10f;

        [Header("Sensor de Combate e Distâncias")]
        public LayerMask enemyLayers = 1 << 8;
        public LayerMask obstacleLayers = 1 << 6;
        [Min(1f)] public float combatAwarenessRadius = 8.5f;
        [Min(0.5f)] public float combatExitDelay = 3.5f;
        [Min(0.5f)] public float quickDrawEngageRange = 3.8f;
        [Min(0.2f)] public float maxVerticalEngageDiff = 1.6f;
        [Min(0.1f)] public float sensorEyeHeight = 1.05f;

        [Header("Combo Escalável (Armado)")]
        public ComboStepConfig[] comboSteps = new ComboStepConfig[]
        {
            new ComboStepConfig
            {
                stateName = "ComboAttack",
                duration = 1.05f,
                normalizedStart = 0f,
                continueSameStateContinuously = false,
                hitWindowStartRatio = 0.22f,
                hitWindowEndRatio = 0.62f,
                comboBufferStartRatio = 0.35f,
                forwardStepSpeed = 1.35f,
                fadeDuration = 0.06f
            },
            new ComboStepConfig
            {
                stateName = "ComboAttack",
                duration = 1.10f,
                normalizedStart = 0.32f,
                continueSameStateContinuously = true,
                hitWindowStartRatio = 0.22f,
                hitWindowEndRatio = 0.68f,
                comboBufferStartRatio = 0.35f,
                forwardStepSpeed = 1.45f,
                fadeDuration = 0.06f
            },
            new ComboStepConfig
            {
                stateName = "ComboAttack",
                duration = 1.30f,
                normalizedStart = 0.65f,
                continueSameStateContinuously = true,
                hitWindowStartRatio = 0.25f,
                hitWindowEndRatio = 0.72f,
                comboBufferStartRatio = 0.50f,
                forwardStepSpeed = 1.60f,
                fadeDuration = 0.06f
            }
        };
    }
}
