using UnityEngine;

/// <summary>
/// Clase base abstracta para comportamientos reactivos de arquetipos de NPC (composición sin MonoBehaviour extra, 0 GC).
/// Reutiliza directamente <see cref="NPCController"/>, <see cref="banquetaData"/> y <see cref="playerController"/>.
/// </summary>
public abstract class NPCArchetypeBehavior
{
    /// <summary>Si es verdadero, el arquetipo se evalúa incluso cuando el NPC está en estado <see cref="NPCActivationState.Inactive"/> (ej. Interceptor estático).</summary>
    public virtual bool TickWhileInactive => false;

    /// <summary>Si es verdadero durante este tick, el arquetipo controla directamente el motor físico y <see cref="NPCController"/> omite su avance estándar.</summary>
    public virtual bool IsOverridingLocomotion => false;

    /// <summary>Inicializa el comportamiento al arrancar o reiniciar el NPC.</summary>
    public virtual void Initialize(NPCController owner)
    {
        ResetBehavior();
    }

    /// <summary>Evalúa la lógica reactiva del arquetipo en cada tick físico mientras el NPC está activo.</summary>
    public abstract void Tick(NPCController owner, playerController player, float fixedDeltaTime);

    /// <summary>Reinicia el estado interno del arquetipo (útil para pooling o reinicio de nivel).</summary>
    public abstract void ResetBehavior();

    /// <summary>Dibuja Gizmos específicos del arquetipo cuando el NPC está seleccionado en la vista Scene.</summary>
    public virtual void DrawGizmos(NPCController owner)
    {
    }

    // -------------------------------------------------------------------------
    // Helpers geométricos compartidos entre arquetipos (0 GC)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Devuelve la distancia frontal con signo del NPC respecto a Robert sobre el eje de avance de Robert.
    /// Positivo = el NPC está delante de Robert; Negativo = Robert ya rebasó al NPC.
    /// </summary>
    protected static float GetForwardDistanceAheadOfPlayer(NPCController owner, playerController player)
    {
        Vector2 delta = owner.PositionXZ - player.PositionXZ;
        return Vector2.Dot(delta, player.CurrentAxis.Direction);
    }

    /// <summary>
    /// Devuelve la distancia lateral absoluta entre el NPC y Robert perpendicular al eje de Robert.
    /// </summary>
    protected static float GetLateralDistanceToPlayer(NPCController owner, playerController player)
    {
        Vector2 delta = owner.PositionXZ - player.PositionXZ;
        return Mathf.Abs(Vector2.Dot(delta, player.CurrentAxis.Right));
    }

    /// <summary>Verdadero si el NPC y Robert caminan en ejes colineales (mismo sentido u opuesto).</summary>
    protected static bool AreCollinear(NPCController owner, playerController player)
    {
        return owner.CurrentAxis.IsCollinearWith(player.CurrentAxis);
    }

    /// <summary>Verdadero si el NPC camina en el mismo sentido que Robert (no en contra).</summary>
    protected static bool IsSameDirection(NPCController owner, playerController player)
    {
        return Vector2.Dot(owner.CurrentAxis.Direction, player.CurrentAxis.Direction) > 0.7f;
    }

    /// <summary>
    /// Devuelve el <see cref="RailAxis"/> perpendicular (±90°) respecto a <paramref name="axis"/>.
    /// <paramref name="sideSign"/> &gt; 0 devuelve +90° (derecha); &lt; 0 devuelve -90° (izquierda).
    /// </summary>
    protected static RailAxis GetPerpendicularAxis(RailAxis axis, int sideSign)
    {
        int offset = sideSign >= 0 ? 2 : 6;
        int nextCwIndex = (axis.ClockwiseIndex + offset) % 8;
        return RailAxis.TryParse(RailAxis.ValidNames[nextCwIndex], out RailAxis perp) ? perp : axis;
    }

    /// <summary>
    /// Convierte el carril comprometido actual de Robert al índice de carril equivalente (0..laneCount-1)
    /// en el sistema de referencia del NPC, funcionando en misma dirección, dirección opuesta y banquetas de distinto ancho.
    /// </summary>
    protected static bool TryResolvePlayerLaneInNpcFrame(NPCController owner, playerController player, out int equivalentNpcLane)
    {
        equivalentNpcLane = owner.CurrentLaneIndex;
        if (!AreCollinear(owner, player))
        {
            return false;
        }

        int npcLaneCount = owner.CurrentLaneCount;
        float spacing = owner.LaneSpacing;

        // Si ambos tienen banqueta conocida, proyectar la recta comprometida del carril de Robert sobre el eje Right del NPC
        banquetaData npcSidewalk = owner.CurrentSidewalk;
        banquetaData playerSidewalk = player.CurrentSidewalk;

        if (npcSidewalk != null && playerSidewalk != null)
        {
            float playerLaneOffset = banquetaData.GetLaneOffset(player.CurrentLaneIndex, player.CurrentLaneCount, spacing);
            Vector2 playerLaneAnchor = playerSidewalk.CenterXZ + player.CurrentAxis.Right * playerLaneOffset;
            float lateralInNpcFrame = Vector2.Dot(playerLaneAnchor - npcSidewalk.CenterXZ, owner.CurrentAxis.Right);
            float rawIndex = (lateralInNpcFrame / spacing) + (npcLaneCount - 1) * 0.5f;
            equivalentNpcLane = Mathf.Clamp(Mathf.RoundToInt(rawIndex), 0, npcLaneCount - 1);
            return true;
        }

        // Respaldo cuando alguna banqueta es null (modo legacy)
        if (IsSameDirection(owner, player))
        {
            equivalentNpcLane = Mathf.Clamp(player.CurrentLaneIndex, 0, npcLaneCount - 1);
        }
        else
        {
            int mirrored = (player.CurrentLaneCount - 1) - player.CurrentLaneIndex;
            equivalentNpcLane = Mathf.Clamp(mirrored, 0, npcLaneCount - 1);
        }

        return true;
    }
}
