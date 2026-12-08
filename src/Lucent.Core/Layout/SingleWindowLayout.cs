namespace Lucent.Layout;

/// <summary>
/// Single window (U, or "Single window" on a right-click): Lucent's windows shown as panels inside one
/// window, with one title bar across the top. The panels are laid out the way Lucent full screen lays the
/// windows out (<see cref="FullScreenLayout"/>), in the part of the window under the title bar instead of
/// across a screen, so the tidy layouts and swaps work the same. Locks don't apply inside the window.
/// Shared by both apps; tools/LayoutCheck checks it.
/// </summary>
public static class SingleWindowLayout
{
    /// <summary>The narrowest and shortest the window's body is ever made, whatever's open.</summary>
    public const double SmallestSide = 200;

    /// <summary>The most the window's body is searched up to for a size that fits every panel.</summary>
    private const double LargestSide = 8000;

    /// <summary>The step the smallest size is found to.</summary>
    private const double Step = 8;

    /// <summary>
    /// Lays the panels out in a body <paramref name="width"/> by <paramref name="height"/>, its top left
    /// corner at 0, 0, keeping the swaps made by dragging one panel onto another. Panels that don't fit at
    /// their smallest are left out until the window's big enough.
    /// </summary>
    public static TileResult Arrange(double width, double height, IReadOnlyList<TileWindow> panels, TileStyle style,
        IReadOnlyList<List<string>> swaps)
    {
        var free = Unlocked(panels);
        var result = FullScreenLayout.Arrange(new TileRect(0, 0, width, height), free, style);
        WindowSwap.Apply(result, free, swaps);
        return result;
    }

    /// <summary>
    /// The panels that size themselves (the player and the equalizer) stretched sideways over any empty space beside
    /// them, up to the next panel or the body's edge, so there's never an empty block beside them: with just the queue
    /// or the library under the player, the player (and the equalizer under it) run the whole width of a body
    /// <paramref name="width"/> wide, flush with the panels under them. <see cref="Arrange"/> lays them out at their own
    /// width; this is applied to what it gives (after any lines moved by hand), and each panel stretches its insides to match.
    /// </summary>
    public static TileResult Stretched(TileResult result, double width, IReadOnlyList<TileWindow> panels)
    {
        var stretched = new TileResult();
        foreach (var (key, at) in result.Places)
        {
            stretched.Places[key] = at;
        }

        stretched.LeftOut.AddRange(result.LeftOut);
        // From the top down, so the equalizer under the player follows it across.
        foreach (var panel in panels.Where(panel => panel.FixedSize && result.Places.ContainsKey(panel.Key))
                     .OrderBy(panel => result.Places[panel.Key].Top).ThenBy(panel => panel.Kind))
        {
            var place = stretched.Places[panel.Key];
            var beside = stretched.Places.Where(entry => entry.Key != panel.Key
                    && Math.Min(entry.Value.Bottom, place.Bottom) - Math.Max(entry.Value.Top, place.Top) > 1)
                .Select(entry => entry.Value).ToList();
            var left = beside.Where(other => other.Right <= place.Left + 1).Select(other => other.Right).DefaultIfEmpty(0).Max();
            var right = beside.Where(other => other.Left >= place.Right - 1).Select(other => other.Left).DefaultIfEmpty(width).Min();
            if (left < place.Left - 0.5 || right > place.Right + 0.5)
            {
                stretched.Places[panel.Key] = place with { Left = Math.Min(left, place.Left), Width = Math.Max(right, place.Right) - Math.Min(left, place.Left) };
            }
        }

        return stretched;
    }

