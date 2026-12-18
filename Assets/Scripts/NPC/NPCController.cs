using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Coordinador principal de un NPC en escena. Gestiona su estado de activación (Activo / Inactivo / Holding),
/// locomoción base por ejes (<see cref="RailAxis"/>), alineación a <see cref="banquetaData"/> o carril irregular,
/// cambios laterales básicos y giros planificados en intersecciones.
/// </summary>
public class NPCController : MonoBehaviour
{
    [Header("Profile & References")]
    /// <summary>Arquetipo de comportamiento reactivo de este NPC.</summary>
    [SerializeField] private NPCArchetype archetype = NPCArchetype.Standard;

    /// <summary>Asset opcional con velocidades base y tiempos por defecto compartidos. Si es null usa el de NPCManager o valores de respaldo.</summary>
    [SerializeField] private NPCData npcData;

    /// <summary>Rigidbody opcional del NPC. Si se asigna, el movimiento se ejecuta físicamente; si es null usa Transform.</summary>
    [SerializeField] private Rigidbody npcRigidbody;

    /// <summary>Transform visual opcional (hijo con el modelo y Animator).</summary>
    [SerializeField] private Transform visualRoot;

    /// <summary>Banqueta inicial sobre la que se alinea y camina este NPC.</summary>
    [SerializeField] private banquetaData startingSidewalk;

    [Header("Activation & Lifecycle")]
    /// <summary>Estado inicial de activación del NPC (Active, Inactive o Holding).</summary>
    [SerializeField] private NPCActivationState initialActivationState = NPCActivationState.Active;

    /// <summary>Si es verdadero, usa <see cref="customActivationDistance"/> en lugar del valor global de <see cref="NPCManager"/>.</summary>
    [SerializeField] private bool overrideActivationDistance = false;

    /// <summary>Distancia a Robert en metros para activar este NPC cuando está en estado Holding.</summary>
    [SerializeField, Min(1f)] private float customActivationDistance = 28f;

    /// <summary>Si es verdadero, <see cref="NPCManager"/> puede eliminar/desactivar este NPC tras quedar detrás de Robert y de la cámara.</summary>
    [SerializeField] private bool allowDespawn = true;

    /// <summary>Si es verdadero, usa <see cref="customDespawnDistance"/> en lugar del valor global de <see cref="NPCManager"/>.</summary>
    [SerializeField] private bool overrideDespawnDistance = false;

    /// <summary>Distancia detrás de Robert y de la cámara antes de despawnear este NPC.</summary>
    [SerializeField, Min(1f)] private float customDespawnDistance = 22f;

    [Header("Speed")]
    /// <summary>Preset de velocidad base (Lento, Estándar, Rápido o Custom). Al cambiarlo actualiza <see cref="moveSpeed"/> automáticamente.</summary>
    [SerializeField] private NPCSpeedPreset speedPreset = NPCSpeedPreset.Standard;

    /// <summary>Velocidad de avance real en m/s. Puede editarse libremente por instancia aunque se haya partido de un preset.</summary>
    [SerializeField, Min(0f)] private float moveSpeed = 3.0f;

    [Header("Axis & Lane Placement")]
    /// <summary>Eje inicial de respaldo cuando <see cref="startingSidewalk"/> es null (uno de los 8 ejes de RailAxis).</summary>
    [SerializeField] private string initialAxis = "z+";

    /// <summary>Si es verdadero y hay <see cref="startingSidewalk"/>, el NPC camina en sentido opuesto al eje principal de la banqueta (de frente hacia Robert).</summary>
    [SerializeField] private bool invertSidewalkDirection = false;

    /// <summary>Activa el posicionamiento perpendicular libre fuera de los carriles estándar (para aglomeraciones que obliguen a usar Slide).</summary>
    [SerializeField] private bool irregularLane = false;

    /// <summary>Índice base 0 del carril asignado cuando <see cref="irregularLane"/> es falso (0..laneCount-1).</summary>
    [SerializeField, Min(0)] private int laneIndex = 2;

    /// <summary>Desplazamiento lateral en metros respecto al centro de la banqueta cuando <see cref="irregularLane"/> es verdadero.</summary>
    [SerializeField] private float irregularLateralOffset = 0f;

