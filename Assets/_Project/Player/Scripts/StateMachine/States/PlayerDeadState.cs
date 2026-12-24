using PrototipoMove.Core;

namespace PrototipoMove.Player
{
    public sealed class PlayerDeadState : PlayerBaseState
    {
        public PlayerDeadState(PlayerStateContext context) : base(context) { }

        public override void Enter()
        {
            Ctx.ClearActionRequests();
            Ctx.WeaponHandler.SetHitboxActive(false);
            Ctx.RigController?.SetLookAimActive(false);
            Ctx.RigController?.SetDrawHandWeight(0f);
            Ctx.Animator.ForceClearOverlayLayers();
            Ctx.Animator.PlayBaseState(PlayerAnimator.DeathStateHash, 0.1f);
            Ctx.Animator.UpdateLocomotionParams(0f, Ctx.Stance == WeaponStance.Armed, isGrounded: Ctx.Movement.IsGroundedStable, isDead: true);
        }

        public override void Tick(float deltaTime)
        {
            Ctx.Movement.TickDeadGravity(deltaTime);
        }

        public override bool CanTransitionTo(IState nextState) => false;
    }
}
