using System;

namespace UniversalRPG.Rm2k.Simulation;

/// <summary>
/// Experience needed per level. <strong>This is an approximation.</strong>
/// </summary>
/// <remarks>
/// No source outside GPL player code was found that states the original
/// curve exactly. A community forum post (rpgmaker.net topic 24439) gives a
/// quadratic form with the three actor values called base B, acceleration A
/// (the "inflation" value) and extra X (the "correction" value):
/// <c>total(L) = (L-1)(B+X) + A*L(L-1)/2</c>. This class uses it and nothing
/// else, so it can be replaced by changing <see cref="TotalFor"/> only. The
/// real curve may differ (a forum answer says level 40 costs about double
/// level 20), so level pacing is not guaranteed to match the original.
/// </remarks>
public static class Rm2kExpCurve
{
    public const int DefaultBase = 30;
    public const int DefaultInflation = 30;
    public const int DefaultCorrection = 0;

    /// <summary>Total experience needed to be at the given level.</summary>
    public static long TotalFor(int pLevel, int pBase, int pInflation, int pCorrection)
    {
        if (pLevel <= 1)
        {
            return 0;
        }

        long l = pLevel;
        return (l - 1) * (pBase + pCorrection) + (long)pInflation * l * (l - 1) / 2;
    }

    /// <summary>The level an experience total reaches, capped at a maximum.</summary>
    public static int LevelFor(
        long pExp, int pBase, int pInflation, int pCorrection, int pStart, int pMax)
    {
        var level = Math.Max(1, pStart);
        while (level < pMax && pExp >= TotalFor(level + 1, pBase, pInflation, pCorrection))
        {
            level++;
        }

        return level;
    }
}
