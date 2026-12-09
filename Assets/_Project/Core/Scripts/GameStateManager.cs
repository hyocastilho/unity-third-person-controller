using System;
using UnityEngine;

namespace PrototipoMove.Core
{
    /// <summary>
    /// Fonte única de verdade do estado do jogo, coordenando TimeScale, cursor e Action Maps.
    /// </summary>
    public class GameStateManager : MonoBehaviour
    {
        public GameState CurrentState { get; private set; } = GameState.Intro;
        public GameState PreviousState { get; private set; } = GameState.Intro;

        public bool IsPaused => CurrentState == GameState.Paused;
        public bool CanPause => CurrentState == GameState.Gameplay;

        public event Action<GameState, GameState> OnStateChanged;

        private InputManager _inputManager;
        private int _lastStateChangeFrame = -1;
        private bool _isInitialized;

        public void Initialize(InputManager inputManager)
        {
            _inputManager = inputManager;
            _isInitialized = true;
            SetState(GameState.Intro, force: true);
        }

        public void SetState(GameState newState, bool force = false)
        {
            if (!force && newState == CurrentState)
                return;

            GameState previous = CurrentState;
            PreviousState = previous;
            CurrentState = newState;
            _lastStateChangeFrame = Time.frameCount;

            Time.timeScale = newState == GameState.Paused ? 0f : 1f;
            ApplyCursorForState(newState);

            if (_isInitialized)
                _inputManager?.ApplyState(newState);

            OnStateChanged?.Invoke(previous, newState);
        }

        public void Pause()
        {
            if (!CanPause || Time.frameCount == _lastStateChangeFrame)
                return;

            SetState(GameState.Paused);
        }

        public void Resume()
        {
            if (!IsPaused || Time.frameCount == _lastStateChangeFrame)
                return;

            SetState(GameState.Gameplay);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus && _isInitialized)
                ApplyCursorForState(CurrentState);
        }

        private static void ApplyCursorForState(GameState state)
        {
            switch (state)
            {
                case GameState.Gameplay:
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                    break;

                case GameState.MainMenu:
                case GameState.Paused:
                case GameState.GameOver:
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                    break;

                case GameState.Intro:
                case GameState.Cutscene:
                case GameState.Loading:
                default:
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = false;
                    break;
            }
        }
    }
}
