using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tipo de acción de navegación devuelta por <see cref="LaneNavigationSystem.EvaluateNavigation"/>.
/// </summary>
public enum NavigationActionKind
{
    None,
    StartTurn,
    StartAlignment,
    StartDecisionStop,
    SwitchSidewalkDirect
}

/// <summary>
/// Resultado devuelto al evaluar la navegación pendiente en el tick físico actual.
/// </summary>
public readonly struct NavigationStepResult
{
    public NavigationActionKind Kind { get; }
    public Vector2 TargetPositionXZ { get; }
    public float RotationDegrees { get; }
    public DecisionOptions DecisionOptions { get; }
    public bool IsDeadEnd { get; }

    public NavigationStepResult(
        NavigationActionKind kind,
        Vector2 targetPositionXZ,
        float rotationDegrees,
        DecisionOptions decisionOptions,
        bool isDeadEnd)
    {
        Kind = kind;
        TargetPositionXZ = targetPositionXZ;
        RotationDegrees = rotationDegrees;
        DecisionOptions = decisionOptions;
        IsDeadEnd = isDeadEnd;
    }

    public static NavigationStepResult None =>
        new NavigationStepResult(NavigationActionKind.None, Vector2.zero, 0f, DecisionOptions.None, false);

    public static NavigationStepResult Turn(Vector2 targetXZ, float rotationDegrees) =>
        new NavigationStepResult(NavigationActionKind.StartTurn, targetXZ, rotationDegrees, DecisionOptions.None, false);

    public static NavigationStepResult Align(Vector2 targetXZ, float rotationDegrees) =>
        new NavigationStepResult(NavigationActionKind.StartAlignment, targetXZ, rotationDegrees, DecisionOptions.None, false);

    public static NavigationStepResult DecisionStop(Vector2 stopXZ, DecisionOptions options, bool isDeadEnd) =>
        new NavigationStepResult(NavigationActionKind.StartDecisionStop, stopXZ, 0f, options, isDeadEnd);

    public static NavigationStepResult SwitchDirect() =>
        new NavigationStepResult(NavigationActionKind.SwitchSidewalkDirect, Vector2.zero, 0f, DecisionOptions.None, false);
}

/// <summary>
/// Tipo de resolución tras una elección del jugador en <see cref="PlayerState.WaitingDecision"/>.
/// </summary>
public enum DecisionResolutionKind
{
    None,
    ContinueStraight,
    StepOnCurrentSidewalk,
    StartTurn,
    StartAlignment
}

/// <summary>
/// Resultado de procesar una elección del jugador mientras está en <see cref="PlayerState.WaitingDecision"/>.
/// </summary>
public readonly struct DecisionResolution
{
    public DecisionResolutionKind Kind { get; }
    public int LaneDelta { get; }
    public Vector2 TargetPositionXZ { get; }
    public float RotationDegrees { get; }

    public DecisionResolution(DecisionResolutionKind kind, int laneDelta, Vector2 targetPositionXZ, float rotationDegrees)
    {
        Kind = kind;
        LaneDelta = laneDelta;
        TargetPositionXZ = targetPositionXZ;
        RotationDegrees = rotationDegrees;
    }

    public static DecisionResolution None => new DecisionResolution(DecisionResolutionKind.None, 0, Vector2.zero, 0f);
    public static DecisionResolution ContinueStraight() => new DecisionResolution(DecisionResolutionKind.ContinueStraight, 0, Vector2.zero, 0f);
    public static DecisionResolution StepOnCurrentSidewalk(int laneDelta) => new DecisionResolution(DecisionResolutionKind.StepOnCurrentSidewalk, laneDelta, Vector2.zero, 0f);
    public static DecisionResolution Turn(Vector2 targetXZ, float rotationDegrees) => new DecisionResolution(DecisionResolutionKind.StartTurn, 0, targetXZ, rotationDegrees);
    public static DecisionResolution Align(Vector2 targetXZ, float rotationDegrees) => new DecisionResolution(DecisionResolutionKind.StartAlignment, 0, targetXZ, rotationDegrees);
}

/// <summary>
/// Administra carriles dinámicos (0..N-1 centrados), cambios de ancho/embudos, cruces integrados y desvíos con parada de decisión.
/// </summary>
public class LaneNavigationSystem
{
    public const int MaxSupportedLanes = 16;

    private enum ActiveDecisionSource
    {
        None,
        MidSidewalkDetour,
        DeadEndByLane,
        SquareHubStopAll
    }

    private readonly float laneSpacing;
    private readonly float turnTolerance;

    // Buffers preasignados para 0 GC en FixedUpdate
    private readonly Vector2[] currentRailAnchors = new Vector2[MaxSupportedLanes];
    private readonly Vector2[] nextRailAnchors = new Vector2[MaxSupportedLanes];
    private readonly Vector2[] nextTurnPoints = new Vector2[MaxSupportedLanes];
    private readonly int[] pendingTargetLaneIndices = new int[MaxSupportedLanes];
    private readonly Vector2[] scratchAnchors = new Vector2[MaxSupportedLanes];

    private readonly List<banquetaData> ignoredDetours = new List<banquetaData>(4);

    // Estado de giro simple pendiente (trigger estándar)
    private bool hasPendingTurn;
    private RailAxis pendingAxis;
    private int pendingLaneCount;
    private banquetaData pendingSidewalk;

