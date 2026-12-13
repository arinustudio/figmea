using UnityEngine;

/// <summary>
/// Coordinador principal del jugador que conecta los eventos de Unity y GameMaster con los módulos de navegación, estados, física y visuales.
/// </summary>
public class playerController : MonoBehaviour
{
    [Header("References")]
    /// <summary>ScriptableObject con velocidades y duraciones del personaje.</summary>
    public CharacterData player_data;

    /// <summary>Rigidbody raíz del jugador encargado del movimiento físico.</summary>
    public Rigidbody player_rigidbody;

    /// <summary>Transform del nodo hijo visual (modelo/Animator) donde se aplica la rotación estética del slide.</summary>
    [SerializeField] private Transform visualRoot;

    /// <summary>Banqueta inicial opcional desde la cual se leen laneCount, eje y ramas iniciales. Si es null se usa el modo legacy de 5 carriles.</summary>
    [SerializeField] private banquetaData startingSidewalk;

    [Header("Navigation Settings")]
    /// <summary>Eje inicial de desplazamiento y lectura en tiempo real del eje activo.</summary>
    public string currentAxis = "z+";

    /// <summary>Separación lateral en metros entre carriles adyacentes.</summary>
    [SerializeField, Min(0.01f)] private float laneSpacing = 2f;

    /// <summary>Margen de tolerancia en metros para detectar la llegada al punto de intersección de un giro.</summary>
    [SerializeField, Min(0.001f)] private float turnTolerance = 0.1f;

    /// <summary>Duración en segundos de la rotación suave del jugador al girar en una esquina.</summary>
    [SerializeField, Min(0.01f)] private float turnRotationDuration = 0.3f;

    /// <summary>Duración mínima en segundos de la alineación suave en embudos o cambios de ancho.</summary>
    [SerializeField, Min(0.05f)] private float minLaneAlignmentDuration = 0.2f;

    [Header("Runtime Debug (Read-Only)")]
    /// <summary>Último comando leído desde GameMaster (solo referencia de depuración).</summary>
    public PlayerCommand currentInput = PlayerCommand.None;

    /// <summary>Módulo encargado de ejes, carriles variables, embudos y cruces.</summary>
    private LaneNavigationSystem navigation;

    /// <summary>Módulo de máquina de estados y temporizadores de acciones.</summary>
    private PlayerStateMachine stateMachine;

    /// <summary>Módulo de física de velocidades, snaps de posición, alineaciones y rotaciones de giro.</summary>
    private PlayerMotor motor;

    /// <summary>Módulo de sincronización de animaciones y rotación visual desacoplada.</summary>
    private PlayerVisualController visualController;

    /// <summary>Indica que se completó un cambio de carril y debe alinearse la posición horizontal a la recta del carril en el siguiente FixedUpdate.</summary>
    private bool needsLaneSnap;

    /// <summary>
    /// Resuelve componentes requeridos, instancia los cuatro módulos del jugador y suscribe los eventos de estado y decisión.
    /// </summary>
    private void Awake()
    {
        if (player_rigidbody == null)
        {
            player_rigidbody = GetComponent<Rigidbody>();
        }

        Animator animator = visualRoot != null
            ? visualRoot.GetComponentInChildren<Animator>()
            : GetComponentInChildren<Animator>();

        navigation = new LaneNavigationSystem(laneSpacing, turnTolerance);
        stateMachine = new PlayerStateMachine(player_data);
        motor = new PlayerMotor(player_rigidbody, transform, player_data);
        visualController = new PlayerVisualController(animator, visualRoot);

        stateMachine.OnStateChanged += HandleStateChanged;
        stateMachine.OnDecisionSelected += HandleDecisionSelected;
        stateMachine.OnDeadEndStumble += HandleDeadEndStumble;
    }

