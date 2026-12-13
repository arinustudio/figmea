using System;
using UnityEngine;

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
    /// <summary>Frenado rápido desde estado Boosted antes de detenerse o reanudar marcha.</summary>
    Braking,
    /// <summary>Detenido temporalmente mientras se mantiene el comando de alto.</summary>
    Stopped,
    /// <summary>Ejecutando un giro en esquina (bloquea inputs y movimiento hasta finalizar).</summary>
    Turning,
    /// <summary>Alineando suavemente hacia un carril destino en un embudo o cambio de ancho (bloquea inputs hasta finalizar).</summary>
    AligningLane,
    /// <summary>Detenido en un punto de decisión (DeadEnd, banqueta cuadrada o desvío opcional) esperando elección del jugador; el reloj sigue corriendo.</summary>
    WaitingDecision
}

/// <summary>
/// Comandos de entrada normalizados provenientes de GameMaster.
/// </summary>
public enum PlayerCommand
{
    /// <summary>Sin comando activo en el frame actual.</summary>
    None,
    /// <summary>Activa el estado Boosted (o continuar recto en WaitingDecision).</summary>
    Run,
    /// <summary>Solicita cambio al carril izquierdo (o elegir rama izquierda en WaitingDecision).</summary>
    Left,
    /// <summary>Solicita cambio al carril derecho (o elegir rama derecha en WaitingDecision).</summary>
    Right,
    /// <summary>Activa el estado Sliding.</summary>
    Slide,
    /// <summary>Solicita detener al jugador.</summary>
    Stop
}

/// <summary>
/// Opciones de dirección permitidas mientras el jugador está en <see cref="PlayerState.WaitingDecision"/>.
/// </summary>
public readonly struct DecisionOptions
{
    /// <summary>Permite elegir Left.</summary>
    public bool AllowLeft { get; }

    /// <summary>Permite elegir Right.</summary>
    public bool AllowRight { get; }

    /// <summary>Permite elegir Run (seguir recto).</summary>
    public bool AllowStraight { get; }

    public DecisionOptions(bool allowLeft, bool allowRight, bool allowStraight)
    {
        AllowLeft = allowLeft;
        AllowRight = allowRight;
        AllowStraight = allowStraight;
    }

    public static DecisionOptions None => new DecisionOptions(false, false, false);
}

/// <summary>
/// Máquina de estados finita del jugador que controla temporizadores de boost y acción, encadenamiento de acciones, frenado, giros, alineaciones y decisiones de cruce.
/// </summary>
public class PlayerStateMachine
{
    private const float MinActionDuration = 0.02f;

    /// <summary>Datos de duraciones y multiplicadores de acción del personaje.</summary>
    private readonly CharacterData data;

    /// <summary>Temporizador restante (en segundos) de la ventana de boost activa.</summary>
    private float boostTimer;

    /// <summary>Temporizador restante (en segundos) de la acción temporal actualmente en ejecución.</summary>
    private float actionTimer;

    /// <summary>Cantidad de desplazamientos laterales consecutivos encadenados durante el boost.</summary>
    private int lateralChainCount;

    /// <summary>Cantidad de deslizamientos consecutivos encadenados durante el boost.</summary>
    private int slideChainCount;

    /// <summary>Opciones válidas activas durante <see cref="PlayerState.WaitingDecision"/>.</summary>
    private DecisionOptions activeDecisionOptions;

    /// <summary>Estado actualmente activo del jugador.</summary>
    public PlayerState CurrentState { get; private set; } = PlayerState.Running;

    /// <summary>Tiempo restante en segundos de la acción actual o del boost si no hay acción en curso.</summary>
    public float StateTimer => actionTimer > 0f ? actionTimer : boostTimer;

    /// <summary>Tiempo restante en segundos de la ventana de boost.</summary>
    public float BoostTimer => boostTimer;

    /// <summary>Indica si el boost sigue activo.</summary>
    public bool IsBoostActive => boostTimer > 0f;

