using System;
using UnityEngine;

/// <summary>
/// Reloj mundial de 24 horas que calcula el progreso del día y emite eventos de cambio de minuto, hora y día.
/// </summary>
public class WorldClock
{
    /// <summary>Cantidad de horas que componen un día completo.</summary>
    public const float HoursPerDay = 24f;

    /// <summary>Duración mínima permitida en segundos reales para un ciclo completo de 24 horas.</summary>
    public const float MinDayDurationSeconds = 1f;

    private float dayDurationSeconds;
    private float currentHour;
    private int dayCount;
    private int lastHour = -1;
    private int lastMinute = -1;
    private string formattedTime = "00:00";

    /// <summary>Duración configurada en segundos reales para completar un ciclo de 24 horas.</summary>
    public float DayDurationSeconds => dayDurationSeconds;

    /// <summary>Hora actual del mundo en el rango [0, 24).</summary>
    public float CurrentHour => currentHour;

    /// <summary>Tiempo normalizado del día en el rango [0, 1).</summary>
    public float NormalizedTime => currentHour / HoursPerDay;

    /// <summary>Hora entera actual en formato 24 horas [0, 23].</summary>
    public int Hour => Mathf.FloorToInt(currentHour) % 24;

    /// <summary>Minuto entero actual dentro de la hora [0, 59].</summary>
    public int Minute => Mathf.FloorToInt((currentHour - Mathf.Floor(currentHour)) * 60f) % 60;

    /// <summary>Contador de días transcurridos (inicia en 1).</summary>
    public int DayCount => dayCount;

    /// <summary>Hora formateada en caché como "HH:mm", reconstruida solo al cambiar la hora o el minuto.</summary>
    public string FormattedTime => formattedTime;

    /// <summary>Se invoca cuando cambia el minuto o la hora (parámetros: hora, minuto).</summary>
    public event Action<int, int> OnMinuteChanged;

    /// <summary>Se invoca cuando cambia la hora entera (parámetro: hora).</summary>
    public event Action<int> OnHourChanged;

    /// <summary>Se invoca cuando se completa un día y el reloj vuelve a 00:00 (parámetro: día actual).</summary>
    public event Action<int> OnDayChanged;

    /// <summary>
    /// Inicializa un nuevo reloj mundial con duración de día y hora inicial configurables.
    /// </summary>
    /// <param name="dayDurationSeconds">Duración en segundos reales para un día de 24 horas.</param>
    /// <param name="initialHour">Hora inicial en el rango [0, 24).</param>
    public WorldClock(float dayDurationSeconds = 180f, float initialHour = 6f)
    {
        Configure(dayDurationSeconds);
        dayCount = 1;
        SetHour(initialHour, false);
    }

    /// <summary>
    /// Configura la duración del día en segundos reales, asegurando el mínimo permitido.
    /// </summary>
    /// <param name="dayDurationSeconds">Duración deseada en segundos reales.</param>
    public void Configure(float dayDurationSeconds)
    {
        this.dayDurationSeconds = Mathf.Max(MinDayDurationSeconds, dayDurationSeconds);
    }

    /// <summary>
    /// Establece la hora actual del reloj envolviéndola en [0, 24) y opcionalmente notifica eventos.
    /// </summary>
    /// <param name="hour">Nueva hora deseada.</param>
    /// <param name="notifyEvents">Si es true, dispara eventos si la hora o el minuto cambiaron.</param>
    public void SetHour(float hour, bool notifyEvents = false)
    {
        currentHour = WrapHour(hour);
        UpdateTimeCache(notifyEvents);
    }

    /// <summary>
    /// Avanza el reloj según el tiempo transcurrido en segundos reales.
    /// </summary>
    /// <param name="deltaTime">Tiempo transcurrido en segundos.</param>
    /// <param name="loopDay">Si es true, al llegar a 24h reinicia a 0h e incrementa el contador de días; si es false, detiene en 23.9999h.</param>
    public void Advance(float deltaTime, bool loopDay = true)
    {
        if (deltaTime <= 0f)
        {
            return;
        }

        float hoursDelta = (deltaTime / dayDurationSeconds) * HoursPerDay;
        float nextHour = currentHour + hoursDelta;
        bool dayChanged = false;

        if (nextHour >= HoursPerDay)
        {
            if (loopDay)
            {
                int daysPassed = Mathf.FloorToInt(nextHour / HoursPerDay);
                dayCount += daysPassed;
                currentHour = WrapHour(nextHour);
                dayChanged = daysPassed > 0;
            }
            else
            {
                currentHour = 23.9999f;
            }
        }
        else
        {
            currentHour = nextHour;
        }

        UpdateTimeCache(true);

        if (dayChanged)
        {
            OnDayChanged?.Invoke(dayCount);
        }
    }

    private static float WrapHour(float hour)
    {
        float wrapped = Mathf.Repeat(hour, HoursPerDay);
        return wrapped >= HoursPerDay ? 0f : wrapped;
    }

    private void UpdateTimeCache(bool notifyEvents)
    {
        int newHour = Hour;
        int newMinute = Minute;

        if (newHour == lastHour && newMinute == lastMinute)
        {
            return;
        }

        bool hourChanged = newHour != lastHour;
        lastHour = newHour;
        lastMinute = newMinute;
        formattedTime = $"{newHour:00}:{newMinute:00}";

        if (!notifyEvents)
        {
            return;
        }

        OnMinuteChanged?.Invoke(newHour, newMinute);

        if (hourChanged)
        {
            OnHourChanged?.Invoke(newHour);
        }
    }
}
