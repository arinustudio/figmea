using UnityEngine;

public class banquetaData : MonoBehaviour
{
    [Header("Sidewalk Axis")]
    [SerializeField] private string axis = "z+";
    [SerializeField] private bool allowBothDirections = true;

    [Header("Turn Trigger (World Meters)")]
    [SerializeField] private BoxCollider turnTriggerCollider;
    [SerializeField] private bool autoConfigureTrigger = true;
    [SerializeField, Min(0.1f)] private float anticipationDistance = 8f;
    [SerializeField, Min(0.5f)] private float triggerHeight = 3f;

    public Vector2 CenterXZ => new Vector2(transform.position.x, transform.position.z);

    private void Awake()
    {
        ResolveTurnTriggerCollider();
        if (autoConfigureTrigger)
        {
            SyncTurnTrigger();
        }
    }

    private void OnValidate()
    {
        ResolveTurnTriggerCollider();
        if (autoConfigureTrigger)
        {
            SyncTurnTrigger();
        }
    }

    public bool IsTurnTrigger(Collider other)
    {
        if (turnTriggerCollider == null)
        {
            ResolveTurnTriggerCollider();
        }

        return other != null && other == turnTriggerCollider;
    }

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
