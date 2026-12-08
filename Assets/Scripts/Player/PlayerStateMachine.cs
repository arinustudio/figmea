using System;

public enum PlayerState
{
    Running,
    Boosted,
    MovingLeft,
    MovingRight,
    Sliding,
    Stopped,
    Turning
}

public enum PlayerCommand
{
    None,
    Run,
    Left,
    Right,
    Slide,
    Stop
}

public class PlayerStateMachine
{
    private readonly CharacterData data;
    private float stateTimer;

    public PlayerState CurrentState { get; private set; } = PlayerState.Running;
    public float StateTimer => stateTimer;

    public bool CanExecuteTurn =>
        CurrentState != PlayerState.MovingLeft &&
        CurrentState != PlayerState.MovingRight &&
        CurrentState != PlayerState.Sliding &&
        CurrentState != PlayerState.Turning;

    public event Action<PlayerState, PlayerState> OnStateChanged;

    public PlayerStateMachine(CharacterData characterData)
    {
        data = characterData;
    }

    public static PlayerCommand ParseCommand(string rawInput)
    {
        switch (rawInput)
        {
            case "run": return PlayerCommand.Run;
            case "left": return PlayerCommand.Left;
            case "right": return PlayerCommand.Right;
            case "slide": return PlayerCommand.Slide;
            case "stop": return PlayerCommand.Stop;
            default: return PlayerCommand.None;
        }
    }

    public void Tick(float deltaTime, PlayerCommand command, Func<int, bool> canChangeLane, Action<int> onLaneChangeCommitted)
    {
        if (CurrentState == PlayerState.Turning)
        {
            return;
        }

        if (IsTimedState(CurrentState))
        {
            stateTimer -= deltaTime;
            if (stateTimer <= 0f)
            {
                stateTimer = 0f;
                TransitionTo(PlayerState.Running);
            }
            return;
        }

        if (CurrentState == PlayerState.Stopped)
        {
            if (command != PlayerCommand.Stop)
            {
                TransitionTo(PlayerState.Running);
            }
            return;
        }

        // CurrentState == PlayerState.Running
        switch (command)
        {
            case PlayerCommand.Run:
                stateTimer = data.boostDuration;
                TransitionTo(PlayerState.Boosted);
                break;

            case PlayerCommand.Left:
                if (canChangeLane != null && canChangeLane(-1))
                {
                    onLaneChangeCommitted?.Invoke(-1);
                    stateTimer = data.movementDuration;
                    TransitionTo(PlayerState.MovingLeft);
                }
                break;

            case PlayerCommand.Right:
                if (canChangeLane != null && canChangeLane(1))
                {
                    onLaneChangeCommitted?.Invoke(1);
                    stateTimer = data.movementDuration;
                    TransitionTo(PlayerState.MovingRight);
                }
                break;

            case PlayerCommand.Slide:
                stateTimer = data.slideDuration;
                TransitionTo(PlayerState.Sliding);
                break;

            case PlayerCommand.Stop:
                TransitionTo(PlayerState.Stopped);
                break;
        }
    }

    public void EnterTurning()
    {
        stateTimer = 0f;
        TransitionTo(PlayerState.Turning);
    }

    public void ExitTurning()
    {
        stateTimer = 0f;
        TransitionTo(PlayerState.Running);
    }

    private static bool IsTimedState(PlayerState state)
    {
        return state == PlayerState.Boosted ||
               state == PlayerState.MovingLeft ||
               state == PlayerState.MovingRight ||
               state == PlayerState.Sliding;
    }

    private void TransitionTo(PlayerState nextState)
    {
        if (CurrentState == nextState)
        {
            return;
        }

        PlayerState previous = CurrentState;
        CurrentState = nextState;
        OnStateChanged?.Invoke(previous, nextState);
    }
}
