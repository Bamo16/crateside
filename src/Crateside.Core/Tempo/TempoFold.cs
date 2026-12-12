namespace Crateside.Core.Tempo;

/// <summary>The floor and ceiling a steady reading's tempo is folded into, by doubling or halving (#265).</summary>
public readonly record struct TempoFold(int Floor, int Ceiling)
{
    public const int DefaultFloor = 60;
    public const int DefaultCeiling = 220;
    public const int Lowest = 20;
    public const int Highest = 999;

    public static TempoFold Default => new(DefaultFloor, DefaultCeiling);

    public static TempoFold None => new(0, int.MaxValue);

    /// <summary>What to multiply <paramref name="bpm"/> by to bring it inside the range: a power of two, 1 when it is inside. A tempo on a limit stays.</summary>
    public double Factor(double bpm)
    {
        if (bpm is not > 0 || Floor <= 0 || Ceiling < 2 * Floor)
            return 1;

        var factor = 1.0;

        while (bpm * factor < Floor)
            factor *= 2;

        while (bpm * factor > Ceiling)
            factor /= 2;

        return factor;
    }

    /// <summary>Why this pair cannot be kept, or null when it can.</summary>
    public static string? Refusal(int floor, int ceiling) =>
        floor is < Lowest or > Highest ? $"The floor must be from {Lowest} to {Highest}."
        : ceiling is < Lowest or > Highest ? $"The ceiling must be from {Lowest} to {Highest}."
        : ceiling < 2 * floor
            ? $"The ceiling must be at least twice the floor ({2 * floor} or more), so every tempo has an octave inside the range."
        : null;
}