    /// <summary>
    /// The panels as they'd be with the player <paramref name="by"/> times its size (the line under it dragged), as the
    /// apps lay it out: as wide as that makes it, its height measured again and rounded up (from
    /// <paramref name="height"/>, its height now before it was rounded up, or its panel's if that isn't known), and an
    /// equalizer that's laid out to the player's width as wide as it again.
    /// </summary>
    public static List<TileWindow> WithPlayerSized(IReadOnlyList<TileWindow> panels, double by, double height = 0)
    {
        var player = panels.FirstOrDefault(panel => panel.Kind == TileKind.Player);
        if (player is null)
        {
            return panels.ToList();
        }

        var (wide, tall) = (player.Width * by, Math.Ceiling((height > 0 ? height : player.Height) * by - 0.0001));
        return panels.Select(panel => panel == player
                ? panel with { MinWidth = wide, MinHeight = tall, Width = wide, Height = tall }
            : panel is { Kind: TileKind.Equalizer, FixedSize: true } && Math.Abs(panel.Width - player.Width) < 1
                ? panel with { MinWidth = panel.MinWidth * by, Width = panel.Width * by }
            : panel).ToList();
    }

    /// <summary>
    /// How much bigger the player can be made in a body <paramref name="width"/> by <paramref name="height"/>, by the
    /// line under it dragged down: the most times its size now, from 1 (no bigger) to <paramref name="most"/>, up to
    /// which every panel that's shown still fits and the same panels are still under the player in its column, so
    /// nothing goes out of sight or jumps to another part of the window as it grows. It's tried a step at a time from
    /// the size it is, as the layouts can come out differently from one size to the next. Each size has to fit as the
    /// apps would lay it out (<see cref="WithPlayerSized"/>, with <paramref name="playerHeight"/>), and with a point
    /// to spare, as measuring it again can come out a point over. With <paramref name="titleBar"/> (the single window's
    /// title bar's height) and <paramref name="sizeNow"/> (how many times its usual size the player is now), it also
    /// has to fit with the room the player's own title bar takes once it's a window again, which is that many times
    /// taller (see <see cref="RoomForPlayer"/>), so the windows under it still have it to give when single window ends.
    /// With <paramref name="keepsWindow"/>, the window's smallest size with the player that big (<see cref="Smallest"/>,
    /// which rounds up) is still no bigger than the body, so making the player bigger never makes the window bigger
    /// (filling a small screen, it would be pushed past the screen's edge). Asking only whether it can grow at all
    /// (<paramref name="most"/> just over 1) can leave that out, as it takes a search of its own.
    /// </summary>
    public static double RoomToGrow(double width, double height, IReadOnlyList<TileWindow> panels, TileStyle style,
        IReadOnlyList<List<string>> swaps, double most, double titleBar = 0, double sizeNow = 1, double playerHeight = 0,
        bool keepsWindow = true)
    {
        var player = panels.FirstOrDefault(panel => panel.Kind == TileKind.Player);
        var now = Arrange(width, height, panels, style, swaps);
        if (player is null || most <= 1 || !now.Places.ContainsKey(player.Key))
        {
            return 1;
        }

        var under = Under(now.Places, player.Key);
        var body = new TileRect(0, 0, width, height);
        bool Fits(double by)
        {
            var sized = WithPlayerSized(panels, by, playerHeight);
            var own = Math.Max(0, titleBar * (sizeNow * by - 1));
            foreach (var spare in own > 0 ? new[] { 0, 1, 1 + own } : new[] { 0.0, 1 })
            {
                var tried = spare == 0 ? sized : sized.Select(panel => panel.Kind == TileKind.Player
                    ? panel with { MinHeight = panel.MinHeight + spare, Height = panel.Height + spare } : panel).ToList();
                // The layouts place the player at its own size however big it is, so it has to be inside the body too.
                var grown = Arrange(width, height, tried, style, swaps);
                if (grown.LeftOut.Except(now.LeftOut).Any() || !grown.Places.Values.All(place => place.IsInside(body))
                    || !Under(grown.Places, player.Key).SequenceEqual(under))
                {
                    return false;
                }
            }

            return true;
        }

        // Up from its size now a twentieth at a time, to the first size that doesn't fit; then the gap between that and
        // the last that did is halved until it's a thousandth wide.
        var (low, high) = (1.0, most);
        while (low < most)
        {
            var next = Math.Min(most, low + 0.05);
            if (!Fits(next))
            {
                high = next;
                break;
            }

            low = next;
        }

        while (low < most && high - low > 0.001)
        {
            var middle = (low + high) / 2;
            if (Fits(middle))
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        bool KeepsWindow(double by)
        {
            var (smallestWidth, smallestHeight) = Smallest(WithPlayerSized(panels, by, playerHeight), style);
            return smallestWidth <= width + 0.5 && smallestHeight <= height + 0.5;
        }

        if (!keepsWindow || low <= 1 || KeepsWindow(low))
        {
            return low;
        }

        // The window's smallest size comes out a few points over the body: back down to the biggest that keeps it inside.
        var (kept, over) = (1.0, low);
        for (var tries = 0; tries < 8; tries++)
        {
            var middle = (kept + over) / 2;
            if (KeepsWindow(middle))
            {
                kept = middle;
            }
            else
            {
                over = middle;
            }
        }

        return kept;
    }

    /// <summary>
    /// As single window ends, the player's window is <paramref name="taller"/> than its panel was: its title bar is part
    /// of it as a window and scales with it, where the single window's own title bar doesn't. Every window that rests on
    /// the player's bottom edge, or on one that does, makes room: the ones on top move down by as much, and the lowest
    /// that can give up the height do (down to <paramref name="smallestHeight"/>, then the ones above them), so they
    /// still end where they did. What they can't give up (the equalizer sizes itself), they end lower by, and the windows
    /// beside them that then end higher (they ended level with them, or a little lower) run down to meet them, so the
    /// block still ends flush. Windows side by
    /// side keep the edges they share: every edge at the same height moves by the same amount. Changes
    /// <paramref name="places"/>, the windows' places.
    /// </summary>
    public static void RoomForPlayer<T>(IDictionary<T, TileRect> places, T player, double taller, Func<T, double> smallestHeight)
        where T : notnull
    {
        if (taller < 0.5 || !places.TryGetValue(player, out var top))
        {
            return;
        }

        static bool RestsOn(TileRect lower, TileRect upper) => Math.Abs(lower.Top - upper.Bottom) < 2
            && Math.Min(lower.Right, upper.Right) - Math.Max(lower.Left, upper.Left) > 2;
        var were = places.ToDictionary(entry => entry.Key, entry => entry.Value);
        var under = new List<T>();
        var above = new List<TileRect> { top };
        while (were.Where(entry => !entry.Key.Equals(player) && !under.Contains(entry.Key) && above.Any(upper => RestsOn(entry.Value, upper)))
                   .Select(entry => entry.Key).ToList() is { Count: > 0 } next)
        {
            under.AddRange(next);
            above.AddRange(next.Select(key => were[key]));
        }

        // The heights their edges are at, from the player's bottom down.
        var levels = new List<double> { top.Bottom };
        foreach (var edge in under.SelectMany(key => new[] { were[key].Top, were[key].Bottom }).Order())
        {
            if (edge - levels[^1] >= 2)
            {
                levels.Add(edge);
            }
        }

        int LevelOf(double edge) => Enumerable.Range(0, levels.Count).MinBy(index => Math.Abs(levels[index] - edge));

        // From the bottom up, the band between two levels gives up what every window across it can spare. How far each
        // level then moves down: the player's bottom by all of it, each one under a band by that much less.
        var spare = under.ToDictionary(key => key, key => Math.Max(0, were[key].Height - smallestHeight(key)));
        var given = new double[levels.Count];
        var left = taller;
        for (var band = levels.Count - 1; band >= 1 && left > 0.01; band--)
        {
            var across = under.Where(key => were[key].Top < levels[band - 1] + 2 && were[key].Bottom > levels[band] - 2).ToList();
            var give = Math.Min(left, Math.Min(levels[band] - levels[band - 1], across.Count == 0 ? double.PositiveInfinity : across.Min(key => spare[key])));
            across.ForEach(key => spare[key] -= give);
            given[band] = give;
            left -= give;
        }

        var moves = new double[levels.Count];
        moves[0] = taller;
        for (var level = 1; level < levels.Count; level++)
        {
            moves[level] = moves[level - 1] - given[level];
        }

        places[player] = top with { Height = top.Height + taller };
        foreach (var key in under)
        {
            var (down, end) = (moves[LevelOf(were[key].Top)], moves[LevelOf(were[key].Bottom)]);
            places[key] = were[key] with { Top = were[key].Top + down, Height = were[key].Height + end - down };
        }

        // A window beside them that rests on one of them (a wide one under both the player and the visuals) runs down to
        // meet it. One along the bottom (nothing under it) that ended level with them or lower, but not as low as they
        // end now (their column stopped a little short of it), runs down to where they end, so none of them hangs below it.
        var (ended, ends) = (levels[^1], levels[^1] + moves[^1]);
        foreach (var (key, was) in were)
        {
            if (key.Equals(player) || under.Contains(key))
            {
                continue;
            }

            var grow = under.Any(lower => RestsOn(were[lower], was)) ? moves[LevelOf(was.Bottom)]
                : was.Bottom > ended - 2 && !were.Any(entry => !entry.Key.Equals(key) && RestsOn(entry.Value, was)) ? ends - was.Bottom
                : 0;
            if (grow > 0.5)
            {
                places[key] = was with { Height = was.Height + grow };
            }
        }
    }

    /// <summary>The panels stacked under <paramref name="key"/> (the player) in its column, from the top down.</summary>
    public static List<string> Under(IReadOnlyDictionary<string, TileRect> places, string key)
    {
        var under = new List<string>();
        if (!places.TryGetValue(key, out var top))
        {
            return under;
        }

        var bottom = top.Bottom;
        while (true)
        {
            var next = places.Where(entry => entry.Key != key && !under.Contains(entry.Key) && Math.Abs(entry.Value.Top - bottom) < 1
                && Math.Min(entry.Value.Right, top.Right) - Math.Max(entry.Value.Left, top.Left) > 1).Select(entry => entry.Key).FirstOrDefault();
            if (next is null)
            {
                return under;
            }

            under.Add(next);
            bottom = places[next].Bottom;
        }
    }

    /// <summary>
    /// Tidy layout (Shift+D) in the single window: the next tidy layout that moves something, as
    /// <see cref="FullScreenLayout.Tidy"/> does across a screen.
    /// </summary>
    public static (TileStyle Style, TileResult Result) Tidy(double width, double height, IReadOnlyList<TileWindow> panels,
        IReadOnlyDictionary<string, TileRect> now, TileStyle current) =>
        FullScreenLayout.Tidy(new TileRect(0, 0, width, height), Unlocked(panels), now, current);

    /// <summary>True when every panel fits a body this size.</summary>
    public static bool Fits(double width, double height, IReadOnlyList<TileWindow> panels, TileStyle style) =>
        FullScreenLayout.Arrange(new TileRect(0, 0, width, height), Unlocked(panels), style).LeftOut.Count == 0;

    /// <summary>
    /// The window's body's smallest width and height: narrower than the width, nothing fits however tall the
    /// window is, and shorter than the height, nothing fits however wide. (At both at once some panels can
    /// still be left out; <see cref="Grown"/> gives a size that fits them all.)
    /// </summary>
    public static (double Width, double Height) Smallest(IReadOnlyList<TileWindow> panels, TileStyle style)
    {
        if (panels.Count == 0)
        {
            return (SmallestSide, SmallestSide);
        }

        var free = Unlocked(panels);
        var width = Search(Math.Max(SmallestSide, free.Max(panel => panel.MinWidth)), size => Fits(size, LargestSide, free, style));
        var height = Search(Math.Max(SmallestSide, free.Max(panel => panel.MinHeight)), size => Fits(LargestSide, size, free, style));
        return (width, height);
    }

    /// <summary>
    /// A body at least <paramref name="width"/> by <paramref name="height"/> that every panel fits, grown a
    /// little at a time (taller first, as full screen's compact block does) but never past
    /// <paramref name="most"/>. If nothing up to that fits them all, it's <paramref name="most"/> (or the size
    /// asked for, if that's already bigger), and the panels that don't fit are left out.
    /// </summary>
    public static (double Width, double Height) Grown(double width, double height, IReadOnlyList<TileWindow> panels,
        TileStyle style, (double Width, double Height) most)
    {
        var free = Unlocked(panels);
        var (smallestWidth, smallestHeight) = Smallest(free, style);
        width = Math.Max(width, smallestWidth);
        height = Math.Max(height, smallestHeight);
        if (Fits(width, height, free, style))
        {
            return (width, height);
        }

        foreach (var (wider, taller) in new[] { (1.0, 1.1), (1.0, 1.25), (1.1, 1.25), (1.1, 1.5), (1.25, 1.5), (1.25, 2.0), (1.5, 2.0), (2.0, 2.0) })
        {
            var tryWidth = Math.Min(Math.Max(width, most.Width), width * wider);
            var tryHeight = Math.Min(Math.Max(height, most.Height), height * taller);
            if (Fits(tryWidth, tryHeight, free, style))
            {
                return (tryWidth, tryHeight);
            }
        }

        return (Math.Max(width, most.Width), Math.Max(height, most.Height));
    }

    /// <summary>
    /// A classic skin's column (its player, equalizer, and playlist, one under the other) grown to fit them all: no
    /// wider, as they're pictures that don't stretch, and as tall as they are together, the playlist no shorter than
    /// its skin's smallest at the column's width (116 at 275, twice that at double size).
    /// </summary>
    public static (double Width, double Height) ColumnGrown(double width, double height, IReadOnlyList<TileWindow> panels)
    {
        var playlist = ClassicSkins.ClassicPlaylistFrame.MinHeight * width / ClassicSkins.ClassicPlaylistFrame.MinWidth;
        return (width, Math.Max(height, panels.Sum(panel => panel.FixedSize ? panel.Height : Math.Max(panel.Height, playlist))));
    }

    /// <summary>
    /// Where the window goes as single window is switched on: around the windows that are open now (their
    /// outer edges, <paramref name="windows"/>), kept on the screen. The body is that less the title bar.
    /// </summary>
    public static TileRect Around(IReadOnlyCollection<TileRect> windows, TileRect screen)
    {
        if (windows.Count == 0)
        {
            return screen;
        }

        var left = windows.Min(rect => rect.Left);
        var top = windows.Min(rect => rect.Top);
        var bounds = new TileRect(left, top, windows.Max(rect => rect.Right) - left, windows.Max(rect => rect.Bottom) - top);
        return OnScreen(bounds, screen);
    }

    /// <summary>The rectangle no bigger than the screen, moved as little as it takes to be on it.</summary>
    public static TileRect OnScreen(TileRect rect, TileRect screen)
    {
        var width = Math.Min(rect.Width, screen.Width);
        var height = Math.Min(rect.Height, screen.Height);
        return new TileRect(
            Math.Max(screen.Left, Math.Min(rect.Left, screen.Right - width)),
            Math.Max(screen.Top, Math.Min(rect.Top, screen.Bottom - height)),
            width, height);
    }

    private static List<TileWindow> Unlocked(IReadOnlyList<TileWindow> panels) =>
        panels.Select(panel => panel.LockedAt is null ? panel : panel with { LockedAt = null }).ToList();

    /// <summary>The smallest size from <paramref name="from"/> up (to <see cref="Step"/>) that <paramref name="fits"/>, or the largest searched.</summary>
    private static double Search(double from, Func<double, bool> fits)
    {
        if (fits(from))
        {
            return from;
        }

        if (!fits(LargestSide))
        {
            return LargestSide;
        }

        // Fits at the top and not at the bottom: halve the gap until it's a step wide.
        var low = from;
        var high = LargestSide;
        while (high - low > Step)
        {
            var middle = (low + high) / 2;
            if (fits(middle))
            {
                high = middle;
            }
            else
            {
                low = middle;
            }
        }

        return Math.Ceiling(high);
    }
}
