using UnityEngine;

/// <summary>
/// Muestra evaluada de iluminación URP para un instante normalizado del día.
/// </summary>
public struct DayLightingSample
{
    /// <summary>Color de la luz direccional del sol.</summary>
    public Color sunColor;

    /// <summary>Intensidad de la luz direccional del sol.</summary>
    public float sunIntensity;

    /// <summary>Ángulo azimutal (eje Y) de la luz direccional en grados.</summary>
    public float sunAzimuth;

    /// <summary>Color ambiental del cielo (modo Trilight).</summary>
    public Color ambientSky;

    /// <summary>Color ambiental del ecuador (modo Trilight).</summary>
    public Color ambientEquator;

    /// <summary>Color ambiental del suelo (modo Trilight).</summary>
    public Color ambientGround;

    /// <summary>Color de la niebla de escena.</summary>
    public Color fogColor;
}

/// <summary>
/// Preset ScriptableObject que define gradientes y curvas de iluminación URP a lo largo de un ciclo de 24 horas.
/// </summary>
[CreateAssetMenu(fileName = "DayLightingPreset", menuName = "FIGMEA/Day Lighting Preset")]
public class DayLightingPreset : ScriptableObject
{
    private const float DefaultSunAzimuth = 170f;

    [SerializeField] private Gradient sunColor;
    [SerializeField] private AnimationCurve sunIntensity;
    [SerializeField, Range(0f, 360f)] private float sunAzimuth = DefaultSunAzimuth;
    [SerializeField] private Gradient ambientSkyColor;
    [SerializeField] private Gradient ambientEquatorColor;
    [SerializeField] private Gradient ambientGroundColor;
    [SerializeField] private Gradient fogColor;

    private static bool defaultInitialized;
    private static Gradient defaultSunColor;
    private static AnimationCurve defaultSunIntensity;
    private static Gradient defaultAmbientSkyColor;
    private static Gradient defaultAmbientEquatorColor;
    private static Gradient defaultAmbientGroundColor;
    private static Gradient defaultFogColor;

    /// <summary>
    /// Restablece los gradientes y curvas del preset a los valores predeterminados de ciclo diario.
    /// </summary>
    public void Reset()
    {
        sunColor = CreateDefaultSunColorGradient();
        sunIntensity = CreateDefaultSunIntensityCurve();
        sunAzimuth = DefaultSunAzimuth;
        ambientSkyColor = CreateDefaultAmbientSkyGradient();
        ambientEquatorColor = CreateDefaultAmbientEquatorGradient();
        ambientGroundColor = CreateDefaultAmbientGroundGradient();
        fogColor = CreateDefaultFogGradient();
    }

    /// <summary>
    /// Evalúa el preset para un tiempo normalizado en [0, 1] y devuelve los parámetros de iluminación resultantes.
    /// </summary>
    /// <param name="normalizedTime">Tiempo normalizado del día (0 = 00:00, 0.5 = 12:00, 1 = 24:00).</param>
    /// <returns>Muestra de iluminación evaluada para el instante especificado.</returns>
    public DayLightingSample Evaluate(float normalizedTime)
    {
        float t = WrapNormalizedTime(normalizedTime);
        EnsureDefaultData();

        return new DayLightingSample
        {
            sunColor = (sunColor ?? defaultSunColor).Evaluate(t),
            sunIntensity = (sunIntensity ?? defaultSunIntensity).Evaluate(t),
            sunAzimuth = sunAzimuth,
            ambientSky = (ambientSkyColor ?? defaultAmbientSkyColor).Evaluate(t),
            ambientEquator = (ambientEquatorColor ?? defaultAmbientEquatorColor).Evaluate(t),
            ambientGround = (ambientGroundColor ?? defaultAmbientGroundColor).Evaluate(t),
            fogColor = (fogColor ?? defaultFogColor).Evaluate(t)
        };
    }

    /// <summary>
    /// Evalúa la configuración predeterminada en memoria sin instanciar ScriptableObjects, ideal para OnValidate o cuando no hay preset asignado.
    /// </summary>
    /// <param name="normalizedTime">Tiempo normalizado del día en [0, 1].</param>
    /// <returns>Muestra de iluminación predeterminada para el instante especificado.</returns>
    public static DayLightingSample EvaluateDefault(float normalizedTime)
    {
        float t = WrapNormalizedTime(normalizedTime);
        EnsureDefaultData();

        return new DayLightingSample
        {
            sunColor = defaultSunColor.Evaluate(t),
            sunIntensity = defaultSunIntensity.Evaluate(t),
            sunAzimuth = DefaultSunAzimuth,
            ambientSky = defaultAmbientSkyColor.Evaluate(t),
            ambientEquator = defaultAmbientEquatorColor.Evaluate(t),
            ambientGround = defaultAmbientGroundColor.Evaluate(t),
            fogColor = defaultFogColor.Evaluate(t)
        };
    }

