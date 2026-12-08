namespace Lucent.Layout;

/// <summary>One of the windows docked in the player's block now, for <see cref="DockedBlock"/>.</summary>
/// <param name="Key">What the app knows it by, e.g. "Queue".</param>
/// <param name="At">Where it is on the screen.</param>
/// <param name="FixedSize">It sizes itself (the player and the equalizer): it only ever moves.</param>
public sealed record DockedWindow(string Key, TileKind Kind, TileRect At, double MinWidth, double MinHeight, bool FixedSize = false);

/// <summary>
/// Separate windows: where a window goes as it opens, so it's always attached to the player's block (the player and
/// the windows docked to it) with its edges in line with its neighbours', never floating beside them, hanging past
/// them, or over one of them. The windows that are open stay where they are unless one has to make room:
/// <list type="bullet">
/// <item>A gap in the block (a corner no window fills) is filled first, whole, so the block is one clean rectangle again.</item>
/// <item>Otherwise the window takes its usual place: the equalizer right under the player (what's under the player
/// moves down, and the lowest window there gives up the height); the queue under the player's column; the library down
/// the block's left side; the visuals down its right; the artwork under the library, or under the player's column; the
/// analyzer and the video under the visuals, which give up some of their height (or beside a window that's already
/// there, sharing its row).</item>
/// <item>When that makes the block taller, the windows that ended at its old bottom run down to the new one, and near
/// the edge of the screen the block moves over to make room (as far as the screen allows), then the window opens narrower
/// or shorter, down to its smallest.</item>
/// </list>
/// Windows that aren't part of the block (left on their own, or locked) are never moved, and nothing is put over them.
/// <see cref="Close"/> is the other way round: the neighbours a window took its room from take it back, and the
/// windows that were docked through it move over to the block.
/// Shared by both apps so they dock the same; tools/LayoutCheck checks it.
/// </summary>
public static class DockedBlock
{
    /// <summary>Edges this close are the same edge (window places are rounded to whole pixels, which at 175% aren't whole units).</summary>
    private const double Near = 2;

    /// <summary>A window that gives up some of its height to one opening under it keeps at least this much of it.</summary>
    private const double HostKeeps = 0.6;

    /// <summary>A window that shares its row with one opening beside it keeps at least this much of its width.</summary>
    private const double RowHostKeeps = 0.5;

    /// <summary>
    /// Where <paramref name="opening"/> goes, and where any window of the <paramref name="block"/> that has to move or
    /// change size for it goes (windows that stay as they are aren't in the result). If there's nowhere it fits
    /// against the block on this screen, it's left out and nothing moves.
    /// </summary>
    /// <param name="screen">The usable part of the screen the player is on.</param>
    /// <param name="block">The player and the unlocked windows docked to it, as they are now.</param>
    /// <param name="apart">Every other window that's shown: nothing is put over these, and they don't move.</param>
    /// <param name="opening">The window that's opening: its smallest size, and the size it would like (the size it was last).</param>
    /// <param name="canMove">The block can move to make room at the edge of the screen (the player isn't locked).</param>
    public static TileResult Open(TileRect screen, IReadOnlyList<DockedWindow> block, IReadOnlyList<TileRect> apart,
        TileWindow opening, bool canMove = true)
    {
        var result = new TileResult();
        var player = block.FirstOrDefault(window => window.Kind == TileKind.Player);
        if (player is null || block.Any(window => window.Key == opening.Key))
        {
            result.LeftOut.Add(opening.Key);
            return result;
        }

        var state = new State(screen, block, apart, opening, player, canMove);
        foreach (var candidate in state.Candidates())
        {
            if (candidate is null || state.Settled(candidate) is not { } settled)
            {
                continue;
            }

            foreach (var (key, place) in settled)
            {
                if (key == opening.Key || !Same(place, state.At[key]))
                {
                    result.Places[key] = place;
                }
            }

            return result;
        }

        if (opening.Kind == TileKind.Equalizer && UnderPlayerAfresh(screen, block, apart, opening, player, canMove) is { } afresh)
        {
            return afresh;
        }

        result.LeftOut.Add(opening.Key);
        return result;
    }

    /// <summary>
    /// The equalizer has no room under the player even with the windows there at their smallest (a short screen, with
    /// two or three windows already under the player): it still goes right under the player, and the windows that were
    /// under the player dock again round the two of them, one at a time from the top, as if each had just opened. Null
    /// if one of them then has nowhere to go, or the equalizer doesn't fit under the player at all.
    /// </summary>
    private static TileResult? UnderPlayerAfresh(TileRect screen, IReadOnlyList<DockedWindow> block, IReadOnlyList<TileRect> apart,
        TileWindow opening, DockedWindow player, bool canMove)
    {
        var under = new List<DockedWindow>();
        var above = new List<TileRect> { player.At };
        while (block.Where(window => window != player && !under.Contains(window)
                       && above.Any(upper => Math.Abs(window.At.Top - upper.Bottom) < Near && Spans(window.At, upper) > Near)).ToList() is { Count: > 0 } next)
        {
            under.AddRange(next);
            above.AddRange(next.Select(window => window.At));
        }

        if (under.Count == 0 || under.Any(window => window.FixedSize))
        {
            return null;
        }

        // What's left once they're out of the way has to hold together: the windows that were docked through them go too.
        var kept = new List<DockedWindow> { player };
        var rest = block.Where(window => window != player && !under.Contains(window)).ToList();
        for (var index = 0; index < kept.Count; index++)
        {
            foreach (var window in rest.Where(window => Touches(kept[index].At, window.At)).ToList())
            {
                kept.Add(window);
                rest.Remove(window);
            }
        }

        if (rest.Any(window => window.FixedSize))
        {
            return null;
        }

        var again = under.Concat(rest).OrderBy(window => window.At.Top).ThenBy(window => window.At.Left).ToList();
        var first = Open(screen, kept, apart, opening, canMove);
        if (first.LeftOut.Count > 0)
        {
            return null;
        }

        var now = kept.Select(window => first.Places.TryGetValue(window.Key, out var moved) ? window with { At = moved } : window)
            .Append(new DockedWindow(opening.Key, opening.Kind, first.Places[opening.Key], opening.Width, opening.Height, FixedSize: true)).ToList();
        foreach (var window in again)
        {
            var opened = Open(screen, now, apart, new TileWindow(window.Key, window.Kind, window.MinWidth, window.MinHeight, window.At.Width, window.At.Height), canMove);
            if (opened.LeftOut.Count > 0)
            {
                return null;
            }

            now = now.Select(other => opened.Places.TryGetValue(other.Key, out var moved) ? other with { At = moved } : other)
                .Append(window with { At = opened.Places[window.Key] }).ToList();
        }

        // The player and the equalizer may now stop short of the block's bottom with nothing to go under them: the windows
        // beside them come up to end where they do, as far as they can.
        var places = now.ToDictionary(window => window.Key, window => window.At);
        var equalizerAt = places[opening.Key];
        var bottom = places.Values.Max(place => place.Bottom);
        if (bottom > equalizerAt.Bottom + 0.5 && !places.Values.Any(place => Math.Abs(place.Top - equalizerAt.Bottom) < Near && Spans(place, equalizerAt) > Near)
            && MoveBottom(places, now.ToDictionary(window => window.Key, window => window), bottom, equalizerAt.Bottom, equalizerAt))
        {
            now = now.Select(window => window with { At = places[window.Key] }).ToList();
        }

        var result = new TileResult();
        foreach (var window in now)
        {
            var was = block.FirstOrDefault(other => other.Key == window.Key);
            if (was is null || !Same(was.At, window.At))
            {
                result.Places[window.Key] = window.At;
            }
        }

        return result;
    }

