using System;
using UnityEngine;

/// <summary>
/// Estado de activación del ciclo de vida de un NPC gestionado por <see cref="NPCManager"/>.
/// </summary>
public enum NPCActivationState
{
    /// <summary>El NPC se desplaza normalmente según su eje, velocidad y perfil.</summary>
    Active,

    /// <summary>El NPC permanece fijo en su posición/carril, pero puede reaccionar según su arquetipo o interacción.</summary>
    Inactive,

    /// <summary>En espera hasta que Robert se acerque a la distancia de activación para pasar a <see cref="Active"/>.</summary>
    Holding
}

/// <summary>
/// Presets de velocidad base para NPCs. Al seleccionar un preset se asigna su valor por defecto,
/// pero la velocidad numérica puede modificarse libremente por instancia en el Inspector.
/// </summary>
public enum NPCSpeedPreset
{
    Slow,
    Standard,
    Fast,
    Custom
}

/// <summary>
/// Arquetipo de comportamiento de un NPC (humanos, figmeos y robots).
/// </summary>
public enum NPCArchetype
{
    /// <summary>Predecible: mantiene su carril y velocidad constante (con giros planificados opcionales).</summary>
    Standard,

    /// <summary>Freno en seco: se detiene repentinamente justo delante de Robert cuando este se acerca por detrás.</summary>
    SuddenStop,

    /// <summary>Cambio tardío: cambia a un carril predefinido en el último instante al acercarse Robert (misma dirección u opuesta).</summary>
    LateLaneChange,

    /// <summary>Indeciso / "Te sigue por delante": imita lateralmente el carril de Robert N veces (misma dirección u opuesta).</summary>
    Indecisive,

    /// <summary>Perpendicular: avanza por su eje hasta alcanzar un elemento vinculado y luego cruza perpendicularmente al eje de la banqueta.</summary>
    Perpendicular,

    /// <summary>Inteligente: avanza a cualquier velocidad esquivando activamente a otros peatones en su camino (sirve también para carreras).</summary>
    Smart,

    /// <summary>Interceptor: caminando o estático, al acercarse Robert corre perpendicularmente a su carril para interceptarlo o le habla si pasa justo al lado.</summary>
    Interceptor
}

/// <summary>
/// Dirección de cruce perpendicular para el arquetipo <see cref="NPCArchetype.Perpendicular"/>.
/// </summary>
public enum NPCPerpendicularDirection
{
    /// <summary>Gira 90° a la izquierda respecto a su eje de avance actual.</summary>
    Left,

    /// <summary>Gira 90° a la derecha respecto a su eje de avance actual.</summary>
    Right,

    /// <summary>Gira 90° hacia el lado donde se encuentra el objeto/edificio vinculado.</summary>
    TowardsLinkedTarget,

    /// <summary>Gira 90° en sentido contrario al objeto/edificio vinculado (saliendo desde un edificio hacia la calle).</summary>
    AwayFromLinkedTarget
}

/// <summary>
/// Tipo de interacción disparada por un NPC (hook listo para el sistema de diálogos y misiones).
/// </summary>
public enum NPCInteractionType
{
    InterceptedFront,
    PassedBySide,
    Collision
}

/// <summary>
/// Parámetros configurables para el arquetipo <see cref="NPCArchetype.SuddenStop"/> (Freno en seco).
/// </summary>
[Serializable]
public class NPCSuddenStopSettings
{
    /// <summary>Distancia frontal en metros desde Robert hacia el NPC a la cual el NPC frena en seco.</summary>
    [Min(0.5f)] public float triggerDistance = 5.5f;

    /// <summary>Si es verdadero, solo frena cuando Robert viene alineado en el mismo carril (o dentro de lateralTolerance).</summary>
    public bool requireSameLane = true;

    /// <summary>Tolerancia lateral en metros usada cuando el NPC está en Carril Irregular o entre carriles.</summary>
    [Min(0.1f)] public float lateralTolerance = 1.1f;

    /// <summary>Si es verdadero, retoma la marcha automáticamente cuando Robert lo rebasa.</summary>
    public bool resumeAfterPlayerPasses = true;

    /// <summary>Distancia detrás de Robert tras la cual el NPC retoma la marcha (si resumeAfterPlayerPasses es verdadero).</summary>
    [Min(0.5f)] public float resumeBehindPlayerDistance = 2.0f;

    /// <summary>Tiempo en segundos antes de retomar la marcha automáticamente (0 = desactivado, permanece detenido o espera rebase).</summary>
    [Min(0f)] public float resumeDelay = 0f;
}

