namespace Lucent.Layout;

/// <summary>Something a dragged window's edges snap to: another of Lucent's windows, or the usable part of the screen.</summary>
public readonly record struct SnapTarget(TileRect At, bool IsScreen);

/// <summary>
/// Separate windows: where a window dragged by its title bar snaps to, and how it's lined up once it's dropped, so it
/// ends flush with the windows it was put beside.
/// <list type="bullet">
/// <item>While it's dragged (<see cref="Offset"/>): an edge that can sit against the facing edge of a window it's
/// beside, or on the edge of the screen, snaps there first. Only when there's no such edge in reach does it snap to a
/// line that merely lines it up with another window (its top level with a neighbour's top, say). Taking whichever was
/// nearest left a window lined up with one neighbour and a few pixels short of the one it was dropped against.</item>
/// <item>Once it's dropped (<see cref="Settle"/>): a gap a little wider than snapping reaches closes (the window
/// moves); with one corner lined up and the other nearly, it stretches to line that one up too; and then any edge
/// still a sliver away from the window across from it, or from the matching edge of a window it's docked beside,
/// goes onto that line (the window is resized), as long as it's then over nothing and no smaller than its smallest.</item>
/// </list>
/// Shared by both apps' snappers, which work in their own units (pixels on Windows, points on the Mac), so every
/// distance here is in whatever units it's given. tools/LayoutCheck checks it.
/// </summary>
public static class WindowSnap
{
    /// <summary>
    /// How far to move a dragged window across and down so its edges snap. With the windows it carries (the player
    /// carries the windows docked to it), they snap as one: whichever of their edges is nearest a line.
    /// </summary>
    /// <param name="members">The dragged window where it would be with no snapping, then the windows it carries there.</param>
    /// <param name="targets">The other shown windows (not the carried ones), and the screen the window's on.</param>
    /// <param name="reach">How close an edge has to come before it snaps.</param>
    /// <param name="screens">
    /// With carried windows that may be on other screens: for each of <paramref name="members"/>, the usable part of
    /// the screen it's on itself (each snaps to its own screen's edges, never to another's), in place of a screen
    /// among <paramref name="targets"/>.
    /// </param>
    public static (double Dx, double Dy) Offset(IReadOnlyList<TileRect> members, IReadOnlyList<SnapTarget> targets, double reach,
        IReadOnlyList<TileRect?>? screens = null)
    {
        var dockX = reach + 1;
        var dockY = reach + 1;
        var lineX = reach + 1;
        var lineY = reach + 1;
        for (var member = 0; member < members.Count; member++)
        {
            var rect = members[member];
            var own = screens is not null && member < screens.Count && screens[member] is { } screen
                ? targets.Append(new SnapTarget(screen, true))
                : targets;
            foreach (var target in own)
            {
                var at = target.At;
                var nearY = rect.Top < at.Bottom + reach && at.Top < rect.Bottom + reach;
                var nearX = rect.Left < at.Right + reach && at.Left < rect.Right + reach;
                // Really beside it: by more than snapping could take away again (a corner that only just laps over a
                // window isn't docked under it).
                var besideY = rect.Top < at.Bottom - reach && at.Top < rect.Bottom - reach;
                var besideX = rect.Left < at.Right - reach && at.Left < rect.Right - reach;
                if (target.IsScreen)
                {
                    // Against the inside of the screen's edges, or lined up just outside them (the next screen along).
                    Consider(ref dockX, at.Left - rect.Left);
                    Consider(ref dockX, at.Right - rect.Right);
                    Consider(ref lineX, at.Left - rect.Right);
                    Consider(ref lineX, at.Right - rect.Left);
                    Consider(ref dockY, at.Top - rect.Top);
                    Consider(ref dockY, at.Bottom - rect.Bottom);
                    Consider(ref lineY, at.Top - rect.Bottom);
                    Consider(ref lineY, at.Bottom - rect.Top);
                    continue;
                }

                if (nearY)
                {
                    // Up against its side when the two really are side by side, else (corner to corner) just a line.
                    Consider(ref besideY ? ref dockX : ref lineX, at.Left - rect.Right);
                    Consider(ref besideY ? ref dockX : ref lineX, at.Right - rect.Left);
                    Consider(ref lineX, at.Left - rect.Left);
                    Consider(ref lineX, at.Right - rect.Right);
                }

                if (nearX)
                {
                    Consider(ref besideX ? ref dockY : ref lineY, at.Top - rect.Bottom);
                    Consider(ref besideX ? ref dockY : ref lineY, at.Bottom - rect.Top);
                    Consider(ref lineY, at.Top - rect.Top);
                    Consider(ref lineY, at.Bottom - rect.Bottom);
                }
            }
        }

        var dx = Math.Abs(dockX) <= reach ? dockX : Math.Abs(lineX) <= reach ? lineX : 0;
        var dy = Math.Abs(dockY) <= reach ? dockY : Math.Abs(lineY) <= reach ? lineY : 0;
        return (dx, dy);
    }

