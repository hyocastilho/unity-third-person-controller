using PrototipoMove.Core;

namespace PrototipoMove.Player
{
    public abstract class PlayerBaseState : IState
    {
        protected readonly PlayerStateContext Ctx;

        protected PlayerBaseState(PlayerStateContext context)
        {
            Ctx = context;
        }

        public virtual void Enter() { }
        public virtual void Tick(float deltaTime) { }
        public virtual void FixedTick(float fixedDeltaTime) { }
        public virtual void Exit() { }
        public virtual bool CanTransitionTo(IState nextState) => true;

        protected bool CheckDeathTransition()
        {
            if (Ctx.Vitals != null && Ctx.Vitals.IsDead)
            {
                Ctx.Machine.ChangeState(Ctx.DeadState, force: true);
                return true;
            }
            return false;
        }
    }
}
