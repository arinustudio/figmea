using System;
using UnityEngine;

/// <summary>
/// Representa de forma inmutable uno de los 8 ejes cardinales/diagonales permitidos para los carriles del jugador.
/// </summary>
public readonly struct RailAxis : IEquatable<RailAxis>
{
    /// <summary>Nombres de los 8 ejes ordenados en sentido horario (visto desde +Y) para calcular rotaciones mínimas.</summary>
    private static readonly string[] ClockwiseNames =
    {
        "z+", "x+z+", "x+", "x+z-", "z-", "x-z-", "x-", "x-z+"
    };

    /// <summary>Lista de solo lectura con los 8 nombres válidos de ejes en sentido horario.</summary>
    public static readonly string[] ValidNames =
    {
        "z+", "x+z+", "x+", "x+z-", "z-", "x-z-", "x-", "x-z+"
    };

    /// <summary>Nombres de los 8 ejes ordenados por ángulo trigonométrico estándar (0° en x+ incrementando de 45° en 45°).</summary>
    private static readonly string[] DegreeNames =
    {
        "x+", "x+z+", "z+", "x-z+", "x-", "x-z-", "z-", "x+z-"
    };

    /// <summary>Nombre textual del eje (por ejemplo "z+", "x+z-").</summary>
    public string Name { get; }

    /// <summary>Índice del eje dentro del orden horario (0 a 7).</summary>
    public int ClockwiseIndex { get; }

    /// <summary>Ángulo trigonométrico del eje en grados sobre el plano XZ (0° a 315°).</summary>
    public float AngleDegrees { get; }

    /// <summary>Vector unitario de avance del eje en el plano XZ (x = mundo X, y = mundo Z).</summary>
    public Vector2 Direction { get; }

    /// <summary>Vector unitario perpendicular hacia la derecha respecto a <see cref="Direction"/> en el plano XZ.</summary>
    public Vector2 Right { get; }

    /// <summary>Ángulo Yaw en grados en el espacio de mundo de Unity (0° en z+, +90° en x+, ±180° en z-, -90° en x-).</summary>
    public float YawDegrees => Mathf.Atan2(Direction.x, Direction.y) * Mathf.Rad2Deg;

    /// <summary>Devuelve el eje exactamente opuesto (rotado 180°, es decir, +4 posiciones en sentido horario).</summary>
    public RailAxis Opposite
    {
        get
        {
            int oppositeCwIndex = (ClockwiseIndex + 4) % 8;
            TryParse(ClockwiseNames[oppositeCwIndex], out RailAxis opposite);
            return opposite;
        }
    }

    /// <summary>
    /// Constructor privado que precalcula los vectores unitarios de dirección y derecha a partir del ángulo.
    /// </summary>
    private RailAxis(string name, int clockwiseIndex, float angleDegrees)
    {
        Name = name;
        ClockwiseIndex = clockwiseIndex;
        AngleDegrees = angleDegrees;
        float rad = angleDegrees * Mathf.Deg2Rad;
        Direction = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)).normalized;
        Right = new Vector2(Direction.y, -Direction.x);
    }

    /// <summary>
    /// Intenta convertir un nombre de eje (ej. "z+", "x-z+") en una instancia válida de <see cref="RailAxis"/>.
    /// </summary>
    public static bool TryParse(string axisName, out RailAxis axis)
    {
        axis = default;
        if (string.IsNullOrEmpty(axisName))
        {
            return false;
        }

        int cwIndex = Array.IndexOf(ClockwiseNames, axisName);
        int degIndex = Array.IndexOf(DegreeNames, axisName);
        if (cwIndex < 0 || degIndex < 0)
        {
            return false;
        }

        axis = new RailAxis(axisName, cwIndex, degIndex * 45f);
        return true;
    }

    /// <summary>Eje predeterminado utilizado como respaldo ("z+").</summary>
    public static RailAxis Default => new RailAxis("z+", 0, 90f);

    /// <summary>
    /// Indica si dos ejes comparten la misma línea (son iguales u opuestos a 180°).
    /// </summary>
    public bool IsCollinearWith(RailAxis other)
    {
        return (ClockwiseIndex % 4) == (other.ClockwiseIndex % 4);
    }

    /// <summary>
    /// Calcula el ángulo más corto en grados (-135° a +180°) para rotar desde <paramref name="from"/> hacia <paramref name="to"/>.
    /// </summary>
    public static float GetShortestRotationDegrees(RailAxis from, RailAxis to)
    {
        int diff = (to.ClockwiseIndex - from.ClockwiseIndex + 8) % 8;
        if (diff > 4)
        {
            diff -= 8;
        }
        return diff * 45f;
    }

    /// <summary>Compara igualdad por índice horario y nombre del eje.</summary>
    public bool Equals(RailAxis other) => ClockwiseIndex == other.ClockwiseIndex && Name == other.Name;

    /// <summary>Sobrecarga de comparación de objetos para igualdad por valor.</summary>
    public override bool Equals(object obj) => obj is RailAxis other && Equals(other);

    /// <summary>Devuelve el código hash basado en el índice horario del eje.</summary>
    public override int GetHashCode() => ClockwiseIndex;

    /// <summary>Devuelve el nombre textual del eje.</summary>
    public override string ToString() => Name ?? string.Empty;
}