    // Estado de desvío a mitad de banqueta (requireDecisionStop = true)
    private bool hasPendingDetour;
    private banquetaData detourSidewalk;
    private RailAxis detourAxis;
    private Vector2 detourStopXZ;
    private int detourTargetLaneIndex;
    private float detourRotationDegrees;
    private int detourComputedForLane = -1;

    // Estado de seguimiento de cruce de punto objetivo (compartido por giros, desvíos y ramas)
    private float previousSignedDistance;
    private Vector2 previousSamplePosition;
    private int previousSampleLane = -1;
    private banquetaData previousSampleSidewalk;
    private int previousSampleTag = -1;
    private bool hasPreviousSample;
    private bool targetPointCrossed;

    // Contexto activo durante WaitingDecision
    private ActiveDecisionSource activeDecisionSource = ActiveDecisionSource.None;
    private Vector2 activeDecisionStopXZ;

    /// <summary>Eje de avance actualmente activo.</summary>
    public RailAxis CurrentAxis { get; private set; } = RailAxis.Default;

    /// <summary>Indica si <see cref="Initialize"/> ya fue ejecutado al menos una vez.</summary>
    public bool IsInitialized { get; private set; }

    /// <summary>Cantidad actual de carriles de la banqueta activa.</summary>
    public int CurrentLaneCount { get; private set; } = 5;

    /// <summary>Índice base 0 del carril actual en [0, CurrentLaneCount - 1].</summary>
    public int LaneIndex { get; private set; } = 2;

    /// <summary>Banqueta actualmente recorrida (puede ser null en escenas legacy sin asignar banqueta inicial).</summary>
    public banquetaData CurrentSidewalk { get; private set; }

    /// <summary>Verdadero cuando existe un giro simple o desvío pendiente en evaluación.</summary>
    public bool HasPendingTurn => hasPendingTurn || hasPendingDetour;

    public LaneNavigationSystem(float laneSpacing, float turnTolerance)
    {
        this.laneSpacing = Mathf.Max(0.01f, laneSpacing);
        this.turnTolerance = Mathf.Max(0.001f, turnTolerance);
    }

    /// <summary>
    /// Inicializa el eje, la cantidad de carriles, el carril inicial y los anclajes centrados.
    /// </summary>
    public void Initialize(
        string initialAxisName,
        Vector2 startPositionXZ,
        int laneCount = 5,
        int initialLaneIndex = -1,
        banquetaData initialSidewalk = null)
    {
        CurrentSidewalk = initialSidewalk;
        CurrentLaneCount = Mathf.Clamp(laneCount, 1, MaxSupportedLanes);
        CurrentAxis = RailAxis.TryParse(initialAxisName, out RailAxis parsed) ? parsed : RailAxis.Default;

        if (initialLaneIndex < 0)
        {
            LaneIndex = (CurrentLaneCount - 1) / 2;
        }
        else
        {
            LaneIndex = Mathf.Clamp(initialLaneIndex, 0, CurrentLaneCount - 1);
        }

        Vector2 centralAnchor = initialSidewalk != null
            ? initialSidewalk.CenterXZ
            : startPositionXZ - CurrentAxis.Right * banquetaData.GetLaneOffset(LaneIndex, CurrentLaneCount, laneSpacing);

        TryBuildRailsForAxis(CurrentAxis, centralAnchor, CurrentLaneCount, currentRailAnchors);

        if (initialSidewalk != null && initialLaneIndex < 0)
        {
            LaneIndex = FindClosestLaneIndex(startPositionXZ, currentRailAnchors, CurrentLaneCount, CurrentAxis);
        }

        ignoredDetours.Clear();
        ClearPendingTurn();
        ClearPendingDetour();
        activeDecisionSource = ActiveDecisionSource.None;
        IsInitialized = true;
    }

    /// <summary>
    /// Indica si la banqueta dada pertenece a las ramas salientes explícitas de <see cref="CurrentSidewalk"/>.
    /// </summary>
    public bool IsOutgoingBranchOfCurrentSidewalk(banquetaData sidewalk)
    {
        if (sidewalk == null || CurrentSidewalk == null || !CurrentSidewalk.HasOutgoingBranches)
        {
            return false;
        }

        if (CurrentSidewalk.LeftBranch != null && CurrentSidewalk.LeftBranch.targetSidewalk == sidewalk) return true;
        if (CurrentSidewalk.StraightBranch != null && CurrentSidewalk.StraightBranch.targetSidewalk == sidewalk) return true;
        if (CurrentSidewalk.RightBranch != null && CurrentSidewalk.RightBranch.targetSidewalk == sidewalk) return true;
        return false;
    }

    /// <summary>
    /// Permite limpiar un desvío ignorado al salir de su trigger.
    /// </summary>
    public void NotifyExitedDetourTrigger(banquetaData sidewalk)
    {
        if (sidewalk != null)
        {
            ignoredDetours.Remove(sidewalk);
        }
    }

    /// <summary>
    /// Valida si el jugador puede cambiar al carril indicado sin salirse de [0, CurrentLaneCount - 1] ni saltar detrás del punto de giro pendiente.
    /// </summary>
    public bool CanChangeLane(int laneDelta, Vector2 playerPosXZ)
    {
        int targetLane = LaneIndex + laneDelta;
        if (targetLane < 0 || targetLane >= CurrentLaneCount)
        {
            return false;
        }

        return IsLaneTurnPointAhead(targetLane, playerPosXZ);
    }

