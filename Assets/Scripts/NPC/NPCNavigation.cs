using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Resultado de evaluar si un NPC alcanzó el punto de giro de su siguiente intersección planificada.
/// </summary>
public readonly struct NPCTurnTriggerResult
{
    public bool ShouldTurn { get; }
    public Vector2 TurnPointXZ { get; }
    public float RotationDegrees { get; }
    public RailAxis NewAxis { get; }

    public NPCTurnTriggerResult(bool shouldTurn, Vector2 turnPointXZ, float rotationDegrees, RailAxis newAxis)
    {
        ShouldTurn = shouldTurn;
        TurnPointXZ = turnPointXZ;
        RotationDegrees = rotationDegrees;
        NewAxis = newAxis;
    }

    public static NPCTurnTriggerResult None => new NPCTurnTriggerResult(false, Vector2.zero, 0f, RailAxis.Default);
}

/// <summary>
/// Administra el eje activo (<see cref="RailAxis"/>), la alineación a carriles regulares o carril irregular
/// sobre <see cref="banquetaData"/>, cambios laterales básicos y giros secuenciales en intersecciones para un NPC.
/// </summary>
public class NPCNavigation
{
    public const int MaxSupportedLanes = LaneNavigationSystem.MaxSupportedLanes;

    private readonly float laneSpacing;
    private readonly float turnTolerance;

    private Vector2 centralAnchorXZ;

    // Estado de giro pendiente en la intersección actual
    private bool hasPendingTurn;
    private RailAxis pendingAxis;
    private banquetaData pendingSidewalk;
    private int pendingLaneCount;
    private int pendingTargetLane;
    private Vector2 pendingTurnPointXZ;
    private float previousSignedDistance;
    private bool hasPreviousSample;

    /// <summary>Eje de desplazamiento actualmente activo.</summary>
    public RailAxis CurrentAxis { get; private set; }

    /// <summary>Banqueta actualmente recorrida por el NPC (puede ser null si se mueve solo por eje libre).</summary>
    public banquetaData CurrentSidewalk { get; private set; }

    /// <summary>Cantidad de carriles disponibles en el tramo actual.</summary>
    public int CurrentLaneCount { get; private set; } = 5;

    /// <summary>Índice base 0 del carril actual en modo regular [0, CurrentLaneCount - 1].</summary>
    public int LaneIndex { get; private set; } = 2;

    /// <summary>Verdadero cuando el NPC usa posicionamiento perpendicular libre fuera de carriles estándar.</summary>
    public bool IsIrregularLane { get; private set; }

    /// <summary>Desplazamiento lateral en metros respecto al centro de la banqueta cuando <see cref="IsIrregularLane"/> es verdadero.</summary>
    public float IrregularLateralOffset { get; private set; }

    /// <summary>Cantidad de giros planificados ya completados.</summary>
    public int CompletedTurns { get; private set; }

    /// <summary>Verdadero si hay un giro armado esperando alcanzar el punto de intersección.</summary>
    public bool HasPendingTurn => hasPendingTurn;

    /// <summary>Punto de intersección XZ del giro armado actualmente (útil para Gizmos).</summary>
    public Vector2 PendingTurnPointXZ => pendingTurnPointXZ;

    public NPCNavigation(float laneSpacing, float turnTolerance)
    {
        this.laneSpacing = Mathf.Max(0.05f, laneSpacing);
        this.turnTolerance = Mathf.Max(0.01f, turnTolerance);
    }

