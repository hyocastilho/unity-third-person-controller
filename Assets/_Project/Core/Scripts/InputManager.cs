using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PrototipoMove.Core
{
    /// <summary>
    /// Centraliza o acesso ao InputActionAsset e alterna os Action Maps conforme o GameState.
    /// </summary>
    public class InputManager : MonoBehaviour
    {
        [Header("Asset de Input")]
        [SerializeField] private InputActionAsset inputActions;

        public InputActionAsset ActionsAsset => inputActions;

        public Vector2 MoveInput =>
            _playerMap != null && _playerMap.enabled && _moveAction != null
                ? _moveAction.ReadValue<Vector2>()
                : Vector2.zero;

        public Vector2 LookInput =>
            _playerMap != null && _playerMap.enabled && _lookAction != null
                ? _lookAction.ReadValue<Vector2>()
                : Vector2.zero;

        public bool IsCurrentLookGamepad => _lookAction?.activeControl?.device is Gamepad;

        public bool IsSprintPressed =>
            _playerMap != null && _playerMap.enabled && _sprintAction != null && _sprintAction.IsPressed();

        public event Action OnJumpPerformed;
        public event Action OnAttackPerformed;
        public event Action OnDrawWeaponPerformed;
        public event Action OnInteractPerformed;
        public event Action OnToggleCameraPerformed;
        public event Action OnPausePerformed;
        public event Action OnUICancelPerformed;

        private InputActionMap _playerMap;
        private InputActionMap _uiMap;

        private InputAction _moveAction;
        private InputAction _lookAction;
        private InputAction _sprintAction;
        private InputAction _jumpAction;
        private InputAction _attackAction;
        private InputAction _drawWeaponAction;
        private InputAction _interactAction;
        private InputAction _toggleCameraAction;
        private InputAction _playerPauseAction;
        private InputAction _uiCancelAction;
        private InputAction _uiPauseAction;

        private bool _isInitialized;

        public void Initialize()
        {
            if (_isInitialized)
                return;

            if (inputActions == null)
            {
                Debug.LogError("[InputManager] InputActionAsset não atribuído no Inspector de _Core.");
                return;
            }

            _playerMap = inputActions.FindActionMap("Player", throwIfNotFound: false);
            _uiMap = inputActions.FindActionMap("UI", throwIfNotFound: false);

            if (_playerMap == null)
                Debug.LogError("[InputManager] Action Map 'Player' não encontrado no InputActionAsset.");
            if (_uiMap == null)
                Debug.LogError("[InputManager] Action Map 'UI' não encontrado no InputActionAsset.");

            if (_playerMap != null)
            {
                _moveAction = _playerMap.FindAction("Move", throwIfNotFound: false);
                _lookAction = _playerMap.FindAction("Look", throwIfNotFound: false);
                _sprintAction = _playerMap.FindAction("Sprint", throwIfNotFound: false);
                _jumpAction = _playerMap.FindAction("Jump", throwIfNotFound: false);
                _attackAction = _playerMap.FindAction("Attack", throwIfNotFound: false);
                _drawWeaponAction = _playerMap.FindAction("DrawWeapon", throwIfNotFound: false);
                _interactAction = _playerMap.FindAction("Interact", throwIfNotFound: false);
                _toggleCameraAction = _playerMap.FindAction("ToggleCamera", throwIfNotFound: false);
                _playerPauseAction = _playerMap.FindAction("Pause", throwIfNotFound: false);
            }

            if (_uiMap != null)
            {
                _uiCancelAction = _uiMap.FindAction("Cancel", throwIfNotFound: false);
                _uiPauseAction = _uiMap.FindAction("Pause", throwIfNotFound: false);
            }

            SubscribeActionCallbacks();
            _isInitialized = true;
        }

        public void ApplyState(GameState state)
        {
            if (!_isInitialized)
                return;

            switch (state)
            {
                case GameState.Gameplay:
                    _uiMap?.Disable();
                    _playerMap?.Enable();
                    break;

                case GameState.MainMenu:
                case GameState.Paused:
                case GameState.GameOver:
                    _playerMap?.Disable();
                    _uiMap?.Enable();
                    break;

                case GameState.Intro:
                case GameState.Cutscene:
                case GameState.Loading:
                default:
                    _playerMap?.Disable();
                    _uiMap?.Disable();
                    break;
            }
        }

        private void OnDestroy()
        {
            UnsubscribeActionCallbacks();
            _playerMap?.Disable();
            _uiMap?.Disable();
            _isInitialized = false;
        }

        private void SubscribeActionCallbacks()
        {
            if (_jumpAction != null)
                _jumpAction.performed += HandleJumpPerformed;

            if (_attackAction != null)
                _attackAction.performed += HandleAttackPerformed;

            if (_drawWeaponAction != null)
                _drawWeaponAction.performed += HandleDrawWeaponPerformed;

            if (_interactAction != null)
                _interactAction.performed += HandleInteractPerformed;

            if (_toggleCameraAction != null)
                _toggleCameraAction.performed += HandleToggleCameraPerformed;

            if (_playerPauseAction != null)
                _playerPauseAction.performed += HandlePausePerformed;

            if (_uiCancelAction != null)
                _uiCancelAction.performed += HandleUICancelPerformed;

            if (_uiPauseAction != null)
                _uiPauseAction.performed += HandleUICancelPerformed;
        }

        private void UnsubscribeActionCallbacks()
        {
            if (_jumpAction != null)
                _jumpAction.performed -= HandleJumpPerformed;

            if (_attackAction != null)
                _attackAction.performed -= HandleAttackPerformed;

            if (_drawWeaponAction != null)
                _drawWeaponAction.performed -= HandleDrawWeaponPerformed;

            if (_interactAction != null)
                _interactAction.performed -= HandleInteractPerformed;

            if (_toggleCameraAction != null)
                _toggleCameraAction.performed -= HandleToggleCameraPerformed;

            if (_playerPauseAction != null)
                _playerPauseAction.performed -= HandlePausePerformed;

            if (_uiCancelAction != null)
                _uiCancelAction.performed -= HandleUICancelPerformed;

            if (_uiPauseAction != null)
                _uiPauseAction.performed -= HandleUICancelPerformed;
        }

        private void HandleJumpPerformed(InputAction.CallbackContext context)
        {
            OnJumpPerformed?.Invoke();
        }

        private void HandleAttackPerformed(InputAction.CallbackContext context)
        {
            OnAttackPerformed?.Invoke();
        }

        private void HandleDrawWeaponPerformed(InputAction.CallbackContext context)
        {
            OnDrawWeaponPerformed?.Invoke();
        }

        private void HandleInteractPerformed(InputAction.CallbackContext context)
        {
            OnInteractPerformed?.Invoke();
        }

        private void HandleToggleCameraPerformed(InputAction.CallbackContext context)
        {
            OnToggleCameraPerformed?.Invoke();
        }

        private void HandlePausePerformed(InputAction.CallbackContext context)
        {
            OnPausePerformed?.Invoke();
        }

        private void HandleUICancelPerformed(InputAction.CallbackContext context)
        {
            OnUICancelPerformed?.Invoke();
        }
    }
}