    /// <summary>
    /// Aplica el cambio de índice de carril manteniéndolo acotado dentro de [0, CurrentLaneCount - 1].
    /// </summary>
    public void CommitLaneChange(int laneDelta)
    {
        LaneIndex = Mathf.Clamp(LaneIndex + laneDelta, 0, CurrentLaneCount - 1);
    }

    /// <summary>
    /// Proyecta una posición XZ cualquiera sobre la recta del carril actual para eliminar desviaciones laterales preservando el avance.
    /// </summary>
    public Vector2 ProjectOntoCurrentLane(Vector2 worldPosXZ)
    {
        return ProjectOntoLane(worldPosXZ, LaneIndex);
    }

    /// <summary>
    /// Proyecta una posición XZ sobre la recta de un carril específico de la banqueta actual.
    /// </summary>
    public Vector2 ProjectOntoLane(Vector2 worldPosXZ, int laneIndex)
    {
        int clamped = Mathf.Clamp(laneIndex, 0, CurrentLaneCount - 1);
        Vector2 anchor = currentRailAnchors[clamped];
        Vector2 dir = CurrentAxis.Direction;
        float t = Vector2.Dot(worldPosXZ - anchor, dir);
        return anchor + dir * t;
    }

    /// <summary>
    /// Encola un giro simple o un desvío con parada desde el trigger de una <see cref="banquetaData"/>.
    /// </summary>
    public bool TryQueueSidewalkTrigger(banquetaData sidewalk, RailAxis candidateAxis, Vector2 playerPosXZ)
    {
        if (sidewalk == null || candidateAxis.IsCollinearWith(CurrentAxis))
        {
            return false;
        }

        if (sidewalk.RequireDecisionStop)
        {
            if (hasPendingDetour || hasPendingTurn || ignoredDetours.Contains(sidewalk))
            {
                return false;
            }

            return TryQueueMidSidewalkDetour(sidewalk, candidateAxis, playerPosXZ);
        }

        if (hasPendingTurn || hasPendingDetour)
        {
            return false;
        }

        int targetLaneCount = Mathf.Clamp(sidewalk.LaneCount, 1, MaxSupportedLanes);
        if (!TryBuildRailsForAxis(candidateAxis, sidewalk.CenterXZ, targetLaneCount, nextRailAnchors))
        {
            ClearPendingTurn();
            return false;
        }

        if (!TryCalculateTurnPoints(candidateAxis, targetLaneCount))
        {
            ClearPendingTurn();
            return false;
        }

        pendingAxis = candidateAxis;
        pendingLaneCount = targetLaneCount;
        pendingSidewalk = sidewalk;
        ResetTargetTracking();
        hasPendingTurn = true;
        return true;
    }

    /// <summary>
    /// Evalúa en cada tick físico giros simples, desvíos con parada o ramas salientes de <see cref="CurrentSidewalk"/>.
    /// </summary>
    public NavigationStepResult EvaluateNavigation(Vector2 playerPosXZ, float maxConfiguredStep, bool canExecuteTurnNow)
    {
        if (hasPendingTurn)
        {
            return EvaluatePendingSimpleTurn(playerPosXZ, maxConfiguredStep, canExecuteTurnNow);
        }

        if (hasPendingDetour)
        {
            return EvaluatePendingDetour(playerPosXZ, maxConfiguredStep, canExecuteTurnNow);
        }

        if (CurrentSidewalk != null && CurrentSidewalk.HasOutgoingBranches)
        {
            return EvaluateCurrentSidewalkBranches(playerPosXZ, maxConfiguredStep, canExecuteTurnNow);
        }

        return NavigationStepResult.None;
    }

    /// <summary>
    /// Procesa la dirección elegida por el jugador mientras está en <see cref="PlayerState.WaitingDecision"/>.
    /// </summary>
    public DecisionResolution ResolveDecision(PlayerCommand choice, Vector2 playerPosXZ)
    {
        switch (activeDecisionSource)
        {
            case ActiveDecisionSource.MidSidewalkDetour:
                return ResolveDetourDecision(choice);

            case ActiveDecisionSource.DeadEndByLane:
                return ResolveDeadEndDecision(choice, playerPosXZ);

            case ActiveDecisionSource.SquareHubStopAll:
                return ResolveSquareHubDecision(choice, playerPosXZ);

            default:
                return DecisionResolution.None;
        }
    }

    /// <summary>
    /// Cancela y limpia cualquier giro simple pendiente.
    /// </summary>
    public void ClearPendingTurn()
    {
        hasPendingTurn = false;
        pendingAxis = default;
        pendingLaneCount = 0;
        pendingSidewalk = null;
        ResetTargetTracking();
    }

    /// <summary>
    /// Cancela y limpia cualquier desvío pendiente.
    /// </summary>
    public void ClearPendingDetour()
    {
        hasPendingDetour = false;
        detourSidewalk = null;
        detourAxis = default;
        detourStopXZ = Vector2.zero;
        detourTargetLaneIndex = 0;
        detourRotationDegrees = 0f;
        detourComputedForLane = -1;
        ResetTargetTracking();
    }

    // -------------------------------------------------------------------------
    // Evaluación de giro simple (retrocompatible + carriles variables)
    // -------------------------------------------------------------------------

