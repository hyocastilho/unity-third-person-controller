namespace PrototipoMove.Core
{
    /// <summary>
    /// Contrato base para estados gerenciados pela StateMachine.
    /// </summary>
    public interface IState
    {
        void Enter();
        void Tick(float deltaTime);
        void FixedTick(float fixedDeltaTime);
        void Exit();
        bool CanTransitionTo(IState nextState);
    }
}
