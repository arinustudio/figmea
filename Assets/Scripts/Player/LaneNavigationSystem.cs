using UnityEngine;

/// <summary>
/// Resultado devuelto al evaluar un giro pendiente en el tick físico actual.
/// </summary>
public readonly struct TurnTriggerResult
{
    /// <summary>Indica si el jugador alcanzó el punto de intersección y debe iniciar el giro ahora.</summary>
    public bool ShouldStartTurn { get; }

    /// <summary>Coordenada exacta XZ de la intersección a la que debe alinearse el jugador antes de rotar.</summary>
    public Vector2 TargetPositionXZ { get; }

    /// <summary>Ángulo más corto en grados que deben rotar el jugador y la cámara.</summary>
    public float RotationDegrees { get; }

    /// <summary>
    /// Construye un resultado de evaluación de giro.
    /// </summary>
    public TurnTriggerResult(bool shouldStartTurn, Vector2 targetPositionXZ, float rotationDegrees)
    {
        ShouldStartTurn = shouldStartTurn;
        TargetPositionXZ = targetPositionXZ;
        RotationDegrees = rotationDegrees;
    }

    /// <summary>Resultado vacío que indica que aún no debe ejecutarse ningún giro.</summary>
    public static TurnTriggerResult None => new TurnTriggerResult(false, Vector2.zero, 0f);
}

/// <summary>
/// Administra los 5 carriles unificados (ortogonales y diagonales), la proyección de posición y el cálculo/detección de giros en esquinas.
/// </summary>
public class LaneNavigationSystem
{
    /// <summary>Cantidad total de carriles disponibles en la banqueta.</summary>
    public const int LaneCount = 5;

    /// <summary>Índice mínimo permitido (extremo izquierdo).</summary>
    public const int MinLaneIndex = -2;

    /// <summary>Índice máximo permitido (extremo derecho).</summary>
    public const int MaxLaneIndex = 2;

    /// <summary>Separación lateral en metros entre carriles consecutivos.</summary>
    private readonly float laneSpacing;

    /// <summary>Tolerancia de distancia en metros para considerar alcanzado un punto de giro.</summary>
    private readonly float turnTolerance;

    /// <summary>Puntos de anclaje XZ de los 5 carriles del tramo actual (índice 0..4 corresponde a carril -2..+2).</summary>
    private readonly Vector2[] currentRailAnchors = new Vector2[LaneCount];

    /// <summary>Puntos de anclaje XZ precalculados de los 5 carriles del siguiente tramo tras un giro pendiente.</summary>
    private readonly Vector2[] nextRailAnchors = new Vector2[LaneCount];

    /// <summary>Puntos XZ exactos de intersección entre cada carril actual y su carril correspondiente del siguiente tramo.</summary>
    private readonly Vector2[] nextTurnPoints = new Vector2[LaneCount];

    /// <summary>Eje destino encolado mientras existe un giro pendiente.</summary>
    private RailAxis pendingAxis;

    /// <summary>Indica si hay un giro planificado esperando que el jugador alcance su punto de intersección.</summary>
    private bool hasPendingTurn;

    /// <summary>Distancia firmada hacia el punto de giro registrada en el tick físico anterior.</summary>
    private float previousTurnSignedDistance;

    /// <summary>Posición XZ del jugador registrada en el tick físico anterior durante el seguimiento del giro.</summary>
    private Vector2 previousTurnSamplePosition;

    /// <summary>Índice de arreglo (0..4) del carril muestreado en el tick anterior para detectar cambios de carril en medio de la aproximación.</summary>
    private int previousTurnLaneArrayIndex = -1;

    /// <summary>Indica si ya existe al menos una muestra previa válida para detectar cruces del punto de giro.</summary>
    private bool hasPreviousTurnSample;

    /// <summary>Marca que el punto de giro ya fue cruzado de forma segura dentro del margen permitido de overshoot.</summary>
    private bool turnPointCrossed;

    /// <summary>Eje de avance actualmente activo.</summary>
    public RailAxis CurrentAxis { get; private set; }

    /// <summary>Índice del carril actual en el rango [-2, 2] donde 0 es el carril central.</summary>
    public int LaneIndex { get; private set; }