    private NavigationStepResult EvaluatePendingSimpleTurn(Vector2 playerPosXZ, float maxConfiguredStep, bool canExecuteTurnNow)
    {
        if (LaneIndex < 0 || LaneIndex >= CurrentLaneCount)
        {
            ClearPendingTurn();
            return NavigationStepResult.None;
        }

        Vector2 targetXZ = nextTurnPoints[LaneIndex];

        if (!EvaluateTargetPointReached(targetXZ, playerPosXZ, maxConfiguredStep, LaneIndex, pendingSidewalk, 1, out bool cancelled))
        {
            if (cancelled)
            {
                ClearPendingTurn();
            }
            return NavigationStepResult.None;
        }

        if (!canExecuteTurnNow)
        {
            return NavigationStepResult.None;
        }

        float rotationDegrees = RailAxis.GetShortestRotationDegrees(CurrentAxis, pendingAxis);
        int newLaneIndex = pendingTargetLaneIndices[LaneIndex];
        PromoteSidewalk(pendingSidewalk, pendingAxis, pendingLaneCount, newLaneIndex, nextRailAnchors);
        ClearPendingTurn();
        return NavigationStepResult.Turn(targetXZ, rotationDegrees);
    }

    // -------------------------------------------------------------------------
    // Evaluación de desvío a mitad de banqueta (requireDecisionStop = true)
    // -------------------------------------------------------------------------

    private bool TryQueueMidSidewalkDetour(banquetaData sidewalk, RailAxis candidateAxis, Vector2 playerPosXZ)
    {
        int targetLaneCount = Mathf.Clamp(sidewalk.LaneCount, 1, MaxSupportedLanes);
        if (!TryBuildRailsForAxis(candidateAxis, sidewalk.CenterXZ, targetLaneCount, scratchAnchors))
        {
            return false;
        }

        if (!TryFindFirstForwardIntersection(LaneIndex, candidateAxis, targetLaneCount, scratchAnchors, playerPosXZ, out Vector2 stopXZ, out int targetLane))
        {
            return false;
        }

        hasPendingDetour = true;
        detourSidewalk = sidewalk;
        detourAxis = candidateAxis;
        detourStopXZ = stopXZ;
        detourTargetLaneIndex = targetLane;
        detourRotationDegrees = RailAxis.GetShortestRotationDegrees(CurrentAxis, candidateAxis);
        detourComputedForLane = LaneIndex;
        ResetTargetTracking();
        return true;
    }

    private NavigationStepResult EvaluatePendingDetour(Vector2 playerPosXZ, float maxConfiguredStep, bool canExecuteTurnNow)
    {
        if (detourSidewalk == null)
        {
            ClearPendingDetour();
            return NavigationStepResult.None;
        }

        if (detourComputedForLane != LaneIndex)
        {
            int targetLaneCount = Mathf.Clamp(detourSidewalk.LaneCount, 1, MaxSupportedLanes);
            if (!TryBuildRailsForAxis(detourAxis, detourSidewalk.CenterXZ, targetLaneCount, scratchAnchors) ||
                !TryFindFirstForwardIntersection(LaneIndex, detourAxis, targetLaneCount, scratchAnchors, playerPosXZ, out Vector2 updatedStop, out int updatedLane))
            {
                ClearPendingDetour();
                return NavigationStepResult.None;
            }

            detourStopXZ = updatedStop;
            detourTargetLaneIndex = updatedLane;
            detourComputedForLane = LaneIndex;
            ResetTargetTracking();
        }

        if (!EvaluateTargetPointReached(detourStopXZ, playerPosXZ, maxConfiguredStep, LaneIndex, detourSidewalk, 2, out bool cancelled))
        {
            if (cancelled)
            {
                ClearPendingDetour();
            }
            return NavigationStepResult.None;
        }

        if (!canExecuteTurnNow)
        {
            return NavigationStepResult.None;
        }

        activeDecisionSource = ActiveDecisionSource.MidSidewalkDetour;
        activeDecisionStopXZ = detourStopXZ;
        // Swipe hacia el desvío entra; swipe arriba (Run) o lado opuesto continúa derecho.
        DecisionOptions options = new DecisionOptions(allowLeft: true, allowRight: true, allowStraight: true);
        return NavigationStepResult.DecisionStop(detourStopXZ, options, isDeadEnd: false);
    }

    private DecisionResolution ResolveDetourDecision(PlayerCommand choice)
    {
        activeDecisionSource = ActiveDecisionSource.None;
        if (detourSidewalk == null)
        {
            ClearPendingDetour();
            return DecisionResolution.ContinueStraight();
        }

        bool detourIsRight = detourRotationDegrees > 0f;
        bool enterDetour = (detourIsRight && choice == PlayerCommand.Right) ||
                           (!detourIsRight && choice == PlayerCommand.Left);

        if (!enterDetour)
        {
            if (!ignoredDetours.Contains(detourSidewalk))
            {
                ignoredDetours.Add(detourSidewalk);
            }
            ClearPendingDetour();
            return DecisionResolution.ContinueStraight();
        }

        banquetaData target = detourSidewalk;
        RailAxis targetAxis = detourAxis;
        int targetLaneCount = Mathf.Clamp(target.LaneCount, 1, MaxSupportedLanes);
        int targetLane = detourTargetLaneIndex;
        Vector2 turnPoint = detourStopXZ;
        float rotDeg = detourRotationDegrees;

        TryBuildRailsForAxis(targetAxis, target.CenterXZ, targetLaneCount, scratchAnchors);
        PromoteSidewalk(target, targetAxis, targetLaneCount, targetLane, scratchAnchors);
        ClearPendingDetour();
        return DecisionResolution.Turn(turnPoint, rotDeg);
    }