    /// <summary>Indica si el jugador está actualmente en Boosted o Sliding (usado para detectar tropiezo en DeadEnd).</summary>
    public bool IsBoostOrSlideActive =>
        CurrentState == PlayerState.Boosted ||
        CurrentState == PlayerState.Sliding ||
        boostTimer > 0f;

    /// <summary>Multiplicador de velocidad/duración activo para la acción actual (1f fuera de boost).</summary>
    public float CurrentActionMultiplier { get; private set; } = 1f;

    /// <summary>Duración configurada en segundos de la acción actual (0f si no aplica).</summary>
    public float CurrentActionDuration { get; private set; }

    /// <summary>Progreso normalizado [0, 1] de la acción actual.</summary>
    public float NormalizedActionProgress =>
        CurrentActionDuration > 0f ? Mathf.Clamp01(1f - actionTimer / CurrentActionDuration) : 1f;

    /// <summary>Dirección del giro activo (-1 izquierda, +1 derecha, 0 ninguno).</summary>
    public int CurrentTurnDirection { get; private set; }

    /// <summary>Indica si el estado actual permite iniciar un giro de esquina o transición de cruce de inmediato.</summary>
    public bool CanExecuteTurn =>
        CurrentState != PlayerState.MovingLeft &&
        CurrentState != PlayerState.MovingRight &&
        CurrentState != PlayerState.Sliding &&
        CurrentState != PlayerState.Turning &&
        CurrentState != PlayerState.AligningLane &&
        CurrentState != PlayerState.WaitingDecision;

    /// <summary>Evento emitido cada vez que ocurre una transición válida: (estadoAnterior, estadoNuevo).</summary>
    public event Action<PlayerState, PlayerState> OnStateChanged;

    /// <summary>Evento emitido cuando el jugador selecciona una opción válida en <see cref="PlayerState.WaitingDecision"/>.</summary>
    public event Action<PlayerCommand> OnDecisionSelected;

    /// <summary>Hook emitido cuando el jugador llega en Boosted o Sliding a un carril DeadEnd (reservado para sistema de tropiezo/choque).</summary>
    public event Action OnDeadEndStumble;

    /// <summary>
    /// Inicializa la máquina de estados con la configuración de duraciones y multiplicadores del personaje.
    /// </summary>
    public PlayerStateMachine(CharacterData characterData)
    {
        data = characterData;
    }

