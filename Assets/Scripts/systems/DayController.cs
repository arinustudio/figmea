using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Controlador de ciclo día/noche para URP que coordina el reloj mundial, la rotación solar y la iluminación ambiental.
/// </summary>
[DisallowMultipleComponent]
public class DayController : MonoBehaviour
{
    [Header("Clock Settings")]
    [SerializeField, Min(1f)] private float dayDurationSeconds = 180f;
    [SerializeField, Range(0f, 24f)] private float currentHour = 6f;
    [SerializeField] private bool loopDay = true;
    [SerializeField] private bool isPaused = false;
    [SerializeField, Min(0f)] private float timeScale = 1f;

    [Header("Clock Readout")]
    [SerializeField, ReadOnlyInspector] private string currentTimeFormatted = "06:00";
    [SerializeField, ReadOnlyInspector] private int dayCount = 1;

    [Header("URP Lighting")]
    [SerializeField] private Light directionalLight;
    [SerializeField] private DayLightingPreset lightingPreset;
    [SerializeField] private bool assignRenderSettingsSun = true;
    [SerializeField] private bool controlAmbientLighting = true;
    [SerializeField] private bool controlFogColor = false;
    [SerializeField] private bool disableShadowsAtNight = true;
    [SerializeField, Range(-15f, 15f)] private float shadowCutoffPitch = 2f;
    [SerializeField] private bool previewInEditMode = true;

    private WorldClock clock;
    private float lastInspectorHour;
    private LightShadows cachedDayShadows = LightShadows.Soft;

    /// <summary>Instancia del reloj mundial administrada por el controlador.</summary>
    public WorldClock Clock => clock;

    /// <summary>Hora actual del mundo en el rango [0, 24).</summary>
    public float CurrentHour => clock != null ? clock.CurrentHour : currentHour;

    /// <summary>Tiempo normalizado del día en el rango [0, 1).</summary>
    public float NormalizedTime => clock != null ? clock.NormalizedTime : WrapHour(currentHour) / WorldClock.HoursPerDay;

    /// <summary>Hora actual formateada como "HH:mm".</summary>
    public string FormattedTime => clock != null ? clock.FormattedTime : currentTimeFormatted;

    /// <summary>Número de día actual (inicia en 1).</summary>
    public int DayCount => clock != null ? clock.DayCount : dayCount;

    /// <summary>Indica o establece si el avance del reloj está pausado.</summary>
    public bool IsPaused
    {
        get => isPaused;
        set => isPaused = value;
    }

    /// <summary>
    /// Establece la hora actual del día y actualiza inmediatamente la lectura e iluminación URP.
    /// </summary>
    /// <param name="hour">Hora deseada en formato 24 horas.</param>
    public void SetHour(float hour)
    {
        float safeHour = WrapHour(hour);

        if (clock != null)
        {
            clock.SetHour(safeHour, Application.isPlaying);
            SyncFromClock();
            ApplyLighting(clock.CurrentHour, clock.NormalizedTime);
            return;
        }

        currentHour = safeHour;
        lastInspectorHour = safeHour;
        currentTimeFormatted = FormatHourString(safeHour);
        ApplyLighting(safeHour, safeHour / WorldClock.HoursPerDay);
    }

    private void Awake()
    {
        ResolveDirectionalLight();
        CacheDayShadows();

        clock = new WorldClock(dayDurationSeconds, currentHour);
        SyncFromClock();
        ApplyLighting(clock.CurrentHour, clock.NormalizedTime);
    }

    private void OnEnable()
    {
        if (assignRenderSettingsSun && directionalLight != null)
        {
            RenderSettings.sun = directionalLight;
        }
    }