    // -------------------------------------------------------------------------
    // Evaluación de ramas salientes de CurrentSidewalk (Embudos, T/Tridente, Banqueta Cuadrada)
    // -------------------------------------------------------------------------

    private NavigationStepResult EvaluateCurrentSidewalkBranches(Vector2 playerPosXZ, float maxConfiguredStep, bool canExecuteTurnNow)
    {
        banquetaData source = CurrentSidewalk;
        Vector2 stopPointXZ = source.GetStopPointXZ(CurrentAxis);
        float distToStop = Vector2.Dot(stopPointXZ - playerPosXZ, CurrentAxis.Direction);

        if (distToStop > source.BranchActivationDistance)
        {
            return NavigationStepResult.None;
        }

        // Caso 4A: Banqueta Cuadrada / Intersección de pasillos (todos los carriles se detienen)
        if (source.RoutingMode == SidewalkRoutingMode.StopAllForDecision)
        {
            Vector2 laneStopXZ = ProjectOntoLane(stopPointXZ, LaneIndex);

            if (!EvaluateTargetPointReached(laneStopXZ, playerPosXZ, maxConfiguredStep, LaneIndex, source, 3, out _))
            {
                return NavigationStepResult.None;
            }

            if (!canExecuteTurnNow)
            {
                return NavigationStepResult.None;
            }

            activeDecisionSource = ActiveDecisionSource.SquareHubStopAll;
            activeDecisionStopXZ = laneStopXZ;
            return NavigationStepResult.DecisionStop(laneStopXZ, BuildBranchDecisionOptions(source), isDeadEnd: false);
        }

        // Caso 2: Embudo con 1 sola rama saliente (recto, diagonal o perpendicular)
        int branchCount = source.OutgoingBranchCount;
        if (branchCount == 1)
        {
            SidewalkBranch singleBranch = source.GetSingleOutgoingBranch();
            return EvaluateBranchTransition(source, singleBranch, stopPointXZ, playerPosXZ, maxConfiguredStep, canExecuteTurnNow, allowFunnelAlignmentOnDeadEnd: true);
        }

        // Caso 3: Cruce en T / Tridente por carril (2 o 3 ramas salientes)
        SidewalkBranch assignedBranch = FindBranchOwningLane(source, LaneIndex);
        if (assignedBranch != null)
        {
            return EvaluateBranchTransition(source, assignedBranch, stopPointXZ, playerPosXZ, maxConfiguredStep, canExecuteTurnNow, allowFunnelAlignmentOnDeadEnd: false);
        }

        // Carril DeadEnd en cruce con 2+ ramas -> parar en stopPoint y esperar decisión
        Vector2 deadEndStopXZ = ProjectOntoLane(stopPointXZ, LaneIndex);

        if (!EvaluateTargetPointReached(deadEndStopXZ, playerPosXZ, maxConfiguredStep, LaneIndex, source, 4, out _))
        {
            return NavigationStepResult.None;
        }

        if (!canExecuteTurnNow)
        {
            return NavigationStepResult.None;
        }

        activeDecisionSource = ActiveDecisionSource.DeadEndByLane;
        activeDecisionStopXZ = deadEndStopXZ;
        return NavigationStepResult.DecisionStop(deadEndStopXZ, BuildBranchDecisionOptions(source), isDeadEnd: true);
    }

