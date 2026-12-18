using UnityEngine;

/// <summary>
/// Arquetipo 4 — Indeciso / "Te sigue por delante" (<see cref="NPCArchetype.Indecisive"/>):
/// Funciona en misma dirección o dirección opuesta a Robert. Dentro de la distancia de enganche,
/// se desplaza lateralmente imitando el carril de Robert hasta N veces definidas, creando tensión
/// que puede superarse usando Boost o agotando sus N cambios.
/// </summary>
public sealed class IndecisiveBehavior : NPCArchetypeBehavior
{
    private readonly NPCIndecisiveSettings settings;

    private int mirrorsRemaining;
    private float cooldownTimer;
    private bool hasPendingReaction;
    private int pendingTargetLane;
    private float reactionTimer;

    /// <summary>Cantidad restante de cambios espejo disponibles en tiempo de ejecución.</summary>
    public int MirrorsRemaining => mirrorsRemaining;

    public IndecisiveBehavior(NPCIndecisiveSettings settings)
    {
        this.settings = settings ?? new NPCIndecisiveSettings();
    }

    public override void ResetBehavior()
    {
        mirrorsRemaining = Mathf.Max(1, settings.maxMirrorCount);
        cooldownTimer = 0f;
        hasPendingReaction = false;
        pendingTargetLane = -1;
        reactionTimer = 0f;
    }

    public override void Tick(NPCController owner, playerController player, float fixedDeltaTime)
    {
        if (owner == null || player == null || mirrorsRemaining <= 0)
        {
            return;
        }

        if (owner.ActivationState != NPCActivationState.Active || owner.IsMovementPaused)
        {
            return;
        }

        if (cooldownTimer > 0f)
        {
            cooldownTimer -= fixedDeltaTime;
        }

        if (owner.MovementState == NPCMovementState.Turning || owner.MovementState == NPCMovementState.ChangingLane)
        {
            return;
        }

        if (!AreCollinear(owner, player))
        {
            hasPendingReaction = false;
            return;
        }

        float forwardAhead = GetForwardDistanceAheadOfPlayer(owner, player);
        if (forwardAhead < settings.minStopMirrorDistance || forwardAhead > settings.engageDistance)
        {
            hasPendingReaction = false;
            return;
        }

        if (!TryResolvePlayerLaneInNpcFrame(owner, player, out int desiredLane))
        {
            return;
        }

        // Si el NPC ya está alineado en el carril de Robert (en modo regular), no necesita moverse todavía
        if (!owner.IsIrregularLane && desiredLane == owner.CurrentLaneIndex)
        {
            hasPendingReaction = false;
            return;
        }

        if (cooldownTimer > 0f)
        {
            return;
        }

        // Aplicar retraso de reacción humano (también permite counterplay con Boost)
        if (!hasPendingReaction || pendingTargetLane != desiredLane)
        {
            hasPendingReaction = true;
            pendingTargetLane = desiredLane;
            reactionTimer = settings.reactionDelay;
        }

        if (reactionTimer > 0f)
        {
            reactionTimer -= fixedDeltaTime;
            if (reactionTimer > 0f)
            {
                return;
            }
        }

        hasPendingReaction = false;

        int laneToMoveTo = pendingTargetLane;
        if (settings.stepOneLaneAtATime && !owner.IsIrregularLane)
        {
            int delta = pendingTargetLane - owner.CurrentLaneIndex;
            laneToMoveTo = owner.CurrentLaneIndex + (delta > 0 ? 1 : -1);
        }

        float? durationOverride = settings.customLaneChangeDuration > 0f
            ? settings.customLaneChangeDuration
            : (float?)null;

        if (owner.RequestMoveToLane(laneToMoveTo, durationOverride))
        {
            mirrorsRemaining--;
            cooldownTimer = settings.mirrorCooldown;
        }
    }

    public override void DrawGizmos(NPCController owner)
    {
        if (owner == null)
        {
            return;
        }

        Gizmos.color = new Color(0.75f, 0.25f, 1f, 0.35f);
        Gizmos.DrawWireSphere(owner.transform.position, settings.engageDistance);
    }
}
