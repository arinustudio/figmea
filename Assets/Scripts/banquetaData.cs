using System;
using UnityEngine;

/// <summary>
/// Modo de enrutamiento de salidas cuando una banqueta tiene ramas conectadas.
/// </summary>
public enum SidewalkRoutingMode
{
    /// <summary>Cada carril de entrada sigue su rama asignada de forma fluida; los carriles sin conexión actúan como DeadEnd (o embudo si solo hay 1 rama).</summary>
    ByLane,
    /// <summary>Todos los carriles se detienen en el punto central (ej. banqueta cuadrada / intersección de pasillos) para que el jugador elija dirección.</summary>
    StopAllForDecision
}

/// <summary>
/// Conexión dirigida desde una banqueta hacia una banqueta destino, con mapeo de carriles opcional.
/// </summary>
[Serializable]
public class SidewalkBranch
{
    /// <summary>Banqueta destino de esta rama (en cruces se recomienda unidireccional: allowBothDirections = false).</summary>
    public banquetaData targetSidewalk;

    /// <summary>
    /// Mapeo manual opcional por cada carril de entrada (índice 0..laneCount-1).
    /// Valores 0..targetLaneCount-1 conectan directamente; -1 indica carril sin conexión (DeadEnd).
    /// Si está vacío, se aplica Clamp(i, 0, targetLaneCount - 1).
    /// </summary>
    public int[] laneMap;

    /// <summary>Indica si la rama tiene una banqueta destino asignada.</summary>
    public bool IsValid => targetSidewalk != null;

    /// <summary>
    /// Resuelve el índice de carril destino para un carril de entrada dado. Devuelve -1 si no conecta (DeadEnd).
    /// </summary>
    public int ResolveTargetLane(int sourceLaneIndex, int targetLaneCount)
    {
        if (targetLaneCount <= 0)
        {
            return -1;
        }

        if (laneMap != null && laneMap.Length > 0)
        {
            if (sourceLaneIndex < 0 || sourceLaneIndex >= laneMap.Length)
            {
                return -1;
            }

            int mapped = laneMap[sourceLaneIndex];
            if (mapped < 0)
            {
                return -1;
            }

            return Mathf.Clamp(mapped, 0, targetLaneCount - 1);
        }

        return Mathf.Clamp(sourceLaneIndex, 0, targetLaneCount - 1);
    }

    /// <summary>
    /// Busca el carril de entrada conectado más cercano a <paramref name="sourceLaneIndex"/>. Devuelve -1 si ninguno conecta.
    /// </summary>
    public int FindNearestConnectedSourceLane(int sourceLaneIndex, int sourceLaneCount, int targetLaneCount)
    {
        int bestSource = -1;
        int bestDistance = int.MaxValue;

        for (int i = 0; i < sourceLaneCount; i++)
        {
            if (ResolveTargetLane(i, targetLaneCount) >= 0)
            {
                int distance = Mathf.Abs(i - sourceLaneIndex);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestSource = i;
                }
            }
        }

        return bestSource;
    }

    /// <summary>
    /// Devuelve el carril destino más cercano para un carril de entrada, incluso si el carril original estaba marcado como DeadEnd (-1).
    /// </summary>
    public int ResolveNearestTargetLane(int sourceLaneIndex, int sourceLaneCount, int targetLaneCount)
    {
        if (targetLaneCount <= 0)
        {
            return 0;
        }

        int direct = ResolveTargetLane(sourceLaneIndex, targetLaneCount);
        if (direct >= 0)
        {
            return direct;
        }

        int nearestSource = FindNearestConnectedSourceLane(sourceLaneIndex, sourceLaneCount, targetLaneCount);
        if (nearestSource >= 0)
        {
            return ResolveTargetLane(nearestSource, targetLaneCount);
        }

        return Mathf.Clamp(sourceLaneIndex, 0, targetLaneCount - 1);
    }
}

