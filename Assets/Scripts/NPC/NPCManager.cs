using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gestor centralizado del ciclo de vida de los NPCs en la escena:
/// activa NPCs en estado <see cref="NPCActivationState.Holding"/> cuando Robert se acerca
/// y ejecuta la eliminación diferida (Despawn) solo cuando el NPC queda a cierta distancia
/// detrás de Robert y también fuera del frente de la cámara (verosimilitud en Fase B al mirar atrás).
/// </summary>
[DefaultExecutionOrder(-50)]
public class NPCManager : MonoBehaviour
{
    /// <summary>Instancia global activa de NPCManager en la escena.</summary>
    public static NPCManager Instance { get; private set; }

    [Header("References")]
    /// <summary>Transform de Robert (jugador). Si es null se resuelve automáticamente buscando playerController.</summary>
    [SerializeField] private Transform playerTransform;

    /// <summary>Referencia opcional a la cámara principal. Si es null usa Camera.main.</summary>
    [SerializeField] private Camera mainCamera;

    /// <summary>Asset NPCData por defecto usado como respaldo cuando un NPC no tiene uno asignado.</summary>
    [SerializeField] private NPCData defaultNpcData;

    [Header("Lifecycle Settings")]
    /// <summary>Distancia horizontal por defecto a Robert para activar NPCs en estado Holding.</summary>
    [SerializeField, Min(1f)] private float defaultActivationDistance = 28f;

    /// <summary>Distancia mínima detrás de Robert (a lo largo de su avance) antes de despawnear un NPC.</summary>
    [SerializeField, Min(1f)] private float defaultDespawnDistance = 22f;

    /// <summary>Margen mínimo detrás de la cámara para permitir despawn (evita desaparecer NPCs si el jugador mira hacia atrás en Fase B).</summary>
    [SerializeField, Min(0f)] private float minCameraBehindMargin = 2f;

    /// <summary>Intervalo en segundos entre evaluaciones de Holding y Despawn (optimización móvil, 0 GC).</summary>
    [SerializeField, Min(0.02f)] private float evaluationInterval = 0.1f;

    /// <summary>Si es falso (recomendado), desactiva el GameObject (pool-ready, sin picos de GC). Si es verdadero, destruye el objeto.</summary>
    [SerializeField] private bool destroyOnDespawn = false;

    [Header("Runtime Stats (Read-Only)")]
    [SerializeField, ReadOnlyInspector] private int totalRegistered;
    [SerializeField, ReadOnlyInspector] private int activeCount;
    [SerializeField, ReadOnlyInspector] private int inactiveCount;
    [SerializeField, ReadOnlyInspector] private int holdingCount;
    [SerializeField, ReadOnlyInspector] private int despawnedCount;

    private readonly List<NPCController> registeredNpcs = new List<NPCController>(64);
    private playerController playerControllerRef;
    private float evaluationTimer;

    public NPCData DefaultNpcData => defaultNpcData;
    public float DefaultActivationDistance => defaultActivationDistance;
    public float DefaultDespawnDistance => defaultDespawnDistance;
    public IReadOnlyList<NPCController> RegisteredNpcs => registeredNpcs;

    /// <summary>Referencia cacheada al <see cref="playerController"/> de Robert en la escena.</summary>
    public playerController Player
    {
        get
        {
            if (playerControllerRef == null)
            {
                ResolveReferences();
            }

            return playerControllerRef;
        }
    }

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else if (Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        ResolveReferences();
    }

    private void Start()
    {
        ResolveReferences();
        SyncStats();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        evaluationTimer += Time.deltaTime;
        if (evaluationTimer < evaluationInterval)
        {
            return;
        }

        evaluationTimer = 0f;
        EvaluateLifecycle();
    }

    /// <summary>
    /// Registra un NPC en el gestor evitando duplicados.
    /// </summary>
    public void RegisterNPC(NPCController npc)
    {
        if (npc == null || registeredNpcs.Contains(npc))
        {
            return;
        }

        registeredNpcs.Add(npc);
        SyncStats();
    }

    /// <summary>
    /// Elimina un NPC del registro activo del gestor.
    /// </summary>
    public void UnregisterNPC(NPCController npc)
    {
        if (npc == null)
        {
            return;
        }

        if (registeredNpcs.Remove(npc))
        {
            SyncStats();
        }
    }