    private NavigationStepResult EvaluateBranchTransition(
        banquetaData source,
        SidewalkBranch branch,
        Vector2 sourceStopPointXZ,
        Vector2 playerPosXZ,
        float maxConfiguredStep,
        bool canExecuteTurnNow,
        bool allowFunnelAlignmentOnDeadEnd)
    {
        if (branch == null || !branch.IsValid)
        {
            return NavigationStepResult.None;
        }

        banquetaData target = branch.targetSidewalk;
        if (!target.TryResolveBranchAxis(playerPosXZ, CurrentAxis, out RailAxis targetAxis))
        {
            return NavigationStepResult.None;
        }

        int targetLaneCount = Mathf.Clamp(target.LaneCount, 1, MaxSupportedLanes);
        if (!TryBuildRailsForAxis(targetAxis, target.CenterXZ, targetLaneCount, scratchAnchors))
        {
            return NavigationStepResult.None;
        }

        int directTargetLane = branch.ResolveTargetLane(LaneIndex, targetLaneCount);
        bool isCollinear = targetAxis.IsCollinearWith(CurrentAxis);

        // Subcaso A: Carril conectado directamente
        if (directTargetLane >= 0)
        {
            if (isCollinear)
            {
                Vector2 entryRefXZ = target.GetEntryPointXZ(targetAxis);
                Vector2 transitionPlaneXZ = ProjectOntoLane(entryRefXZ, LaneIndex);
                Vector2 destEntryXZ = ProjectPointOntoLine(entryRefXZ, scratchAnchors[directTargetLane], targetAxis.Direction);

                if (!EvaluateTargetPointReached(transitionPlaneXZ, playerPosXZ, maxConfiguredStep, LaneIndex, target, 5, out _))
                {
                    return NavigationStepResult.None;
                }

                if (!canExecuteTurnNow)
                {
                    return NavigationStepResult.None;
                }

                float lateralOffset = Vector2.Distance(transitionPlaneXZ, destEntryXZ);
                PromoteSidewalk(target, targetAxis, targetLaneCount, directTargetLane, scratchAnchors);

                if (lateralOffset <= turnTolerance)
                {
                    return NavigationStepResult.SwitchDirect();
                }

                // Colineal con desfase lateral (ej. 5->4 o carril 4->2 en 5->3): AligningLane SIN rotar cámara
                return NavigationStepResult.Align(destEntryXZ, 0f);
            }

            // Cambio de eje (diagonal o perpendicular) en carril conectado -> intersección exacta + cámara
            if (!TryGetLineIntersection(
                currentRailAnchors[LaneIndex],
                CurrentAxis.Direction,
                scratchAnchors[directTargetLane],
                targetAxis.Direction,
                out Vector2 intersectionXZ))
            {
                return NavigationStepResult.None;
            }

            if (!EvaluateTargetPointReached(intersectionXZ, playerPosXZ, maxConfiguredStep, LaneIndex, target, 6, out _))
            {
                return NavigationStepResult.None;
            }

            if (!canExecuteTurnNow)
            {
                return NavigationStepResult.None;
            }

            float rotDeg = RailAxis.GetShortestRotationDegrees(CurrentAxis, targetAxis);
            PromoteSidewalk(target, targetAxis, targetLaneCount, directTargetLane, scratchAnchors);
            return NavigationStepResult.Turn(intersectionXZ, rotDeg);
        }

        // Subcaso B: Carril DeadEnd en embudo de 1 sola rama (recto, diagonal o perpendicular)
        if (!allowFunnelAlignmentOnDeadEnd)
        {
            return NavigationStepResult.None;
        }

        Vector2 funnelTriggerXZ = ProjectOntoLane(sourceStopPointXZ, LaneIndex);

        if (!EvaluateTargetPointReached(funnelTriggerXZ, playerPosXZ, maxConfiguredStep, LaneIndex, target, 7, out _))
        {
            return NavigationStepResult.None;
        }

        if (!canExecuteTurnNow)
        {
            return NavigationStepResult.None;
        }

        int nearestTargetLane = branch.ResolveNearestTargetLane(LaneIndex, CurrentLaneCount, targetLaneCount);
        Vector2 targetEntryRefXZ = target.GetEntryPointXZ(targetAxis);
        Vector2 targetEntryXZ = ProjectPointOntoLine(targetEntryRefXZ, scratchAnchors[nearestTargetLane], targetAxis.Direction);
        float funnelRotDeg = isCollinear ? 0f : RailAxis.GetShortestRotationDegrees(CurrentAxis, targetAxis);

        PromoteSidewalk(target, targetAxis, targetLaneCount, nearestTargetLane, scratchAnchors);
        return NavigationStepResult.Align(targetEntryXZ, funnelRotDeg);
    }

    private DecisionResolution ResolveDeadEndDecision(PlayerCommand choice, Vector2 playerPosXZ)
    {
        activeDecisionSource = ActiveDecisionSource.None;
        if (CurrentSidewalk == null)
        {
            return DecisionResolution.ContinueStraight();
        }

        SidewalkBranch chosenBranch = GetBranchForCommand(CurrentSidewalk, choice);
        if (chosenBranch == null || !chosenBranch.IsValid)
        {
            return DecisionResolution.None;
        }

        int targetLaneCount = Mathf.Clamp(chosenBranch.targetSidewalk.LaneCount, 1, MaxSupportedLanes);
        int nearestSourceLane = chosenBranch.FindNearestConnectedSourceLane(LaneIndex, CurrentLaneCount, targetLaneCount);

        if (nearestSourceLane >= 0 && nearestSourceLane != LaneIndex)
        {
            int delta = nearestSourceLane - LaneIndex;
            if (Mathf.Abs(delta) == 1)
            {
                // Paso lateral normal de 1 carril en la banqueta actual -> luego avanza y gira en la intersección
                ResetTargetTracking();
                return DecisionResolution.StepOnCurrentSidewalk(delta);
            }

            // Si el carril conectado más cercano está a 2+ carriles de distancia, alinear suavemente sobre la banqueta actual
            LaneIndex = nearestSourceLane;
            Vector2 alignedXZ = ProjectOntoLane(playerPosXZ, nearestSourceLane);
            ResetTargetTracking();
            return DecisionResolution.Align(alignedXZ, 0f);
        }

        // Respaldo: si no había carril fuente mapeado, alinear directamente a la rama elegida
        return ResolveDirectBranchEntry(chosenBranch, playerPosXZ);
    }

    private DecisionResolution ResolveSquareHubDecision(PlayerCommand choice, Vector2 playerPosXZ)
    {
        activeDecisionSource = ActiveDecisionSource.None;
        if (CurrentSidewalk == null)
        {
            return DecisionResolution.ContinueStraight();
        }

        SidewalkBranch chosenBranch = GetBranchForCommand(CurrentSidewalk, choice);
        if (chosenBranch == null || !chosenBranch.IsValid)
        {
            return DecisionResolution.None;
        }

        return ResolveDirectBranchEntry(chosenBranch, playerPosXZ);
    }

