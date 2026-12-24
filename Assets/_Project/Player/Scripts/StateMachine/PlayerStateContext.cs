using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Contexto compartilhado entre os estados da PlayerStateMachine.
    /// Centraliza referências, Stance da arma e buffers de intenção de input.
    /// </summary>
    public sealed class PlayerStateContext
    {
        public readonly StateMachine Machine;
        public readonly PlayerMovement Movement;
        public readonly PlayerAnimator Animator;
        public readonly PlayerWeaponHandler WeaponHandler;
        public readonly PlayerVitals Vitals;
        public readonly PlayerCombatConfig CombatConfig;
        public readonly PlayerRigController RigController;
        public readonly PlayerCombatSensor CombatSensor;
        public readonly PlayerInteractionSensor InteractionSensor;

        public PlayerGroundedState GroundedState;
        public PlayerJumpState JumpState;
        public PlayerFallState FallState;
        public PlayerDrawSheatheState DrawSheatheState;
        public PlayerAttackState AttackState;
        public PlayerInteractState InteractState;
        public PlayerDeadState DeadState;

        public WeaponStance Stance { get; set; } = WeaponStance.Unarmed;
        public bool PendingQuickDrawAttack { get; set; }
        public IInteractable ActiveInteractable { get; set; }
        public bool IsInCombat => CombatSensor != null && CombatSensor.IsInCombat;

        private bool _drawRequested;
        private bool _attackRequested;
        private bool _interactRequested;
        private float _jumpBufferTimer;
        private Vector3 _pendingRootMotionDelta;

        public PlayerStateContext(
            StateMachine machine,
            PlayerMovement movement,
            PlayerAnimator animator,
            PlayerWeaponHandler weaponHandler,
            PlayerVitals vitals,
            PlayerCombatConfig combatConfig,
            PlayerRigController rigController,
            PlayerCombatSensor combatSensor,
            PlayerInteractionSensor interactionSensor)
        {
            Machine = machine;
            Movement = movement;
            Animator = animator;
            WeaponHandler = weaponHandler;
            Vitals = vitals;
            CombatConfig = combatConfig;
            RigController = rigController;
            CombatSensor = combatSensor;
            InteractionSensor = interactionSensor;
        }

        public void RequestDrawToggle() => _drawRequested = true;
        public void RequestAttack() => _attackRequested = true;
        public void RequestInteract() => _interactRequested = true;
        public void RequestJump(float bufferDuration) => _jumpBufferTimer = Mathf.Max(_jumpBufferTimer, bufferDuration);

        public void TickBuffers(float deltaTime)
        {
            if (_jumpBufferTimer > 0f)
                _jumpBufferTimer = Mathf.Max(0f, _jumpBufferTimer - deltaTime);
        }

        public bool ConsumeDrawRequest()
        {
            if (!_drawRequested) return false;
            _drawRequested = false;
            return true;
        }

        public bool ConsumeAttackRequest()
        {
            if (!_attackRequested) return false;
            _attackRequested = false;
            return true;
        }

        public bool ConsumeInteractRequest()
        {
            if (!_interactRequested) return false;
            _interactRequested = false;
            return true;
        }

        public bool ConsumeJumpRequest()
        {
            if (_jumpBufferTimer <= 0f) return false;
            _jumpBufferTimer = 0f;
            return true;
        }

        public void ClearActionRequests()
        {
            _drawRequested = false;
            _attackRequested = false;
            _interactRequested = false;
            _jumpBufferTimer = 0f;
        }

        public void AccumulateRootMotion(Vector3 delta)
        {
            _pendingRootMotionDelta += delta;
        }

        public Vector3 ConsumeRootMotionDelta()
        {
            Vector3 delta = _pendingRootMotionDelta;
            _pendingRootMotionDelta = Vector3.zero;
            return delta;
        }

        public void ClearRootMotionDelta()
        {
            _pendingRootMotionDelta = Vector3.zero;
        }
    }
}
