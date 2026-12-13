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

    [Header("Navigation Settings")]
    /// <summary>Eje inicial de desplazamiento y lectura en tiempo real del eje activo.</summary>
    public string currentAxis = "z+";

    /// <summary>Separación lateral en metros entre carriles adyacentes.</summary>
    [SerializeField, Min(0.01f)] private float laneSpacing = 2f;

    /// <summary>Margen de tolerancia en metros para detectar la llegada al punto de intersección de un giro.</summary>
    [SerializeField, Min(0.001f)] private float turnTolerance = 0.1f;

    /// <summary>Duración en segundos de la rotación suave del jugador al girar en una esquina.</summary>
    [SerializeField, Min(0.01f)] private float turnRotationDuration = 0.3f;

    [Header("Runtime Debug (Read-Only)")]
    /// <summary>Último comando leído desde GameMaster (solo referencia de depuración).</summary>
    public PlayerCommand currentInput = PlayerCommand.None;

    /// <summary>Módulo encargado de ejes, carriles e intersecciones de esquinas.</summary>
    private LaneNavigationSystem navigation;

    /// <summary>Módulo de máquina de estados y temporizadores de acciones.</summary>
    private PlayerStateMachine stateMachine;

    /// <summary>Módulo de física de velocidades, snaps de posición y rotaciones de giro.</summary>
    private PlayerMotor motor;

    /// <summary>Módulo de sincronización de animaciones y rotación visual desacoplada.</summary>
    private PlayerVisualController visualController;

    /// <summary>Indica que se completó un cambio de carril y debe alinearse la posición horizontal a la recta del carril en el siguiente FixedUpdate.</summary>
    private bool needsLaneSnap;

    /// <summary>
    /// Resuelve componentes requeridos, instancia los cuatro módulos del jugador y suscribe el evento de cambio de estado.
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
    }

    /// <summary>
    /// Desuscribe eventos internos para evitar fugas de referencias al destruirse el objeto.
    /// </summary>
    private void OnDestroy()
    {
        if (stateMachine != null)
        {
            stateMachine.OnStateChanged -= HandleStateChanged;
        }
    }

    /// <summary>
    /// Inicializa los 5 carriles a partir de la posición y eje iniciales y sincroniza el estado visual inicial.
    /// </summary>
    private void Start()
    {
        Vector2 startXZ = new Vector2(transform.position.x, transform.position.z);
        navigation.Initialize(currentAxis, startXZ, initialLaneIndex: 0);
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
    /// Ejecuta en el ciclo físico el avance de rotaciones de esquina, la evaluación de giros pendientes, el alineado de carril y el movimiento del Rigidbody.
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

        if (navigation.HasPendingTurn)
        {
            Vector2 posXZ = new Vector2(player_rigidbody.position.x, player_rigidbody.position.z);
            float maxSpeed = Mathf.Max(
                player_data.regularSpeed,
                Mathf.Max(
                    player_data.ActiveBoostSpeed,
                    player_data.boostedSpeed * Mathf.Max(1f, stateMachine.CurrentActionMultiplier)
                )
            );
            float maxStep = maxSpeed * Time.fixedDeltaTime;
            TurnTriggerResult turnResult = navigation.EvaluatePendingTurn(posXZ, maxStep, stateMachine.CanExecuteTurn);

            if (turnResult.ShouldStartTurn)
            {
                StartCornerTurn(turnResult);
                return;
            }
        }

        if (needsLaneSnap && stateMachine.CurrentState != PlayerState.MovingLeft && stateMachine.CurrentState != PlayerState.MovingRight)
        {
            Vector2 posXZ = new Vector2(player_rigidbody.position.x, player_rigidbody.position.z);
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
    /// Detecta la entrada al volumen trigger de una banqueta (<see cref="banquetaData"/>) y encola el giro hacia su eje correspondiente.
    /// </summary>
    private void OnTriggerEnter(Collider other)
    {
        if (!other.isTrigger)
        {
            return;
        }

        if (stateMachine.CurrentState == PlayerState.Turning || navigation.HasPendingTurn)
        {
            return;
        }

        if (!other.TryGetComponent(out banquetaData sidewalk) || !sidewalk.IsTurnTrigger(other))
        {
            return;
        }

        Vector2 playerPosXZ = new Vector2(player_rigidbody.position.x, player_rigidbody.position.z);
        if (sidewalk.TryResolveTargetAxis(playerPosXZ, navigation.CurrentAxis, out RailAxis targetAxis))
        {
            navigation.TryQueueTurn(targetAxis, sidewalk.CenterXZ);
        }
    }

    /// <summary>
    /// Reacciona a las transiciones de estado activando el snap de carril al terminar desplazamientos laterales y actualizando animaciones/visuales.
    /// </summary>
    private void HandleStateChanged(PlayerState previous, PlayerState next)
    {
        if ((previous == PlayerState.MovingLeft || previous == PlayerState.MovingRight) && next != PlayerState.Turning)
        {
            needsLaneSnap = true;
        }

        float duration = next == PlayerState.Turning
            ? turnRotationDuration
            : stateMachine.CurrentActionDuration;
        visualController.ApplyState(next, duration, stateMachine.CurrentActionMultiplier, stateMachine.CurrentTurnDirection);
    }

    /// <summary>
    /// Inicia el giro físico en una esquina: alinea al punto exacto, bloquea el input, notifica la rotación a la cámara e inicia la interpolación de giro.
    /// </summary>
    private void StartCornerTurn(TurnTriggerResult turnResult)
    {
        needsLaneSnap = false;
        motor.SnapHorizontalPosition(turnResult.TargetPositionXZ);
        stateMachine.EnterTurning(turnResult.RotationDegrees);
        currentAxis = navigation.CurrentAxis.Name;

        if (GameMaster.Instance != null)
        {
            GameMaster.Instance.activeInput = false;
            GameMaster.Instance.cameraRotation = turnResult.RotationDegrees;
        }

        motor.ApplyMovement(PlayerState.Turning);
        motor.BeginTurnRotation(turnResult.RotationDegrees, turnRotationDuration);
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
}
