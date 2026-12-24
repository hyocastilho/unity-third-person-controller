using PrototipoMove.Core;

namespace PrototipoMove.Player
{
    public sealed class PlayerJumpState : PlayerBaseState
    {
        private float _elapsed;

        public PlayerJumpState(PlayerStateContext context) : base(context) { }

        public override void Enter()
        {
            _elapsed = 0f;
            Ctx.Movement.ExecuteJump();
            Ctx.Animator.PlayBaseState(PlayerAnimator.JumpStateHash, 0.08f);
        }

        public override void Tick(float deltaTime)
        {
            if (CheckDeathTransition())
                return;

            _elapsed += deltaTime;
            Ctx.ClearActionRequests();
            Ctx.Movement.TickMovement(deltaTime, speedMultiplier: 1f, allowRotation: true, allowSprint: false);
            Ctx.Animator.UpdateLocomotionParams(Ctx.Movement.NormalizedSpeed, Ctx.Stance == WeaponStance.Armed, isGrounded: false, isDead: false);

            if (_elapsed > 0.1f && Ctx.Movement.VerticalSpeed <= 0f)
            {
                Ctx.Machine.ChangeState(Ctx.FallState);
            }
            else if (_elapsed > 0.12f && Ctx.Movement.IsGroundedStable)
            {
                Ctx.Machine.ChangeState(Ctx.GroundedState);
            }
        }

        public override bool CanTransitionTo(IState nextState)
        {
            return nextState == Ctx.FallState || nextState == Ctx.GroundedState || nextState == Ctx.DeadState;
        }
    }
}
