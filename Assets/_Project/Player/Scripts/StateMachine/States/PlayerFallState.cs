using PrototipoMove.Core;

namespace PrototipoMove.Player
{
    public sealed class PlayerFallState : PlayerBaseState
    {
        public PlayerFallState(PlayerStateContext context) : base(context) { }

        public override void Enter()
        {
            // Se veio de um pulo, mantém a animação de Jump em andamento sem reiniciar o agachamento inicial.
            // Se caiu de uma borda, inicia diretamente na fase aérea do clipe.
            if (Ctx.Machine.PreviousState != Ctx.JumpState)
            {
                Ctx.Animator.PlayBaseState(PlayerAnimator.JumpStateHash, 0.12f, normalizedTimeOffset: 0.42f);
            }
        }

        public override void Tick(float deltaTime)
        {
            if (CheckDeathTransition())
                return;

            Ctx.ClearActionRequests();
            Ctx.Movement.TickMovement(deltaTime, speedMultiplier: 1f, allowRotation: true, allowSprint: false);
            Ctx.Animator.UpdateLocomotionParams(Ctx.Movement.NormalizedSpeed, Ctx.Stance == WeaponStance.Armed, isGrounded: false, isDead: false);

            if (Ctx.Movement.IsGroundedStable)
            {
                Ctx.Machine.ChangeState(Ctx.GroundedState);
            }
        }

        public override bool CanTransitionTo(IState nextState)
        {
            return nextState == Ctx.GroundedState || nextState == Ctx.DeadState;
        }
    }
}
