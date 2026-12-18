using UnityEngine;

/// <summary>
/// Arquetipo 3 — Cambio tardío (<see cref="NPCArchetype.LateLaneChange"/>):
/// Funciona en misma dirección o dirección opuesta a Robert. Cuando Robert se acerca dentro de la
/// ventana configurada, el NPC cambia en el último instante a un carril predefinido (o al carril de Robert).
/// </summary>
public sealed class LateLaneChangeBehavior : NPCArchetypeBehavior
{
    private readonly NPCLateLaneChangeSettings settings;
    private bool hasTriggered;

    public LateLaneChangeBehavior(NPCLateLaneChangeSettings settings)
    {
        this.settings = settings ?? new NPCLateLaneChangeSettings();
    }

    public override void ResetBehavior()
    {
        hasTriggered = false;
    }

    public override void Tick(NPCController owner, playerController player, float fixedDeltaTime)
    {
        if (hasTriggered || owner == null || player == null)
        {
            return;
        }

        if (owner.ActivationState != NPCActivationState.Active || owner.IsMovementPaused)
        {
            return;
        }

        if (owner.MovementState == NPCMovementState.Turning || owner.MovementState == NPCMovementState.ChangingLane)
        {
            return;
        }

        if (!AreCollinear(owner, player))
        {
            return;
        }

        float forwardAhead = GetForwardDistanceAheadOfPlayer(owner, player);
        if (forwardAhead < settings.minTriggerDistance || forwardAhead > settings.triggerDistance)
        {
            return;
        }

        int targetLane;
        if (settings.dynamicTargetPlayerLane && TryResolvePlayerLaneInNpcFrame(owner, player, out int playerLane))
        {
            targetLane = playerLane;
        }
        else
        {
            targetLane = Mathf.Clamp(settings.targetLaneIndex, 0, owner.CurrentLaneCount - 1);
        }

        // Si ya está exactamente en ese carril (y no está en modo irregular), dar por disparado
        if (!owner.IsIrregularLane && targetLane == owner.CurrentLaneIndex)
        {
            hasTriggered = true;
            return;
        }

        float? durationOverride = settings.customLaneChangeDuration > 0f
            ? settings.customLaneChangeDuration
            : (float?)null;

        if (owner.RequestMoveToLane(targetLane, durationOverride))
        {
            hasTriggered = true;
        }
    }

    public override void DrawGizmos(NPCController owner)
    {
        if (owner == null)
        {
            return;
        }

        RailAxis axis = owner.CurrentAxis;
        Vector3 origin = owner.transform.position + Vector3.up * 0.45f;

        // Mostrar línea hacia el carril destino predefinido si tiene banqueta inicial
        banquetaData sidewalk = owner.CurrentSidewalk;
        if (sidewalk != null && !settings.dynamicTargetPlayerLane)
        {
            int targetLane = Mathf.Clamp(settings.targetLaneIndex, 0, Mathf.Max(0, sidewalk.LaneCount - 1));
            Vector2 currentXZ = new Vector2(owner.transform.position.x, owner.transform.position.z);
            Vector2 targetLaneXZ = NPCNavigation.ComputeAlignedPositionXZ(
                currentXZ,
                sidewalk,
                axis,
                targetLane,
                irregularLane: false,
                irregularOffset: 0f,
                spacing: owner.LaneSpacing
            );

            Vector3 targetPos = new Vector3(targetLaneXZ.x, origin.y, targetLaneXZ.y);
            Gizmos.color = new Color(1f, 0.55f, 0f, 0.95f);
            Gizmos.DrawLine(origin, targetPos);
            Gizmos.DrawWireSphere(targetPos, 0.3f);
        }

        // Indicador de distancia de disparo
        Gizmos.color = new Color(1f, 0.55f, 0f, 0.35f);
        Gizmos.DrawWireSphere(owner.transform.position, settings.triggerDistance);
    }
}
