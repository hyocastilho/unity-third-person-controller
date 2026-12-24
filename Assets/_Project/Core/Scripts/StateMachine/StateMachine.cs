using System;

namespace PrototipoMove.Core
{
    /// <summary>
    /// Máquina de Estados Finita (FSM) genérica e zero-GC, reutilizável para Player e Inimigos.
    /// Única autoridade sobre o estado ativo e transições.
    /// </summary>
    public sealed class StateMachine
    {
        public IState CurrentState { get; private set; }
        public IState PreviousState { get; private set; }

        public event Action<IState, IState> OnStateChanged;

        public bool ChangeState(IState nextState, bool force = false)
        {
            if (nextState == null || nextState == CurrentState)
                return false;

            if (!force && CurrentState != null && !CurrentState.CanTransitionTo(nextState))
                return false;

            IState previous = CurrentState;
            CurrentState?.Exit();
            PreviousState = previous;
            CurrentState = nextState;
            CurrentState.Enter();

            OnStateChanged?.Invoke(previous, CurrentState);
            return true;
        }

        public void Tick(float deltaTime)
        {
            CurrentState?.Tick(deltaTime);
        }

        public void FixedTick(float fixedDeltaTime)
        {
            CurrentState?.FixedTick(fixedDeltaTime);
        }
    }
}