    private static bool Touches(TileRect a, TileRect b) =>
        SpansDown(a, b) > Near && (Math.Abs(a.Right - b.Left) < Near || Math.Abs(b.Right - a.Left) < Near)
        || Spans(a, b) > Near && (Math.Abs(a.Bottom - b.Top) < Near || Math.Abs(b.Bottom - a.Top) < Near);

    /// <summary>
    /// As a docked window closes, the windows of the <paramref name="block"/> that take up the room it leaves, and where
    /// they go, so the block stays one clean rectangle with every window still joined to it:
    /// <list type="bullet">
    /// <item>A whole side of the block (the library down its left, say), or a strip right across it: nothing changes
    /// size. The block is a clean rectangle without it, once any windows on the far side of it from the player have
    /// moved over to close the space.</item>
    /// <item>Otherwise the window over it that's just as wide grows down over it (the one it took its height from as it
    /// opened), or else the one beside it that's just as tall, or the one under it; or else the windows along one whole
    /// edge of it, when together they're exactly as long as that edge (two side by side under the visuals, say), each
    /// growing over its own part.</item>
    /// <item>If it was alone down one side of the block but for windows that run on past it under or over it (a window
    /// right across the block's bottom, say), they draw back to where it ended, and the block's that much narrower.</item>
    /// <item>If none can and it was the bottom of its column (the queue under the equalizer, say), the windows beside the
    /// column that ended where it did end where the column does now: in a stack, the windows share the change by
    /// their heights (each down to its smallest), as when the column's bottom moves for any other reason. If they
    /// can't all give up that much, they stay as they are rather than be squeezed to their smallest and still not end
    /// level: the space is the first place the next window to open goes. A window right under the player is the
    /// exception: with nothing left under the player there's no column to end level with, and the windows beside it
    /// would be squeezed to strips, so they keep their size.</item>
    /// <item>A space that's boxed in (on each side of it there's nothing, a window that sizes itself, or one that runs
    /// on past its corner) stays free the same way.</item>
    /// <item>Windows that were joined to the block only through the one that closed move straight over to the block, as
    /// they are, until they touch it: the nearest first, so none is put over another, and one with no straight way over
    /// (the block's past its corner) by way of the corner the closed window left.</item>
    /// </list>
    /// </summary>
    /// <param name="block">The player and the unlocked windows docked to it, the closing one among them.</param>
    /// <param name="closing">The key of the window that's closing.</param>
    /// <param name="apart">Every other window that's shown: nothing grows or moves over these.</param>
    public static Dictionary<string, TileRect> Close(IReadOnlyList<DockedWindow> block, string closing, IReadOnlyList<TileRect> apart)
    {
        var gone = block.FirstOrDefault(window => window.Key == closing);
        if (gone is null || gone.Kind == TileKind.Player)
        {
            return new();
        }

        var rest = block.Where(window => window.Key != closing).ToList();
        var changes = Filled(block, gone, rest, apart);
        var after = rest.Select(window => changes.TryGetValue(window.Key, out var place) ? window with { At = place } : window).ToList();
        Rejoin(after, apart, changes, gone.At);
        return changes;
    }

