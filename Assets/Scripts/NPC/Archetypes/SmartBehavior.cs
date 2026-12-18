using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Arquetipo 6 — Inteligente (<see cref="NPCArchetype.Smart"/>):
/// Avanza a cualquier velocidad esquivando activamente a otros peatones en su camino
/// (consultando <see cref="NPCManager.RegisteredNpcs"/> con 0 GC). Sirve también para niveles de carrera.
/// </summary>
public sealed class SmartBehavior : NPCArchetypeBehavior
{
    private readonly NPCSmartSettings settings;

    private float scanTimer;
    private bool isYieldPaused;

    public SmartBehavior(NPCSmartSettings settings)
    {
        this.settings = settings ?? new NPCSmartSettings();
    }

    public override void ResetBehavior()
    {
        scanTimer = 0f;
        isYieldPaused = false;
    }

    public override void Tick(NPCController owner, playerController player, float fixedDeltaTime)
    {
        if (owner == null || owner.ActivationState != NPCActivationState.Active)
        {
            return;
        }

        if (owner.MovementState == NPCMovementState.Turning || owner.MovementState == NPCMovementState.ChangingLane)
        {
            return;
        }

        scanTimer -= fixedDeltaTime;
        if (scanTimer > 0f)
        {
            return;
        }

        scanTimer = settings.scanInterval;

        // Evaluar si la trayectoria actual está obstruida por otro NPC (o por Robert si avoidPlayer = true)
        bool currentPathBlocked = IsPathBlockedAtLateralOffset(
            owner,
            player,
            lateralShiftMeters: 0f,
            minForwardCheck: 0.15f,
            maxForwardCheck: settings.detectionDistance,
            out float nearestBlockerDist
        );

        if (!currentPathBlocked)
        {
            if (isYieldPaused)
            {
                isYieldPaused = false;
                owner.SetMovementPaused(false);
            }
            return;
        }

        // Buscar el mejor carril libre adyacente (o más cercano) dentro de 0..CurrentLaneCount-1
        if (TryFindBestEscapeLane(owner, player, out int bestLane))
        {
            if (isYieldPaused)
            {
                isYieldPaused = false;
                owner.SetMovementPaused(false);
            }

            float? durationOverride = settings.customLaneChangeDuration > 0f
                ? settings.customLaneChangeDuration
                : (float?)null;

            owner.RequestMoveToLane(bestLane, durationOverride);
            return;
        }

        // Si todos los carriles vecinos están bloqueados y el obstáculo está muy cerca, ceder paso temporalmente
        if (settings.slowDownWhenBlocked && nearestBlockerDist <= settings.sideSafetyMargin + 0.5f)
        {
            if (!isYieldPaused && !owner.IsMovementPaused)
            {
                isYieldPaused = true;
                owner.SetMovementPaused(true);
            }
        }
        else if (isYieldPaused)
        {
            isYieldPaused = false;
            owner.SetMovementPaused(false);
        }
    }

    private bool TryFindBestEscapeLane(NPCController owner, playerController player, out int bestLane)
    {
        bestLane = -1;
        int laneCount = owner.CurrentLaneCount;
        if (laneCount <= 1)
        {
            return false;
        }

        int currentLane = owner.CurrentLaneIndex;
        float spacing = owner.LaneSpacing;
        float bestClearanceScore = -1f;

        // Evaluar primero carriles adyacentes (-1 y +1), priorizando el que tenga mayor distancia libre delante
        for (int delta = -1; delta <= 1; delta += 2)
        {
            int candidateLane = currentLane + delta;
            if (candidateLane < 0 || candidateLane >= laneCount)
            {
                continue;
            }

            float lateralShift = delta * spacing;
            bool blocked = IsPathBlockedAtLateralOffset(
                owner,
                player,
                lateralShiftMeters: lateralShift,
                minForwardCheck: -settings.sideSafetyMargin,
                maxForwardCheck: settings.detectionDistance,
                out float blockerDist
            );

            if (!blocked)
            {
                // Carril completamente libre; preferir ligeramente carriles interiores si empatan
                float centerBias = 1f - Mathf.Abs(candidateLane - (laneCount - 1) * 0.5f) * 0.01f;
                float score = settings.detectionDistance + centerBias;
                if (score > bestClearanceScore)
                {
                    bestClearanceScore = score;
                    bestLane = candidateLane;
                }
            }
            else if (blockerDist > settings.sideSafetyMargin * 1.5f && blockerDist > bestClearanceScore)
            {
                // Si el obstáculo en ese carril está más lejos que el actual, sirve como escape parcial seguro
                bestClearanceScore = blockerDist;
                bestLane = candidateLane;
            }
        }

        return bestLane >= 0;
    }

