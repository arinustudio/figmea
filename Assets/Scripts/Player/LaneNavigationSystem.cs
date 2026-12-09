using UnityEngine;

public readonly struct TurnTriggerResult
{
    public bool ShouldStartTurn { get; }
    public Vector2 TargetPositionXZ { get; }
    public float RotationDegrees { get; }

    public TurnTriggerResult(bool shouldStartTurn, Vector2 targetPositionXZ, float rotationDegrees)
    {
        ShouldStartTurn = shouldStartTurn;
        TargetPositionXZ = targetPositionXZ;
        RotationDegrees = rotationDegrees;
    }

    public static TurnTriggerResult None => new TurnTriggerResult(false, Vector2.zero, 0f);
}

public class LaneNavigationSystem
{
    public const int LaneCount = 5;
    public const int MinLaneIndex = -2;
    public const int MaxLaneIndex = 2;

    private readonly float laneSpacing;
    private readonly float turnTolerance;

    private readonly Vector2[] currentRailAnchors = new Vector2[LaneCount];
    private readonly Vector2[] nextRailAnchors = new Vector2[LaneCount];
    private readonly Vector2[] nextTurnPoints = new Vector2[LaneCount];

    private RailAxis pendingAxis;
    private bool hasPendingTurn;

    private float previousTurnSignedDistance;
    private Vector2 previousTurnSamplePosition;
    private int previousTurnLaneArrayIndex = -1;
    private bool hasPreviousTurnSample;
    private bool turnPointCrossed;

    public RailAxis CurrentAxis { get; private set; }
    public int LaneIndex { get; private set; }
    public bool HasPendingTurn => hasPendingTurn;

    public LaneNavigationSystem(float laneSpacing, float turnTolerance)
    {
        this.laneSpacing = Mathf.Max(0.01f, laneSpacing);
        this.turnTolerance = Mathf.Max(0.001f, turnTolerance);
    }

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

    public bool CanChangeLane(int laneDelta, Vector2 playerPosXZ)
    {
        int targetLane = LaneIndex + laneDelta;
        if (targetLane < MinLaneIndex || targetLane > MaxLaneIndex)
        {
            return false;
        }

        return IsLaneTurnPointAhead(targetLane, playerPosXZ);
    }

    public void CommitLaneChange(int laneDelta)
    {
        LaneIndex = Mathf.Clamp(LaneIndex + laneDelta, MinLaneIndex, MaxLaneIndex);
    }

    public Vector2 ProjectOntoCurrentLane(Vector2 worldPosXZ)
    {
        Vector2 anchor = currentRailAnchors[LaneIndex + 2];
        Vector2 dir = CurrentAxis.Direction;
        float t = Vector2.Dot(worldPosXZ - anchor, dir);
        return anchor + dir * t;
    }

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

    private void CommitTurnAxis()
    {
        CurrentAxis = pendingAxis;
        for (int i = 0; i < LaneCount; i++)
        {
            currentRailAnchors[i] = nextRailAnchors[i];
        }
        ClearPendingTurn();
    }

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

    private void ResetTurnPointTracking()
    {
        previousTurnSignedDistance = 0f;
        previousTurnSamplePosition = Vector2.zero;
        previousTurnLaneArrayIndex = -1;
        hasPreviousTurnSample = false;
        turnPointCrossed = false;
    }

    private static bool IsFinite(Vector2 v)
    {
        return !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsInfinity(v.x) && !float.IsInfinity(v.y);
    }
}