    /// <summary>
    /// Desuscribe eventos internos para evitar fugas de referencias al destruirse el objeto.
    /// </summary>
    private void OnDestroy()
    {
        if (stateMachine != null)
        {
            stateMachine.OnStateChanged -= HandleStateChanged;
            stateMachine.OnDecisionSelected -= HandleDecisionSelected;
            stateMachine.OnDeadEndStumble -= HandleDeadEndStumble;
        }
    }

    /// <summary>
    /// Inicializa los carriles a partir de la banqueta inicial (si existe) o de la posición/eje actuales y sincroniza el estado visual inicial.
    /// </summary>
    private void Start()
    {
        Vector2 startXZ = new Vector2(transform.position.x, transform.position.z);
        int initialLaneCount = startingSidewalk != null ? startingSidewalk.LaneCount : 5;
        string initialAxis = currentAxis;

        if (startingSidewalk != null && startingSidewalk.TryGetPrimaryAxis(out RailAxis sidewalkAxis))
        {
            initialAxis = sidewalkAxis.Name;
        }

        navigation.Initialize(initialAxis, startXZ, initialLaneCount, initialLaneIndex: -1, initialSidewalk: startingSidewalk);
        currentAxis = navigation.CurrentAxis.Name;
        visualController.ApplyState(stateMachine.CurrentState);
    }

    /// <summary>
    /// Lee el input actual de GameMaster cada frame y actualiza la máquina de estados del jugador.
    /// </summary>
    private void Update()
    {
        if (GameMaster.Instance == null)
        {
            return;
        }

        currentInput = GameMaster.Instance.currentInput;
        Vector2 posXZ = new Vector2(transform.position.x, transform.position.z);

        stateMachine.Tick(
            Time.deltaTime,
            currentInput,
            laneDelta => navigation.CanChangeLane(laneDelta, posXZ),
            laneDelta => navigation.CommitLaneChange(laneDelta)
        );
    }

    /// <summary>
    /// Ejecuta en el ciclo físico rotaciones de esquina, alineaciones de embudo, evaluación de navegación/cruces y movimiento del Rigidbody.
    /// </summary>
    private void FixedUpdate()
    {
        if (motor.IsRotatingTurn)
        {
            motor.ApplyMovement(PlayerState.Turning);
            if (motor.StepTurnRotation(Time.fixedDeltaTime))
            {
                FinishCornerTurn();
            }
            return;
        }

        if (motor.IsAligningLane)
        {
            motor.ApplyMovement(PlayerState.AligningLane);
            if (motor.StepLaneAlignment(Time.fixedDeltaTime))
            {
                FinishLaneAlignment();
            }
            return;
        }

        if (stateMachine.CurrentState == PlayerState.WaitingDecision)
        {
            motor.ApplyMovement(PlayerState.WaitingDecision);
            return;
        }

        Vector2 posXZ = new Vector2(player_rigidbody.position.x, player_rigidbody.position.z);
        float maxSpeed = Mathf.Max(
            player_data.regularSpeed,
            Mathf.Max(
                player_data.ActiveBoostSpeed,
                player_data.boostedSpeed * Mathf.Max(1f, stateMachine.CurrentActionMultiplier)
            )
        );
        float maxStep = maxSpeed * Time.fixedDeltaTime;
        NavigationStepResult navResult = navigation.EvaluateNavigation(posXZ, maxStep, stateMachine.CanExecuteTurn);

        switch (navResult.Kind)
        {
            case NavigationActionKind.StartTurn:
                StartCornerTurn(navResult.TargetPositionXZ, navResult.RotationDegrees);
                return;

            case NavigationActionKind.StartAlignment:
                StartLaneAlignment(navResult.TargetPositionXZ, navResult.RotationDegrees);
                return;

            case NavigationActionKind.StartDecisionStop:
                StartDecisionStop(navResult.TargetPositionXZ, navResult.DecisionOptions, navResult.IsDeadEnd);
                return;

            case NavigationActionKind.SwitchSidewalkDirect:
                currentAxis = navigation.CurrentAxis.Name;
                break;
        }

        if (needsLaneSnap && stateMachine.CurrentState != PlayerState.MovingLeft && stateMachine.CurrentState != PlayerState.MovingRight)
        {
            motor.SnapHorizontalPosition(navigation.ProjectOntoCurrentLane(posXZ));
            needsLaneSnap = false;
        }

        motor.ApplyMovement(
            stateMachine.CurrentState,
            stateMachine.CurrentActionMultiplier,
            stateMachine.NormalizedActionProgress
        );
    }

