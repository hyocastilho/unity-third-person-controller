using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.UI
{
    /// <summary>
    /// Presenter do HUD do Player.
    /// Conecta-se dinamicamente ao IPlayerVitalsProvider ativo e exibe o Canvas somente durante GameState.Gameplay.
    /// </summary>
    [RequireComponent(typeof(Canvas))]
    public class PlayerHUDController : MonoBehaviour
    {
        [Header("Referências do HUD")]
        [SerializeField] private Canvas hudCanvas;
        [SerializeField] private StatBarView healthBar;
        [SerializeField] private StatBarView armorBar;
        [SerializeField] private InteractionPromptView interactionPrompt;

        private GameStateManager _gameState;
        private IPlayerVitalsProvider _boundPlayer;
        private bool _isPlayerBound;
        private bool _isInitialized;

        public bool IsVisible => hudCanvas != null && hudCanvas.enabled;

        private void Awake()
        {
            if (hudCanvas == null)
                hudCanvas = GetComponent<Canvas>();

            if (hudCanvas != null)
                hudCanvas.enabled = false;
        }

        public void Initialize(GameStateManager gameState)
        {
            if (_isInitialized)
                return;

            _gameState = gameState;

            if (hudCanvas == null)
                hudCanvas = GetComponent<Canvas>();

            EnsureInteractionPrompt();

            ActivePlayerRegistry.OnChanged += HandleActivePlayerChanged;

            if (_gameState != null)
                _gameState.OnStateChanged += HandleGameStateChanged;

            _isInitialized = true;

            BindPlayer(ActivePlayerRegistry.Current);
            RefreshVisibility();
        }

        private void OnDestroy()
        {
            UnbindCurrentPlayer();
            ActivePlayerRegistry.OnChanged -= HandleActivePlayerChanged;

            if (_gameState != null)
                _gameState.OnStateChanged -= HandleGameStateChanged;

            _isInitialized = false;
        }

        private void HandleActivePlayerChanged(IPlayerVitalsProvider activePlayer)
        {
            BindPlayer(activePlayer);
        }

        private void HandleGameStateChanged(GameState previousState, GameState currentState)
        {
            RefreshVisibility();
        }

        private void BindPlayer(IPlayerVitalsProvider nextPlayer)
        {
            if (_isPlayerBound && ReferenceEquals(_boundPlayer, nextPlayer))
            {
                RefreshVisibility();
                return;
            }

            UnbindCurrentPlayer();

            if (nextPlayer != null)
            {
                _boundPlayer = nextPlayer;
                _boundPlayer.OnHealthChanged += HandleHealthChanged;
                _boundPlayer.OnArmorChanged += HandleArmorChanged;
                _isPlayerBound = true;

                SyncAllImmediate();
            }

            RefreshVisibility();
        }

        private void UnbindCurrentPlayer()
        {
            if (!_isPlayerBound)
                return;

            if (!ReferenceEquals(_boundPlayer, null))
            {
                _boundPlayer.OnHealthChanged -= HandleHealthChanged;
                _boundPlayer.OnArmorChanged -= HandleArmorChanged;
            }

            _boundPlayer = null;
            _isPlayerBound = false;
        }

        private void HandleHealthChanged(int current, int max)
        {
            if (healthBar != null)
                healthBar.SetValue(current, max, immediate: !IsVisible);
        }

        private void HandleArmorChanged(int current, int max)
        {
            if (armorBar != null)
                armorBar.SetValue(current, max, immediate: !IsVisible);
        }

        private void SyncAllImmediate()
        {
            if (_boundPlayer == null)
                return;

            if (healthBar != null)
                healthBar.SetValue(_boundPlayer.CurrentHealth, _boundPlayer.MaxHealth, immediate: true);

            if (armorBar != null)
                armorBar.SetValue(_boundPlayer.CurrentArmor, _boundPlayer.MaxArmor, immediate: true);
        }

        private void EnsureInteractionPrompt()
        {
            if (interactionPrompt != null)
                return;

            interactionPrompt = GetComponentInChildren<InteractionPromptView>(true);
            if (interactionPrompt != null)
                return;

            Transform parent = hudCanvas != null ? hudCanvas.transform : transform;
            var promptGo = new GameObject("InteractionPrompt", typeof(RectTransform), typeof(InteractionPromptView));
            promptGo.layer = gameObject.layer;
            promptGo.transform.SetParent(parent, false);
            interactionPrompt = promptGo.GetComponent<InteractionPromptView>();
        }

        private void RefreshVisibility()
        {
            bool hasActivePlayer = _isPlayerBound && _boundPlayer != null && _boundPlayer.IsActiveAndEnabled;
            bool isGameplay = _gameState != null && _gameState.CurrentState == GameState.Gameplay;
            bool shouldShow = hasActivePlayer && isGameplay;

            if (hudCanvas == null || hudCanvas.enabled == shouldShow)
                return;

            hudCanvas.enabled = shouldShow;

            if (shouldShow)
            {
                SyncAllImmediate();
            }
        }
    }
}