    /// <summary>Si es verdadero, al iniciar Play Mode alinea automáticamente la posición XZ del NPC a su carril o desplazamiento irregular.</summary>
    [SerializeField] private bool snapToLaneOnStart = true;

    /// <summary>Si es verdadero, orienta el Transform al eje configurado al iniciar.</summary>
    [SerializeField] private bool orientToAxisOnStart = true;

    [Header("Intersection Turns")]
    /// <summary>Lista ordenada de giros que ejecutará el NPC en intersecciones (1, 2 o más ejes de rotación).</summary>
    [SerializeField] private List<NPCTurnStep> plannedTurns = new List<NPCTurnStep>();

    /// <summary>Duración en segundos de la rotación física al girar en una esquina (0 usa el valor de NPCData).</summary>
    [SerializeField, Min(0f)] private float turnRotationDurationOverride = 0f;

    /// <summary>Tolerancia en metros para detectar el punto de giro (0 usa el valor de NPCData).</summary>
    [SerializeField, Min(0f)] private float turnToleranceOverride = 0f;

    [Header("Lateral Movement")]
    /// <summary>Duración en segundos de un cambio lateral de 1 carril (0 usa el valor de NPCData).</summary>
    [SerializeField, Min(0f)] private float laneChangeDurationOverride = 0f;

    /// <summary>Separación lateral en metros entre carriles (0 usa el valor de NPCData o 2.0f).</summary>
    [SerializeField, Min(0f)] private float laneSpacingOverride = 0f;

    [Header("Archetype Settings")]
    /// <summary>Configuración usada cuando <see cref="archetype"/> es <see cref="NPCArchetype.SuddenStop"/>.</summary>
    [SerializeField] private NPCSuddenStopSettings suddenStopSettings = new NPCSuddenStopSettings();

    /// <summary>Configuración usada cuando <see cref="archetype"/> es <see cref="NPCArchetype.LateLaneChange"/>.</summary>
    [SerializeField] private NPCLateLaneChangeSettings lateLaneChangeSettings = new NPCLateLaneChangeSettings();

    /// <summary>Configuración usada cuando <see cref="archetype"/> es <see cref="NPCArchetype.Indecisive"/>.</summary>
    [SerializeField] private NPCIndecisiveSettings indecisiveSettings = new NPCIndecisiveSettings();

    /// <summary>Configuración usada cuando <see cref="archetype"/> es <see cref="NPCArchetype.Perpendicular"/>.</summary>
    [SerializeField] private NPCPerpendicularSettings perpendicularSettings = new NPCPerpendicularSettings();

    /// <summary>Configuración usada cuando <see cref="archetype"/> es <see cref="NPCArchetype.Smart"/>.</summary>
    [SerializeField] private NPCSmartSettings smartSettings = new NPCSmartSettings();

    /// <summary>Configuración usada cuando <see cref="archetype"/> es <see cref="NPCArchetype.Interceptor"/>.</summary>
    [SerializeField] private NPCInterceptorSettings interceptorSettings = new NPCInterceptorSettings();

    [Header("Runtime Debug (Read-Only)")]
    [SerializeField, ReadOnlyInspector] private NPCActivationState currentActivationState;
    [SerializeField, ReadOnlyInspector] private NPCMovementState currentMovementState;
    [SerializeField, ReadOnlyInspector] private string runtimeAxis = "z+";
    [SerializeField, ReadOnlyInspector] private int runtimeLaneIndex;
    [SerializeField, ReadOnlyInspector] private int runtimeTurnsCompleted;

    private NPCNavigation navigation;
    private NPCMotor motor;
    private NPCVisualController visualController;
    private NPCArchetypeBehavior archetypeBehavior;
    private bool isMovementPaused;
    private bool isDespawned;
    private bool isInitialized;

    /// <summary>Se dispara cuando cambia el estado de activación (Active / Inactive / Holding).</summary>
    public event Action<NPCController, NPCActivationState, NPCActivationState> OnActivationStateChanged;