    /// <summary>
    /// Inicializa la navegación del NPC sobre su banqueta o eje inicial.
    /// </summary>
    public void Initialize(
        string initialAxisName,
        bool invertSidewalkDirection,
        banquetaData startingSidewalk,
        int configuredLaneIndex,
        bool irregularLane,
        float irregularOffset,
        Vector2 startPosXZ)
    {
        CurrentSidewalk = startingSidewalk;
        CurrentLaneCount = startingSidewalk != null
            ? Mathf.Clamp(startingSidewalk.LaneCount, 1, MaxSupportedLanes)
            : 5;

        CurrentAxis = ResolveInitialAxis(initialAxisName, startingSidewalk, invertSidewalkDirection);
        IsIrregularLane = irregularLane;
        IrregularLateralOffset = irregularOffset;
        LaneIndex = Mathf.Clamp(configuredLaneIndex, 0, CurrentLaneCount - 1);
        CompletedTurns = 0;

        if (startingSidewalk != null)
        {
            centralAnchorXZ = startingSidewalk.CenterXZ;
        }
        else
        {
            float currentOffset = GetCurrentLateralOffset();
            centralAnchorXZ = startPosXZ - CurrentAxis.Right * currentOffset;
        }

        ClearPendingTurn();
    }

    /// <summary>
    /// Resuelve el <see cref="RailAxis"/> inicial a partir de la banqueta asignada (opcionalmente invertido) o del texto del eje.
    /// </summary>
    public static RailAxis ResolveInitialAxis(string fallbackAxisName, banquetaData sidewalk, bool invertSidewalkDirection)
    {
        if (sidewalk != null && sidewalk.TryGetPrimaryAxis(out RailAxis sidewalkAxis))
        {
            return invertSidewalkDirection ? sidewalkAxis.Opposite : sidewalkAxis;
        }

        return RailAxis.TryParse(fallbackAxisName, out RailAxis parsed) ? parsed : RailAxis.Default;
    }

    /// <summary>
    /// Calcula el desplazamiento lateral actual (en metros respecto al centro de la banqueta a lo largo de <see cref="CurrentAxis"/>.Right).
    /// </summary>
    public float GetCurrentLateralOffset()
    {
        return IsIrregularLane
            ? IrregularLateralOffset
            : banquetaData.GetLaneOffset(LaneIndex, CurrentLaneCount, laneSpacing);
    }

    /// <summary>
    /// Devuelve el punto ancla XZ de la recta actual del NPC (carril regular o desplazamiento irregular).
    /// </summary>
    public Vector2 GetCurrentPathAnchorXZ()
    {
        return centralAnchorXZ + CurrentAxis.Right * GetCurrentLateralOffset();
    }

    /// <summary>
    /// Proyecta una posición XZ sobre la recta actual del NPC, eliminando cualquier deriva lateral.
    /// </summary>
    public Vector2 ProjectOntoCurrentPath(Vector2 worldPosXZ)
    {
        Vector2 anchor = GetCurrentPathAnchorXZ();
        Vector2 dir = CurrentAxis.Direction;
        float t = Vector2.Dot(worldPosXZ - anchor, dir);
        return anchor + dir * t;
    }

    /// <summary>
    /// Calcula la posición XZ alineada en Edit Mode o Runtime para una configuración dada de banqueta, carril o desplazamiento irregular.
    /// </summary>
    public static Vector2 ComputeAlignedPositionXZ(
        Vector2 currentPosXZ,
        banquetaData sidewalk,
        RailAxis axis,
        int laneIndex,
        bool irregularLane,
        float irregularOffset,
        float spacing)
    {
        if (sidewalk == null)
        {
            return currentPosXZ;
        }

        int totalLanes = Mathf.Clamp(sidewalk.LaneCount, 1, MaxSupportedLanes);
        int clampedLane = Mathf.Clamp(laneIndex, 0, totalLanes - 1);
        float offset = irregularLane
            ? irregularOffset
            : banquetaData.GetLaneOffset(clampedLane, totalLanes, Mathf.Max(0.05f, spacing));

        Vector2 anchor = sidewalk.CenterXZ + axis.Right * offset;
        float forwardProj = Vector2.Dot(currentPosXZ - anchor, axis.Direction);
        return anchor + axis.Direction * forwardProj;
    }