/// <summary>
/// Almacena la configuración de eje, carriles variables, trigger de giro/desvío y ramas enlazadas de cada banqueta.
/// </summary>
public class banquetaData : MonoBehaviour
{
    [Header("Sidewalk Axis")]
    /// <summary>Eje principal de esta banqueta (ej. "z+", "x+z-").</summary>
    [SerializeField] private string axis = "z+";

    /// <summary>Si es verdadero, la banqueta puede recorrerse en ambos sentidos y el trigger se extiende por ambos extremos.</summary>
    [SerializeField] private bool allowBothDirections = true;

    [Header("Lanes")]
    /// <summary>Cantidad de carriles de esta banqueta (impares o pares, siempre centrados respecto al centro y eje).</summary>
    [SerializeField, Min(1)] private int laneCount = 5;

    /// <summary>Separación lateral usada para previsualizar los carriles en Gizmos (debe coincidir con laneSpacing del jugador).</summary>
    [SerializeField, Min(0.1f)] private float gizmoLaneSpacing = 2f;

    [Header("Turn Trigger (World Meters)")]
    /// <summary>Referencia al segundo BoxCollider (con IsTrigger = true) usado para detectar la llegada del jugador.</summary>
    [SerializeField] private BoxCollider turnTriggerCollider;

    /// <summary>Si es verdadero, ajusta automáticamente Size y Center del trigger en metros reales según la escala de la banqueta.</summary>
    [SerializeField] private bool autoConfigureTrigger = true;

    /// <summary>Distancia en metros que el trigger sobresale antes del borde de la banqueta para anticipar el giro.</summary>
    [SerializeField, Min(0.1f)] private float anticipationDistance = 8f;

    /// <summary>Altura en metros del volumen trigger por encima de la superficie de la banqueta.</summary>
    [SerializeField, Min(0.5f)] private float triggerHeight = 3f;

    [Header("Mid-Sidewalk Detour")]
    /// <summary>Si es verdadero, el jugador se detiene en la primera intersección de esta banqueta para decidir si entra o sigue derecho.</summary>
    [SerializeField] private bool requireDecisionStop = false;

    [Header("Linked Branches / Junction")]
    /// <summary>Modo de enrutamiento cuando esta banqueta tiene ramas conectadas (ByLane o StopAllForDecision).</summary>
    [SerializeField] private SidewalkRoutingMode routingMode = SidewalkRoutingMode.ByLane;

    /// <summary>Punto máximo de avance (opcional) donde Robert se detiene en DeadEnd o Banqueta Cuadrada. Si es null usa el borde final de la banqueta.</summary>
    [SerializeField] private Transform decisionStopPoint;

    /// <summary>Distancia en metros antes del punto de parada/transición desde la cual se arman las ramas salientes.</summary>
    [SerializeField, Min(0.5f)] private float branchActivationDistance = 8f;

    /// <summary>Rama de salida izquierda (opcional).</summary>
    [SerializeField] private SidewalkBranch leftBranch;

    /// <summary>Rama de salida recta/colineal (opcional).</summary>
    [SerializeField] private SidewalkBranch straightBranch;

    /// <summary>Rama de salida derecha (opcional).</summary>
    [SerializeField] private SidewalkBranch rightBranch;

    /// <summary>Posición central de la banqueta proyectada en el plano XZ (ancla central de los carriles).</summary>
    public Vector2 CenterXZ => new Vector2(transform.position.x, transform.position.z);

    /// <summary>Cantidad efectiva de carriles de esta banqueta (mínimo 1).</summary>
    public int LaneCount => Mathf.Max(1, laneCount);

    /// <summary>Indica si entrar al trigger de esta banqueta requiere parada de decisión en la primera intersección.</summary>
    public bool RequireDecisionStop => requireDecisionStop;

    /// <summary>Modo de enrutamiento de ramas salientes de esta banqueta.</summary>
    public SidewalkRoutingMode RoutingMode => routingMode;

    /// <summary>Distancia de activación en metros para armar las ramas salientes al aproximarse al final de la banqueta.</summary>
    public float BranchActivationDistance => Mathf.Max(0.5f, branchActivationDistance);