    /// <summary>The windows that grow, or come up, into the room <paramref name="gone"/> leaves, for <see cref="Close"/>.</summary>
    private static Dictionary<string, TileRect> Filled(IReadOnlyList<DockedWindow> block, DockedWindow gone, List<DockedWindow> rest, IReadOnlyList<TileRect> apart)
    {
        var changes = new Dictionary<string, TileRect>();
        var hole = gone.At;
        var (blockLeft, blockTop) = (block.Min(window => window.At.Left), block.Min(window => window.At.Top));
        var (blockRight, bottom) = (block.Max(window => window.At.Right), block.Max(window => window.At.Bottom));
        if (Math.Abs(hole.Top - blockTop) < Near && Math.Abs(hole.Bottom - bottom) < Near
            || Math.Abs(hole.Left - blockLeft) < Near && Math.Abs(hole.Right - blockRight) < Near)
        {
            return changes;
        }

        // The windows against one edge of it, if none sizes itself or runs past the edge's ends and together they're as long as it.
        List<DockedWindow> Along(Func<TileRect, bool> against, Func<TileRect, (double From, double To)> span, double from, double to)
        {
            var along = rest.Where(window => against(window.At) && Math.Min(span(window.At).To, to) - Math.Max(span(window.At).From, from) > Near).ToList();
            var whole = along.Count > 0
                && along.All(window => !window.FixedSize && span(window.At).From > from - Near && span(window.At).To < to + Near)
                && along.Sum(window => span(window.At).To - span(window.At).From) > to - from - Near * along.Count;
            return whole ? along : new List<DockedWindow>();
        }

        (double, double) Across(TileRect rect) => (rect.Left, rect.Right);
        (double, double) Down(TileRect rect) => (rect.Top, rect.Bottom);
        var over = Along(rect => Math.Abs(rect.Bottom - hole.Top) < Near, Across, hole.Left, hole.Right);
        var left = Along(rect => Math.Abs(rect.Right - hole.Left) < Near, Down, hole.Top, hole.Bottom);
        var right = Along(rect => Math.Abs(rect.Left - hole.Right) < Near, Down, hole.Top, hole.Bottom);
        var under = Along(rect => Math.Abs(rect.Top - hole.Bottom) < Near, Across, hole.Left, hole.Right);

        // One neighbour with the whole edge to itself first (over it, then beside it, then under it), then several along an edge.
        var sides = new[] { over, left, right, under };
        var taking = sides.FirstOrDefault(side => side.Count == 1) ?? sides.FirstOrDefault(side => side.Count > 1);
        if (taking is not null)
        {
            foreach (var window in taking)
            {
                changes[window.Key] = taking == over ? window.At with { Height = hole.Bottom - window.At.Top }
                    : taking == left ? window.At with { Width = hole.Right - window.At.Left }
                    : taking == right ? window.At with { Left = hole.Left, Width = window.At.Right - hole.Left }
                    : window.At with { Top = hole.Top, Height = window.At.Bottom - hole.Top };
            }

            return changes.Values.Any(place => apart.Any(other => other.Overlaps(place))) ? new() : changes;
        }

        // Alone down one side of the block, but for windows that run across under or over it into the rest of the block
        // (one right across the block's bottom, say): they draw back out of that side, and the block's that much narrower.
        var (atLeft, atRight) = (Math.Abs(hole.Left - blockLeft) < Near, Math.Abs(hole.Right - blockRight) < Near);
        var across = rest.Where(window => Spans(window.At, hole) > Near).ToList();
        if (atLeft != atRight && across.Count > 0 && across.All(window => !window.FixedSize && window.At.Width - hole.Width >= window.MinWidth - 0.5
                && (atLeft ? Math.Abs(window.At.Left - hole.Left) < Near && window.At.Right > hole.Right + Near
                    : Math.Abs(window.At.Right - hole.Right) < Near && window.At.Left < hole.Left - Near)))
        {
            foreach (var window in across)
            {
                changes[window.Key] = atLeft ? window.At with { Left = hole.Right, Width = window.At.Right - hole.Right } : window.At with { Width = hole.Left - window.At.Left };
            }

            return changes;
        }

        // The bottom of its column, with nothing to take its place: the rest of the block's bottom edge comes up to
        // where the column ends now.
        var rests = rest.Any(window => Math.Abs(window.At.Bottom - hole.Top) < Near && Spans(window.At, hole) > Near);
        var covered = rest.Any(window => Math.Abs(window.At.Top - hole.Bottom) < Near && Spans(window.At, hole) > Near);
        var player = block.FirstOrDefault(window => window.Kind == TileKind.Player);
        var underPlayer = player is not null && Math.Abs(hole.Top - player.At.Bottom) < Near && Spans(player.At, hole) > Near;
        if (!rests || covered || underPlayer || Math.Abs(hole.Bottom - bottom) >= Near)
        {
            return changes;
        }

        var places = rest.ToDictionary(window => window.Key, window => window.At);
        var sizes = rest.ToDictionary(window => window.Key, window => window);
        return MoveBottom(places, sizes, bottom, hole.Top, hole, allTheWay: true) ? Changed(places, sizes) : new();
    }

    /// <summary>
    /// The windows of <paramref name="after"/> that are no longer joined to the player's block (the window they were
    /// docked through has closed) move straight over to it, together and as they are, the shortest way that brings one
    /// of them against it; into <paramref name="changes"/>. The nearest go first, so the ones beyond them close up
    /// behind. Windows with no straight way over (the block is past their corner) first move across the room the closed
    /// window left, into its far corner. They stay where they are if moving would put one over a window.
    /// </summary>
    private static void Rejoin(List<DockedWindow> after, IReadOnlyList<TileRect> apart, Dictionary<string, TileRect> changes, TileRect hole)
    {
        var staying = new HashSet<string>();
        var crossed = new HashSet<string>();
        for (var round = 0; round < after.Count * 2; round++)
        {
            var player = after.FirstOrDefault(window => window.Kind == TileKind.Player);
            if (player is null)
            {
                return;
            }

            var joined = Chain(after, player);
            var loose = after.Where(window => !joined.Contains(window)).ToList();
            var parts = new List<List<DockedWindow>>();
            foreach (var window in loose.Where(window => !staying.Contains(window.Key) && parts.All(part => !part.Contains(window))))
            {
                parts.Add(Chain(loose, window));
            }

            if (parts.Count == 0)
            {
                return;
            }

            List<DockedWindow>? moving = null;
            var (dx, dy, distance) = (0.0, 0.0, double.PositiveInfinity);
            foreach (var part in parts)
            {
                foreach (var window in part)
                {
                    foreach (var other in joined)
                    {
                        var level = SpansDown(window.At, other.At) > Near;
                        var inLine = Spans(window.At, other.At) > Near;
                        var ways = new (bool Faces, double Gap, double X, double Y)[]
                        {
                            (level, window.At.Left - other.At.Right, -1, 0),
                            (level, other.At.Left - window.At.Right, 1, 0),
                            (inLine, window.At.Top - other.At.Bottom, 0, -1),
                            (inLine, other.At.Top - window.At.Bottom, 0, 1),
                        };
                        foreach (var (faces, gap, x, y) in ways)
                        {
                            if (faces && gap > -0.5 && gap < distance)
                            {
                                (moving, dx, dy, distance) = (part, x * gap, y * gap, gap);
                            }
                        }
                    }
                }
            }

            if (moving is null)
            {
                // No straight way over for any of them: one that was against the closed window crosses the room it left,
                // if that brings it level or in line with the block.
                foreach (var part in parts.Where(part => !part.Any(window => crossed.Contains(window.Key))))
                {
                    var across = part.Where(window => Spans(window.At, hole) > Near
                        && (Math.Abs(window.At.Top - hole.Bottom) < Near || Math.Abs(window.At.Bottom - hole.Top) < Near)).Select(window => (TileRect?)window.At).FirstOrDefault();
                    var down = part.Where(window => SpansDown(window.At, hole) > Near
                        && (Math.Abs(window.At.Left - hole.Right) < Near || Math.Abs(window.At.Right - hole.Left) < Near)).Select(window => (TileRect?)window.At).FirstOrDefault();
                    var (x, y) = across is { } under ? (0.0, Math.Abs(under.Top - hole.Bottom) < Near ? -hole.Height : hole.Height)
                        : down is { } beside ? (Math.Abs(beside.Left - hole.Right) < Near ? -hole.Width : hole.Width, 0.0)
                        : (0.0, 0.0);
                    crossed.UnionWith(part.Select(window => window.Key));
                    if ((x != 0 || y != 0) && part.Select(window => window.At with { Left = window.At.Left + x, Top = window.At.Top + y })
                            .Any(place => joined.Any(other => SpansDown(place, other.At) > Near || Spans(place, other.At) > Near)))
                    {
                        (moving, dx, dy) = (part, x, y);
                        break;
                    }
                }

                if (moving is null)
                {
                    return;
                }
            }

            var moved = moving.ToDictionary(window => window.Key, window => window.At with { Left = window.At.Left + dx, Top = window.At.Top + dy });
            if (moved.Values.Any(place => apart.Any(other => other.Overlaps(place))
                    || after.Any(other => !moved.ContainsKey(other.Key) && other.At.Overlaps(place))))
            {
                staying.UnionWith(moved.Keys);
                continue;
            }

            for (var index = 0; index < after.Count; index++)
            {
                if (moved.TryGetValue(after[index].Key, out var place))
                {
                    after[index] = after[index] with { At = place };
                    changes[after[index].Key] = place;
                }
            }
        }
    }