    /// <summary>
    /// Detecta la entrada al volumen trigger de una banqueta (<see cref="banquetaData"/>) y encola el giro o desvío correspondiente.
    /// </summary>
    private void OnTriggerEnter(Collider other)
    {
        if (!other.isTrigger)
        {
            return;
        }

        if (stateMachine.CurrentState == PlayerState.Turning ||
            stateMachine.CurrentState == PlayerState.AligningLane ||
            stateMachine.CurrentState == PlayerState.WaitingDecision ||
            navigation.HasPendingTurn)
        {
            return;
        }

        if (!other.TryGetComponent(out banquetaData sidewalk) || !sidewalk.IsTurnTrigger(other))
        {
            return;
        }

        if (sidewalk == navigation.CurrentSidewalk || navigation.IsOutgoingBranchOfCurrentSidewalk(sidewalk))
        {
            return;
        }

        // Si la banqueta actual ya define salidas explícitas (embudo, cruce o enlace a banqueta cuadrada),
        // ignorar triggers automáticos externos para evitar que ramas del siguiente bloque secuestren la transición.
        // Los desvíos opcionales a mitad de banqueta (RequireDecisionStop = true) siguen permitidos.
        if (!sidewalk.RequireDecisionStop &&
            navigation.CurrentSidewalk != null &&
            navigation.CurrentSidewalk.HasOutgoingBranches)
        {
            return;
        }

        Vector2 playerPosXZ = new Vector2(player_rigidbody.position.x, player_rigidbody.position.z);
        if (sidewalk.TryResolveTargetAxis(playerPosXZ, navigation.CurrentAxis, out RailAxis targetAxis))
        {
            navigation.TryQueueSidewalkTrigger(sidewalk, targetAxis, playerPosXZ);
        }
    }

    /// <summary>
    /// Limpia el registro de desvíos ignorados cuando el jugador sale del trigger correspondiente.
    /// </summary>
    private void OnTriggerExit(Collider other)
    {
        if (!other.isTrigger)
        {
            return;
        }

        if (other.TryGetComponent(out banquetaData sidewalk) && sidewalk.IsTurnTrigger(other))
        {
            navigation.NotifyExitedDetourTrigger(sidewalk);
        }
    }

    /// <summary>
    /// Reacciona a las transiciones de estado activando el snap de carril al terminar desplazamientos laterales y actualizando animaciones/visuales.
    /// </summary>
    private void HandleStateChanged(PlayerState previous, PlayerState next)
    {
        if ((previous == PlayerState.MovingLeft || previous == PlayerState.MovingRight) &&
            next != PlayerState.Turning &&
            next != PlayerState.AligningLane &&
            next != PlayerState.WaitingDecision)
        {
            needsLaneSnap = true;
        }

        float duration = next == PlayerState.Turning
            ? turnRotationDuration
            : stateMachine.CurrentActionDuration;
        visualController.ApplyState(next, duration, stateMachine.CurrentActionMultiplier, stateMachine.CurrentTurnDirection);
    }

    /// <summary>
    /// Ejecuta la acción de navegación correspondiente cuando el jugador elige una dirección en <see cref="PlayerState.WaitingDecision"/>.
    /// </summary>
    private void HandleDecisionSelected(PlayerCommand choice)
    {
        Vector2 posXZ = new Vector2(player_rigidbody.position.x, player_rigidbody.position.z);
        DecisionResolution resolution = navigation.ResolveDecision(choice, posXZ);

        switch (resolution.Kind)
        {
            case DecisionResolutionKind.ContinueStraight:
                currentAxis = navigation.CurrentAxis.Name;
                stateMachine.ExitWaitingDecisionToRunning();
                break;

            case DecisionResolutionKind.StepOnCurrentSidewalk:
                stateMachine.ExitWaitingDecisionWithLaneStep(
                    resolution.LaneDelta,
                    delta => navigation.CommitLaneChange(delta)
                );
                break;

            case DecisionResolutionKind.StartTurn:
                StartCornerTurn(resolution.TargetPositionXZ, resolution.RotationDegrees);
                break;

            case DecisionResolutionKind.StartAlignment:
                StartLaneAlignment(resolution.TargetPositionXZ, resolution.RotationDegrees);
                break;
        }
    }