    /// <summary>Verdadero cuando existe un giro pendiente en evaluación.</summary>
    public bool HasPendingTurn => hasPendingTurn;

    /// <summary>
    /// Crea el sistema de navegación con el espaciado entre carriles y la tolerancia de giro configurados.
    /// </summary>
    public LaneNavigationSystem(float laneSpacing, float turnTolerance)
    {
        this.laneSpacing = Mathf.Max(0.01f, laneSpacing);
        this.turnTolerance = Mathf.Max(0.001f, turnTolerance);
    }

    /// <summary>
    /// Inicializa el eje actual, el carril de partida y construye los 5 anclajes iniciales centrados respecto a la posición de inicio.
    /// </summary>
    public void Initialize(string initialAxisName, Vector2 startPositionXZ, int initialLaneIndex = 0)
    {
        CurrentAxis = RailAxis.TryParse(initialAxisName, out RailAxis parsed) ? parsed : RailAxis.Default;
        LaneIndex = Mathf.Clamp(initialLaneIndex, MinLaneIndex, MaxLaneIndex);

        Vector2 centralAnchor = startPositionXZ - CurrentAxis.Right * (LaneIndex * laneSpacing);
        for (int i = 0; i < LaneCount; i++)
        {
            currentRailAnchors[i] = centralAnchor + CurrentAxis.Right * ((i - 2) * laneSpacing);
        }

        ClearPendingTurn();
    }

    /// <summary>
    /// Valida si el jugador puede cambiar al carril indicado sin salirse de [-2, 2] ni saltar detrás del punto de giro pendiente.
    /// </summary>
    public bool CanChangeLane(int laneDelta, Vector2 playerPosXZ)
    {
        int targetLane = LaneIndex + laneDelta;
        if (targetLane < MinLaneIndex || targetLane > MaxLaneIndex)
        {
            return false;
        }

        return IsLaneTurnPointAhead(targetLane, playerPosXZ);
    }

    /// <summary>
    /// Aplica el cambio de índice de carril manteniéndolo acotado dentro de [MinLaneIndex, MaxLaneIndex].
    /// </summary>
    public void CommitLaneChange(int laneDelta)
    {
        LaneIndex = Mathf.Clamp(LaneIndex + laneDelta, MinLaneIndex, MaxLaneIndex);
    }

    /// <summary>
    /// Proyecta una posición XZ cualquiera sobre la recta del carril actual para eliminar desviaciones laterales preservando el avance.
    /// </summary>
    public Vector2 ProjectOntoCurrentLane(Vector2 worldPosXZ)
    {
        Vector2 anchor = currentRailAnchors[LaneIndex + 2];
        Vector2 dir = CurrentAxis.Direction;
        float t = Vector2.Dot(worldPosXZ - anchor, dir);
        return anchor + dir * t;
    }

    /// <summary>
    /// Sobrecarga que parsea un nombre de eje textual e intenta encolar un giro hacia él.
    /// </summary>
    public bool TryQueueTurn(string candidateAxisName, Vector2 triggerCenterXZ)
    {
        if (hasPendingTurn)
        {
            return false;
        }

        if (!RailAxis.TryParse(candidateAxisName, out RailAxis candidateAxis))
        {
            ClearPendingTurn();
            Debug.LogWarning("LaneNavigationSystem.TryQueueTurn: Invalid axis option: " + candidateAxisName);
            return false;
        }

        return TryQueueTurn(candidateAxis, triggerCenterXZ);
    }

    /// <summary>
    /// Encola un giro pendiente hacia <paramref name="candidateAxis"/> calculando los 5 carriles destino y sus 5 puntos de intersección.
    /// Ignora silenciosamente ejes colineales con el eje actual.
    /// </summary>
    public bool TryQueueTurn(RailAxis candidateAxis, Vector2 triggerCenterXZ)
    {
        if (hasPendingTurn || candidateAxis.IsCollinearWith(CurrentAxis))
        {
            return false;
        }

        if (!TryBuildRailsForAxis(candidateAxis, triggerCenterXZ, nextRailAnchors))
        {
            ClearPendingTurn();
            Debug.LogWarning("LaneNavigationSystem.TryQueueTurn: Failed to calculate next rail anchors.");
            return false;
        }

        if (!TryCalculateTurnPoints(candidateAxis))
        {
            ClearPendingTurn();
            Debug.LogWarning("LaneNavigationSystem.TryQueueTurn: Failed to calculate turn intersection points.");
            return false;
        }

        pendingAxis = candidateAxis;
        ResetTurnPointTracking();
        hasPendingTurn = true;
        return true;
    }