    /// <summary>The windows of <paramref name="windows"/> joined to <paramref name="from"/>, edge to edge, one through another; it among them.</summary>
    private static List<DockedWindow> Chain(IReadOnlyList<DockedWindow> windows, DockedWindow from)
    {
        var chain = new List<DockedWindow> { from };
        for (var index = 0; index < chain.Count; index++)
        {
            chain.AddRange(windows.Where(window => !chain.Contains(window) && Touches(chain[index].At, window.At)).ToList());
        }

        return chain;
    }

    private static Dictionary<string, TileRect> Changed(Dictionary<string, TileRect> places, Dictionary<string, DockedWindow> windows) =>
        places.Where(entry => !Same(entry.Value, windows[entry.Key].At)).ToDictionary(entry => entry.Key, entry => entry.Value);

    private static bool Same(TileRect a, TileRect b) =>
        Math.Abs(a.Left - b.Left) < 0.1 && Math.Abs(a.Top - b.Top) < 0.1 && Math.Abs(a.Width - b.Width) < 0.1 && Math.Abs(a.Height - b.Height) < 0.1;

    /// <summary>How much of their widths two rectangles share.</summary>
    private static double Spans(TileRect a, TileRect b) => Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);

    /// <summary>How much of their heights two rectangles share.</summary>
    private static double SpansDown(TileRect a, TileRect b) => Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);

    /// <summary>
    /// The block's bottom edge moves from <paramref name="was"/> toward <paramref name="now"/>, beside the column over or
    /// under <paramref name="beside"/> (which sees to itself): the windows that ended at the old bottom end at the new
    /// one. Each group of windows there (one over another, or side by side under one) is taken as a whole: its rows
    /// share the change by their heights, so they keep their proportions; getting shorter, a row stops at its smallest
    /// and the others give up the rest. Moving up, the edge only goes as far as every group can give up (they all end
    /// level with each other, and the column stops short of them). False, with nothing changed, if a group can't take
    /// the change at all (its windows size themselves), or, with <paramref name="allTheWay"/>, can't take all of it.
    /// </summary>
    private static bool MoveBottom(Dictionary<string, TileRect> places, IReadOnlyDictionary<string, DockedWindow> windows,
        double was, double now, TileRect beside, bool allTheWay = false)
    {
        if (Math.Abs(now - was) < 0.5)
        {
            return true;
        }

        // The windows beside the column, in groups that share some of their width (so one's edge moving moves the others').
        var groups = new List<List<string>>();
        foreach (var key in places.Where(entry => Spans(entry.Value, beside) <= Near).Select(entry => entry.Key))
        {
            var joined = groups.Where(group => group.Any(other => Spans(places[other], places[key]) > Near)).ToList();
            var merged = joined.SelectMany(group => group).Append(key).ToList();
            groups.RemoveAll(joined.Contains);
            groups.Add(merged);
        }

        var moving = groups.Where(group => group.Any(key => Math.Abs(places[key].Bottom - was) < Near))
            .Select(group => new Group(group, places, windows, was)).ToList();
        var by = now - was;
        if (by < 0 && moving.Count > 0)
        {
            // No further up than the group with the least to spare can come.
            var spare = moving.Min(group => group.Spare());
            if (allTheWay && spare < -by - 0.5)
            {
                return false;
            }

            by = -Math.Min(-by, spare);
        }

        if (Math.Abs(by) < 0.5)
        {
            return true;
        }

        var moved = new Dictionary<string, TileRect>();
        foreach (var group in moving)
        {
            if (!group.Move(by, moved))
            {
                return false;
            }
        }

        foreach (var (key, place) in moved)
        {
            places[key] = place;
        }

        return true;
    }

    /// <summary>
    /// A group of windows whose bottom edge is moving: the heights their edges are at (its levels), and the bands
    /// between them. A band can change height when windows cross all of it from side to side and none sizes itself.
    /// </summary>
    private sealed class Group
    {
        private readonly List<string> _keys;
        private readonly IReadOnlyDictionary<string, TileRect> _places;
        private readonly IReadOnlyDictionary<string, DockedWindow> _windows;
        private readonly List<double> _levels = new();
        private readonly double _width;

        public Group(List<string> keys, IReadOnlyDictionary<string, TileRect> places, IReadOnlyDictionary<string, DockedWindow> windows, double bottom)
        {
            _keys = keys.Where(key => places[key].Top < bottom - Near).ToList();
            _places = places;
            _windows = windows;
            foreach (var edge in _keys.SelectMany(key => new[] { places[key].Top, Math.Min(places[key].Bottom, bottom) }).Order())
            {
                if (_levels.Count == 0 || edge - _levels[^1] >= Near)
                {
                    _levels.Add(edge);
                }
            }

            _width = _keys.Count == 0 ? 0 : _keys.Max(key => places[key].Right) - _keys.Min(key => places[key].Left);
        }

        private int LevelOf(double edge) => Enumerable.Range(0, _levels.Count).MinBy(index => Math.Abs(_levels[index] - edge));

        /// <summary>The windows that cross a band from top to bottom, or none unless together they cross it from side to side too.</summary>
        private List<string> Across(int band)
        {
            var across = _keys.Where(key => _places[key].Top < _levels[band] + Near && _places[key].Bottom > _levels[band + 1] - Near).ToList();
            return across.Sum(key => _places[key].Width) >= _width - Near * Math.Max(1, across.Count) && across.All(key => !_windows[key].FixedSize)
                ? across
                : new List<string>();
        }

        /// <summary>
        /// How much each band changes for the bottom to move by <paramref name="by"/>, and what's left over. The bands
        /// that can change share it by their heights, so the windows keep their proportions (and opening a window, then
        /// closing it, leaves the others as they were); getting shorter, a band stops at its windows' smallest and the
        /// others give up the rest.
        /// </summary>
        private (double[] Changes, double Left) Share(double by)
        {
            var changes = new double[Math.Max(0, _levels.Count - 1)];
            var spare = _keys.ToDictionary(key => key, key => Math.Max(0, _places[key].Height - _windows[key].MinHeight));
            var bands = Enumerable.Range(0, changes.Length).Select(band => (Band: band, Across: Across(band)))
                .Where(entry => entry.Across.Count > 0).ToList();
            var left = by;
            for (var pass = 0; pass < 8 && Math.Abs(left) > 0.01; pass++)
            {
                // Growing, every band takes its share; getting shorter, only the bands with something still to give.
                var sharing = bands.Where(entry => left > 0 || entry.Across.Min(key => spare[key]) > 0.01).ToList();
                var height = sharing.Sum(entry => _levels[entry.Band + 1] - _levels[entry.Band]);
                if (height <= 0)
                {
                    break;
                }

                var toShare = left;
                foreach (var (band, across) in sharing)
                {
                    var share = toShare * (_levels[band + 1] - _levels[band]) / height;
                    var change = share > 0 ? share : -Math.Min(-share, across.Min(key => spare[key]));
                    across.ForEach(key => spare[key] += change);
                    changes[band] += change;
                    left -= change;
                }
            }

            return (changes, left);
        }

        /// <summary>How far up the group's bottom can come.</summary>
        public double Spare() => -Share(-1e9).Changes.Sum();

        /// <summary>Moves the group's bottom by <paramref name="by"/>, into <paramref name="moved"/>. False if it can't move that far.</summary>
        public bool Move(double by, Dictionary<string, TileRect> moved)
        {
            var (changes, left) = Share(by);
            if (Math.Abs(left) > 0.5)
            {
                return false;
            }

            // Each level moves by what the bands over it changed.
            var shifts = new double[_levels.Count];
            for (var level = 1; level < shifts.Length; level++)
            {
                shifts[level] = shifts[level - 1] + changes[level - 1];
            }

            foreach (var key in _keys)
            {
                var place = _places[key];
                var (down, end) = (shifts[LevelOf(place.Top)], shifts[LevelOf(place.Bottom)]);
                moved[key] = place with { Top = place.Top + down, Height = place.Height + end - down };
            }

            return true;
        }
    }

    private enum Side
    {
        Left,
        Right,
        Bottom,
    }

    /// <summary>One window opening against one block: the places it could go, best first, and whether each works out.</summary>
    private sealed class State
    {
        private readonly TileRect _screen;
        private readonly IReadOnlyList<TileRect> _apart;
        private readonly TileWindow _opening;
        private readonly DockedWindow _player;
        private readonly bool _canMove;
        private readonly Dictionary<string, DockedWindow> _windows;
        private readonly TileRect _bounds;

        public State(TileRect screen, IReadOnlyList<DockedWindow> block, IReadOnlyList<TileRect> apart, TileWindow opening,
            DockedWindow player, bool canMove)
        {
            _screen = screen;
            _apart = apart;
            _opening = opening;
            _player = player;
            _canMove = canMove;
            _windows = block.ToDictionary(window => window.Key, window => window);
            At = block.ToDictionary(window => window.Key, window => window.At);
            var left = block.Min(window => window.At.Left);
            var top = block.Min(window => window.At.Top);
            _bounds = new TileRect(left, top, block.Max(window => window.At.Right) - left, block.Max(window => window.At.Bottom) - top);
        }

        /// <summary>Where the block's windows are now.</summary>
        public Dictionary<string, TileRect> At { get; }

        private DockedWindow? First(TileKind kind) => _windows.Values.FirstOrDefault(window => window.Kind == kind);

        /// <summary>The places to try, best first. Each is every window's place with the opening one added, or null if it can't be had.</summary>
        public IEnumerable<Dictionary<string, TileRect>?> Candidates()
        {
            if (_opening.Kind == TileKind.Equalizer || _opening.FixedSize)
            {
                // It sizes itself, so it can't fill a gap or share a window's room: right under the player.
                yield return _opening.Kind == TileKind.Equalizer ? UnderPlayer() : null;
                yield break;
            }

            if (_opening.Kind is TileKind.Radio or TileKind.Editor)
            {
                yield break;
            }

            foreach (var gap in Gaps())
            {
                yield return With(gap);
            }

            var visuals = First(TileKind.Visuals);
            var library = First(TileKind.Library);
            switch (_opening.Kind)
            {
                case TileKind.Queue:
                    yield return UnderColumn();
                    yield return UnderColumnEnd();
                    yield return visuals is null ? null : BesideRowUnder(visuals);
                    yield return visuals is null ? null : Under(visuals);
                    yield return Strip(Side.Bottom);
                    yield return Strip(Side.Right);
                    yield return Strip(Side.Left);
                    break;
                case TileKind.Library:
                    // The artwork alone down a side (it grew into the library's place as the library closed): the library over it again.
                    yield return First(TileKind.Artwork) is { } art && Spans(art.At, _player.At) <= Near ? Over(art) : null;
                    yield return Strip(Side.Left);
                    yield return Strip(Side.Right);
                    yield return UnderColumn();
                    yield return UnderColumnEnd();
                    yield return Strip(Side.Bottom);
                    break;
                case TileKind.Visuals:
                    // A video or analyzer with a column of its own (it grew into the visuals' place as they closed): the visuals over it again.
                    yield return _windows.Values.Where(window => window.Kind is TileKind.Video or TileKind.Analyzer && Spans(window.At, _player.At) <= Near)
                        .OrderByDescending(window => window.At.Area).FirstOrDefault() is { } main ? Over(main) : null;
                    yield return Strip(Side.Right);
                    yield return Strip(Side.Left);
                    yield return Strip(Side.Bottom);
                    // No room for a side of their own: over the biggest window beside the player's column (the one that
                    // grew into their place as they closed), never under it.
                    foreach (var beside in _windows.Values.Where(window => Spans(window.At, _player.At) <= Near).OrderByDescending(window => window.At.Area))
                    {
                        yield return Over(beside);
                    }

                    break;
                case TileKind.Artwork:
                    yield return library is null ? null : Under(library);
                    yield return UnderColumn();
                    yield return UnderColumnEnd();
                    yield return Strip(Side.Right);
                    yield return Strip(Side.Left);
                    yield return visuals is null ? null : Under(visuals);
                    yield return Strip(Side.Bottom);
                    break;
                default:
                    yield return visuals is null ? null : BesideRowUnder(visuals);
                    yield return visuals is null ? null : Under(visuals);
                    // With no visuals to go under, it has their place down the block's right side, unless the block's
                    // only as tall as the player.
                    yield return visuals is null && _bounds.Height >= Math.Max(_opening.MinHeight, _player.At.Width * 0.6) - 0.5 ? Strip(Side.Right) : null;
                    yield return UnderColumn();
                    yield return UnderColumnEnd();
                    yield return Strip(Side.Right);
                    yield return Strip(Side.Bottom);
                    yield return Strip(Side.Left);
                    break;
            }

            // Nowhere it can go without crowding a window: the biggest windows give up all they can spare, down to their
            // smallest, rather than leave it floating.
            foreach (var host in _windows.Values.Where(window => !window.FixedSize && window.Kind is not (TileKind.Radio or TileKind.Editor))
                         .OrderByDescending(window => window.At.Area))
            {
                yield return Under(host, squeezed: true);
                yield return BesideRowUnder(host, squeezed: true);
            }
        }

        private Dictionary<string, TileRect> With(TileRect place) => new(At) { [_opening.Key] = place };

        /// <summary>
        /// The gaps in the block the window fits: each the biggest rectangle of free space inside the block's outline
        /// that no window (of the block or apart from it) is in. The queue takes one right under the player's column
        /// first; otherwise the biggest first. The visuals pass over one that's less than half the size they were.
        /// </summary>
        private List<TileRect> Gaps()
        {
            var taken = At.Values.Concat(_apart).ToList();
            var xs = Lines(taken.SelectMany(rect => new[] { rect.Left, rect.Right }), _bounds.Left, _bounds.Right);
            var ys = Lines(taken.SelectMany(rect => new[] { rect.Top, rect.Bottom }), _bounds.Top, _bounds.Bottom);
            var (across, down) = (xs.Count - 1, ys.Count - 1);
            var gaps = new List<TileRect>();
            if (across <= 0 || down <= 0)
            {
                return gaps;
            }

            // How many cells of the grid their edges make are taken, up to each corner, so any rectangle of cells is quick to count.
            var count = new int[across + 1, down + 1];
            for (var x = 0; x < across; x++)
            {
                for (var y = 0; y < down; y++)
                {
                    var (midX, midY) = ((xs[x] + xs[x + 1]) / 2, (ys[y] + ys[y + 1]) / 2);
                    var full = taken.Any(rect => midX > rect.Left && midX < rect.Right && midY > rect.Top && midY < rect.Bottom);
                    count[x + 1, y + 1] = count[x, y + 1] + count[x + 1, y] - count[x, y] + (full ? 1 : 0);
                }
            }

            bool Free(int x0, int x1, int y0, int y1) => count[x1 + 1, y1 + 1] - count[x0, y1 + 1] - count[x1 + 1, y0] + count[x0, y0] == 0;
            for (var x0 = 0; x0 < across; x0++)
            {
                for (var x1 = x0; x1 < across; x1++)
                {
                    for (var y0 = 0; y0 < down; y0++)
                    {
                        for (var y1 = y0; y1 < down && Free(x0, x1, y0, y1); y1++)
                        {
                            // Only the biggest: one that can't grow any way without running into a window.
                            if (x0 > 0 && Free(x0 - 1, x1, y0, y1) || x1 < across - 1 && Free(x0, x1 + 1, y0, y1)
                                || y0 > 0 && Free(x0, x1, y0 - 1, y1) || y1 < down - 1 && Free(x0, x1, y0, y1 + 1))
                            {
                                continue;
                            }

                            gaps.Add(new TileRect(xs[x0], ys[y0], xs[x1 + 1] - xs[x0], ys[y1 + 1] - ys[y0]));
                        }
                    }
                }
            }

            var (_, columnBottom) = ColumnEnd();
            var wanted = _opening.Width * _opening.Height;
            return gaps
                .Where(gap => gap.Width >= _opening.MinWidth - 0.5 && gap.Height >= _opening.MinHeight - 0.5
                    && (_opening.Kind != TileKind.Visuals || gap.Area >= wanted / 2)
                    && At.Values.Any(rect => Touches(rect, gap)))
                .OrderByDescending(gap => _opening.Kind == TileKind.Queue && Math.Abs(gap.Top - columnBottom) < Near && Math.Abs(gap.Left - _player.At.Left) < Near)
                .ThenByDescending(gap => gap.Area)
                .ToList();
        }

        private static List<double> Lines(IEnumerable<double> edges, double from, double to) =>
            edges.Where(edge => edge > from && edge < to).Append(from).Append(to).Distinct().Order().ToList();

        /// <summary>The lowest window of the column under the player (the player itself with nothing under it), and where it ends.</summary>
        private (DockedWindow Last, double Bottom) ColumnEnd()
        {
            var last = _player;
            var seen = new HashSet<string> { _player.Key };
            while (_windows.Values.FirstOrDefault(window => !seen.Contains(window.Key) && Math.Abs(window.At.Top - last.At.Bottom) < Near
                       && Spans(window.At, _player.At) > Near) is { } next)
            {
                seen.Add(next.Key);
                last = next;
            }

            return (last, last.At.Bottom);
        }

        /// <summary>
        /// How much room there is to grow by <paramref name="want"/> past an edge of the block <paramref name="room"/>
        /// short of the screen's, with the block moved the other way to make more (it has <paramref name="slack"/> on
        /// that side) if it can move: what's to be had, or null if that's less than <paramref name="least"/>.
        /// </summary>
        private double? Room(double room, double slack, double want, double least)
        {
            var had = Math.Min(want, Math.Max(0, room) + (_canMove ? Math.Max(0, slack) : 0));
            return had >= least - 0.5 ? Math.Max(had, least) : null;
        }

        /// <summary>
        /// Under the player's column, as wide as the window it goes under, at the height it was (shorter, down to its
        /// smallest, near the bottom of the screen). When that's lower than the block ended, the windows that ended there
        /// run down to it; when it's not as low, it runs down to where the block ends, if nothing's in the way.
        /// </summary>
        private Dictionary<string, TileRect>? UnderColumn()
        {
            var (last, top) = ColumnEnd();
            var (left, width) = (last.At.Left, last.At.Width);
            if (width < _opening.MinWidth - 0.5)
            {
                return null;
            }

            // No further down than the first window in the way.
            var floor = At.Values.Concat(_apart)
                .Where(rect => rect.Top >= top - 1 && Math.Min(rect.Right, left + width) - Math.Max(rect.Left, left) > 1)
                .Select(rect => rect.Top).DefaultIfEmpty(double.PositiveInfinity).Min();
            var want = Math.Min(Math.Max(_opening.Height, _opening.MinHeight), floor - top);
            if (top + want < _bounds.Bottom - 0.5 && floor >= _bounds.Bottom - 0.5)
            {
                want = _bounds.Bottom - top;
            }

            if (Room(_screen.Bottom - top, _bounds.Top - _screen.Top, want, _opening.MinHeight) is not { } height)
            {
                return null;
            }

            var place = new TileRect(left, top, width, height);
            var after = With(place);
            return place.Bottom <= _bounds.Bottom + 0.5 || MoveBottom(after, Sized(), _bounds.Bottom, place.Bottom, place) ? after : null;
        }

        /// <summary>
        /// No room under the player's column (it ends at the bottom of the screen): in the bottom of the room the lowest
        /// window there has, which gives up the height as in <see cref="Under"/>.
        /// </summary>
        private Dictionary<string, TileRect>? UnderColumnEnd() => ColumnEnd().Last is { FixedSize: false } last ? Under(last) : null;

        /// <summary>The block's windows and the one that's opening, by key, for the sizes they can go down to.</summary>
        private Dictionary<string, DockedWindow> Sized() => new(_windows)
        {
            [_opening.Key] = new DockedWindow(_opening.Key, _opening.Kind, default, _opening.MinWidth, _opening.MinHeight, _opening.FixedSize),
        };

        /// <summary>
        /// Down one side of the block, or across under it, from one end to the other, as wide (or as tall) as it was;
        /// narrower, down to its smallest, where the screen ends, after the block has moved over as far as it can. A
        /// block that's shorter than the window can be (just the player, say) has it at its own height, top to top.
        /// </summary>
        private Dictionary<string, TileRect>? Strip(Side side)
        {
            if (side == Side.Bottom)
            {
                if (_bounds.Width < _opening.MinWidth - 0.5
                    || Room(_screen.Bottom - _bounds.Bottom, _bounds.Top - _screen.Top, Math.Max(_opening.Height, _opening.MinHeight), _opening.MinHeight) is not { } tall)
                {
                    return null;
                }

                return With(new TileRect(_bounds.Left, _bounds.Bottom, _bounds.Width, tall));
            }

            // Not a letterbox beside a block that's only as tall as the player.
            var height = _bounds.Height >= _opening.MinHeight - 0.5 && _bounds.Height >= _player.At.Width * 0.6
                ? _bounds.Height
                : Math.Min(Math.Max(_opening.Height, _bounds.Height), _screen.Bottom - _bounds.Top);
            if (height < _opening.MinHeight - 0.5)
            {
                return null;
            }

            var want = Math.Max(_opening.Width, _opening.MinWidth);
            var (room, slack) = side == Side.Right
                ? (_screen.Right - _bounds.Right, _bounds.Left - _screen.Left)
                : (_bounds.Left - _screen.Left, _screen.Right - _bounds.Right);
            if (Room(room, slack, want, _opening.MinWidth) is not { } width)
            {
                return null;
            }

            return With(new TileRect(side == Side.Right ? _bounds.Right : _bounds.Left - width, _bounds.Top, width, height));
        }

        /// <summary>
        /// Under <paramref name="host"/>, as wide as it, in the bottom of the room it has now: the host gives up the
        /// height, keeping most of its own and never less than its smallest.
        /// </summary>
        /// <param name="squeezed">The host keeps only its smallest height (when there's nowhere else).</param>
        private Dictionary<string, TileRect>? Under(DockedWindow host, bool squeezed = false)
        {
            var spare = host.At.Height - Math.Max(host.MinHeight, squeezed ? 0 : host.At.Height * HostKeeps);
            if (host.FixedSize || host.At.Width < _opening.MinWidth - 0.5 || spare < _opening.MinHeight - 0.5)
            {
                return null;
            }

            var height = Math.Clamp(_opening.Height, _opening.MinHeight, Math.Max(_opening.MinHeight, spare));
            var after = With(new TileRect(host.At.Left, host.At.Bottom - height, host.At.Width, height));
            after[host.Key] = host.At with { Height = host.At.Height - height };
            return after;
        }

        /// <summary>
        /// Over <paramref name="host"/>, as wide as it, in the top of the room it has now: the host keeps the bottom of it,
        /// the lesser part, and never less than its smallest. Only where the host has that whole width to itself from its
        /// top down (nothing beside it shares its row).
        /// </summary>
        private Dictionary<string, TileRect>? Over(DockedWindow host)
        {
            var keeps = Math.Max(host.MinHeight, host.At.Height * (1 - HostKeeps));
            var height = host.At.Height - keeps;
            if (host.FixedSize || host.At.Width < _opening.MinWidth - 0.5 || height < _opening.MinHeight - 0.5)
            {
                return null;
            }

            var after = With(new TileRect(host.At.Left, host.At.Top, host.At.Width, height));
            after[host.Key] = host.At with { Top = host.At.Top + height, Height = keeps };
            return after;
        }

        /// <summary>
        /// Beside a window that's already under <paramref name="host"/> (the widest that can spare it), sharing its row:
        /// that window gives up the width, keeping at least half its own (or all but the least the opening window can
        /// be, when that's more than half) and never less than its smallest.
        /// </summary>
        /// <param name="squeezed">That window keeps only its smallest width (when there's nowhere else).</param>
        private Dictionary<string, TileRect>? BesideRowUnder(DockedWindow host, bool squeezed = false)
        {
            double Spare(DockedWindow window) => window.At.Width
                - Math.Max(window.MinWidth, squeezed ? 0 : Math.Min(window.At.Width * RowHostKeeps, window.At.Width - _opening.MinWidth));
            var row = _windows.Values
                .Where(window => !window.FixedSize && window.Kind is not (TileKind.Radio or TileKind.Editor)
                    && Math.Abs(window.At.Top - host.At.Bottom) < Near && window.At.Left >= host.At.Left - Near && window.At.Right <= host.At.Right + Near
                    && window.At.Height >= _opening.MinHeight - 0.5 && Spare(window) >= _opening.MinWidth - 0.5)
                .OrderByDescending(window => window.At.Width).FirstOrDefault();
            if (row is null)
            {
                return null;
            }

            var spare = Spare(row);
            var width = Math.Clamp(_opening.Width, _opening.MinWidth, Math.Max(_opening.MinWidth, spare));
            var after = With(new TileRect(row.At.Right - width, row.At.Top, width, row.At.Height));
            after[row.Key] = row.At with { Width = row.At.Width - width };
            return after;
        }

        /// <summary>
        /// The equalizer right under the player. With that space free, it just goes there (and when it ends lower than
        /// the block did, the windows that ended there run down to it). Otherwise the windows under the player make room,
        /// as they do for a player that's got taller: they move down, the lowest giving up the height, and what they can't
        /// give up the block ends lower by, the windows beside them running down to meet them.
        /// </summary>
        private Dictionary<string, TileRect>? UnderPlayer()
        {
            var place = new TileRect(_player.At.Left, _player.At.Bottom, _opening.Width, _opening.Height);
            if (!At.Values.Concat(_apart).Any(rect => rect.Overlaps(place)))
            {
                var free = With(place);
                return place.Bottom <= _bounds.Bottom + 0.5 || MoveBottom(free, Sized(), _bounds.Bottom, place.Bottom, place) ? free : null;
            }

            var after = new Dictionary<string, TileRect>(At);
            SingleWindowLayout.RoomForPlayer(after, _player.Key, _opening.Height,
                key => _windows[key].FixedSize ? At[key].Height : _windows[key].MinHeight);
            after[_player.Key] = _player.At;
            after[_opening.Key] = place;
            return after;
        }

        /// <summary>
        /// The places as they'd end up: moved over together when the window that's opening would be past the edge of the
        /// screen, as far as that takes. Null if that can't be done (the block can't move), or a window that's moved or
        /// changed size would be off the screen, under its smallest size, or over another window.
        /// </summary>
        public Dictionary<string, TileRect>? Settled(Dictionary<string, TileRect> after)
        {
            var changed = after.Where(entry => !At.TryGetValue(entry.Key, out var was) || !Same(was, entry.Value)).Select(entry => entry.Value).ToList();
            var (left, top) = (changed.Min(rect => rect.Left), changed.Min(rect => rect.Top));
            var (right, bottom) = (changed.Max(rect => rect.Right), changed.Max(rect => rect.Bottom));
            var dx = right > _screen.Right + 0.5 ? _screen.Right - right : left < _screen.Left - 0.5 ? _screen.Left - left : 0;
            var dy = bottom > _screen.Bottom + 0.5 ? _screen.Bottom - bottom : top < _screen.Top - 0.5 ? _screen.Top - top : 0;
            if (dx != 0 || dy != 0)
            {
                if (!_canMove)
                {
                    return null;
                }

                after = after.ToDictionary(entry => entry.Key, entry => entry.Value with { Left = entry.Value.Left + dx, Top = entry.Value.Top + dy });
            }

            foreach (var (key, place) in after)
            {
                var isNew = key == _opening.Key;
                if (!isNew && Same(place, At[key]))
                {
                    continue;
                }

                var (minWidth, minHeight, fixedSize) = isNew
                    ? (_opening.MinWidth, _opening.MinHeight, _opening.FixedSize)
                    : (_windows[key].MinWidth, _windows[key].MinHeight, _windows[key].FixedSize);
                var resized = isNew ? !fixedSize : Math.Abs(place.Width - At[key].Width) > 0.1 || Math.Abs(place.Height - At[key].Height) > 0.1;
                if (!place.IsInside(_screen)
                    || resized && (fixedSize || place.Width < minWidth - 0.5 || place.Height < minHeight - 0.5)
                    || _apart.Any(other => other.Overlaps(place))
                    || after.Any(other => other.Key != key && other.Value.Overlaps(place)))
                {
                    return null;
                }
            }

            return after;
        }
    }
}
