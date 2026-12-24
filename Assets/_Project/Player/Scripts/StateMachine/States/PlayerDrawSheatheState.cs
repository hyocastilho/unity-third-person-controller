using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Estado de sacar/embainhar espada (tecla R) rodando na UpperBody Layer,
    /// permitindo locomoção moderada sem sobrepor ataques ou novos saques.
    /// </summary>
    public sealed class PlayerDrawSheatheState : PlayerBaseState
    {
        private bool _targetArmed;
        private bool _weaponSwitched;
        private float _elapsed;
        private float _duration;
        private float _switchTime;

        public PlayerDrawSheatheState(PlayerStateContext context) : base(context) { }

        public override void Enter()
        {
            _elapsed = 0f;
            _weaponSwitched = false;
            _targetArmed = Ctx.Stance == WeaponStance.Unarmed;

            _duration = Ctx.CombatConfig != null ? Ctx.CombatConfig.drawSwordCooldown : 0.75f;
            _switchTime = Ctx.CombatConfig != null
                ? (_targetArmed ? Ctx.CombatConfig.drawEquipFallbackDelay : Ctx.CombatConfig.sheatheFallbackDelay)
                : 0.22f;

            Ctx.ClearActionRequests();
            if (_targetArmed)
                Ctx.Animator.PlayUpperBodyState(PlayerAnimator.DrawSwordStateHash, 0.08f, 0f);
            else
                Ctx.Animator.PlayUpperBodyState(PlayerAnimator.SheatheSwordStateHash, 0.08f, 1f);
            Ctx.RigController?.SetDrawHandWeight(0.85f, Ctx.WeaponHandler.HipSocket);
        }

        public override void Tick(float deltaTime)
        {
            if (CheckDeathTransition())
                return;

            _elapsed += deltaTime;
            Ctx.ClearActionRequests();

            // Permite caminhar durante o saque (UpperBody Layer), sem sprint
            Ctx.Movement.TickMovement(deltaTime, speedMultiplier: 0.75f, allowRotation: true, allowSprint: false);
            Ctx.Animator.UpdateLocomotionParams(Ctx.Movement.NormalizedSpeed, Ctx.Stance == WeaponStance.Armed, isGrounded: Ctx.Movement.IsGroundedStable, isDead: false);

            if (!_weaponSwitched && _elapsed >= _switchTime)
            {
                ApplyWeaponSwitch();
            }

            if (_elapsed >= _duration)
            {
                if (!_weaponSwitched)
                    ApplyWeaponSwitch();

                Ctx.Machine.ChangeState(Ctx.Movement.IsGroundedStable ? (IState)Ctx.GroundedState : Ctx.FallState);
            }
        }

        public override void Exit()
        {
            Ctx.Animator.ClearUpperBodyLayer();
            Ctx.RigController?.SetDrawHandWeight(0f);
        }

        public override bool CanTransitionTo(IState nextState)
        {
            if (nextState == Ctx.DeadState) return true;
            return _elapsed >= _duration && (nextState == Ctx.GroundedState || nextState == Ctx.FallState);
        }

        public void NotifyAnimationEventSwitch()
        {
            if (!_weaponSwitched)
                ApplyWeaponSwitch();
        }

        private void ApplyWeaponSwitch()
        {
            _weaponSwitched = true;
            Ctx.Stance = _targetArmed ? WeaponStance.Armed : WeaponStance.Unarmed;
            if (_targetArmed)
                Ctx.WeaponHandler.EquipWeaponToHand();
            else
                Ctx.WeaponHandler.SheatheWeaponToHip();

            Ctx.RigController?.SetDrawHandWeight(0f);
        }
    }
}