/// <summary>
/// Parámetros configurables para el arquetipo <see cref="NPCArchetype.LateLaneChange"/> (Cambio tardío).
/// </summary>
[Serializable]
public class NPCLateLaneChangeSettings
{
    /// <summary>Distancia frontal en metros desde Robert hacia el NPC a la cual se dispara el cambio tardío.</summary>
    [Min(0.5f)] public float triggerDistance = 7.5f;

    /// <summary>Distancia mínima frontal para disparar (evita cambiar cuando Robert ya está encima o rebasándolo).</summary>
    [Min(0.2f)] public float minTriggerDistance = 1.5f;

    /// <summary>Carril predefinido (0..laneCount-1 desde la perspectiva del NPC) al que cambia en el último momento.</summary>
    [Min(0)] public int targetLaneIndex = 2;

    /// <summary>Si es verdadero, ignora targetLaneIndex y salta dinámicamente al carril actual de Robert.</summary>
    public bool dynamicTargetPlayerLane = false;

    /// <summary>Duración personalizada en segundos del cambio tardío (0 usa la duración estándar del NPC).</summary>
    [Min(0f)] public float customLaneChangeDuration = 0.22f;
}

/// <summary>
/// Parámetros configurables para el arquetipo <see cref="NPCArchetype.Indecisive"/> (Indeciso / Bloqueador-Espejeador).
/// </summary>
[Serializable]
public class NPCIndecisiveSettings
{
    /// <summary>Distancia máxima frontal desde Robert a la que el NPC empieza a imitar sus cambios de carril.</summary>
    [Min(1f)] public float engageDistance = 14f;

    /// <summary>Distancia mínima frontal por debajo de la cual deja de espejear (Robert ya lo está rebasando).</summary>
    [Min(0.5f)] public float minStopMirrorDistance = 2.0f;

    /// <summary>Número máximo de veces (N) que el NPC imitará el carril de Robert.</summary>
    [Min(1)] public int maxMirrorCount = 2;

    /// <summary>Pequeño retraso de reacción en segundos antes de ejecutar cada cambio espejo (habilita counterplay con Boost).</summary>
    [Min(0f)] public float reactionDelay = 0.08f;

    /// <summary>Enfriamiento mínimo en segundos entre dos cambios espejo consecutivos.</summary>
    [Min(0f)] public float mirrorCooldown = 0.12f;

    /// <summary>Si es verdadero, se desplaza solo 1 carril por reacción hacia Robert; si es falso, salta directo al carril de Robert.</summary>
    public bool stepOneLaneAtATime = false;

    /// <summary>Duración personalizada en segundos por carril al espejear (0 usa la duración estándar del NPC).</summary>
    [Min(0f)] public float customLaneChangeDuration = 0.28f;
}

/// <summary>
/// Parámetros configurables para el arquetipo <see cref="NPCArchetype.Perpendicular"/>.
/// </summary>
[Serializable]
public class NPCPerpendicularSettings
{
    /// <summary>Edificio, personaje o marcador vinculado. Al llegar a su altura sobre el eje actual, el NPC gira 90° y cruza perpendicularmente.</summary>
    public Transform linkedTarget;

    /// <summary>Dirección del giro perpendicular (Izquierda, Derecha, Hacia el objetivo vinculado o Alejándose de él).</summary>
    public NPCPerpendicularDirection crossDirection = NPCPerpendicularDirection.Right;

    /// <summary>Tolerancia en metros para detectar que el NPC alcanzó la altura del elemento vinculado.</summary>
    [Min(0.05f)] public float reachTolerance = 0.35f;

    /// <summary>Respaldo cuando linkedTarget es null: distancia frontal a Robert a la cual empieza a cruzar perpendicularmente.</summary>
    [Min(0.5f)] public float fallbackPlayerTriggerDistance = 8.0f;

    /// <summary>Velocidad al cruzar perpendicularmente en m/s (0 conserva la velocidad actual del NPC).</summary>
    [Min(0f)] public float crossingSpeedOverride = 0f;

    /// <summary>Distancia máxima a recorrer tras girar perpendicularmente antes de detenerse (0 = continúa caminando hasta despawn).</summary>
    [Min(0f)] public float maxCrossDistance = 0f;
}

/// <summary>
/// Parámetros configurables para el arquetipo <see cref="NPCArchetype.Smart"/> (Inteligente).
/// </summary>
[Serializable]
public class NPCSmartSettings
{
    /// <summary>Distancia frontal en metros a la que detecta otros peatones para esquivarlos con anticipación.</summary>
    [Min(1f)] public float detectionDistance = 6.5f;

    /// <summary>Margen lateral en metros para considerar que otro peatón obstruye su trayectoria actual.</summary>
    [Min(0.2f)] public float lateralClearance = 1.25f;

