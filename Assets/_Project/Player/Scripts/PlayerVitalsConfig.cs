using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Configuração desacoplada dos atributos vitais iniciais e máximos do Player.
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultPlayerVitals", menuName = "PrototipoMove/Player/Vitals Config")]
    public class PlayerVitalsConfig : ScriptableObject
    {
        [Header("Vida (HP)")]
        [SerializeField, Min(1)] private int maxHealth = 100;
        [SerializeField, Min(1)] private int initialHealth = 100;

        [Header("Armadura (Escudo Absorvente)")]
        [SerializeField, Min(0)] private int maxArmor = 25;
        [SerializeField, Min(0)] private int initialArmor = 25;

        public int MaxHealth => maxHealth;
        public int InitialHealth => initialHealth;
        public int MaxArmor => maxArmor;
        public int InitialArmor => initialArmor;

        private void OnValidate()
        {
            if (maxHealth < 1)
                maxHealth = 1;

            initialHealth = Mathf.Clamp(initialHealth, 1, maxHealth);

            if (maxArmor < 0)
                maxArmor = 0;

            initialArmor = Mathf.Clamp(initialArmor, 0, maxArmor);
        }
    }
}