    private static void Consider(ref double best, double candidate)
    {
        if (Math.Abs(candidate) < Math.Abs(best))
        {
            best = candidate;
        }
    }

    /// <summary>
    /// Where a window that's just been dropped (dragged by its title bar, not carrying others) ends up: moved to close a
    /// gap beside it, then (if it can be resized) stretched or trimmed so its edges are on its neighbours' lines.
    /// </summary>
    /// <param name="rect">Where it was dropped.</param>
    /// <param name="others">The other shown windows.</param>
    /// <param name="resizable">It can be resized (not the player or the equalizer, which only move).</param>
    /// <param name="flush">Edges this close are the same edge.</param>
    /// <param name="snapReach">How close an edge has to be to a line to be put on it.</param>
    /// <param name="dropReach">How wide a gap beside it closes.</param>
    /// <param name="cornerReach">How far it stretches to line up its other corner, with one lined up.</param>
    public static TileRect Settle(TileRect rect, IReadOnlyList<TileRect> others, double minWidth, double minHeight, bool resizable,
        double flush, double snapReach, double dropReach, double cornerReach)
    {
        rect = CloseGap(rect, others, flush, dropReach);
        if (!resizable)
        {
            return rect;
        }

        rect = MatchCorners(rect, others, minWidth, minHeight, flush, cornerReach);
        return LineUp(rect, others, minWidth, minHeight, flush, snapReach);
    }

    /// <summary>
    /// Dropped a little way from another window (further than snapping reaches, but no further than
    /// <paramref name="reach"/>), it moves up against that one, so it docks instead of sitting a sliver away. Only
    /// where it'd then be over nothing, and not away from a window it's already against on its other side.
    /// </summary>
    public static TileRect CloseGap(TileRect rect, IReadOnlyList<TileRect> others, double flush, double reach)
    {
        var bestX = 0.0;
        var bestY = 0.0;
        var dockedX = false;
        var dockedY = false;
        foreach (var other in others)
        {
            var besideY = rect.Top < other.Bottom - flush && other.Top < rect.Bottom - flush;
            var besideX = rect.Left < other.Right - flush && other.Left < rect.Right - flush;
            if (besideY)
            {
                dockedX |= Math.Abs(other.Left - rect.Right) <= flush || Math.Abs(other.Right - rect.Left) <= flush;
                Gap(ref bestX, other.Left - rect.Right);
                Gap(ref bestX, other.Right - rect.Left);
            }

            if (besideX)
            {
                dockedY |= Math.Abs(other.Top - rect.Bottom) <= flush || Math.Abs(other.Bottom - rect.Top) <= flush;
                Gap(ref bestY, other.Top - rect.Bottom);
                Gap(ref bestY, other.Bottom - rect.Top);
            }
        }

        // Already against a window on one side, it isn't pulled off that one to close a gap on its other side.
        if (dockedX)
        {
            bestX = 0;
        }

        if (dockedY)
        {
            bestY = 0;
        }

        // A gap to the right (or below) is positive, one to the left (or above) negative: the nearest, inside the reach.
        void Gap(ref double best, double gap)
        {
            var facing = gap > 0 ? gap > flush : gap < -flush;
            if (facing && Math.Abs(gap) <= reach && (best == 0 || Math.Abs(gap) < Math.Abs(best)))
            {
                best = gap;
            }
        }

        foreach (var (dx, dy) in new[] { (bestX, bestY), (bestX, 0.0), (0.0, bestY) })
        {
            var moved = new TileRect(rect.Left + dx, rect.Top + dy, rect.Width, rect.Height);
            if (dx == 0 && dy == 0 || others.Any(other => Overlapping(moved, other, flush)))
            {
                continue;
            }

            return moved;
        }

        return rect;
    }