    private bool IsPathBlockedAtLateralOffset(
        NPCController owner,
        playerController player,
        float lateralShiftMeters,
        float minForwardCheck,
        float maxForwardCheck,
        out float nearestForwardDistance)
    {
        nearestForwardDistance = float.MaxValue;
        bool blocked = false;

        Vector2 originXZ = owner.PositionXZ + owner.CurrentAxis.Right * lateralShiftMeters;
        Vector2 forwardDir = owner.CurrentAxis.Direction;
        Vector2 rightDir = owner.CurrentAxis.Right;

        // 1. Revisar otros NPCs registrados en NPCManager (0 GC)
        if (NPCManager.Instance != null)
        {
            IReadOnlyList<NPCController> npcs = NPCManager.Instance.RegisteredNpcs;
            for (int i = 0; i < npcs.Count; i++)
            {
                NPCController other = npcs[i];
                if (other == null || other == owner || other.IsDespawned || !other.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Vector2 delta = other.PositionXZ - originXZ;
                float forwardProj = Vector2.Dot(delta, forwardDir);
                if (forwardProj < minForwardCheck || forwardProj > maxForwardCheck)
                {
                    continue;
                }

                float lateralProj = Mathf.Abs(Vector2.Dot(delta, rightDir));
                if (lateralProj <= settings.lateralClearance)
                {
                    blocked = true;
                    if (forwardProj < nearestForwardDistance)
                    {
                        nearestForwardDistance = forwardProj;
                    }
                }
            }
        }

        // 2. Opcionalmente esquivar también a Robert (ej. niveles de carrera)
        if (settings.avoidPlayer && player != null)
        {
            Vector2 delta = player.PositionXZ - originXZ;
            float forwardProj = Vector2.Dot(delta, forwardDir);
            if (forwardProj >= minForwardCheck && forwardProj <= maxForwardCheck)
            {
                float lateralProj = Mathf.Abs(Vector2.Dot(delta, rightDir));
                if (lateralProj <= settings.lateralClearance)
                {
                    blocked = true;
                    if (forwardProj < nearestForwardDistance)
                    {
                        nearestForwardDistance = forwardProj;
                    }
                }
            }
        }

        return blocked;
    }

    public override void DrawGizmos(NPCController owner)
    {
        if (owner == null)
        {
            return;
        }

        RailAxis axis = owner.CurrentAxis;
        Vector3 forward = new Vector3(axis.Direction.x, 0f, axis.Direction.y);
        Vector3 right = new Vector3(axis.Right.x, 0f, axis.Right.y);
        Vector3 origin = owner.transform.position + Vector3.up * 0.45f;

        Vector3 frontCenter = origin + forward * settings.detectionDistance;
        Vector3 halfWidth = right * settings.lateralClearance;

        Gizmos.color = new Color(0.15f, 0.95f, 0.75f, 0.85f);
        Gizmos.DrawLine(origin - halfWidth, frontCenter - halfWidth);
        Gizmos.DrawLine(origin + halfWidth, frontCenter + halfWidth);
        Gizmos.DrawLine(frontCenter - halfWidth, frontCenter + halfWidth);
    }
}