    /// <summary>Se dispara cuando cambia el estado de locomoción del NPC.</summary>
    public event Action<NPCController, NPCMovementState, NPCMovementState> OnMovementStateChanged;

    /// <summary>Se dispara cada vez que el NPC completa un giro de intersección.</summary>
    public event Action<NPCController, RailAxis> OnTurnCompleted;

    /// <summary>Se dispara cuando el NPC es despawneado por <see cref="NPCManager"/> o manualmente.</summary>
    public event Action<NPCController> OnDespawned;

    /// <summary>Se dispara cuando el NPC inicia una interacción/conversación con Robert (hook listo para Sistema de Diálogos y Misiones).</summary>
    public event Action<NPCController, NPCInteractionType, string> OnInteractionTriggered;

    // Propiedades públicas de lectura para NPCManager y futuros arquetipos reactivos
    public NPCArchetype Archetype => archetype;
    public NPCData ProfileData => npcData != null ? npcData : (NPCManager.Instance != null ? NPCManager.Instance.DefaultNpcData : null);
    public banquetaData StartingSidewalk => startingSidewalk;
    public bool InvertSidewalkDirection => invertSidewalkDirection;
    public NPCActivationState ActivationState => currentActivationState;
    public NPCMovementState MovementState => currentMovementState;
    public RailAxis CurrentAxis => navigation != null ? navigation.CurrentAxis : NPCNavigation.ResolveInitialAxis(initialAxis, startingSidewalk, invertSidewalkDirection);
    public banquetaData CurrentSidewalk => navigation != null ? navigation.CurrentSidewalk : startingSidewalk;
    public int CurrentLaneIndex => navigation != null ? navigation.LaneIndex : laneIndex;
    public int CurrentLaneCount => navigation != null ? navigation.CurrentLaneCount : (startingSidewalk != null ? startingSidewalk.LaneCount : 5);
    public bool IsIrregularLane => navigation != null ? navigation.IsIrregularLane : irregularLane;
    public float LaneSpacing => EffectiveLaneSpacing;
    public Vector2 PositionXZ => motor != null ? motor.GetPositionXZ() : new Vector2(transform.position.x, transform.position.z);
    public float MoveSpeed => moveSpeed;
    public bool AllowDespawn => allowDespawn;
    public bool IsDespawned => isDespawned;
    public bool IsMovementPaused => isMovementPaused;

    /// <summary>Distancia efectiva de activación desde estado Holding.</summary>
    public float EffectiveActivationDistance => overrideActivationDistance
        ? customActivationDistance
        : (NPCManager.Instance != null
            ? NPCManager.Instance.DefaultActivationDistance
            : (ProfileData != null ? ProfileData.defaultHoldingActivationDistance : 28f));

    /// <summary>Distancia efectiva detrás de Robert y la cámara antes de despawnear.</summary>
    public float EffectiveDespawnDistance => overrideDespawnDistance
        ? customDespawnDistance
        : (NPCManager.Instance != null
            ? NPCManager.Instance.DefaultDespawnDistance
            : (ProfileData != null ? ProfileData.defaultDespawnDistance : 22f));

    private float EffectiveLaneSpacing => laneSpacingOverride > 0f
        ? laneSpacingOverride
        : (ProfileData != null ? ProfileData.laneSpacing : 2.0f);

    private float EffectiveLaneChangeDuration => laneChangeDurationOverride > 0f
        ? laneChangeDurationOverride
        : (ProfileData != null ? ProfileData.laneChangeDuration : 0.35f);

    private float EffectiveTurnDuration => turnRotationDurationOverride > 0f
        ? turnRotationDurationOverride
        : (ProfileData != null ? ProfileData.turnRotationDuration : 0.30f);

    private float EffectiveTurnTolerance => turnToleranceOverride > 0f
        ? turnToleranceOverride
        : (ProfileData != null ? ProfileData.turnTolerance : 0.12f);

