using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Mantido apenas como provedor de configuração caso referenciado em cenas/prefabs legados;
    /// toda autoridade de estado, input e combate pertence exclusivamente à PlayerStateMachine.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerCombatController : MonoBehaviour
    {
        [SerializeField] private PlayerCombatConfig config;
        public PlayerCombatConfig Config => config;
    }
}