    /// <summary>
    /// Evalúa activación de NPCs en Holding y despawn diferido detrás de Robert y la cámara.
    /// </summary>
    private void EvaluateLifecycle()
    {
        if (playerTransform == null)
        {
            ResolveReferences();
            if (playerTransform == null)
            {
                return;
            }
        }

        if (mainCamera == null)
        {
            mainCamera = Camera.main;
        }

        Vector3 playerPos3D = playerTransform.position;
        Vector2 playerPosXZ = new Vector2(playerPos3D.x, playerPos3D.z);

        Vector2 playerForwardXZ;
        if (playerControllerRef != null && RailAxis.TryParse(playerControllerRef.currentAxis, out RailAxis playerAxis))
        {
            playerForwardXZ = playerAxis.Direction;
        }
        else
        {
            playerForwardXZ = new Vector2(playerTransform.forward.x, playerTransform.forward.z);
            if (playerForwardXZ.sqrMagnitude > 0.0001f)
            {
                playerForwardXZ.Normalize();
            }
            else
            {
                playerForwardXZ = Vector2.up;
            }
        }

        bool hasCamera = mainCamera != null;
        Vector3 camPos = hasCamera ? mainCamera.transform.position : playerPos3D;
        Vector3 camForward = hasCamera ? mainCamera.transform.forward : playerTransform.forward;

        int active = 0;
        int inactive = 0;
        int holding = 0;

        // Iterar en reversa para poder remover al despawnear sin crear basura en memoria
        for (int i = registeredNpcs.Count - 1; i >= 0; i--)
        {
            NPCController npc = registeredNpcs[i];
            if (npc == null)
            {
                registeredNpcs.RemoveAt(i);
                continue;
            }

            Vector3 npcPos3D = npc.transform.position;
            Vector2 npcPosXZ = new Vector2(npcPos3D.x, npcPos3D.z);
            Vector2 toNpcFromPlayerXZ = npcPosXZ - playerPosXZ;

            // 1. Activación Holding -> Active por proximidad a Robert
            if (npc.ActivationState == NPCActivationState.Holding)
            {
                float activationDist = npc.EffectiveActivationDistance;
                if (toNpcFromPlayerXZ.sqrMagnitude <= activationDist * activationDist)
                {
                    npc.SetActivationState(NPCActivationState.Active);
                }
            }

            // 2. Eliminación diferida (Despawn): solo tras quedar detrás de Robert Y detrás de la cámara
            if (npc.AllowDespawn && npc.ActivationState != NPCActivationState.Holding)
            {
                float despawnDist = npc.EffectiveDespawnDistance;
                float playerForwardProjection = Vector2.Dot(toNpcFromPlayerXZ, playerForwardXZ);

                if (playerForwardProjection < -despawnDist)
                {
                    bool behindCamera = true;
                    if (hasCamera)
                    {
                        Vector3 toNpcFromCam = npcPos3D - camPos;
                        float camForwardProjection = Vector3.Dot(toNpcFromCam, camForward);
                        behindCamera = camForwardProjection < -minCameraBehindMargin;
                    }

                    if (behindCamera)
                    {
                        DespawnNPCAt(i, npc);
                        continue;
                    }
                }
            }

            switch (npc.ActivationState)
            {
                case NPCActivationState.Active:
                    active++;
                    break;
                case NPCActivationState.Inactive:
                    inactive++;
                    break;
                case NPCActivationState.Holding:
                    holding++;
                    break;
            }
        }

        totalRegistered = registeredNpcs.Count;
        activeCount = active;
        inactiveCount = inactive;
        holdingCount = holding;
    }

    private void DespawnNPCAt(int index, NPCController npc)
    {
        registeredNpcs.RemoveAt(index);
        npc.NotifyDespawned();
        despawnedCount++;

        if (destroyOnDespawn)
        {
            Destroy(npc.gameObject);
        }
        else
        {
            npc.gameObject.SetActive(false);
        }
    }

    private void ResolveReferences()
    {
        if (playerControllerRef == null)
        {
            playerControllerRef = playerTransform != null
                ? playerTransform.GetComponent<playerController>()
                : FindAnyObjectByType<playerController>();
        }

        if (playerTransform == null && playerControllerRef != null)
        {
            playerTransform = playerControllerRef.transform;
        }

        if (mainCamera == null)
        {
            mainCamera = Camera.main;
        }
    }

    private void SyncStats()
    {
        int active = 0;
        int inactive = 0;
        int holding = 0;

        for (int i = 0; i < registeredNpcs.Count; i++)
        {
            NPCController npc = registeredNpcs[i];
            if (npc == null)
            {
                continue;
            }

            switch (npc.ActivationState)
            {
                case NPCActivationState.Active:
                    active++;
                    break;
                case NPCActivationState.Inactive:
                    inactive++;
                    break;
                case NPCActivationState.Holding:
                    holding++;
                    break;
            }
        }

        totalRegistered = registeredNpcs.Count;
        activeCount = active;
        inactiveCount = inactive;
        holdingCount = holding;
    }
}
