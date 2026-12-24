using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Configuração de combate e equipamento de espada do Player.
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
        [Min(0.1f)] public float quickDrawAttackCooldown = 0.85f;
        [Min(0f)] public float drawEquipFallbackDelay = 0.22f;
        [Min(0f)] public float sheatheFallbackDelay = 0.25f;
        [Min(0f)] public float quickAttackEquipFallbackDelay = 0.10f;
    }
}
