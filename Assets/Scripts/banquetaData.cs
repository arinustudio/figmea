using UnityEngine;

/// <summary>
/// Almacena la configuración de eje y gestiona el volumen trigger de anticipación de giro directamente en cada banqueta.
/// </summary>
public class banquetaData : MonoBehaviour
{
    [Header("Sidewalk Axis")]
    /// <summary>Eje principal de esta banqueta (ej. "z+", "x+z-").</summary>
    [SerializeField] private string axis = "z+";

    /// <summary>Si es verdadero, la banqueta puede recorrerse en ambos sentidos y el trigger se extiende por ambos extremos.</summary>
    [SerializeField] private bool allowBothDirections = true;

    [Header("Turn Trigger (World Meters)")]
    /// <summary>Referencia al segundo BoxCollider (con IsTrigger = true) usado para detectar la llegada del jugador.</summary>
    [SerializeField] private BoxCollider turnTriggerCollider;

    /// <summary>Si es verdadero, ajusta automáticamente Size y Center del trigger en metros reales según la escala de la banqueta.</summary>
    [SerializeField] private bool autoConfigureTrigger = true;

    /// <summary>Distancia en metros que el trigger sobresale antes del borde de la banqueta para anticipar el giro.</summary>
    [SerializeField, Min(0.1f)] private float anticipationDistance = 8f;

    /// <summary>Altura en metros del volumen trigger por encima de la superficie de la banqueta.</summary>
    [SerializeField, Min(0.5f)] private float triggerHeight = 3f;

    /// <summary>Posición central de la banqueta proyectada en el plano XZ (usada como ancla de los 5 carriles).</summary>
    public Vector2 CenterXZ => new Vector2(transform.position.x, transform.position.z);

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
    /// Determina el eje destino válido al que debe girar el jugador al entrar al trigger de esta banqueta.
    /// Ignora ejes colineales y, si es bidireccional, elige automáticamente el sentido hacia el centro de la banqueta.
    /// </summary>
    public bool TryResolveTargetAxis(Vector2 playerPosXZ, RailAxis currentAxis, out RailAxis resolvedAxis)
    {
        resolvedAxis = default;

        if (!RailAxis.TryParse(axis, out RailAxis primaryAxis))
        {
            Debug.LogWarning("banquetaData (" + name + "): Invalid axis value: " + axis);
            return false;
        }

        if (primaryAxis.IsCollinearWith(currentAxis))
        {
            return false;
        }

        if (!allowBothDirections)
        {
            resolvedAxis = primaryAxis;
            return true;
        }

        Vector2 toCenter = CenterXZ - playerPosXZ;
        float dot = Vector2.Dot(toCenter, primaryAxis.Direction);
        resolvedAxis = dot >= 0f ? primaryAxis : primaryAxis.Opposite;
        return true;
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
    /// Dibuja en la vista Scene el volumen cian del trigger de giro cuando la banqueta está seleccionada.
    /// </summary>
    private void OnDrawGizmosSelected()
    {
        ResolveTurnTriggerCollider();
        if (turnTriggerCollider == null)
        {
            return;
        }

        Gizmos.color = new Color(0f, 1f, 1f, 0.25f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawCube(turnTriggerCollider.center, turnTriggerCollider.size);
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(turnTriggerCollider.center, turnTriggerCollider.size);
    }
}
