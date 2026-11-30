namespace SubZeroProtocol.Core.Patterns
{
    public interface IState<TContext>
    {
        string Name { get; }
        void Enter(TContext ctx);
        void Update(TContext ctx, float dt);
        void Exit(TContext ctx);
    }

    /// <summary>
    /// Reusable Finite State Machine (State pattern) driving enemy behavior transitions.
    /// </summary>
    public class StateMachine<TContext>
    {
        private readonly TContext _context;
        private IState<TContext> _currentState;

        public IState<TContext> CurrentState { get { return _currentState; } }
        public string CurrentStateName { get { return _currentState != null ? _currentState.Name : "None"; } }

        public StateMachine(TContext context)
        {
            _context = context;
        }

        public void ChangeState(IState<TContext> newState)
        {
            if (newState == null) return;
            if (_currentState == newState) return;

            if (_currentState != null)
                _currentState.Exit(_context);

            _currentState = newState;
            _currentState.Enter(_context);
        }

        public void Update(float dt)
        {
            if (_currentState != null)
                _currentState.Update(_context, dt);
        }
    }
}