    /// <summary>
    /// Valida si el NPC puede desplazarse <paramref name="laneDelta"/> carriles hacia izquierda (-1) o derecha (+1).
    /// </summary>
    public bool CanChangeLane(int laneDelta)
    {
        if (laneDelta == 0)
        {
            return false;
        }

        if (IsIrregularLane)
        {
            float halfWidth = CurrentLaneCount * laneSpacing * 0.5f;
            float candidateOffset = IrregularLateralOffset + laneDelta * laneSpacing;
            return Mathf.Abs(candidateOffset) <= halfWidth;
        }

        int targetLane = LaneIndex + laneDelta;
        return targetLane >= 0 && targetLane < CurrentLaneCount;
    }

    /// <summary>
    /// Aplica el cambio de carril lógico y devuelve la distancia lateral exacta (en metros con signo) a recorrer.
    /// Si había un giro pendiente, recalcula su punto de intersección para el nuevo carril.
    /// </summary>
    public bool TryCommitLaneChange(int laneDelta, out float signedLateralDistance)
    {
        signedLateralDistance = 0f;
        if (!CanChangeLane(laneDelta))
        {
            return false;
        }

        float previousOffset = GetCurrentLateralOffset();
        if (IsIrregularLane)
        {
            IrregularLateralOffset += laneDelta * laneSpacing;
        }
        else
        {
            LaneIndex = Mathf.Clamp(LaneIndex + laneDelta, 0, CurrentLaneCount - 1);
        }

        float newOffset = GetCurrentLateralOffset();
        signedLateralDistance = newOffset - previousOffset;

        // Si había un giro armado, recalcular su intersección con el nuevo carril
        if (hasPendingTurn)
        {
            RecalculatePendingTurnIntersection();
        }

        return Mathf.Abs(signedLateralDistance) > 0.001f;
    }

    /// <summary>
    /// Permite alinear un NPC directamente a un índice de carril objetivo (útil para arquetipos como Cambio Tardío o Indeciso).
    /// </summary>
    public bool TryCommitMoveToLane(int targetLaneIndex, out float signedLateralDistance)
    {
        signedLateralDistance = 0f;
        int clampedTarget = Mathf.Clamp(targetLaneIndex, 0, CurrentLaneCount - 1);
        float previousOffset = GetCurrentLateralOffset();

        IsIrregularLane = false;
        LaneIndex = clampedTarget;

        float newOffset = GetCurrentLateralOffset();
        signedLateralDistance = newOffset - previousOffset;

        if (hasPendingTurn)
        {
            RecalculatePendingTurnIntersection();
        }

        return Mathf.Abs(signedLateralDistance) > 0.001f;
    }

    /// <summary>
    /// Intenta armar el siguiente giro planificado cuando el NPC entra al trigger de una <see cref="banquetaData"/>.
    /// </summary>
    public bool TryQueueTurnFromTrigger(banquetaData triggerSidewalk, IReadOnlyList<NPCTurnStep> plannedTurns, Vector2 npcPosXZ)
    {
        if (hasPendingTurn || triggerSidewalk == null || plannedTurns == null || CompletedTurns >= plannedTurns.Count)
        {
            return false;
        }

        if (triggerSidewalk == CurrentSidewalk)
        {
            return false;
        }

        NPCTurnStep step = plannedTurns[CompletedTurns];
        if (step == null || (step.targetSidewalk != null && step.targetSidewalk != triggerSidewalk))
        {
            return false;
        }

        return TryArmTurnStep(step, triggerSidewalk, npcPosXZ);
    }

