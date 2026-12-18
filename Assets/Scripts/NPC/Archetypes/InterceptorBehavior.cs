using UnityEngine;

/// <summary>
/// Arquetipo 7 — Interceptores (<see cref="NPCArchetype.Interceptor"/>):
/// Puede estar caminando (misma dirección u opuesta) o estático (<see cref="NPCActivationState.Inactive"/>),
/// en un carril regular o en Carril Irregular.
/// Al acercarse Robert:
/// - Si Robert pasa justo al lado: se detiene/gira hacia él y dispara la interacción de diálogo.
/// - Si Robert viene por otro carril: corre perpendicularmente hacia el carril de Robert para interceptarlo de frente.
/// </summary>
public sealed class InterceptorBehavior : NPCArchetypeBehavior
{
    private enum InterceptorPhase
    {
        Watching,
        RunningToIntercept,
        Interacted,
        Cancelled
    }

    private readonly NPCInterceptorSettings settings;
    private InterceptorPhase phase = InterceptorPhase.Watching;

    public override bool TickWhileInactive => true;

    public override bool IsOverridingLocomotion =>
        phase == InterceptorPhase.RunningToIntercept ||
        phase == InterceptorPhase.Interacted;

    public InterceptorBehavior(NPCInterceptorSettings settings)
    {
        this.settings = settings ?? new NPCInterceptorSettings();
    }

    public override void ResetBehavior()
    {
        phase = InterceptorPhase.Watching;
    }

    public override void Tick(NPCController owner, playerController player, float fixedDeltaTime)
    {
        if (owner == null || player == null)
        {
            return;
        }

        if (owner.ActivationState == NPCActivationState.Holding || owner.IsDespawned)
        {
            return;
        }

        if (phase == InterceptorPhase.Cancelled)
        {
            return;
        }

        Vector2 playerPosXZ = player.PositionXZ;

        if (phase == InterceptorPhase.Interacted)
        {
            owner.StopHorizontalPhysics();
            owner.FaceWorldPointXZ(playerPosXZ, fixedDeltaTime);
            return;
        }

        float forwardAhead = GetForwardDistanceAheadOfPlayer(owner, player);
        float lateralDist = GetLateralDistanceToPlayer(owner, player);

        if (phase == InterceptorPhase.Watching)
        {
            // Caso 1: Robert pasa justo al lado -> hablar directamente sin correr a cruzar
            if (Mathf.Abs(forwardAhead) <= settings.passBySideForwardDistance &&
                lateralDist <= settings.passBySideLateralDistance)
            {
                EnterInteracted(owner, NPCInteractionType.PassedBySide);
                return;
            }

            // Caso 2: Robert se acerca dentro del rango de intercepción por otro carril -> correr perpendicularmente
            if (forwardAhead > 0.25f && forwardAhead <= settings.triggerDistance)
            {
                if (owner.MovementState == NPCMovementState.Turning)
                {
                    return;
                }

                phase = InterceptorPhase.RunningToIntercept;
                StepPerpendicularIntercept(owner, player, fixedDeltaTime);
            }

            return;
        }

        if (phase == InterceptorPhase.RunningToIntercept)
        {
            // Si Robert ya logró rebasar al interceptor sin contacto, cancelar intercepción limpiamente
            if (forwardAhead < -settings.cancelBehindPlayerDistance)
            {
                phase = InterceptorPhase.Cancelled;
                owner.StopHorizontalPhysics();
                return;
            }

            StepPerpendicularIntercept(owner, player, fixedDeltaTime);
        }
    }

    private void StepPerpendicularIntercept(NPCController owner, playerController player, float fixedDeltaTime)
    {
        Vector2 npcPosXZ = owner.PositionXZ;
        Vector2 targetPointXZ = ComputePerpendicularInterceptPoint(npcPosXZ, player);

        bool arrivedAtLane = owner.StepMoveTowardsXZ(
            targetPointXZ,
            settings.interceptRunSpeed,
            fixedDeltaTime,
            settings.arrivalTolerance
        );

        float distToPlayer = Vector2.Distance(owner.PositionXZ, player.PositionXZ);
        if (arrivedAtLane || distToPlayer <= settings.arrivalTolerance + 0.5f)
        {
            EnterInteracted(owner, NPCInteractionType.InterceptedFront);
        }
    }

    private Vector2 ComputePerpendicularInterceptPoint(Vector2 npcPosXZ, playerController player)
    {
        RailAxis playerAxis = player.CurrentAxis;
        Vector2 laneLineOrigin = GetPlayerCommittedLaneOrigin(player);

        // Proyectar la posición del NPC perpendicularmente sobre la recta del carril comprometido de Robert
        float npcForwardProj = Vector2.Dot(npcPosXZ - laneLineOrigin, playerAxis.Direction);
        float playerForwardProj = Vector2.Dot(player.PositionXZ - laneLineOrigin, playerAxis.Direction);

        // Mantener el punto perpendicular ligeramente por delante de Robert para interceptarlo de frente
        float targetForwardProj = Mathf.Max(npcForwardProj, playerForwardProj + settings.forwardLeadDistance);
        return laneLineOrigin + playerAxis.Direction * targetForwardProj;
    }

    private static Vector2 GetPlayerCommittedLaneOrigin(playerController player)
    {
        if (player.CurrentSidewalk != null)
        {
            float offset = banquetaData.GetLaneOffset(player.CurrentLaneIndex, player.CurrentLaneCount, player.LaneSpacing);
            return player.CurrentSidewalk.CenterXZ + player.CurrentAxis.Right * offset;
        }

        return player.PositionXZ;
    }

    private void EnterInteracted(NPCController owner, NPCInteractionType interactionType)
    {
        phase = InterceptorPhase.Interacted;
        owner.StopHorizontalPhysics();
        owner.TriggerInteraction(interactionType, settings.interactionId, settings.logInteractionInConsole);
    }

    public override void DrawGizmos(NPCController owner)
    {
        if (owner == null)
        {
            return;
        }

        Vector3 pos = owner.transform.position;

        // Radio externo de detección para correr a interceptar (rosa/magenta)
        Gizmos.color = new Color(1f, 0.2f, 0.65f, 0.35f);
        Gizmos.DrawWireSphere(pos, settings.triggerDistance);

        // Radio interno de diálogo directo al pasar justo al lado (amarillo)
        Gizmos.color = new Color(1f, 0.9f, 0.2f, 0.6f);
        Gizmos.DrawWireSphere(pos, settings.passBySideLateralDistance);
    }
}