    private DecisionResolution ResolveDirectBranchEntry(SidewalkBranch branch, Vector2 playerPosXZ)
    {
        banquetaData target = branch.targetSidewalk;
        if (!target.TryResolveBranchAxis(playerPosXZ, CurrentAxis, out RailAxis targetAxis))
        {
            return DecisionResolution.ContinueStraight();
        }

        int targetLaneCount = Mathf.Clamp(target.LaneCount, 1, MaxSupportedLanes);
        if (!TryBuildRailsForAxis(targetAxis, target.CenterXZ, targetLaneCount, scratchAnchors))
        {
            return DecisionResolution.ContinueStraight();
        }

        int targetLane = branch.ResolveNearestTargetLane(LaneIndex, CurrentLaneCount, targetLaneCount);
        bool isCollinear = targetAxis.IsCollinearWith(CurrentAxis);
        float rotDeg = isCollinear ? 0f : RailAxis.GetShortestRotationDegrees(CurrentAxis, targetAxis);

        Vector2 entryRefXZ = target.GetEntryPointXZ(targetAxis);
        Vector2 destEntryXZ = ProjectPointOntoLine(entryRefXZ, scratchAnchors[targetLane], targetAxis.Direction);

        PromoteSidewalk(target, targetAxis, targetLaneCount, targetLane, scratchAnchors);

        if (Vector2.Distance(playerPosXZ, destEntryXZ) <= turnTolerance)
        {
            return isCollinear
                ? DecisionResolution.ContinueStraight()
                : DecisionResolution.Turn(destEntryXZ, rotDeg);
        }

        return DecisionResolution.Align(destEntryXZ, rotDeg);
    }

    // -------------------------------------------------------------------------
    // Helpers de seguimiento y geometría
    // -------------------------------------------------------------------------

    private bool EvaluateTargetPointReached(
        Vector2 targetXZ,
        Vector2 playerPosXZ,
        float maxConfiguredStep,
        int laneIndex,
        banquetaData sampleSidewalk,
        int sampleTag,
        out bool cancelled)
    {
        cancelled = false;
        float signedDistance = Vector2.Dot(targetXZ - playerPosXZ, CurrentAxis.Direction);
        bool sameSample = hasPreviousSample &&
                          previousSampleLane == laneIndex &&
                          previousSampleSidewalk == sampleSidewalk &&
                          previousSampleTag == sampleTag;

        if (!sameSample)
        {
            ResetTargetTracking();
            previousSampleLane = laneIndex;
            previousSampleSidewalk = sampleSidewalk;
            previousSampleTag = sampleTag;
            previousSignedDistance = signedDistance;
            previousSamplePosition = playerPosXZ;
            hasPreviousSample = true;

            if (signedDistance < -turnTolerance)
            {
                cancelled = true;
                return false;
            }

            return signedDistance <= turnTolerance;
        }

        float actualStep = Vector2.Distance(playerPosXZ, previousSamplePosition);
        float allowedCorrection = Mathf.Min(actualStep + turnTolerance, maxConfiguredStep + turnTolerance);
        float overshoot = Mathf.Max(0f, -signedDistance);

        bool crossedZero = previousSignedDistance > 0f && signedDistance <= 0f;
        bool steppedPastTolerance = previousSignedDistance >= -turnTolerance
            && previousSignedDistance > signedDistance
            && signedDistance < -turnTolerance;

        if (crossedZero || steppedPastTolerance)
        {
            if (overshoot <= allowedCorrection)
            {
                targetPointCrossed = true;
            }
            else
            {
                cancelled = true;
                return false;
            }
        }
        else if (!targetPointCrossed && signedDistance < -turnTolerance)
        {
            cancelled = true;
            return false;
        }

        bool reached = Mathf.Abs(signedDistance) <= turnTolerance || targetPointCrossed;
        previousSignedDistance = signedDistance;
        previousSamplePosition = playerPosXZ;
        previousSampleLane = laneIndex;
        previousSampleSidewalk = sampleSidewalk;
        previousSampleTag = sampleTag;

        if (!reached && signedDistance < -turnTolerance)
        {
            cancelled = true;
        }

        return reached;
    }

    private void PromoteSidewalk(banquetaData newSidewalk, RailAxis newAxis, int newLaneCount, int newLaneIndex, Vector2[] sourceAnchors)
    {
        CurrentSidewalk = newSidewalk;
        CurrentAxis = newAxis;
        CurrentLaneCount = Mathf.Clamp(newLaneCount, 1, MaxSupportedLanes);
        LaneIndex = Mathf.Clamp(newLaneIndex, 0, CurrentLaneCount - 1);

        for (int i = 0; i < CurrentLaneCount; i++)
        {
            currentRailAnchors[i] = sourceAnchors[i];
        }

        ignoredDetours.Clear();
        ResetTargetTracking();
    }

    private bool IsLaneTurnPointAhead(int targetLaneIndex, Vector2 playerPosXZ)
    {
        if (!hasPendingTurn)
        {
            return true;
        }

        if (targetLaneIndex < 0 || targetLaneIndex >= CurrentLaneCount)
        {
            return false;
        }

        Vector2 targetXZ = nextTurnPoints[targetLaneIndex];
        float signedDistance = Vector2.Dot(targetXZ - playerPosXZ, CurrentAxis.Direction);
        return signedDistance >= -turnTolerance;
    }

    private bool TryBuildRailsForAxis(RailAxis axis, Vector2 centerXZ, int laneCount, Vector2[] output)
    {
        for (int i = 0; i < laneCount; i++)
        {
            float offset = banquetaData.GetLaneOffset(i, laneCount, laneSpacing);
            Vector2 point = centerXZ + axis.Right * offset;
            if (!IsFinite(point))
            {
                return false;
            }
            output[i] = point;
        }

        return true;
    }