    /// <summary>
    /// Evalúa en cada tick físico la distancia firmada al punto de giro del carril actual, controla cruces con overshoot seguro y dispara el giro cuando corresponde.
    /// </summary>
    public TurnTriggerResult EvaluatePendingTurn(Vector2 playerPosXZ, float maxConfiguredStep, bool canExecuteTurnNow)
    {
        if (!hasPendingTurn)
        {
            return TurnTriggerResult.None;
        }

        int arrayIndex = LaneIndex + 2;
        if (arrayIndex < 0 || arrayIndex >= LaneCount)
        {
            Debug.LogWarning("LaneNavigationSystem.EvaluatePendingTurn: laneIndex out of range: " + arrayIndex);
            ClearPendingTurn();
            return TurnTriggerResult.None;
        }

        Vector2 targetXZ = nextTurnPoints[arrayIndex];
        float signedDistance = Vector2.Dot(targetXZ - playerPosXZ, CurrentAxis.Direction);
        bool sameLaneSample = hasPreviousTurnSample && previousTurnLaneArrayIndex == arrayIndex;

        if (!sameLaneSample)
        {
            ResetTurnPointTracking();
            previousTurnLaneArrayIndex = arrayIndex;
            previousTurnSignedDistance = signedDistance;
            previousTurnSamplePosition = playerPosXZ;
            hasPreviousTurnSample = true;

            if (signedDistance < -turnTolerance)
            {
                Debug.LogWarning("LaneNavigationSystem.EvaluatePendingTurn: Target intersection already behind player (signedDistance=" + signedDistance + "). Cancelling pending turn.");
                ClearPendingTurn();
                return TurnTriggerResult.None;
            }

            if (signedDistance > turnTolerance)
            {
                return TurnTriggerResult.None;
            }
        }
        else
        {
            float actualStep = Vector2.Distance(playerPosXZ, previousTurnSamplePosition);
            float allowedCorrection = Mathf.Min(actualStep + turnTolerance, maxConfiguredStep + turnTolerance);
            float overshoot = Mathf.Max(0f, -signedDistance);

            bool crossedZero = previousTurnSignedDistance > 0f && signedDistance <= 0f;
            bool steppedPastTolerance = previousTurnSignedDistance >= -turnTolerance
                && previousTurnSignedDistance > signedDistance
                && signedDistance < -turnTolerance;

            if (crossedZero || steppedPastTolerance)
            {
                if (overshoot <= allowedCorrection)
                {
                    turnPointCrossed = true;
                }
                else
                {
                    Debug.LogWarning("LaneNavigationSystem.EvaluatePendingTurn: Crossing overshoot exceeded allowed distance (overshoot=" + overshoot + ", allowed=" + allowedCorrection + "). Cancelling pending turn.");
                    ClearPendingTurn();
                    return TurnTriggerResult.None;
                }
            }
            else if (!turnPointCrossed && signedDistance < -turnTolerance)
            {
                Debug.LogWarning("LaneNavigationSystem.EvaluatePendingTurn: Passed intersection without safe crossing (signedDistance=" + signedDistance + "). Cancelling pending turn.");
                ClearPendingTurn();
                return TurnTriggerResult.None;
            }
        }

        bool turnPointReached = Mathf.Abs(signedDistance) <= turnTolerance || turnPointCrossed;
        if (!turnPointReached)
        {
            if (signedDistance > turnTolerance)
            {
                previousTurnSignedDistance = signedDistance;
                previousTurnSamplePosition = playerPosXZ;
                previousTurnLaneArrayIndex = arrayIndex;
                return TurnTriggerResult.None;
            }

            Debug.LogWarning("LaneNavigationSystem.EvaluatePendingTurn: Turn point not reached and signedDistance < -turnTolerance. Cancelling pending turn.");
            ClearPendingTurn();
            return TurnTriggerResult.None;
        }

        if (!canExecuteTurnNow)
        {
            previousTurnSignedDistance = signedDistance;
            previousTurnSamplePosition = playerPosXZ;
            previousTurnLaneArrayIndex = arrayIndex;
            return TurnTriggerResult.None;
        }

        float rotationDegrees = RailAxis.GetShortestRotationDegrees(CurrentAxis, pendingAxis);
        CommitTurnAxis();
        return new TurnTriggerResult(true, targetXZ, rotationDegrees);
    }