    /// <summary>Rama de salida izquierda.</summary>
    public SidewalkBranch LeftBranch => leftBranch;

    /// <summary>Rama de salida recta/colineal.</summary>
    public SidewalkBranch StraightBranch => straightBranch;

    /// <summary>Rama de salida derecha.</summary>
    public SidewalkBranch RightBranch => rightBranch;

    /// <summary>Cantidad de ramas salientes válidas configuradas en esta banqueta (0 a 3).</summary>
    public int OutgoingBranchCount
    {
        get
        {
            int count = 0;
            if (leftBranch != null && leftBranch.IsValid) count++;
            if (straightBranch != null && straightBranch.IsValid) count++;
            if (rightBranch != null && rightBranch.IsValid) count++;
            return count;
        }
    }

    /// <summary>Verdadero si esta banqueta tiene al menos una rama saliente configurada.</summary>
    public bool HasOutgoingBranches => OutgoingBranchCount > 0;

    /// <summary>
    /// Calcula el desplazamiento lateral en metros de un carril base 0 centrado respecto al centro de la banqueta (válido para impares y pares).
    /// </summary>
    public static float GetLaneOffset(int laneIndex, int totalLanes, float laneSpacing)
    {
        return (laneIndex - (totalLanes - 1) * 0.5f) * laneSpacing;
    }

    /// <summary>
    /// Inicializa la referencia al collider trigger y sincroniza sus dimensiones al cargar la escena.
    /// </summary>
    private void Awake()
    {
        ResolveTurnTriggerCollider();
        if (autoConfigureTrigger)
        {
            SyncTurnTrigger();
        }
    }

    /// <summary>
    /// Sincroniza automáticamente el trigger en el Editor cada vez que se modifica un campo en el Inspector.
    /// </summary>
    private void OnValidate()
    {
        laneCount = Mathf.Max(1, laneCount);
        ResolveTurnTriggerCollider();
        if (autoConfigureTrigger)
        {
            SyncTurnTrigger();
        }
    }

    /// <summary>
    /// Verifica si el collider recibido corresponde al trigger de giro asignado a esta banqueta.
    /// </summary>
    public bool IsTurnTrigger(Collider other)
    {
        if (turnTriggerCollider == null)
        {
            ResolveTurnTriggerCollider();
        }

        return other != null && other == turnTriggerCollider;
    }

