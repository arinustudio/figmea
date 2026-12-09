using UnityEngine;

public class playerController : MonoBehaviour
{
    [Header("References")]
    public CharacterData player_data;
    public Rigidbody player_rigidbody;
    [SerializeField] private Transform visualRoot;

    [Header("Navigation Settings")]
    public string currentAxis = "z+";
    [SerializeField, Min(0.01f)] private float laneSpacing = 2f;
    [SerializeField, Min(0.001f)] private float turnTolerance = 0.1f;
    [SerializeField, Min(0.01f)] private float turnRotationDuration = 0.3f;

    [Header("Runtime Debug (Read-Only)")]
    public string currentInput = "";

    private LaneNavigationSystem navigation;
    private PlayerStateMachine stateMachine;
    private PlayerMotor motor;
    private PlayerVisualController visualController;
    private bool needsLaneSnap;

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

    private void OnDestroy()
    {
        if (stateMachine != null)
        {
            stateMachine.OnStateChanged -= HandleStateChanged;
        }
    }

    private void Start()
    {
        Vector2 startXZ = new Vector2(transform.position.x, transform.position.z);
        navigation.Initialize(currentAxis, startXZ, initialLaneIndex: 0);
        currentAxis = navigation.CurrentAxis.Name;
        visualController.ApplyState(stateMachine.CurrentState);
    }

    private void Update()
    {
        if (GameMaster.Instance == null)
        {
            return;
        }

        currentInput = GameMaster.Instance.currentInput;
        PlayerCommand command = PlayerStateMachine.ParseCommand(currentInput);
        Vector2 posXZ = new Vector2(transform.position.x, transform.position.z);

        stateMachine.Tick(
            Time.deltaTime,
            command,
            laneDelta => navigation.CanChangeLane(laneDelta, posXZ),
            laneDelta => navigation.CommitLaneChange(laneDelta)
        );
    }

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
            float maxStep = Mathf.Max(player_data.regularSpeed, player_data.boostedSpeed) * Time.fixedDeltaTime;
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

        motor.ApplyMovement(stateMachine.CurrentState);
    }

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

    private void HandleStateChanged(PlayerState previous, PlayerState next)
    {
        if ((previous == PlayerState.MovingLeft || previous == PlayerState.MovingRight) && next != PlayerState.Turning)
        {
            needsLaneSnap = true;
        }

        visualController.ApplyState(next);
    }

    private void StartCornerTurn(TurnTriggerResult turnResult)
    {
        needsLaneSnap = false;
        motor.SnapHorizontalPosition(turnResult.TargetPositionXZ);
        stateMachine.EnterTurning();
        currentAxis = navigation.CurrentAxis.Name;

        if (GameMaster.Instance != null)
        {
            GameMaster.Instance.activeInput = false;
            GameMaster.Instance.cameraRotation = turnResult.RotationDegrees;
        }

        motor.ApplyMovement(PlayerState.Turning);
        motor.BeginTurnRotation(turnResult.RotationDegrees, turnRotationDuration);
    }

    private void FinishCornerTurn()
    {
        stateMachine.ExitTurning();

        if (GameMaster.Instance != null)
        {
            GameMaster.Instance.activeInput = true;
        }
    }
}