    /// <summary>
    /// Actualiza temporizadores de boost y acción y evalúa transiciones de estado en función del comando recibido.
    /// </summary>
    public void Tick(float deltaTime, PlayerCommand command, Func<int, bool> canChangeLane, Action<int> onLaneChangeCommitted)
    {
        if (CurrentState == PlayerState.Turning || CurrentState == PlayerState.AligningLane)
        {
            return;
        }

        if (CurrentState == PlayerState.WaitingDecision)
        {
            switch (command)
            {
                case PlayerCommand.Left:
                    if (activeDecisionOptions.AllowLeft)
                    {
                        OnDecisionSelected?.Invoke(PlayerCommand.Left);
                    }
                    break;

                case PlayerCommand.Right:
                    if (activeDecisionOptions.AllowRight)
                    {
                        OnDecisionSelected?.Invoke(PlayerCommand.Right);
                    }
                    break;

                case PlayerCommand.Run:
                    if (activeDecisionOptions.AllowStraight)
                    {
                        OnDecisionSelected?.Invoke(PlayerCommand.Run);
                    }
                    break;
            }
            return;
        }

        if (boostTimer > 0f)
        {
            boostTimer = Mathf.Max(0f, boostTimer - deltaTime);
        }

        if (IsTimedActionState(CurrentState))
        {
            actionTimer -= deltaTime;
            if (actionTimer <= 0f)
            {
                actionTimer = 0f;
                CurrentActionMultiplier = 1f;
                CurrentActionDuration = 0f;

                if (CurrentState == PlayerState.Braking)
                {
                    TransitionTo(command == PlayerCommand.Stop ? PlayerState.Stopped : PlayerState.Running);
                }
                else if (boostTimer > 0f)
                {
                    TransitionTo(PlayerState.Boosted);
                }
                else
                {
                    ResetChains();
                    TransitionTo(PlayerState.Running);
                }
            }
            return;
        }

        if (CurrentState == PlayerState.Boosted)
        {
            if (boostTimer <= 0f)
            {
                ResetChains();
                CurrentActionMultiplier = 1f;
                TransitionTo(PlayerState.Running);
                return;
            }

            if (!data.enableBoostActionChaining)
            {
                return;
            }

            switch (command)
            {
                case PlayerCommand.Left:
                case PlayerCommand.Right:
                    int delta = command == PlayerCommand.Left ? -1 : 1;
                    if (canChangeLane != null && canChangeLane(delta))
                    {
                        onLaneChangeCommitted?.Invoke(delta);
                        slideChainCount = 0;
                        lateralChainCount++;
                        float baseMult = Mathf.Max(1f, data.boostActionBaseMultiplier);
                        float mult = baseMult + (lateralChainCount - 1) * Mathf.Max(0f, data.lateralChainStep);
                        CurrentActionMultiplier = mult;
                        CurrentActionDuration = Mathf.Max(MinActionDuration, data.movementDuration / mult);
                        actionTimer = CurrentActionDuration;
                        TransitionTo(delta < 0 ? PlayerState.MovingLeft : PlayerState.MovingRight);
                    }
                    break;

                case PlayerCommand.Slide:
                    lateralChainCount = 0;
                    slideChainCount++;
                    float slideBaseMult = Mathf.Max(1f, data.boostActionBaseMultiplier);
                    float maxSlide = Mathf.Max(slideBaseMult, data.slideChainMaxMultiplier);
                    float slideMult = (slideChainCount % 2 == 1) ? slideBaseMult : maxSlide;
                    CurrentActionMultiplier = slideMult;
                    CurrentActionDuration = Mathf.Max(MinActionDuration, data.slideDuration / slideMult);
                    actionTimer = CurrentActionDuration;
                    TransitionTo(PlayerState.Sliding);
                    break;

                case PlayerCommand.Stop:
                    boostTimer = 0f;
                    ResetChains();
                    CurrentActionMultiplier = 1f;
                    CurrentActionDuration = Mathf.Max(MinActionDuration, data.boostedBrakeDuration);
                    actionTimer = CurrentActionDuration;
                    TransitionTo(PlayerState.Braking);
                    break;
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
                ResetChains();
                CurrentActionMultiplier = 1f;
                CurrentActionDuration = 0f;
                boostTimer = Mathf.Max(MinActionDuration, data.ActiveBoostDuration);
                TransitionTo(PlayerState.Boosted);
                break;

            case PlayerCommand.Left:
            case PlayerCommand.Right:
                int delta = command == PlayerCommand.Left ? -1 : 1;
                if (canChangeLane != null && canChangeLane(delta))
                {
                    onLaneChangeCommitted?.Invoke(delta);
                    ResetChains();
                    CurrentActionMultiplier = 1f;
                    CurrentActionDuration = Mathf.Max(MinActionDuration, data.movementDuration);
                    actionTimer = CurrentActionDuration;
                    TransitionTo(delta < 0 ? PlayerState.MovingLeft : PlayerState.MovingRight);
                }
                break;

            case PlayerCommand.Slide:
                ResetChains();
                CurrentActionMultiplier = 1f;
                CurrentActionDuration = Mathf.Max(MinActionDuration, data.slideDuration);
                actionTimer = CurrentActionDuration;
                TransitionTo(PlayerState.Sliding);
                break;

            case PlayerCommand.Stop:
                ResetChains();
                CurrentActionMultiplier = 1f;
                CurrentActionDuration = 0f;
                TransitionTo(PlayerState.Stopped);
                break;
        }
    }

    /// <summary>
    /// Fuerza la entrada al estado <see cref="PlayerState.Turning"/> registrando la dirección del giro y limpiando temporizadores y cadenas.
    /// </summary>
    public void EnterTurning(float rotationDegrees)
    {
        bool wasBoosted = boostTimer > 0f;
        ClearTimersAndChains();
        CurrentTurnDirection = wasBoosted ? (rotationDegrees >= 0f ? 1 : -1) : 0;
        TransitionTo(PlayerState.Turning);
    }

    /// <summary>
    /// Finaliza el estado <see cref="PlayerState.Turning"/> y devuelve al jugador al estado <see cref="PlayerState.Running"/>.
    /// </summary>
    public void ExitTurning()
    {
        ClearTimersAndChains();
        CurrentTurnDirection = 0;
        TransitionTo(PlayerState.Running);
    }

    /// <summary>
    /// Entra al estado <see cref="PlayerState.AligningLane"/> para alinearse suavemente hacia un carril destino en embudos o cambios de ancho.
    /// </summary>
    public void EnterAligningLane()
    {
        ClearTimersAndChains();
        CurrentTurnDirection = 0;
        TransitionTo(PlayerState.AligningLane);
    }

    /// <summary>
    /// Finaliza el estado <see cref="PlayerState.AligningLane"/> y devuelve al jugador a <see cref="PlayerState.Running"/>.
    /// </summary>
    public void ExitAligningLane()
    {
        ClearTimersAndChains();
        CurrentTurnDirection = 0;
        TransitionTo(PlayerState.Running);
    }

    /// <summary>
    /// Entra al estado <see cref="PlayerState.WaitingDecision"/>. Si se llegó en Boosted o Sliding a un DeadEnd, dispara <see cref="OnDeadEndStumble"/>.
    /// </summary>
    public void EnterWaitingDecision(DecisionOptions options, bool isDeadEnd)
    {
        bool shouldStumble = isDeadEnd && IsBoostOrSlideActive;
        ClearTimersAndChains();
        CurrentTurnDirection = 0;
        activeDecisionOptions = options;
        TransitionTo(PlayerState.WaitingDecision);

        if (shouldStumble)
        {
            OnDeadEndStumble?.Invoke();
        }
    }

    /// <summary>
    /// Sale de <see cref="PlayerState.WaitingDecision"/> directamente hacia <see cref="PlayerState.Running"/>.
    /// </summary>
    public void ExitWaitingDecisionToRunning()
    {
        activeDecisionOptions = DecisionOptions.None;
        ClearTimersAndChains();
        TransitionTo(PlayerState.Running);
    }

    /// <summary>
    /// Sale de <see cref="PlayerState.WaitingDecision"/> ejecutando un paso lateral de 1 carril en la banqueta actual (usado al salir de un DeadEnd en T).
    /// </summary>
    public void ExitWaitingDecisionWithLaneStep(int laneDelta, Action<int> onLaneChangeCommitted)
    {
        activeDecisionOptions = DecisionOptions.None;
        ClearTimersAndChains();
        onLaneChangeCommitted?.Invoke(laneDelta);
        CurrentActionMultiplier = 1f;
        CurrentActionDuration = Mathf.Max(MinActionDuration, data.movementDuration);
        actionTimer = CurrentActionDuration;
        TransitionTo(laneDelta < 0 ? PlayerState.MovingLeft : PlayerState.MovingRight);
    }

    private void ClearTimersAndChains()
    {
        boostTimer = 0f;
        actionTimer = 0f;
        ResetChains();
        CurrentActionMultiplier = 1f;
        CurrentActionDuration = 0f;
    }

    private void ResetChains()
    {
        lateralChainCount = 0;
        slideChainCount = 0;
    }

    private static bool IsTimedActionState(PlayerState state)
    {
        return state == PlayerState.MovingLeft ||
               state == PlayerState.MovingRight ||
               state == PlayerState.Sliding ||
               state == PlayerState.Braking;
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