    private void Awake()
    {
        if (npcRigidbody == null)
        {
            npcRigidbody = GetComponent<Rigidbody>();
        }

        Animator animator = visualRoot != null
            ? visualRoot.GetComponentInChildren<Animator>()
            : GetComponentInChildren<Animator>();

        navigation = new NPCNavigation(EffectiveLaneSpacing, EffectiveTurnTolerance);
        motor = new NPCMotor(npcRigidbody, transform);
        visualController = new NPCVisualController(animator);
        archetypeBehavior = CreateArchetypeBehavior();
    }

    private void OnEnable()
    {
        isDespawned = false;
        if (NPCManager.Instance != null)
        {
            NPCManager.Instance.RegisterNPC(this);
        }
    }

    private void OnDisable()
    {
        if (NPCManager.Instance != null)
        {
            NPCManager.Instance.UnregisterNPC(this);
        }
    }

    private void Start()
    {
        // Reintentar registro por si NPCManager despertó después en el mismo frame
        if (NPCManager.Instance != null)
        {
            NPCManager.Instance.RegisterNPC(this);
        }

        InitializeRuntimeState();
    }

    /// <summary>
    /// Inicializa navegación, posición alineada, orientación y estado de activación inicial.
    /// </summary>
    public void InitializeRuntimeState()
    {
        Vector2 startXZ = motor.GetPositionXZ();
        navigation.Initialize(
            initialAxis,
            invertSidewalkDirection,
            startingSidewalk,
            laneIndex,
            irregularLane,
            irregularLateralOffset,
            startXZ
        );

        if (snapToLaneOnStart && startingSidewalk != null)
        {
            motor.SnapHorizontalPosition(navigation.ProjectOntoCurrentPath(startXZ));
        }

        if (orientToAxisOnStart)
        {
            motor.OrientToAxis(navigation.CurrentAxis);
        }

        isMovementPaused = false;
        isDespawned = false;
        isInitialized = true;

        currentActivationState = initialActivationState;
        SetMovementState(currentActivationState == NPCActivationState.Active
            ? NPCMovementState.Walking
            : NPCMovementState.Idle);

        archetypeBehavior?.Initialize(this);
        SyncDebugFields();
    }

    private void FixedUpdate()
    {
        if (!isInitialized || isDespawned)
        {
            return;
        }

        // Evaluar comportamiento del arquetipo (también en Inactive si el arquetipo lo requiere, ej. Interceptor estático)
        bool shouldTickArchetype = archetypeBehavior != null &&
            (currentActivationState == NPCActivationState.Active ||
             (currentActivationState == NPCActivationState.Inactive && archetypeBehavior.TickWhileInactive));

        if (shouldTickArchetype)
        {
            playerController player = NPCManager.Instance != null ? NPCManager.Instance.Player : null;
            if (player != null)
            {
                archetypeBehavior.Tick(this, player, Time.fixedDeltaTime);
            }

            if (archetypeBehavior.IsOverridingLocomotion)
            {
                SyncDebugFields();
                return;
            }
        }

        if (currentActivationState != NPCActivationState.Active || isMovementPaused)
        {
            motor.StopHorizontalMovement();
            NPCMovementState targetStaticState = isMovementPaused ? NPCMovementState.Stopped : NPCMovementState.Idle;
            if (currentMovementState != targetStaticState)
            {
                SetMovementState(targetStaticState);
            }
            return;
        }

        // 1. Si está rotando en una esquina, continuar rotación física
        if (motor.IsRotatingTurn)
        {
            if (motor.StepTurnRotation(Time.fixedDeltaTime))
            {
                FinishCornerTurn();
            }
            return;
        }

        // 2. Si está realizando un cambio de carril lateral, avanzar desplazamiento suave
        if (motor.IsChangingLane)
        {
            if (motor.StepLaneChange(navigation.CurrentAxis, moveSpeed, Time.fixedDeltaTime))
            {
                motor.SnapHorizontalPosition(navigation.ProjectOntoCurrentPath(motor.GetPositionXZ()));
                SetMovementState(NPCMovementState.Walking);
            }
            else
            {
                // Evaluar giro incluso al finalizar/durante cambio de carril (se ejecutará en cuanto termine el cambio)
                EvaluatePlannedTurn(canExecuteTurnNow: false);
            }

            SyncDebugFields();
            return;
        }

        // 3. Evaluar si alcanzó el punto de giro de su siguiente intersección planificada
        if (EvaluatePlannedTurn(canExecuteTurnNow: true))
        {
            return;
        }

        // 4. Avance normal sobre el eje activo
        if (currentMovementState != NPCMovementState.Walking)
        {
            SetMovementState(NPCMovementState.Walking);
        }

        motor.ApplyForwardMovement(navigation.CurrentAxis, moveSpeed, Time.fixedDeltaTime);
        SyncDebugFields();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!isInitialized || isDespawned || !other.isTrigger)
        {
            return;
        }

