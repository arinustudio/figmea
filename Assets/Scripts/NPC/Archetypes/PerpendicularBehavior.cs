using UnityEngine;

/// <summary>
/// Arquetipo 5 — Perpendiculares (<see cref="NPCArchetype.Perpendicular"/>):
/// Avanza por su eje hasta llegar a la altura de un edificio, personaje o elemento vinculado
/// (o por proximidad a Robert si no hay elemento vinculado) y gira ±90° para cruzar perpendicularmente.
/// </summary>
public sealed class PerpendicularBehavior : NPCArchetypeBehavior
{
    private readonly NPCPerpendicularSettings settings;

    private bool hasTurnedPerpendicular;
    private bool hasReachedMaxDistance;
    private bool hasPreviousProjection;
    private float previousSignedDistToTarget;
    private Vector2 turnOriginXZ;

    public PerpendicularBehavior(NPCPerpendicularSettings settings)
    {
        this.settings = settings ?? new NPCPerpendicularSettings();
    }

    public override void ResetBehavior()
    {
        hasTurnedPerpendicular = false;
        hasReachedMaxDistance = false;
        hasPreviousProjection = false;
        previousSignedDistToTarget = 0f;
        turnOriginXZ = Vector2.zero;
    }

    public override void Tick(NPCController owner, playerController player, float fixedDeltaTime)
    {
        if (owner == null || owner.ActivationState != NPCActivationState.Active)
        {
            return;
        }

        // Si ya giró perpendicularmente y tiene distancia máxima de cruce configurada, detenerse al completarla
        if (hasTurnedPerpendicular)
        {
            if (!hasReachedMaxDistance && settings.maxCrossDistance > 0f && owner.MovementState != NPCMovementState.Turning)
            {
                float crossedDist = Vector2.Distance(turnOriginXZ, owner.PositionXZ);
                if (crossedDist >= settings.maxCrossDistance)
                {
                    hasReachedMaxDistance = true;
                    owner.SetMovementPaused(true);
                }
            }
            return;
        }

        if (owner.IsMovementPaused || owner.MovementState == NPCMovementState.Turning || owner.MovementState == NPCMovementState.ChangingLane)
        {
            return;
        }

        bool shouldTurnNow = false;
        Vector2 npcPosXZ = owner.PositionXZ;
        RailAxis currentAxis = owner.CurrentAxis;

        if (settings.linkedTarget != null)
        {
            Vector3 targetPos3D = settings.linkedTarget.position;
            Vector2 targetXZ = new Vector2(targetPos3D.x, targetPos3D.z);
            float signedDist = Vector2.Dot(targetXZ - npcPosXZ, currentAxis.Direction);

            bool withinTolerance = Mathf.Abs(signedDist) <= settings.reachTolerance;
            bool crossed = hasPreviousProjection && previousSignedDistToTarget > 0f && signedDist <= 0f;

            previousSignedDistToTarget = signedDist;
            hasPreviousProjection = true;

            shouldTurnNow = withinTolerance || crossed;
        }
        else if (player != null && AreCollinear(owner, player))
        {
            float forwardAhead = GetForwardDistanceAheadOfPlayer(owner, player);
            shouldTurnNow = forwardAhead > 0.2f && forwardAhead <= settings.fallbackPlayerTriggerDistance;
        }

        if (!shouldTurnNow)
        {
            return;
        }

        int sideSign = ResolveCrossSideSign(owner, currentAxis, npcPosXZ);
        RailAxis perpAxis = GetPerpendicularAxis(currentAxis, sideSign);

        hasTurnedPerpendicular = true;
        turnOriginXZ = npcPosXZ;

        float? speedOverride = settings.crossingSpeedOverride > 0f ? settings.crossingSpeedOverride : (float?)null;
        owner.ExecutePerpendicularTurn(perpAxis, speedOverride);
    }

    private int ResolveCrossSideSign(NPCController owner, RailAxis currentAxis, Vector2 npcPosXZ)
    {
        switch (settings.crossDirection)
        {
            case NPCPerpendicularDirection.Left:
                return -1;

            case NPCPerpendicularDirection.Right:
                return 1;

            case NPCPerpendicularDirection.TowardsLinkedTarget:
                if (settings.linkedTarget != null)
                {
                    Vector2 targetXZ = new Vector2(settings.linkedTarget.position.x, settings.linkedTarget.position.z);
                    float lateral = Vector2.Dot(targetXZ - npcPosXZ, currentAxis.Right);
                    return lateral >= 0f ? 1 : -1;
                }
                return 1;

            case NPCPerpendicularDirection.AwayFromLinkedTarget:
                if (settings.linkedTarget != null)
                {
                    Vector2 targetXZ = new Vector2(settings.linkedTarget.position.x, settings.linkedTarget.position.z);
                    float lateral = Vector2.Dot(targetXZ - npcPosXZ, currentAxis.Right);
                    return lateral >= 0f ? -1 : 1;
                }
                return -1;

            default:
                return 1;
        }
    }

    public override void DrawGizmos(NPCController owner)
    {
        if (owner == null)
        {
            return;
        }

        RailAxis axis = owner.CurrentAxis;
        Vector2 npcPosXZ = new Vector2(owner.transform.position.x, owner.transform.position.z);
        float y = owner.transform.position.y + 0.45f;

        Vector2 triggerPointXZ = npcPosXZ;
        if (settings.linkedTarget != null)
        {
            Vector3 target3D = settings.linkedTarget.position;
            Vector2 targetXZ = new Vector2(target3D.x, target3D.z);
            float forwardDist = Vector2.Dot(targetXZ - npcPosXZ, axis.Direction);
            triggerPointXZ = npcPosXZ + axis.Direction * Mathf.Max(0f, forwardDist);

            // Línea al objeto vinculado
            Gizmos.color = new Color(0.2f, 0.9f, 0.9f, 0.7f);
            Gizmos.DrawLine(new Vector3(triggerPointXZ.x, y, triggerPointXZ.y), new Vector3(target3D.x, y, target3D.z));
            Gizmos.DrawWireCube(new Vector3(target3D.x, y, target3D.z), new Vector3(0.4f, 0.4f, 0.4f));
        }

        int sideSign = ResolveCrossSideSign(owner, axis, triggerPointXZ);
        RailAxis perpAxis = GetPerpendicularAxis(axis, sideSign);
        float previewLen = settings.maxCrossDistance > 0f ? settings.maxCrossDistance : 5f;

        Vector3 triggerPos3D = new Vector3(triggerPointXZ.x, y, triggerPointXZ.y);
        Vector3 perpDir3D = new Vector3(perpAxis.Direction.x, 0f, perpAxis.Direction.y);

        Gizmos.color = new Color(1f, 0.85f, 0.1f, 0.95f);
        Gizmos.DrawWireSphere(triggerPos3D, 0.28f);
        Gizmos.DrawLine(triggerPos3D, triggerPos3D + perpDir3D * previewLen);
        Gizmos.DrawSphere(triggerPos3D + perpDir3D * previewLen, 0.16f);
    }
}