    /// <summary>
    /// Hook temporal para tropiezo al llegar en Boosted o Sliding a un carril DeadEnd (se conectará al estado de choque/tropiezo futuro).
    /// </summary>
    private void HandleDeadEndStumble()
    {
        Debug.Log("[Figmea] Tropiezo en DeadEnd (hook temporal hasta implementar estado de choque/tropiezo).");
    }

    /// <summary>
    /// Inicia el giro físico en una esquina: alinea al punto exacto, bloquea el input, notifica la rotación a la cámara e inicia la interpolación de giro.
    /// </summary>
    private void StartCornerTurn(Vector2 targetXZ, float rotationDegrees)
    {
        needsLaneSnap = false;
        motor.SnapHorizontalPosition(targetXZ);
        stateMachine.EnterTurning(rotationDegrees);
        currentAxis = navigation.CurrentAxis.Name;

        if (GameMaster.Instance != null)
        {
            GameMaster.Instance.activeInput = false;
            if (Mathf.Abs(rotationDegrees) > 0.01f)
            {
                GameMaster.Instance.cameraRotation = rotationDegrees;
            }
        }

        motor.ApplyMovement(PlayerState.Turning);
        motor.BeginTurnRotation(rotationDegrees, turnRotationDuration);
    }

    /// <summary>
    /// Finaliza el giro en esquina restaurando el estado Running y rehabilitando la lectura de input en GameMaster.
    /// </summary>
    private void FinishCornerTurn()
    {
        stateMachine.ExitTurning();

        if (GameMaster.Instance != null)
        {
            GameMaster.Instance.activeInput = true;
        }
    }

    /// <summary>
    /// Inicia una alineación suave hacia un carril destino (embudo colineal sin cámara, o diagonal/perpendicular con cámara).
    /// </summary>
    private void StartLaneAlignment(Vector2 targetXZ, float rotationDegrees)
    {
        needsLaneSnap = false;
        stateMachine.EnterAligningLane();
        currentAxis = navigation.CurrentAxis.Name;

        if (GameMaster.Instance != null)
        {
            GameMaster.Instance.activeInput = false;
            if (Mathf.Abs(rotationDegrees) > 0.01f)
            {
                GameMaster.Instance.cameraRotation = rotationDegrees;
            }
        }

        motor.ApplyMovement(PlayerState.AligningLane);
        motor.BeginLaneAlignment(targetXZ, rotationDegrees, player_data.regularSpeed, minLaneAlignmentDuration);
    }

    /// <summary>
    /// Finaliza la alineación suave restaurando el estado Running y rehabilitando el input en GameMaster.
    /// </summary>
    private void FinishLaneAlignment()
    {
        stateMachine.ExitAligningLane();

        if (GameMaster.Instance != null)
        {
            GameMaster.Instance.activeInput = true;
        }
    }

    /// <summary>
    /// Detiene a Robert en un punto de decisión (DeadEnd, banqueta cuadrada o desvío opcional) sin pausar el reloj del mundo.
    /// </summary>
    private void StartDecisionStop(Vector2 stopXZ, DecisionOptions options, bool isDeadEnd)
    {
        needsLaneSnap = false;
        motor.SnapHorizontalPosition(stopXZ);
        motor.ApplyMovement(PlayerState.WaitingDecision);
        stateMachine.EnterWaitingDecision(options, isDeadEnd);
    }
}