    /// <summary>
    /// Dropped beside others with one corner lined up and the other corner nearly lined up, it stretches so that one
    /// lines up too: beside the player and the queue, it takes the height of the two together. Not where that would
    /// put it over another window.
    /// </summary>
    public static TileRect MatchCorners(TileRect rect, IReadOnlyList<TileRect> others, double minWidth, double minHeight, double flush, double reach)
    {
        // The windows touching each side, taken together as one column or row.
        TileRect? Together(Func<TileRect, bool> touching)
        {
            var side = others.Where(touching).ToList();
            if (side.Count == 0)
            {
                return null;
            }

            var left = side.Min(other => other.Left);
            var top = side.Min(other => other.Top);
            return new TileRect(left, top, side.Max(other => other.Right) - left, side.Max(other => other.Bottom) - top);
        }

        bool Near(double gap) => Math.Abs(gap) > 0.5 && Math.Abs(gap) <= reach;

        // Stretched, it mustn't end up over a window it wasn't over: the column beside it can start higher than the
        // window over it ends.
        bool Clear(TileRect stretched) => !others.Any(other => Overlapping(stretched, other, flush) && !Overlapping(rect, other, flush));

        var top = rect.Top;
        var bottom = rect.Bottom;
        foreach (var column in new[]
                 {
                     Together(other => Math.Abs(other.Right - rect.Left) <= flush && other.Top < rect.Bottom && rect.Top < other.Bottom),
                     Together(other => Math.Abs(other.Left - rect.Right) <= flush && other.Top < rect.Bottom && rect.Top < other.Bottom),
                 })
        {
            if (column is not { } beside || top != rect.Top || bottom != rect.Bottom)
            {
                continue;
            }

            if ((Math.Abs(beside.Top - rect.Top) <= flush && Near(beside.Bottom - rect.Bottom) && beside.Bottom - rect.Top >= minHeight
                    || Math.Abs(beside.Bottom - rect.Bottom) <= flush && Near(beside.Top - rect.Top) && rect.Bottom - beside.Top >= minHeight)
                && Clear(new TileRect(rect.Left, beside.Top, rect.Width, beside.Bottom - beside.Top)))
            {
                top = beside.Top;
                bottom = beside.Bottom;
            }
        }

        var left = rect.Left;
        var right = rect.Right;
        foreach (var row in new[]
                 {
                     Together(other => Math.Abs(other.Bottom - rect.Top) <= flush && other.Left < rect.Right && rect.Left < other.Right),
                     Together(other => Math.Abs(other.Top - rect.Bottom) <= flush && other.Left < rect.Right && rect.Left < other.Right),
                 })
        {
            if (row is not { } over || left != rect.Left || right != rect.Right)
            {
                continue;
            }

            if ((Math.Abs(over.Left - rect.Left) <= flush && Near(over.Right - rect.Right) && over.Right - rect.Left >= minWidth
                    || Math.Abs(over.Right - rect.Right) <= flush && Near(over.Left - rect.Left) && rect.Right - over.Left >= minWidth)
                && Clear(new TileRect(over.Left, top, over.Right - over.Left, bottom - top)))
            {
                left = over.Left;
                right = over.Right;
            }
        }

        return new TileRect(left, top, right - left, bottom - top);
    }

    /// <summary>
    /// Each edge that isn't against a window already, and is a sliver (no more than <paramref name="reach"/>) from the
    /// facing edge of a window across from it, or from the matching edge of a window docked along one of its other
    /// sides, goes onto that line: the queue dropped under the equalizer a few pixels narrower than it takes its
    /// width, and ends where the window beside it ends. Not where it'd end up over a window, or under its smallest.
    /// </summary>
    public static TileRect LineUp(TileRect rect, IReadOnlyList<TileRect> others, double minWidth, double minHeight, double flush, double reach)
    {
        foreach (var side in new[] { EdgeSide.Left, EdgeSide.Right, EdgeSide.Top, EdgeSide.Bottom })
        {
            var opposite = EdgeDrag.Opposite(side);
            var edge = EdgeDrag.Edge(rect, side);
            var across = others.Where(other => Beside(rect, other, side, flush)).ToList();
            if (across.Any(other => Math.Abs(EdgeDrag.Edge(other, opposite) - edge) <= 0.5))
            {
                // Right against a window already.
                continue;
            }

            // The windows docked along the two sides that run into this one.
            var along = others.Where(other => Sides(side).Any(run =>
                Math.Abs(EdgeDrag.Edge(other, EdgeDrag.Opposite(run)) - EdgeDrag.Edge(rect, run)) <= flush && Beside(rect, other, run, flush))).ToList();
            // Up against the window across from it first, then level with one beside it.
            var lines = across.Select(other => EdgeDrag.Edge(other, opposite)).OrderBy(line => Math.Abs(line - edge))
                .Concat(along.Select(other => EdgeDrag.Edge(other, side)).OrderBy(line => Math.Abs(line - edge)))
                .Where(line => Math.Abs(line - edge) <= reach && Math.Abs(line - edge) > 0.5)
                .ToList();
            foreach (var line in lines)
            {
                var moved = EdgeDrag.With(rect, side, line);
                if (moved.Width < minWidth || moved.Height < minHeight
                    || others.Any(other => Overlapping(moved, other, flush) && !Overlapping(rect, other, flush)))
                {
                    continue;
                }

                rect = moved;
                break;
            }
        }

        return rect;
    }

    /// <summary>The two sides that meet this one at its corners.</summary>
    private static EdgeSide[] Sides(EdgeSide side) => side is EdgeSide.Left or EdgeSide.Right
        ? new[] { EdgeSide.Top, EdgeSide.Bottom }
        : new[] { EdgeSide.Left, EdgeSide.Right };

    /// <summary>True when the two overlap along the line of this side, by more than a sliver.</summary>
    private static bool Beside(TileRect a, TileRect b, EdgeSide side, double flush) => side is EdgeSide.Left or EdgeSide.Right
        ? a.Top < b.Bottom - flush && b.Top < a.Bottom - flush
        : a.Left < b.Right - flush && b.Left < a.Right - flush;

    /// <summary>True when the rectangles cover some of the same area, more than the slack allowed for edges that touch.</summary>
    public static bool Overlapping(TileRect a, TileRect b, double flush) =>
        a.Left < b.Right - flush && b.Left < a.Right - flush && a.Top < b.Bottom - flush && b.Top < a.Bottom - flush;
}
