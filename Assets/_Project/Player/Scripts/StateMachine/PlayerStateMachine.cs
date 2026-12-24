using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Autoridade única sobre os estados de movimentação e combate do Player.
    /// Elimina conflitos entre PlayerMovement, PlayerAnimator e PlayerCombatController.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerMovement))]
    [RequireComponent(typeof(PlayerAnimator))]
    [RequireComponent(typeof(PlayerWeaponHandler))]
    public class PlayerStateMachine : MonoBehaviour
    {
        [Header("Configuração de Combate")]
        [SerializeField] private PlayerCombatConfig combatConfig;

        [Header("Buffer de Input")]
        [SerializeField, Min(0f)] private float jumpBufferDuration = 0.12f;

        private StateMachine _machine;
        private PlayerStateContext _context;
        private InputManager _inputManager;
        private GameStateManager _gameStateManager;
        private bool _isInputSubscribed;
        private bool _isVitalsSubscribed;

        public IState CurrentState => _machine?.CurrentState;
        public WeaponStance CurrentStance => _context != null ? _context.Stance : WeaponStance.Unarmed;
        public bool IsInCombat => _context != null && _context.IsInCombat;

        private void Awake()
        {
            var movement = GetComponent<PlayerMovement>();
            var animator = GetComponent<PlayerAnimator>();
            var weaponHandler = GetComponent<PlayerWeaponHandler>();
            var vitals = GetComponent<PlayerVitals>();
            var rigController = GetComponent<PlayerRigController>();

            if (combatConfig == null)
                combatConfig = weaponHandler.Config;

            _machine = new StateMachine();
            var combatSensor = new PlayerCombatSensor(transform, combatConfig);
            var interactionSensor = new PlayerInteractionSensor(transform);
            _context = new PlayerStateContext(_machine, movement, animator, weaponHandler, vitals, combatConfig, rigController, combatSensor, interactionSensor);

            _context.GroundedState = new PlayerGroundedState(_context);
            _context.JumpState = new PlayerJumpState(_context);
            _context.FallState = new PlayerFallState(_context);
            _context.DrawSheatheState = new PlayerDrawSheatheState(_context);
            _context.AttackState = new PlayerAttackState(_context);
            _context.InteractState = new PlayerInteractState(_context);
            _context.DeadState = new PlayerDeadState(_context);

            movement.SetDrivenByStateMachine(true);
            animator.SetDrivenByStateMachine(true);
        }

        private void OnEnable()
        {
            TrySubscribeInput();
            TrySubscribeVitals();
        }

        private void Start()
        {
            TrySubscribeInput();
            TrySubscribeVitals();
            if (_context.Vitals != null && _context.Vitals.IsDead)
                _machine.ChangeState(_context.DeadState, force: true);
            else
                _machine.ChangeState(_context.GroundedState, force: true);
        }

        private void OnDisable()
        {
            UnsubscribeInput();
            UnsubscribeVitals();
            _context?.ClearActionRequests();
        }

        private void Update()
        {
            if (Time.deltaTime <= 0f)
                return;

            if (_context.Vitals != null && _context.Vitals.IsDead)
            {
                if (_machine.CurrentState != _context.DeadState)
                    _machine.ChangeState(_context.DeadState, force: true);

                _context.ClearActionRequests();
                _machine.Tick(Time.deltaTime);
                return;
            }

            if (_gameStateManager != null && _gameStateManager.CurrentState != GameState.Gameplay)
            {
                _context.ClearActionRequests();
                return;
            }

            _context.CombatSensor?.Tick(Time.deltaTime);
            bool publishPrompt = _machine.CurrentState == _context.GroundedState;
            _context.InteractionSensor?.Tick(Time.deltaTime, publishPrompt);
            _context.TickBuffers(Time.deltaTime);
            _machine.Tick(Time.deltaTime);
        }

        private void FixedUpdate()
        {
            if (_gameStateManager != null && _gameStateManager.CurrentState != GameState.Gameplay)
                return;

            _machine.FixedTick(Time.fixedDeltaTime);
        }

        public void NotifyAnimEventWeaponSwitch()
        {
            if (_machine.CurrentState == _context.DrawSheatheState)
                _context.DrawSheatheState.NotifyAnimationEventSwitch();
        }

        public void NotifyAnimEventHitWindow(bool open)
        {
            if (_machine.CurrentState == _context.AttackState)
            {
                if (open) _context.AttackState.OpenHitWindow();
                else _context.AttackState.CloseHitWindow();
            }
        }

        public void AccumulateRootMotion(Vector3 delta)
        {
            if (_machine != null && _context != null && _machine.CurrentState == _context.AttackState)
            {
                _context.AccumulateRootMotion(delta);
            }
        }

        private void TrySubscribeInput()
        {
            if (_isInputSubscribed || GameCore.Instance == null)
                return;

            _inputManager = GameCore.Instance.Input;
            _gameStateManager = GameCore.Instance.GameState;
            if (_inputManager == null)
                return;

            _inputManager.OnJumpPerformed += HandleJumpInput;
            _inputManager.OnDrawWeaponPerformed += HandleDrawWeaponInput;
            _inputManager.OnAttackPerformed += HandleAttackInput;
            _inputManager.OnInteractPerformed += HandleInteractInput;
            _isInputSubscribed = true;
        }

        private void UnsubscribeInput()
        {
            if (!_isInputSubscribed)
                return;

            if (_inputManager != null)
            {
                _inputManager.OnJumpPerformed -= HandleJumpInput;
                _inputManager.OnDrawWeaponPerformed -= HandleDrawWeaponInput;
                _inputManager.OnAttackPerformed -= HandleAttackInput;
                _inputManager.OnInteractPerformed -= HandleInteractInput;
            }
            _isInputSubscribed = false;
        }

        private void TrySubscribeVitals()
        {
            if (_isVitalsSubscribed || _context == null || _context.Vitals == null)
                return;

            _context.Vitals.OnDied += HandlePlayerDied;
            _isVitalsSubscribed = true;
        }

        private void UnsubscribeVitals()
        {
            if (!_isVitalsSubscribed)
                return;

            if (_context != null && _context.Vitals != null)
                _context.Vitals.OnDied -= HandlePlayerDied;

            _isVitalsSubscribed = false;
        }

        private void HandlePlayerDied()
        {
            if (_machine != null && _context != null)
                _machine.ChangeState(_context.DeadState, force: true);
        }

        private void HandleJumpInput()
        {
            if (_gameStateManager != null && _gameStateManager.CurrentState != GameState.Gameplay)
                return;
            _context.RequestJump(jumpBufferDuration);
        }

        private void HandleDrawWeaponInput()
        {
            if (_gameStateManager != null && _gameStateManager.CurrentState != GameState.Gameplay)
                return;
            _context.RequestDrawToggle();
        }

        private void HandleAttackInput()
        {
            if (_gameStateManager != null && _gameStateManager.CurrentState != GameState.Gameplay)
                return;
            _context.RequestAttack();
        }

        private void HandleInteractInput()
        {
            if (_gameStateManager != null && _gameStateManager.CurrentState != GameState.Gameplay)
                return;
            _context.RequestInteract();
        }
    }
}