    private static float WrapNormalizedTime(float normalizedTime)
    {
        float wrapped = Mathf.Repeat(normalizedTime, 1f);
        return wrapped >= 1f ? 0f : wrapped;
    }

    private static void EnsureDefaultData()
    {
        if (defaultInitialized)
        {
            return;
        }

        defaultSunColor = CreateDefaultSunColorGradient();
        defaultSunIntensity = CreateDefaultSunIntensityCurve();
        defaultAmbientSkyColor = CreateDefaultAmbientSkyGradient();
        defaultAmbientEquatorColor = CreateDefaultAmbientEquatorGradient();
        defaultAmbientGroundColor = CreateDefaultAmbientGroundGradient();
        defaultFogColor = CreateDefaultFogGradient();
        defaultInitialized = true;
    }

    private static Gradient CreateDefaultSunColorGradient()
    {
        // Unity Gradient admite hasta 8 color keys; se conservan 0.00 y 1.00 (#1C2541) para continuidad nocturna.
        return CreateGradient(
            (0.00f, "#1C2541"),
            (0.23f, "#4A3F6B"),
            (0.27f, "#FF9E5E"),
            (0.50f, "#FFFFFF"),
            (0.68f, "#FFE3B3"),
            (0.75f, "#FF7B54"),
            (0.80f, "#4A3F6B"),
            (1.00f, "#1C2541")
        );
    }

    private static AnimationCurve CreateDefaultSunIntensityCurve()
    {
        return new AnimationCurve(
            new Keyframe(0.00f, 0.00f),
            new Keyframe(0.22f, 0.00f),
            new Keyframe(0.28f, 0.75f),
            new Keyframe(0.50f, 1.25f),
            new Keyframe(0.72f, 0.75f),
            new Keyframe(0.78f, 0.00f),
            new Keyframe(1.00f, 0.00f)
        );
    }

    private static Gradient CreateDefaultAmbientSkyGradient()
    {
        return CreateGradient(
            (0.00f, "#0D1326"),
            (0.23f, "#2A2847"),
            (0.29f, "#F4A261"),
            (0.50f, "#7FB3D5"),
            (0.71f, "#E76F51"),
            (0.78f, "#262342"),
            (1.00f, "#0D1326")
        );
    }

    private static Gradient CreateDefaultAmbientEquatorGradient()
    {
        return CreateGradient(
            (0.00f, "#141B2D"),
            (0.25f, "#D9825B"),
            (0.50f, "#B7D3E8"),
            (0.75f, "#D96B52"),
            (0.82f, "#1F243D"),
            (1.00f, "#141B2D")
        );
    }

    private static Gradient CreateDefaultAmbientGroundGradient()
    {
        return CreateGradient(
            (0.00f, "#0B0E17"),
            (0.28f, "#3D352E"),
            (0.50f, "#5C534A"),
            (0.75f, "#362C28"),
            (1.00f, "#0B0E17")
        );
    }

    private static Gradient CreateDefaultFogGradient()
    {
        return CreateGradient(
            (0.00f, "#0F1526"),
            (0.27f, "#E09F7D"),
            (0.50f, "#C8DCEB"),
            (0.75f, "#C96F5B"),
            (1.00f, "#0F1526")
        );
    }

    private static Gradient CreateGradient(params (float time, string hex)[] stops)
    {
        Gradient gradient = new Gradient();
        GradientColorKey[] colorKeys = new GradientColorKey[stops.Length];

        for (int i = 0; i < stops.Length; i++)
        {
            colorKeys[i] = new GradientColorKey(ParseHexColor(stops[i].hex), stops[i].time);
        }

        GradientAlphaKey[] alphaKeys = new[]
        {
            new GradientAlphaKey(1f, 0f),
            new GradientAlphaKey(1f, 1f)
        };

        gradient.SetKeys(colorKeys, alphaKeys);
        return gradient;
    }

    private static Color ParseHexColor(string hex)
    {
        return ColorUtility.TryParseHtmlString(hex, out Color color) ? color : Color.white;
    }
}
