using UnityEngine;

namespace PrototipoMove.Core
{
    /// <summary>
    /// Declara o GameState inicial de uma cena e o aplica assim que a cena inicia.
    /// </summary>
    public class SceneContext : MonoBehaviour
    {
        [Header("Estado Inicial da Cena")]
        [SerializeField] private GameState initialGameState = GameState.Gameplay;

        public GameState InitialGameState => initialGameState;

        private void Start()
        {
            if (GameCore.Instance != null && GameCore.Instance.GameState != null)
            {
                GameCore.Instance.GameState.SetState(initialGameState, force: true);
            }
        }
    }
}
