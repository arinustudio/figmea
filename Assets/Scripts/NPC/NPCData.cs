using UnityEngine;

/// <summary>
/// Configuración compartida de velocidades base, tiempos de locomoción y parámetros por defecto para los NPCs.
/// </summary>
[CreateAssetMenu(fileName = "NPCData", menuName = "Scriptable Objects/NPCData")]
public class NPCData : ScriptableObject
{
    [Header("Base Speed Presets (m/s)")]
    /// <summary>Velocidad predeterminada para el preset Lento.</summary>
    [Min(0.1f)] public float slowSpeed = 1.8f;

    /// <summary>Velocidad predeterminada para el preset Estándar.</summary>
    [Min(0.1f)] public float standardSpeed = 3.0f;

    /// <summary>Velocidad predeterminada para el preset Rápido.</summary>
    [Min(0.1f)] public float fastSpeed = 5.0f;

    [Header("Locomotion Defaults")]
    /// <summary>Separación lateral en metros entre carriles adyacentes (debe coincidir con banquetaData y playerController).</summary>
    [Min(0.1f)] public float laneSpacing = 2.0f;

    /// <summary>Duración en segundos de un desplazamiento lateral de 1 carril.</summary>
    [Min(0.05f)] public float laneChangeDuration = 0.35f;

    /// <summary>Duración en segundos de la rotación física al girar en una intersección.</summary>
    [Min(0.05f)] public float turnRotationDuration = 0.30f;

    /// <summary>Margen de tolerancia en metros para detectar el cruce del punto de intersección de un giro.</summary>
    [Min(0.01f)] public float turnTolerance = 0.12f;

    [Header("Lifecycle Defaults")]
    /// <summary>Distancia horizontal por defecto a Robert para activar un NPC en estado Holding.</summary>
    [Min(1f)] public float defaultHoldingActivationDistance = 28f;

    /// <summary>Distancia mínima detrás de Robert y de la cámara antes de eliminar/desactivar un NPC.</summary>
    [Min(1f)] public float defaultDespawnDistance = 22f;

    /// <summary>
    /// Devuelve la velocidad base asociada a un <see cref="NPCSpeedPreset"/>.
    /// </summary>
    public float GetSpeedForPreset(NPCSpeedPreset preset, float currentCustomSpeed = 3.0f)
    {
        switch (preset)
        {
            case NPCSpeedPreset.Slow:
                return slowSpeed;
            case NPCSpeedPreset.Standard:
                return standardSpeed;
            case NPCSpeedPreset.Fast:
                return fastSpeed;
            case NPCSpeedPreset.Custom:
            default:
                return Mathf.Max(0f, currentCustomSpeed);
        }
    }

    /// <summary>
    /// Devuelve el valor por defecto cuando no existe un asset <see cref="NPCData"/> asignado.
    /// </summary>
    public static float GetFallbackSpeedForPreset(NPCSpeedPreset preset, float currentCustomSpeed = 3.0f)
    {
        switch (preset)
        {
            case NPCSpeedPreset.Slow:
                return 1.8f;
            case NPCSpeedPreset.Standard:
                return 3.0f;
            case NPCSpeedPreset.Fast:
                return 5.0f;
            case NPCSpeedPreset.Custom:
            default:
                return Mathf.Max(0f, currentCustomSpeed);
        }
    }
}
