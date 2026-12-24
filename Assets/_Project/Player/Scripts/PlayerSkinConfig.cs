using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Configuração de uma skin Humanoid para o Player.
    /// Permite trocar de modelo/armadura sem reconfigurar componentes ou sockets manualmente.
    /// </summary>
    [CreateAssetMenu(fileName = "Skin_NewPlayer", menuName = "PrototipoMove/Player/Skin Config")]
    public class PlayerSkinConfig : ScriptableObject
    {
        [Header("Modelo Visual (Humanoid)")]
        public GameObject modelPrefab;
        [Min(0.01f)] public float uniformScale = 1f;

        [Header("Ajustes Finos de Sockets (Opcional)")]
        public Vector3 scabbardHipLocalOffset = new Vector3(-0.14f, -0.05f, 0.02f);
        public Vector3 scabbardHipLocalEuler = new Vector3(15f, 0f, -10f);
        public Vector3 rightHandWeaponLocalOffset = Vector3.zero;
        public Vector3 rightHandWeaponLocalEuler = Vector3.zero;
    }
}