    private void Update()
    {
        if (clock == null)
        {
            return;
        }

        clock.Configure(dayDurationSeconds);

        if (!Mathf.Approximately(currentHour, lastInspectorHour))
        {
            clock.SetHour(currentHour, true);
        }

        if (!isPaused && timeScale > 0f)
        {
            clock.Advance(Time.deltaTime * timeScale, loopDay);
        }

        SyncFromClock();
        ApplyLighting(clock.CurrentHour, clock.NormalizedTime);
    }

    private void OnValidate()
    {
        dayDurationSeconds = Mathf.Max(WorldClock.MinDayDurationSeconds, dayDurationSeconds);
        float safeHour = WrapHour(currentHour);
        currentTimeFormatted = FormatHourString(safeHour);

        if (Application.isPlaying && clock != null)
        {
            clock.Configure(dayDurationSeconds);
            clock.SetHour(currentHour, false);
            SyncFromClock();
            ApplyLighting(clock.CurrentHour, clock.NormalizedTime);
        }
        else if (previewInEditMode && !Application.isPlaying)
        {
            ResolveDirectionalLight();
            CacheDayShadows();
            ApplyLighting(safeHour, safeHour / WorldClock.HoursPerDay);
        }
    }

    private void ResolveDirectionalLight()
    {
        if (directionalLight != null)
        {
            return;
        }

        if (RenderSettings.sun != null && RenderSettings.sun.type == LightType.Directional)
        {
            directionalLight = RenderSettings.sun;
            return;
        }

        Light[] lights = FindObjectsByType<Light>();
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i].type == LightType.Directional)
            {
                directionalLight = lights[i];
                return;
            }
        }
    }

    private void CacheDayShadows()
    {
        if (directionalLight != null && directionalLight.shadows != LightShadows.None)
        {
            cachedDayShadows = directionalLight.shadows;
        }
        else if (cachedDayShadows == LightShadows.None)
        {
            cachedDayShadows = LightShadows.Soft;
        }
    }

    private void SyncFromClock()
    {
        currentHour = clock.CurrentHour;
        lastInspectorHour = currentHour;
        currentTimeFormatted = clock.FormattedTime;
        dayCount = clock.DayCount;
    }

    private void ApplyLighting(float hour24, float normalizedTime)
    {
        float sunPitch = (hour24 / WorldClock.HoursPerDay) * 360f - 90f;
        DayLightingSample sample = lightingPreset != null
            ? lightingPreset.Evaluate(normalizedTime)
            : DayLightingPreset.EvaluateDefault(normalizedTime);

        if (directionalLight != null)
        {
            directionalLight.transform.rotation = Quaternion.Euler(sunPitch, sample.sunAzimuth, 0f);
            directionalLight.color = sample.sunColor;
            directionalLight.intensity = sample.sunIntensity;

            if (disableShadowsAtNight)
            {
                bool aboveHorizon = sunPitch >= shadowCutoffPitch && sunPitch <= (180f - shadowCutoffPitch);
                directionalLight.shadows = aboveHorizon ? cachedDayShadows : LightShadows.None;
            }

            if (assignRenderSettingsSun && RenderSettings.sun != directionalLight)
            {
                RenderSettings.sun = directionalLight;
            }
        }

        if (controlAmbientLighting)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = sample.ambientSky;
            RenderSettings.ambientEquatorColor = sample.ambientEquator;
            RenderSettings.ambientGroundColor = sample.ambientGround;
        }

        if (controlFogColor && RenderSettings.fog)
        {
            RenderSettings.fogColor = sample.fogColor;
        }
    }

    private static float WrapHour(float hour)
    {
        float wrapped = Mathf.Repeat(hour, WorldClock.HoursPerDay);
        return wrapped >= WorldClock.HoursPerDay ? 0f : wrapped;
    }

    private static string FormatHourString(float safeHour)
    {
        int hourInt = Mathf.FloorToInt(safeHour) % 24;
        int minuteInt = Mathf.FloorToInt((safeHour - Mathf.Floor(safeHour)) * 60f) % 60;
        return $"{hourInt:00}:{minuteInt:00}";
    }
}
