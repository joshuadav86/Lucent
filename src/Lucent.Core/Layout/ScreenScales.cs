namespace Lucent.Layout;

/// <summary>One screen: where it is on the desktop in pixels, and its scaling (1.75 at 175%).</summary>
public readonly record struct ScaledScreen(TileRect Pixels, double Scale)
{
    /// <summary>The screen in its own units (its pixels over its scaling), which is what a window on it is placed and sized in.</summary>
    public TileRect Units => new(Pixels.Left / Scale, Pixels.Top / Scale, Pixels.Width / Scale, Pixels.Height / Scale);
}

/// <summary>
/// Window places on a desktop whose screens don't all have the same scaling. Windows gives each screen its own
/// units there (a window's place is its pixels over its screen's scaling), so the same numbers can mean a spot
/// on two screens, and a place only says where a window is together with the scaling it was measured at.
/// With one scaling everywhere there's one set of units, and none of this changes anything.
/// </summary>
public static class ScreenScales
{
    /// <summary>True when the screens don't all have the same scaling.</summary>
    public static bool Differ(IReadOnlyList<ScaledScreen> screens) =>
        screens.Count > 1 && screens.Any(screen => !Same(screen.Scale, screens[0].Scale));

    public static bool Same(double scale, double other) => Math.Abs(scale - other) < 0.005;

    /// <summary>
    /// The scaling a place is measured at: that of the screen it's on. Where it could be on screens with different
    /// scalings, the first scaling of <paramref name="likely"/> (the one it was saved with, then its window's now,
    /// say; zeroes are skipped) with a screen that has enough of it to grab wins; otherwise the screen with the most
    /// of it does. Zero when it's on no screen at all.
    /// </summary>
    public static double ScaleOf(IReadOnlyList<ScaledScreen> screens, TileRect place, params double[] likely)
    {
        foreach (var scale in likely.Where(scale => scale > 0))
        {
            if (screens.Any(screen => Same(screen.Scale, scale) && Shared(screen.Units, place) is { Width: >= 100, Height: >= 40 }))
            {
                return scale;
            }
        }

        var best = 0.0;
        var most = 0.0;
        foreach (var screen in screens)
        {
            var area = Shared(screen.Units, place).Area;
            if (area > most + 0.5)
            {
                most = area;
                best = screen.Scale;
            }
        }

        return best;
    }

    /// <summary>
    /// Where a place kept by a Lucent that drew every screen at one scaling (<paramref name="shared"/>, the main
    /// screen's) is in each screen's own units, and the scaling it's measured at from here on. Windows showed that
    /// Lucent every screen from its own corner, at its size in the shared scaling, so a place on a screen with
    /// another scaling moves; its size doesn't change. Null when it's on no screen, or needs no change.
    /// </summary>
    public static (double Left, double Top, double Scale)? FromSharedScale(IReadOnlyList<ScaledScreen> screens, double shared, TileRect place)
    {
        if (shared <= 0)
        {
            return null;
        }

        // The screen with the most of it. Where two had as much (that Lucent's screens could lie over each other too),
        // one at the shared scaling wins: a place on it doesn't move.
        ScaledScreen? on = null;
        var most = 0.0;
        foreach (var screen in screens)
        {
            var area = Shared(AtSharedScale(screen, shared), place).Area;
            if (area > most + 0.5 || area > 0.5 && area > most - 0.5 && on is { } tied && !Same(tied.Scale, shared) && Same(screen.Scale, shared))
            {
                most = Math.Max(most, area);
                on = screen;
            }
        }

        if (on is not { } found)
        {
            return null;
        }

        // The screen's corner stays where it is; what's on it is as far from that corner in the screen's own units.
        var seen = AtSharedScale(found, shared);
        return (found.Pixels.Left / found.Scale + (place.Left - seen.Left), found.Pixels.Top / found.Scale + (place.Top - seen.Top), found.Scale);
    }

    /// <summary>A screen as the one-scaling Lucent saw it, in that Lucent's units: at its own corner, its size in its own units.</summary>
    private static TileRect AtSharedScale(ScaledScreen screen, double shared) =>
        new(screen.Pixels.Left / shared, screen.Pixels.Top / shared, screen.Pixels.Width / screen.Scale, screen.Pixels.Height / screen.Scale);

    private static TileRect Shared(TileRect a, TileRect b)
    {
        var left = Math.Max(a.Left, b.Left);
        var top = Math.Max(a.Top, b.Top);
        return new TileRect(left, top, Math.Max(0, Math.Min(a.Right, b.Right) - left), Math.Max(0, Math.Min(a.Bottom, b.Bottom) - top));
    }
}