    /// <summary>Margen de seguridad detrás/al costado en metros al evaluar si un carril vecino está libre.</summary>
    [Min(0.5f)] public float sideSafetyMargin = 1.8f;

    /// <summary>Intervalo en segundos entre escaneos de peatones (optimización móvil, 0 GC).</summary>
    [Min(0.02f)] public float scanInterval = 0.08f;

    /// <summary>Si es verdadero, también esquiva a Robert (útil para niveles de carrera como Fredo).</summary>
    public bool avoidPlayer = false;

    /// <summary>Si es verdadero, reduce temporalmente la velocidad o pausa si todos los carriles adyacentes están bloqueados.</summary>
    public bool slowDownWhenBlocked = true;

    /// <summary>Duración personalizada en segundos al cambiar de carril para esquivar (0 usa la duración estándar del NPC).</summary>
    [Min(0f)] public float customLaneChangeDuration = 0.25f;
}

/// <summary>
/// Parámetros configurables para el arquetipo <see cref="NPCArchetype.Interceptor"/>.
/// Funciona estando Active (caminando en cualquier sentido) o Inactive (estático), en carril regular o irregular.
/// </summary>
[Serializable]
public class NPCInterceptorSettings
{
    /// <summary>Distancia frontal a Robert a la cual el interceptor detecta su acercamiento y decide interceptar o hablar.</summary>
    [Min(1f)] public float triggerDistance = 9.0f;

    /// <summary>Distancia lateral máxima para considerar que Robert pasa "justo al lado" (habla directamente sin correr a cruzar).</summary>
    [Min(0.5f)] public float passBySideLateralDistance = 2.4f;

    /// <summary>Distancia frontal máxima para disparar el diálogo al pasar justo al lado.</summary>
    [Min(0.5f)] public float passBySideForwardDistance = 2.8f;

    /// <summary>Velocidad en m/s con la que corre perpendicularmente hacia el carril de Robert para interceptarlo de frente.</summary>
    [Min(0.5f)] public float interceptRunSpeed = 5.2f;

    /// <summary>Distancia en metros para considerar que alcanzó el carril objetivo o a Robert e iniciar la interacción.</summary>
    [Min(0.2f)] public float arrivalTolerance = 0.45f;

    /// <summary>Anticipación frontal en metros delante de Robert al correr perpendicularmente hacia su carril.</summary>
    [Min(0f)] public float forwardLeadDistance = 1.6f;

    /// <summary>Distancia detrás de Robert tras la cual cancela la intercepción si Robert logró esquivarlo.</summary>
    [Min(0.5f)] public float cancelBehindPlayerDistance = 2.5f;

    /// <summary>Identificador opcional de diálogo/misión/objeto que se enviará al evento OnInteractionTriggered.</summary>
    public string interactionId = "";

    /// <summary>Si es verdadero, muestra un Debug.Log temporal al disparar la interacción (útil mientras se conecta el sistema de diálogos).</summary>
    public bool logInteractionInConsole = true;
}

/// <summary>
/// Estado interno de locomoción de un NPC.
/// </summary>
public enum NPCMovementState
{
    Idle,
    Walking,
    ChangingLane,
    Turning,
    Stopped
}

/// <summary>
/// Define un giro planificado para un NPC en una intersección de nivel.
/// </summary>
[Serializable]
public class NPCTurnStep
{
    /// <summary>Eje destino al que girará el NPC (uno de los 8 ejes válidos de <see cref="RailAxis"/>, ej. "x+", "z-", "x+z+").</summary>
    public string targetAxis = "x+";

    /// <summary>
    /// Banqueta destino opcional. Si se asigna, el NPC calcula la intersección directamente con esta banqueta
    /// (aunque no comparta trigger o existan otros triggers cercanos). Si es null, usa el próximo trigger de banqueta compatible.
    /// </summary>
    public banquetaData targetSidewalk;

    /// <summary>Si es verdadero, el NPC se alinea al carril <see cref="targetLaneIndex"/> en la nueva banqueta en vez de conservar su carril actual.</summary>
    public bool overrideTargetLane = false;

    /// <summary>Carril destino explícito (0..laneCount-1) usado solo cuando <see cref="overrideTargetLane"/> es verdadero.</summary>
    [Min(0)] public int targetLaneIndex = 0;

    /// <summary>Crea un paso de giro con preservación automática de carril.</summary>
    public static NPCTurnStep Create(string axis, banquetaData sidewalk = null, bool overrideLane = false, int laneIndex = 0)
    {
        return new NPCTurnStep
        {
            targetAxis = axis,
            targetSidewalk = sidewalk,
            overrideTargetLane = overrideLane,
            targetLaneIndex = Mathf.Max(0, laneIndex)
        };
    }
}
