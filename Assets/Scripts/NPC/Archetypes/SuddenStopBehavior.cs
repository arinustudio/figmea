using UnityEngine;

/// <summary>
/// Arquetipo 2 — Freno en seco (<see cref="NPCArchetype.SuddenStop"/>):
/// Funciona tanto en la misma dirección (Robert acercándose por detrás) como en dirección opuesta
/// (NPC caminando de frente hacia Robert). Al entrar dentro de <c>triggerDistance</c>, frena en seco.
/// </summary>
public sealed class SuddenStopBehavior : NPCArchetypeBehavior
{
    private readonly NPCSuddenStopSettings settings;

    private bool hasTriggered;
    private bool isHoldingStop;
    private float stoppedElapsed;

    public SuddenStopBehavior(NPCSuddenStopSettings settings)
    {
        this.settings = settings ?? new NPCSuddenStopSettings();
    }

    public override void ResetBehavior()
    {
        hasTriggered = false;
        isHoldingStop = false;
        stoppedElapsed = 0f;
    }

    public override void Tick(NPCController owner, playerController player, float fixedDeltaTime)
    {
        if (owner == null || player == null || owner.ActivationState != NPCActivationState.Active)
        {
            return;
        }

        float forwardAhead = GetForwardDistanceAheadOfPlayer(owner, player);

        // Si ya frenó en seco, evaluar si debe retomar la marcha
        if (isHoldingStop)
        {
            stoppedElapsed += fixedDeltaTime;

            bool passedByPlayer = settings.resumeAfterPlayerPasses && forwardAhead < -settings.resumeBehindPlayerDistance;
            bool delayFinished = settings.resumeDelay > 0f && stoppedElapsed >= settings.resumeDelay;

            if (passedByPlayer || delayFinished)
            {
                isHoldingStop = false;
                owner.SetMovementPaused(false);
            }

            return;
        }

        if (hasTriggered || owner.IsMovementPaused || owner.MovementState == NPCMovementState.Turning)
        {
            return;
        }

        // Aplica tanto en misma dirección (Robert por detrás) como en dirección opuesta (de frente hacia Robert)
        if (!AreCollinear(owner, player))
        {
            return;
        }

        if (forwardAhead <= 0.2f || forwardAhead > settings.triggerDistance)
        {
            return;
        }

        if (settings.requireSameLane && !IsPlayerAlignedBehind(owner, player))
        {
            return;
        }

        hasTriggered = true;
        isHoldingStop = true;
        stoppedElapsed = 0f;
        owner.SetMovementPaused(true);
    }

    private bool IsPlayerAlignedBehind(NPCController owner, playerController player)
    {
        if (!owner.IsIrregularLane && TryResolvePlayerLaneInNpcFrame(owner, player, out int playerLaneInNpcFrame))
        {
            return playerLaneInNpcFrame == owner.CurrentLaneIndex;
        }

        return GetLateralDistanceToPlayer(owner, player) <= settings.lateralTolerance;
    }

    public override void DrawGizmos(NPCController owner)
    {
        if (owner == null)
        {
            return;
        }

        RailAxis axis = owner.CurrentAxis;
        // Si camina invertido en la banqueta (de frente hacia Robert), Robert viene por delante (+Direction); si no, por detrás (-Direction)
        float approachSign = owner.InvertSidewalkDirection ? 1f : -1f;
        Vector3 approachDir = new Vector3(axis.Direction.x * approachSign, 0f, axis.Direction.y * approachSign);
        Vector3 origin = owner.transform.position + Vector3.up * 0.45f;
        Vector3 triggerPos = origin + approachDir * settings.triggerDistance;

        Gizmos.color = new Color(1f, 0.25f, 0.25f, 0.9f);
        Gizmos.DrawLine(origin, triggerPos);
        Gizmos.DrawWireCube(triggerPos, new Vector3(0.45f, 0.45f, 0.45f));
    }
}