        if (currentActivationState != NPCActivationState.Active || motor.IsRotatingTurn || navigation.HasPendingTurn)
        {
            return;
        }

        if (!other.TryGetComponent(out banquetaData sidewalk) || !sidewalk.IsTurnTrigger(other))
        {
            return;
        }

        navigation.TryQueueTurnFromTrigger(sidewalk, plannedTurns, motor.GetPositionXZ());
    }

    /// <summary>
    /// Cambia el estado de activación del NPC (Active, Inactive o Holding).
    /// </summary>
    public void SetActivationState(NPCActivationState newState)
    {
        if (currentActivationState == newState)
        {
            return;
        }

        NPCActivationState previous = currentActivationState;
        currentActivationState = newState;

        if (newState != NPCActivationState.Active)
        {
            motor.CancelLaneChange();
            motor.StopHorizontalMovement();
            SetMovementState(NPCMovementState.Idle);
        }
        else if (!isMovementPaused)
        {
            SetMovementState(NPCMovementState.Walking);
        }

        SyncDebugFields();
        OnActivationStateChanged?.Invoke(this, previous, newState);
    }

    /// <summary>
    /// Pausa o reanuda el desplazamiento del NPC (por ejemplo, ante un semáforo en rojo o arquetipo Freno en seco).
    /// </summary>
    public void SetMovementPaused(bool paused)
    {
        if (isMovementPaused == paused)
        {
            return;
        }

        isMovementPaused = paused;
        if (paused)
        {
            motor.CancelLaneChange();
            motor.StopHorizontalMovement();
            SetMovementState(NPCMovementState.Stopped);
        }
        else if (currentActivationState == NPCActivationState.Active)
        {
            SetMovementState(NPCMovementState.Walking);
        }

        SyncDebugFields();
    }

    /// <summary>
    /// Modifica la velocidad de desplazamiento en tiempo de ejecución.
    /// </summary>
    public void SetMoveSpeed(float newSpeed)
    {
        moveSpeed = Mathf.Max(0f, newSpeed);
        visualController?.ApplyState(currentMovementState, moveSpeed, motor != null ? motor.ActiveLaneChangeDirection : 0);
    }

    /// <summary>
    /// Solicita un desplazamiento lateral hacia la izquierda (-1 carril respecto al eje del NPC).
    /// </summary>
    public bool RequestMoveLeft() => RequestLaneChange(-1);

    /// <summary>
    /// Solicita un desplazamiento lateral hacia la derecha (+1 carril respecto al eje del NPC).
    /// </summary>
    public bool RequestMoveRight() => RequestLaneChange(1);

    /// <summary>
    /// Solicita un desplazamiento lateral de <paramref name="laneDelta"/> carriles (-1 izquierda, +1 derecha).
    /// </summary>
    public bool RequestLaneChange(int laneDelta, float? durationPerLaneOverride = null)
    {
        if (!isInitialized || isDespawned || currentActivationState != NPCActivationState.Active || isMovementPaused)
        {
            return false;
        }

        if (motor.IsRotatingTurn || motor.IsChangingLane)
        {
            return false;
        }

        if (!navigation.TryCommitLaneChange(laneDelta, out float signedDistance))
        {
            return false;
        }

        float baseDuration = durationPerLaneOverride.HasValue && durationPerLaneOverride.Value > 0f
            ? durationPerLaneOverride.Value
            : EffectiveLaneChangeDuration;
        float scaledDuration = baseDuration * Mathf.Max(1, Mathf.Abs(laneDelta));
        motor.BeginLaneChange(navigation.CurrentAxis, signedDistance, scaledDuration);
        SetMovementState(NPCMovementState.ChangingLane);
        SyncDebugFields();
        return true;
    }

    /// <summary>
    /// Solicita mover al NPC directamente a un índice de carril específico (0..CurrentLaneCount-1).
    /// </summary>
    public bool RequestMoveToLane(int targetLaneIndex, float? durationPerLaneOverride = null)
    {
        if (!isInitialized || isDespawned || currentActivationState != NPCActivationState.Active || isMovementPaused)
        {
            return false;
        }

        if (motor.IsRotatingTurn || motor.IsChangingLane)
        {
            return false;
        }

        if (!navigation.TryCommitMoveToLane(targetLaneIndex, out float signedDistance))
        {
            return false;
        }

        float baseDuration = durationPerLaneOverride.HasValue && durationPerLaneOverride.Value > 0f
            ? durationPerLaneOverride.Value
            : EffectiveLaneChangeDuration;
        float laneSteps = Mathf.Max(1f, Mathf.Abs(signedDistance) / EffectiveLaneSpacing);
        motor.BeginLaneChange(navigation.CurrentAxis, signedDistance, baseDuration * laneSteps);
        SetMovementState(NPCMovementState.ChangingLane);
        SyncDebugFields();
        return true;
    }

    /// <summary>
    /// Aplica el valor de velocidad correspondiente al preset actual.
    /// </summary>
    public void ApplySpeedPreset()
    {
        if (speedPreset == NPCSpeedPreset.Custom)
        {
            return;
        }

        moveSpeed = ProfileData != null
            ? ProfileData.GetSpeedForPreset(speedPreset, moveSpeed)
            : NPCData.GetFallbackSpeedForPreset(speedPreset, moveSpeed);
    }

    /// <summary>
    /// Alinea el Transform del NPC al carril (o desplazamiento irregular) y eje configurados en el Inspector.
    /// </summary>
    [ContextMenu("Snap To Configured Lane")]
    public void SnapToConfiguredLane()
    {
        RailAxis axis = NPCNavigation.ResolveInitialAxis(initialAxis, startingSidewalk, invertSidewalkDirection);
        if (startingSidewalk != null)
        {
            Vector2 currentXZ = new Vector2(transform.position.x, transform.position.z);
            Vector2 alignedXZ = NPCNavigation.ComputeAlignedPositionXZ(
                currentXZ,
                startingSidewalk,
                axis,
                laneIndex,
                irregularLane,
                irregularLateralOffset,
                EffectiveLaneSpacing
            );
            transform.position = new Vector3(alignedXZ.x, transform.position.y, alignedXZ.y);
        }

        float yaw = Mathf.Atan2(axis.Direction.x, axis.Direction.y) * Mathf.Rad2Deg;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    /// <summary>
    /// Marca al NPC como despawneado y dispara su evento de limpieza. Llamado por <see cref="NPCManager"/>.
    /// </summary>
    public void NotifyDespawned()
    {
        if (isDespawned)
        {
            return;
        }

        isDespawned = true;
        motor?.CancelLaneChange();
        motor?.StopHorizontalMovement();
        OnDespawned?.Invoke(this);
    }

    /// <summary>
    /// Ejecuta un giro inmediato hacia un eje perpendicular (±90°) y actualiza la trayectoria activa del NPC.
    /// Usado por el arquetipo <see cref="NPCArchetype.Perpendicular"/>.
    /// </summary>
    public void ExecutePerpendicularTurn(RailAxis newAxis, float? crossingSpeedOverride = null)
    {
        if (!isInitialized || isDespawned)
        {
            return;
        }

        float rotDeg = RailAxis.GetShortestRotationDegrees(navigation.CurrentAxis, newAxis);
        Vector2 posXZ = motor.GetPositionXZ();
        navigation.SetAxisImmediate(newAxis, posXZ);

        if (crossingSpeedOverride.HasValue && crossingSpeedOverride.Value > 0f)
        {
            moveSpeed = crossingSpeedOverride.Value;
        }

        motor.CancelLaneChange();
        motor.StopHorizontalMovement();
        motor.BeginTurnRotation(rotDeg, EffectiveTurnDuration);
        SetMovementState(NPCMovementState.Turning);
        SyncDebugFields();
    }

    /// <summary>
    /// Mueve al NPC directamente hacia un punto XZ objetivo (usado por Interceptores al correr perpendicularmente).
    /// </summary>
    public bool StepMoveTowardsXZ(Vector2 targetXZ, float speed, float fixedDeltaTime, float arrivalTolerance = 0.25f)
    {
        if (!isInitialized || isDespawned)
        {
            return true;
        }

        bool arrived = motor.MoveTowardsXZ(targetXZ, speed, fixedDeltaTime, arrivalTolerance, faceMovement: true);
        SetMovementState(arrived ? NPCMovementState.Stopped : NPCMovementState.Walking);
        return arrived;
    }

    /// <summary>
    /// Rota suavemente al NPC para mirar hacia un punto XZ (por ejemplo, hacia Robert).
    /// </summary>
    public void FaceWorldPointXZ(Vector2 targetXZ, float fixedDeltaTime, float turnSpeedDegPerSec = 420f)
    {
        motor?.FacePointXZ(targetXZ, turnSpeedDegPerSec, fixedDeltaTime);
    }

    /// <summary>
    /// Detiene la velocidad horizontal del motor y actualiza el estado visual a detenido.
    /// </summary>
    public void StopHorizontalPhysics()
    {
        motor?.CancelLaneChange();
        motor?.StopHorizontalMovement();
        SetMovementState(NPCMovementState.Stopped);
    }

    /// <summary>
    /// Dispara el evento de interacción/conversación del NPC (hook listo para el sistema de diálogos y misiones).
    /// </summary>
    public void TriggerInteraction(NPCInteractionType interactionType, string interactionId = "", bool logInConsole = false)
    {
        if (logInConsole)
        {
            string idInfo = string.IsNullOrEmpty(interactionId) ? "(sin ID)" : interactionId;
            Debug.Log($"[Figmea NPC] Interacción '{interactionType}' disparada por '{name}' | ID: {idInfo}");
        }

        OnInteractionTriggered?.Invoke(this, interactionType, interactionId ?? string.Empty);
    }

    private bool EvaluatePlannedTurn(bool canExecuteTurnNow)
    {
        float maxStep = Mathf.Max(0.5f, moveSpeed) * Time.fixedDeltaTime;
        NPCTurnTriggerResult result = navigation.EvaluateTurn(
            motor.GetPositionXZ(),
            maxStep,
            plannedTurns,
            canExecuteTurnNow
        );

        if (!result.ShouldTurn)
        {
            return false;
        }

        motor.SnapHorizontalPosition(result.TurnPointXZ);
        motor.StopHorizontalMovement();
        motor.BeginTurnRotation(result.RotationDegrees, EffectiveTurnDuration);
        SetMovementState(NPCMovementState.Turning);
        SyncDebugFields();
        return true;
    }

    private void FinishCornerTurn()
    {
        motor.OrientToAxis(navigation.CurrentAxis);
        SetMovementState(isMovementPaused ? NPCMovementState.Stopped : NPCMovementState.Walking);
        SyncDebugFields();
        OnTurnCompleted?.Invoke(this, navigation.CurrentAxis);
    }

    private void SetMovementState(NPCMovementState nextState)
    {
        if (currentMovementState == nextState)
        {
            return;
        }

        NPCMovementState previous = currentMovementState;
        currentMovementState = nextState;
        visualController?.ApplyState(nextState, moveSpeed, motor != null ? motor.ActiveLaneChangeDirection : 0);
        OnMovementStateChanged?.Invoke(this, previous, nextState);
    }

    private void SyncDebugFields()
    {
        if (navigation == null)
        {
            return;
        }

        runtimeAxis = navigation.CurrentAxis.Name;
        runtimeLaneIndex = navigation.LaneIndex;
        runtimeTurnsCompleted = navigation.CompletedTurns;
    }

    private NPCArchetypeBehavior CreateArchetypeBehavior()
    {
        switch (archetype)
        {
            case NPCArchetype.SuddenStop:
                return new SuddenStopBehavior(suddenStopSettings);
            case NPCArchetype.LateLaneChange:
                return new LateLaneChangeBehavior(lateLaneChangeSettings);
            case NPCArchetype.Indecisive:
                return new IndecisiveBehavior(indecisiveSettings);
            case NPCArchetype.Perpendicular:
                return new PerpendicularBehavior(perpendicularSettings);
            case NPCArchetype.Smart:
                return new SmartBehavior(smartSettings);
            case NPCArchetype.Interceptor:
                return new InterceptorBehavior(interceptorSettings);
            case NPCArchetype.Standard:
            default:
                return null;
        }
    }

    private void OnValidate()
    {
        if (startingSidewalk != null)
        {
            int maxLane = Mathf.Max(0, startingSidewalk.LaneCount - 1);
            laneIndex = Mathf.Clamp(laneIndex, 0, maxLane);
            if (lateLaneChangeSettings != null)
            {
                lateLaneChangeSettings.targetLaneIndex = Mathf.Clamp(lateLaneChangeSettings.targetLaneIndex, 0, maxLane);
            }
        }

        moveSpeed = Mathf.Max(0f, moveSpeed);
    }

    private void OnDrawGizmosSelected()
    {
        RailAxis axis = Application.isPlaying && navigation != null
            ? navigation.CurrentAxis
            : NPCNavigation.ResolveInitialAxis(initialAxis, startingSidewalk, invertSidewalkDirection);

        NPCActivationState displayState = Application.isPlaying ? currentActivationState : initialActivationState;

        Color stateColor;
        switch (displayState)
        {
            case NPCActivationState.Active:
                stateColor = Color.green;
                break;
            case NPCActivationState.Holding:
                stateColor = Color.yellow;
                break;
            case NPCActivationState.Inactive:
            default:
                stateColor = Color.gray;
                break;
        }

        Vector3 origin = transform.position + Vector3.up * 0.5f;
        Vector3 forward = new Vector3(axis.Direction.x, 0f, axis.Direction.y);

        // Flecha de dirección de avance
        Gizmos.color = stateColor;
        Gizmos.DrawLine(origin, origin + forward * 2.5f);
        Gizmos.DrawSphere(origin + forward * 2.5f, 0.16f);

        // Radio de activación si está en Holding
        if (displayState == NPCActivationState.Holding)
        {
            Gizmos.color = new Color(1f, 0.92f, 0.016f, 0.35f);
            Gizmos.DrawWireSphere(transform.position, EffectiveActivationDistance);
        }

        // Previsualización de la línea de carril o carril irregular sobre la banqueta inicial
        if (startingSidewalk != null)
        {
            Vector2 currentXZ = new Vector2(transform.position.x, transform.position.z);
            Vector2 alignedXZ = NPCNavigation.ComputeAlignedPositionXZ(
                currentXZ,
                startingSidewalk,
                axis,
                laneIndex,
                irregularLane,
                irregularLateralOffset,
                EffectiveLaneSpacing
            );

            Gizmos.color = irregularLane ? new Color(1f, 0.55f, 0f, 1f) : Color.cyan;
            Vector3 alignedPos = new Vector3(alignedXZ.x, transform.position.y + 0.15f, alignedXZ.y);
            Gizmos.DrawWireSphere(alignedPos, 0.25f);
            Gizmos.DrawLine(alignedPos - forward * 3f, alignedPos + forward * 6f);
        }

        // Punto de giro pendiente en Play Mode
        if (Application.isPlaying && navigation != null && navigation.HasPendingTurn)
        {
            Vector2 turnXZ = navigation.PendingTurnPointXZ;
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(new Vector3(turnXZ.x, transform.position.y + 0.3f, turnXZ.y), 0.35f);
        }

        // Gizmos propios del arquetipo activo (tanto en Play Mode como en Edit Mode)
        NPCArchetypeBehavior gizmoBehavior = Application.isPlaying ? archetypeBehavior : CreateArchetypeBehavior();
        gizmoBehavior?.DrawGizmos(this);
    }
}