    /// <summary>
    /// Cancela y limpia por completo cualquier giro pendiente, sus carriles destino y su estado de seguimiento.
    /// </summary>
    public void ClearPendingTurn()
    {
        hasPendingTurn = false;
        pendingAxis = default;
        for (int i = 0; i < LaneCount; i++)
        {
            nextRailAnchors[i] = Vector2.zero;
            nextTurnPoints[i] = Vector2.zero;
        }
        ResetTurnPointTracking();
    }

    /// <summary>
    /// Promueve el eje y los 5 anclajes pendientes como el tramo actual activo y limpia el estado pendiente.
    /// </summary>
    private void CommitTurnAxis()
    {
        CurrentAxis = pendingAxis;
        for (int i = 0; i < LaneCount; i++)
        {
            currentRailAnchors[i] = nextRailAnchors[i];
        }
        ClearPendingTurn();
    }

    /// <summary>
    /// Verifica que el punto de intersección del carril destino siga estando por delante del jugador (dentro de la tolerancia) cuando hay un giro pendiente.
    /// </summary>
    private bool IsLaneTurnPointAhead(int targetLaneIndex, Vector2 playerPosXZ)
    {
        if (!hasPendingTurn)
        {
            return true;
        }

        if (targetLaneIndex < MinLaneIndex || targetLaneIndex > MaxLaneIndex)
        {
            return false;
        }

        Vector2 targetXZ = nextTurnPoints[targetLaneIndex + 2];
        float signedDistance = Vector2.Dot(targetXZ - playerPosXZ, CurrentAxis.Direction);
        return signedDistance >= -turnTolerance;
    }

    /// <summary>
    /// Genera los 5 puntos de anclaje XZ de un eje dado a partir de su centro y vector perpendicular derecho.
    /// </summary>
    private bool TryBuildRailsForAxis(RailAxis axis, Vector2 centerXZ, Vector2[] output)
    {
        for (int i = 0; i < LaneCount; i++)
        {
            float offset = (i - 2) * laneSpacing;
            Vector2 point = centerXZ + axis.Right * offset;
            if (!IsFinite(point))
            {
                return false;
            }
            output[i] = point;
        }
        return true;
    }

    /// <summary>
    /// Calcula las 5 intersecciones entre las rectas de los carriles actuales y las rectas de los carriles del eje candidato.
    /// </summary>
    private bool TryCalculateTurnPoints(RailAxis candidateAxis)
    {
        Vector2[] calculated = new Vector2[LaneCount];
        for (int i = 0; i < LaneCount; i++)
        {
            if (!IsFinite(currentRailAnchors[i]) ||
                !TryGetLineIntersection(currentRailAnchors[i], CurrentAxis.Direction, nextRailAnchors[i], candidateAxis.Direction, out Vector2 intersection))
            {
                return false;
            }
            calculated[i] = intersection;
        }

        for (int i = 0; i < LaneCount; i++)
        {
            nextTurnPoints[i] = calculated[i];
        }

        return true;
    }

    /// <summary>
    /// Calcula la intersección 2D entre dos rectas definidas por punto y dirección. Devuelve falso si son paralelas o producen valores no finitos.
    /// </summary>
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

    /// <summary>
    /// Reinicia las variables de muestreo frame a frame utilizadas para detectar el cruce del punto de giro.
    /// </summary>
    private void ResetTurnPointTracking()
    {
        previousTurnSignedDistance = 0f;
        previousTurnSamplePosition = Vector2.zero;
        previousTurnLaneArrayIndex = -1;
        hasPreviousTurnSample = false;
        turnPointCrossed = false;
    }

    /// <summary>
    /// Comprueba que ambas componentes de un Vector2 sean números válidos (ni NaN ni infinito).
    /// </summary>
    private static bool IsFinite(Vector2 v)
    {
        return !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsInfinity(v.x) && !float.IsInfinity(v.y);
    }
}
