using System;
using UnityEngine;

public readonly struct RailAxis : IEquatable<RailAxis>
{
    private static readonly string[] ClockwiseNames =
    {
        "z+", "x+z+", "x+", "x+z-", "z-", "x-z-", "x-", "x-z+"
    };

    private static readonly string[] DegreeNames =
    {
        "x+", "x+z+", "z+", "x-z+", "x-", "x-z-", "z-", "x+z-"
    };

    public string Name { get; }
    public int ClockwiseIndex { get; }
    public float AngleDegrees { get; }
    public Vector2 Direction { get; }
    public Vector2 Right { get; }

    public RailAxis Opposite
    {
        get
        {
            int oppositeCwIndex = (ClockwiseIndex + 4) % 8;
            TryParse(ClockwiseNames[oppositeCwIndex], out RailAxis opposite);
            return opposite;
        }
    }

    private RailAxis(string name, int clockwiseIndex, float angleDegrees)
    {
        Name = name;
        ClockwiseIndex = clockwiseIndex;
        AngleDegrees = angleDegrees;
        float rad = angleDegrees * Mathf.Deg2Rad;
        Direction = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)).normalized;
        Right = new Vector2(Direction.y, -Direction.x);
    }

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

    public static RailAxis Default => new RailAxis("z+", 0, 90f);

    public bool IsCollinearWith(RailAxis other)
    {
        return (ClockwiseIndex % 4) == (other.ClockwiseIndex % 4);
    }

    public static float GetShortestRotationDegrees(RailAxis from, RailAxis to)
    {
        int diff = (to.ClockwiseIndex - from.ClockwiseIndex + 8) % 8;
        if (diff > 4)
        {
            diff -= 8;
        }
        return diff * 45f;
    }

    public bool Equals(RailAxis other) => ClockwiseIndex == other.ClockwiseIndex && Name == other.Name;
    public override bool Equals(object obj) => obj is RailAxis other && Equals(other);
    public override int GetHashCode() => ClockwiseIndex;
    public override string ToString() => Name ?? string.Empty;
}
