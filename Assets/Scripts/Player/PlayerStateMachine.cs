using System;

/// <summary>
/// Estados mutuamente excluyentes en los que puede encontrarse el jugador.
/// </summary>
public enum PlayerState
{
    /// <summary>Avance normal continuo a velocidad regular.</summary>
    Running,
    /// <summary>Avance acelerado temporal tras activar boost.</summary>
    Boosted,
    /// <summary>Desplazamiento lateral hacia el carril izquierdo.</summary>
    MovingLeft,
    /// <summary>Desplazamiento lateral hacia el carril derecho.</summary>
    MovingRight,
    /// <summary>Deslizamiento rápido hacia adelante con rotación visual desacoplada.</summary>
    Sliding,
    /// <summary>Detenido temporalmente mientras se mantiene el comando de alto.</summary>
    Stopped,
    /// <summary>Ejecutando un giro en esquina (bloquea inputs y movimiento hasta finalizar).</summary>
    Turning
}

/// <summary>
/// Comandos de entrada normalizados provenientes de GameMaster.
/// </summary>
public enum PlayerCommand
{
    /// <summary>Sin comando activo en el frame actual.</summary>
    None,
    /// <summary>Activa el estado Boosted.</summary>
    Run,
    /// <summary>Solicita cambio al carril izquierdo.</summary>
    Left,
    /// <summary>Solicita cambio al carril derecho.</summary>
    Right,
    /// <summary>Activa el estado Sliding.</summary>
    Slide,
    /// <summary>Solicita detener al jugador.</summary>
    Stop
}

/// <summary>
/// Máquina de estados finita del jugador que controla temporizadores, exclusión mutua de acciones y notificaciones de cambio de estado.
/// </summary>
public class PlayerStateMachine
{
    /// <summary>Datos de duraciones de cada acción del personaje (boostDuration, movementDuration, slideDuration).</summary>
    private readonly CharacterData data;

    /// <summary>Temporizador único restante (en segundos) del estado temporal actualmente activo.</summary>
    private float stateTimer;

    /// <summary>Estado actualmente activo del jugador.</summary>
    public PlayerState CurrentState { get; private set; } = PlayerState.Running;

    /// <summary>Tiempo restante en segundos del estado temporal actual (0 si no aplica).</summary>
    public float StateTimer => stateTimer;

    /// <summary>Indica si el estado actual permite iniciar un giro de esquina de inmediato (bloqueado durante cambios de carril, slide o giro).</summary>
    public bool CanExecuteTurn =>
        CurrentState != PlayerState.MovingLeft &&
        CurrentState != PlayerState.MovingRight &&
        CurrentState != PlayerState.Sliding &&
        CurrentState != PlayerState.Turning;

    /// <summary>Evento emitido cada vez que ocurre una transición válida: (estadoAnterior, estadoNuevo).</summary>
    public event Action<PlayerState, PlayerState> OnStateChanged;

    /// <summary>
    /// Inicializa la máquina de estados con la configuración de duraciones del personaje.
    /// </summary>
    public PlayerStateMachine(CharacterData characterData)
    {
        data = characterData;
    }

    /// <summary>
    /// Convierte el texto de entrada de GameMaster ("run", "left", "right", "slide", "stop") a un <see cref="PlayerCommand"/>.
    /// </summary>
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

    /// <summary>
    /// Actualiza el temporizador activo y evalúa transiciones de estado en función del comando recibido.
    /// </summary>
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

    /// <summary>
    /// Fuerza la entrada al estado <see cref="PlayerState.Turning"/> limpiando cualquier temporizador activo.
    /// </summary>
    public void EnterTurning()
    {
        stateTimer = 0f;
        TransitionTo(PlayerState.Turning);
    }

    /// <summary>
    /// Finaliza el estado <see cref="PlayerState.Turning"/> y devuelve al jugador al estado <see cref="PlayerState.Running"/>.
    /// </summary>
    public void ExitTurning()
    {
        stateTimer = 0f;
        TransitionTo(PlayerState.Running);
    }

    /// <summary>
    /// Determina si un estado depende de <see cref="stateTimer"/> para volver automáticamente a Running.
    /// </summary>
    private static bool IsTimedState(PlayerState state)
    {
        return state == PlayerState.Boosted ||
               state == PlayerState.MovingLeft ||
               state == PlayerState.MovingRight ||
               state == PlayerState.Sliding;
    }

    /// <summary>
    /// Cambia el estado actual a <paramref name="nextState"/> y notifica a los suscriptores de <see cref="OnStateChanged"/>.
    /// </summary>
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