    /// <summary>
    /// Evalúa si el siguiente giro planificado tiene una <see cref="banquetaData"/> explícita asignada para armarlo automáticamente
    /// sin depender de triggers, y comprueba si el NPC alcanzó el punto de intersección.
    /// </summary>
    public NPCTurnTriggerResult EvaluateTurn(
        Vector2 npcPosXZ,
        float maxStepDistance,
        IReadOnlyList<NPCTurnStep> plannedTurns,
        bool canExecuteTurnNow)
    {
        // Si el siguiente paso tiene banqueta explícita asignada y aún no está armado, armarlo directamente
        if (!hasPendingTurn && plannedTurns != null && CompletedTurns < plannedTurns.Count)
        {
            NPCTurnStep nextStep = plannedTurns[CompletedTurns];
            if (nextStep != null && nextStep.targetSidewalk != null && nextStep.targetSidewalk != CurrentSidewalk)
            {
                TryArmTurnStep(nextStep, nextStep.targetSidewalk, npcPosXZ);
            }
        }

        if (!hasPendingTurn)
        {
            return NPCTurnTriggerResult.None;
        }

        float signedDistance = Vector2.Dot(pendingTurnPointXZ - npcPosXZ, CurrentAxis.Direction);
        bool reached = Mathf.Abs(signedDistance) <= turnTolerance;

        if (!reached && hasPreviousSample)
        {
            bool crossed = previousSignedDistance > 0f && signedDistance <= 0f;
            float maxOvershoot = Mathf.Max(turnTolerance * 2f, maxStepDistance * 2f);
            if (crossed && Mathf.Abs(signedDistance) <= maxOvershoot)
            {
                reached = true;
            }
        }

        // Si ya quedó muy atrás sin haberse ejecutado, limpiar para no bloquear giros futuros
        if (!reached && signedDistance < -Mathf.Max(1.5f, maxStepDistance * 4f))
        {
            ClearPendingTurn();
            return NPCTurnTriggerResult.None;
        }

        previousSignedDistance = signedDistance;
        hasPreviousSample = true;

        if (!reached || !canExecuteTurnNow)
        {
            return NPCTurnTriggerResult.None;
        }

        float rotDeg = RailAxis.GetShortestRotationDegrees(CurrentAxis, pendingAxis);
        Vector2 turnPoint = pendingTurnPointXZ;
        RailAxis newAxis = pendingAxis;

        // Promover al nuevo eje y banqueta
        CurrentAxis = pendingAxis;
        CurrentSidewalk = pendingSidewalk;
        CurrentLaneCount = pendingLaneCount;
        LaneIndex = pendingTargetLane;
        centralAnchorXZ = pendingSidewalk != null
            ? pendingSidewalk.CenterXZ
            : turnPoint - CurrentAxis.Right * GetCurrentLateralOffset();

        CompletedTurns++;
        ClearPendingTurn();

        return new NPCTurnTriggerResult(true, turnPoint, rotDeg, newAxis);
    }

    /// <summary>
    /// Cambia inmediatamente el eje activo del NPC (usado por arquetipos como Perpendicular al girar ±90°).
    /// Pasa a trayectoria libre anclada en <paramref name="currentPosXZ"/> y limpia cualquier giro pendiente.
    /// </summary>
    public void SetAxisImmediate(RailAxis newAxis, Vector2 currentPosXZ)
    {
        CurrentAxis = newAxis;
        IsIrregularLane = true;
        IrregularLateralOffset = 0f;
        centralAnchorXZ = currentPosXZ;
        ClearPendingTurn();
    }

    /// <summary>
    /// Limpia cualquier giro armado actualmente.
    /// </summary>
    public void ClearPendingTurn()
    {
        hasPendingTurn = false;
        pendingAxis = default;
        pendingSidewalk = null;
        pendingLaneCount = 0;
        pendingTargetLane = 0;
        pendingTurnPointXZ = Vector2.zero;
        previousSignedDistance = 0f;
        hasPreviousSample = false;
    }