    private bool TryCalculateTurnPoints(RailAxis candidateAxis, int targetLaneCount)
    {
        for (int i = 0; i < CurrentLaneCount; i++)
        {
            int mappedTargetLane = Mathf.Clamp(i, 0, targetLaneCount - 1);
            if (!IsFinite(currentRailAnchors[i]) ||
                !TryGetLineIntersection(
                    currentRailAnchors[i],
                    CurrentAxis.Direction,
                    nextRailAnchors[mappedTargetLane],
                    candidateAxis.Direction,
                    out Vector2 intersection))
            {
                return false;
            }

            nextTurnPoints[i] = intersection;
            pendingTargetLaneIndices[i] = mappedTargetLane;
        }

        return true;
    }

    private bool TryFindFirstForwardIntersection(
        int sourceLaneIndex,
        RailAxis candidateAxis,
        int targetLaneCount,
        Vector2[] targetAnchors,
        Vector2 playerPosXZ,
        out Vector2 bestIntersection,
        out int bestTargetLane)
    {
        bestIntersection = Vector2.zero;
        bestTargetLane = -1;
        float bestForwardDistance = float.MaxValue;

        for (int j = 0; j < targetLaneCount; j++)
        {
            if (!TryGetLineIntersection(
                currentRailAnchors[sourceLaneIndex],
                CurrentAxis.Direction,
                targetAnchors[j],
                candidateAxis.Direction,
                out Vector2 intersection))
            {
                continue;
            }

            float forwardDist = Vector2.Dot(intersection - playerPosXZ, CurrentAxis.Direction);
            if (forwardDist >= -turnTolerance && forwardDist < bestForwardDistance)
            {
                bestForwardDistance = forwardDist;
                bestIntersection = intersection;
                bestTargetLane = j;
            }
        }

        return bestTargetLane >= 0;
    }

    private static SidewalkBranch FindBranchOwningLane(banquetaData source, int laneIndex)
    {
        if (source.LeftBranch != null && source.LeftBranch.IsValid &&
            source.LeftBranch.ResolveTargetLane(laneIndex, source.LeftBranch.targetSidewalk.LaneCount) >= 0)
        {
            return source.LeftBranch;
        }

        if (source.StraightBranch != null && source.StraightBranch.IsValid &&
            source.StraightBranch.ResolveTargetLane(laneIndex, source.StraightBranch.targetSidewalk.LaneCount) >= 0)
        {
            return source.StraightBranch;
        }

        if (source.RightBranch != null && source.RightBranch.IsValid &&
            source.RightBranch.ResolveTargetLane(laneIndex, source.RightBranch.targetSidewalk.LaneCount) >= 0)
        {
            return source.RightBranch;
        }

        return null;
    }

    private static SidewalkBranch GetBranchForCommand(banquetaData source, PlayerCommand choice)
    {
        switch (choice)
        {
            case PlayerCommand.Left: return source.LeftBranch;
            case PlayerCommand.Right: return source.RightBranch;
            case PlayerCommand.Run: return source.StraightBranch;
            default: return null;
        }
    }

    private static DecisionOptions BuildBranchDecisionOptions(banquetaData source)
    {
        return new DecisionOptions(
            allowLeft: source.LeftBranch != null && source.LeftBranch.IsValid,
            allowRight: source.RightBranch != null && source.RightBranch.IsValid,
            allowStraight: source.StraightBranch != null && source.StraightBranch.IsValid
        );
    }

    private static int FindClosestLaneIndex(Vector2 posXZ, Vector2[] anchors, int laneCount, RailAxis axis)
    {
        int bestIndex = 0;
        float bestDist = float.MaxValue;
        for (int i = 0; i < laneCount; i++)
        {
            float lateralDist = Mathf.Abs(Vector2.Dot(posXZ - anchors[i], axis.Right));
            if (lateralDist < bestDist)
            {
                bestDist = lateralDist;
                bestIndex = i;
            }
        }
        return bestIndex;
    }

    private static Vector2 ProjectPointOntoLine(Vector2 point, Vector2 lineAnchor, Vector2 lineDir)
    {
        float t = Vector2.Dot(point - lineAnchor, lineDir);
        return lineAnchor + lineDir * t;
    }

    private static bool TryGetLineIntersection(Vector2 pointA, Vector2 dirA, Vector2 pointB, Vector2 dirB, out Vector2 intersection)
    {
        float det = dirA.x * dirB.y - dirA.y * dirB.x;
        if (Mathf.Abs(det) <= 0.0001f)
        {
            intersection = Vector2.zero;
            return false;
        }

        Vector2 diff = pointB - pointA;
        float t = (diff.x * dirB.y - diff.y * dirB.x) / det;
        intersection = pointA + dirA * t;

        if (!IsFinite(intersection))
        {
            intersection = Vector2.zero;
            return false;
        }

        return true;
    }

    private void ResetTargetTracking()
    {
        previousSignedDistance = 0f;
        previousSamplePosition = Vector2.zero;
        previousSampleLane = -1;
        previousSampleSidewalk = null;
        previousSampleTag = -1;
        hasPreviousSample = false;
        targetPointCrossed = false;
    }

    private static bool IsFinite(Vector2 v)
    {
        return !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsInfinity(v.x) && !float.IsInfinity(v.y);
    }
}
