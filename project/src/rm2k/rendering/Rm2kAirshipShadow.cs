using System;

namespace UniversalRPG.Rm2k.Rendering;

/// <summary>
/// The airship shadow of the RPG Maker 2000/2003 map screen.
/// </summary>
/// <remarks>
/// <para>
/// The shadow is not part of the airship sprite and not a generic drop shadow.
/// It is built from two 16 by 16 patches of the System graphic, side by side,
/// and drawn semi-transparent one level below the airship, and only while the
/// player is in the airship.
/// </para>
/// <para>
/// <strong>Provenance of the numbers.</strong> The patch positions
/// (<c>(128, 32)</c> and <c>(144, 32)</c>) are the layout of the original
/// System graphic, and the opacity of about 26 percent is the value the
/// EasyRPG project documents as looking right. Neither could be derived or
/// measured independently here, because the repository holds no original
/// System graphic or RPG_RT screenshot; they are therefore marked as taken
/// over from EasyRPG's documented behaviour (constants only, no code), and
/// should be re-measured against a real game when one is available.
/// </para>
/// </remarks>
public static class Rm2kAirshipShadow
{
    /// <summary>The System graphic patch count: two 16 by 16 cells side by side.</summary>
    public const int PatchCount = 2;

    /// <summary>One patch, <c>16x16</c> tiles, which is the <c>TILE_SIZE</c> square.</summary>
    public const int PatchSize = 16;

    /// <summary>The left edge of the first patch in the System graphic.</summary>
    public const int FirstPatchX = 128;

    /// <summary>The row the patches sit in.</summary>
    public const int PatchY = 32;

    /// <summary>
    /// The shadow opacity: 26 percent of 255, truncated to 66 (rounding up to
    /// 67 would make the shadow slightly darker than the reference).
    /// </summary>
    public const int Opacity255 = 66;

    /// <summary>The source rectangles of the two patches, in draw order.</summary>
    public static (int X, int Y, int Width, int Height) PatchFor(int pIndex)
    {
        if (pIndex < 0 || pIndex >= PatchCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pIndex), pIndex, $"An airship shadow has {PatchCount} patches.");
        }
        return (FirstPatchX + pIndex * PatchSize, PatchY, PatchSize, PatchSize);
    }

    /// <summary>
    /// The screen z the shadow is drawn at: one below the airship's, which puts
    /// the shadow behind the airship instead of in front of it.
    /// </summary>
    public static int ScreenZ(int pAirshipScreenZ)
    {
        return pAirshipScreenZ - 1;
    }

    /// <summary>
    /// Whether the shadow is drawn: only while the player is in the airship.
    /// </summary>
    public static bool IsVisible(bool pPlayerInAirship)
    {
        return pPlayerInAirship;
    }
}