    /// <summary>
    /// Parsea el eje principal configurado en esta banqueta.
    /// </summary>
    public bool TryGetPrimaryAxis(out RailAxis primaryAxis)
    {
        if (!RailAxis.TryParse(axis, out primaryAxis))
        {
            Debug.LogWarning("banquetaData (" + name + "): Invalid axis value: " + axis);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Determina el eje destino válido al que debe girar el jugador al entrar al trigger de esta banqueta.
    /// Ignora ejes colineales y, si es bidireccional, elige automáticamente el sentido hacia el centro de la banqueta.
    /// </summary>
    public bool TryResolveTargetAxis(Vector2 playerPosXZ, RailAxis currentAxis, out RailAxis resolvedAxis)
    {
        resolvedAxis = default;

        if (!TryGetPrimaryAxis(out RailAxis primaryAxis))
        {
            return false;
        }

        if (primaryAxis.IsCollinearWith(currentAxis))
        {
            return false;
        }

        resolvedAxis = ResolveDirectionFromPosition(primaryAxis, playerPosXZ);
        return true;
    }

    /// <summary>
    /// Determina el eje destino de esta banqueta permitiendo también ejes colineales (usado para ramas enlazadas y cambios de ancho rectos).
    /// </summary>
    public bool TryResolveBranchAxis(Vector2 playerPosXZ, RailAxis currentAxis, out RailAxis resolvedAxis)
    {
        resolvedAxis = default;

        if (!TryGetPrimaryAxis(out RailAxis primaryAxis))
        {
            return false;
        }

        if (!allowBothDirections)
        {
            resolvedAxis = primaryAxis;
            return true;
        }

        if (primaryAxis.IsCollinearWith(currentAxis))
        {
            resolvedAxis = currentAxis;
            return true;
        }

        resolvedAxis = ResolveDirectionFromPosition(primaryAxis, playerPosXZ);
        return true;
    }

    /// <summary>
    /// Calcula el punto XZ máximo de avance / parada para DeadEnd o Banqueta Cuadrada a lo largo de <paramref name="travelAxis"/>.
    /// </summary>
    public Vector2 GetStopPointXZ(RailAxis travelAxis)
    {
        if (decisionStopPoint != null)
        {
            return new Vector2(decisionStopPoint.position.x, decisionStopPoint.position.z);
        }

        return CenterXZ + travelAxis.Direction * GetHalfLengthAlong(travelAxis);
    }

    /// <summary>
    /// Calcula el borde de entrada XZ de esta banqueta cuando se entra siguiendo <paramref name="travelAxis"/>.
    /// </summary>
    public Vector2 GetEntryPointXZ(RailAxis travelAxis)
    {
        return CenterXZ - travelAxis.Direction * GetHalfLengthAlong(travelAxis);
    }

    /// <summary>
    /// Devuelve la única rama saliente si <see cref="OutgoingBranchCount"/> es 1; de lo contrario null.
    /// </summary>
    public SidewalkBranch GetSingleOutgoingBranch()
    {
        if (OutgoingBranchCount != 1)
        {
            return null;
        }

        if (leftBranch != null && leftBranch.IsValid) return leftBranch;
        if (straightBranch != null && straightBranch.IsValid) return straightBranch;
        return rightBranch;
    }

    /// <summary>
    /// Estima la semilongitud en metros de la banqueta proyectada sobre <paramref name="travelAxis"/>.
    /// </summary>
    public float GetHalfLengthAlong(RailAxis travelAxis)
    {
        BoxCollider solidCollider = FindSolidBoxCollider();
        if (solidCollider != null)
        {
            Vector3 worldDir = new Vector3(travelAxis.Direction.x, 0f, travelAxis.Direction.y);
            Vector3 ext = Vector3.Scale(solidCollider.size * 0.5f, new Vector3(
                Mathf.Abs(transform.lossyScale.x),
                Mathf.Abs(transform.lossyScale.y),
                Mathf.Abs(transform.lossyScale.z)
            ));

            float projected =
                Mathf.Abs(Vector3.Dot(transform.right, worldDir)) * ext.x +
                Mathf.Abs(Vector3.Dot(transform.up, worldDir)) * ext.y +
                Mathf.Abs(Vector3.Dot(transform.forward, worldDir)) * ext.z;

            if (projected > 0.01f)
            {
                return projected;
            }
        }

        return Mathf.Max(0.5f, Mathf.Abs(transform.lossyScale.z) * 0.5f);
    }

    /// <summary>
    /// Recalcula el tamaño y centro locales del BoxCollider trigger para respetar metros reales sin importar el Scale de la banqueta.
    /// </summary>
    [ContextMenu("Sync Turn Trigger")]
    public void SyncTurnTrigger()
    {
        ResolveTurnTriggerCollider();
        if (turnTriggerCollider == null)
        {
            return;
        }

        Vector3 scale = transform.lossyScale;
        float sy = Mathf.Max(0.0001f, Mathf.Abs(scale.y));
        float sz = Mathf.Max(0.0001f, Mathf.Abs(scale.z));

        float localHeight = triggerHeight / sy;
        float localLength = allowBothDirections
            ? 1f + (2f * anticipationDistance) / sz
            : 1f + anticipationDistance / sz;
        float localCenterZ = allowBothDirections
            ? 0f
            : -(anticipationDistance * 0.5f) / sz;

        turnTriggerCollider.isTrigger = true;
        turnTriggerCollider.size = new Vector3(1f, localHeight, localLength);
        turnTriggerCollider.center = new Vector3(0f, localHeight * 0.5f, localCenterZ);
    }

    private RailAxis ResolveDirectionFromPosition(RailAxis primaryAxis, Vector2 playerPosXZ)
    {
        if (!allowBothDirections)
        {
            return primaryAxis;
        }

        Vector2 toCenter = CenterXZ - playerPosXZ;
        float dot = Vector2.Dot(toCenter, primaryAxis.Direction);
        return dot >= 0f ? primaryAxis : primaryAxis.Opposite;
    }

    private BoxCollider FindSolidBoxCollider()
    {
        BoxCollider[] colliders = GetComponents<BoxCollider>();
        for (int i = 0; i < colliders.Length; i++)
        {
            if (!colliders[i].isTrigger)
            {
                return colliders[i];
            }
        }

        return null;
    }

    /// <summary>
    /// Localiza automáticamente el BoxCollider con IsTrigger = true dentro de este mismo GameObject si no está asignado.
    /// </summary>
    private void ResolveTurnTriggerCollider()
    {
        if (turnTriggerCollider != null && turnTriggerCollider.gameObject == gameObject)
        {
            return;
        }

        BoxCollider[] colliders = GetComponents<BoxCollider>();
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i].isTrigger)
            {
                turnTriggerCollider = colliders[i];
                return;
            }
        }
    }

    /// <summary>
    /// Dibuja en la vista Scene el volumen del trigger, las líneas de cada carril y las conexiones de ramas cuando la banqueta está seleccionada.
    /// </summary>
    private void OnDrawGizmosSelected()
    {
        ResolveTurnTriggerCollider();
        if (turnTriggerCollider != null)
        {
            Gizmos.color = requireDecisionStop
                ? new Color(1f, 0.65f, 0f, 0.25f)
                : new Color(0f, 1f, 1f, 0.25f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawCube(turnTriggerCollider.center, turnTriggerCollider.size);
            Gizmos.color = requireDecisionStop ? new Color(1f, 0.65f, 0f, 1f) : Color.cyan;
            Gizmos.DrawWireCube(turnTriggerCollider.center, turnTriggerCollider.size);
            Gizmos.matrix = Matrix4x4.identity;
        }

        if (!RailAxis.TryParse(axis, out RailAxis primaryAxis))
        {
            return;
        }

        float halfLen = GetHalfLengthAlong(primaryAxis);
        float y = transform.position.y + 0.15f;
        Vector2 center = CenterXZ;
        int lanes = LaneCount;

        for (int i = 0; i < lanes; i++)
        {
            float offset = GetLaneOffset(i, lanes, gizmoLaneSpacing);
            Vector2 laneCenter = center + primaryAxis.Right * offset;
            Vector2 start2D = laneCenter - primaryAxis.Direction * halfLen;
            Vector2 end2D = laneCenter + primaryAxis.Direction * halfLen;

            Gizmos.color = (lanes % 2 == 1 && i == lanes / 2) ? Color.yellow : Color.green;
            Gizmos.DrawLine(new Vector3(start2D.x, y, start2D.y), new Vector3(end2D.x, y, end2D.y));
        }

        if (HasOutgoingBranches)
        {
            Vector2 stop2D = GetStopPointXZ(primaryAxis);
            Vector3 stopPos = new Vector3(stop2D.x, y + 0.2f, stop2D.y);
            Gizmos.color = new Color(1f, 0.4f, 0f, 1f);
            Gizmos.DrawWireSphere(stopPos, 0.45f);

            DrawBranchGizmo(stopPos, leftBranch, Color.magenta);
            DrawBranchGizmo(stopPos, straightBranch, Color.white);
            DrawBranchGizmo(stopPos, rightBranch, Color.blue);
        }
    }

    private static void DrawBranchGizmo(Vector3 origin, SidewalkBranch branch, Color color)
    {
        if (branch == null || !branch.IsValid)
        {
            return;
        }

        Gizmos.color = color;
        Vector3 targetPos = branch.targetSidewalk.transform.position + Vector3.up * 0.35f;
        Gizmos.DrawLine(origin, targetPos);
        Gizmos.DrawSphere(targetPos, 0.25f);
    }
}