    private bool TryArmTurnStep(NPCTurnStep step, banquetaData targetSidewalk, Vector2 npcPosXZ)
    {
        if (step == null || targetSidewalk == null)
        {
            return false;
        }

        RailAxis resolvedTargetAxis;
        if (!string.IsNullOrWhiteSpace(step.targetAxis))
        {
            if (!RailAxis.TryParse(step.targetAxis.Trim(), out resolvedTargetAxis))
            {
                Debug.LogWarning($"NPCNavigation: Eje destino inválido '{step.targetAxis}' en NPCTurnStep.");
                return false;
            }

            // Si el paso no fijó banqueta explícita, comprobar que la banqueta del trigger sea compatible con el eje solicitado
            if (step.targetSidewalk == null &&
                targetSidewalk.TryGetPrimaryAxis(out RailAxis sidewalkPrimaryAxis) &&
                !sidewalkPrimaryAxis.IsCollinearWith(resolvedTargetAxis))
            {
                return false;
            }
        }
        else if (!targetSidewalk.TryResolveTargetAxis(npcPosXZ, CurrentAxis, out resolvedTargetAxis))
        {
            return false;
        }

        if (resolvedTargetAxis.IsCollinearWith(CurrentAxis))
        {
            return false;
        }

        int targetLaneCount = Mathf.Clamp(targetSidewalk.LaneCount, 1, MaxSupportedLanes);
        int targetLane = step.overrideTargetLane
            ? Mathf.Clamp(step.targetLaneIndex, 0, targetLaneCount - 1)
            : Mathf.Clamp(LaneIndex, 0, targetLaneCount - 1);

        float targetLateralOffset = IsIrregularLane
            ? IrregularLateralOffset
            : banquetaData.GetLaneOffset(targetLane, targetLaneCount, laneSpacing);

        Vector2 currentLineOrigin = GetCurrentPathAnchorXZ();
        Vector2 targetLineOrigin = targetSidewalk.CenterXZ + resolvedTargetAxis.Right * targetLateralOffset;

        if (!TryGetLineIntersection(
            currentLineOrigin,
            CurrentAxis.Direction,
            targetLineOrigin,
            resolvedTargetAxis.Direction,
            out Vector2 intersectionXZ))
        {
            return false;
        }

        // Verificar que la intersección esté por delante del NPC (o dentro de la tolerancia)
        float signedDist = Vector2.Dot(intersectionXZ - npcPosXZ, CurrentAxis.Direction);
        if (signedDist < -turnTolerance)
        {
            return false;
        }

        pendingAxis = resolvedTargetAxis;
        pendingSidewalk = targetSidewalk;
        pendingLaneCount = targetLaneCount;
        pendingTargetLane = targetLane;
        pendingTurnPointXZ = intersectionXZ;
        previousSignedDistance = signedDist;
        hasPreviousSample = true;
        hasPendingTurn = true;
        return true;
    }

    private void RecalculatePendingTurnIntersection()
    {
        if (!hasPendingTurn || pendingSidewalk == null)
        {
            return;
        }

        float targetLateralOffset = IsIrregularLane
            ? IrregularLateralOffset
            : banquetaData.GetLaneOffset(pendingTargetLane, pendingLaneCount, laneSpacing);

        Vector2 currentLineOrigin = GetCurrentPathAnchorXZ();
        Vector2 targetLineOrigin = pendingSidewalk.CenterXZ + pendingAxis.Right * targetLateralOffset;

        if (TryGetLineIntersection(
            currentLineOrigin,
            CurrentAxis.Direction,
            targetLineOrigin,
            pendingAxis.Direction,
            out Vector2 updatedIntersection))
        {
            pendingTurnPointXZ = updatedIntersection;
            hasPreviousSample = false;
        }
    }

    private static bool TryGetLineIntersection(
        Vector2 p1,
        Vector2 d1,
        Vector2 p2,
        Vector2 d2,
        out Vector2 intersection)
    {
        float cross = d1.x * d2.y - d1.y * d2.x;
        if (Mathf.Abs(cross) < 0.0001f)
        {
            intersection = Vector2.zero;
            return false;
        }

        Vector2 delta = p2 - p1;
        float t = (delta.x * d2.y - delta.y * d2.x) / cross;
        intersection = p1 + d1 * t;
        return true;
    }
}
