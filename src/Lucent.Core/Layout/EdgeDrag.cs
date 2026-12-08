namespace Lucent.Layout;

/// <summary>One side of a window.</summary>
public enum EdgeSide
{
    Left,
    Top,
    Right,
    Bottom,
}

/// <summary>What another window's dragged edge may do to a window.</summary>
public enum EdgeRole
{
    /// <summary>An ordinary window: it gives way to an edge that's dragged into it, and goes along with one on its own line.</summary>
    Resizable,

    /// <summary>The player: it keeps its shape, so only its own edges resize it, and no edge goes over it.</summary>
    Player,

    /// <summary>The equalizer: it sizes itself, but takes the player's width, so its side goes with the player's.</summary>
    FitsPlayer,

    /// <summary>A window that sizes itself: nothing resizes it, and no edge goes over it.</summary>
    Fixed,

    /// <summary>A locked window: it stays as it is, and no edge goes over it, even one dragged on its own.</summary>
    Locked,
}

/// <summary>A shown window as an edge drag finds it: where it is, its smallest size, and what may be done to it.</summary>
public readonly record struct EdgeWindow(TileRect At, double MinWidth, double MinHeight, EdgeRole Role);

/// <summary>Where one edge of a window goes as another window's edge is dragged. Its other edges stay as they are.</summary>
/// <param name="Window">Its index in the windows the drag was given.</param>
public readonly record struct EdgeMove(int Window, EdgeSide Edge, double To);

/// <summary>
/// Separate windows: what dragging one window's edge (or corner) does to the windows round it, so they behave like the
/// panels of the single window and never end up one over another by accident:
/// <list type="bullet">
/// <item>The dragged edge is part of a line through the block (the windows docked to the dragged one). The windows whose
/// own edge is on that line, on the dragged window's side of it, go along with it (under the player that includes the
/// equalizer), unless one of them can't, and then none does.</item>
/// <item>Every window flush against that line from the other side, beside the dragged window or one going along with it,
/// gives way: its facing edge follows the line both ways, down to its smallest size, where the line stops. If one of
/// them can't be resized (the player, the equalizer, a locked window), none gives way and the line stops there.</item>
/// <item>A window that ends on the line but has nothing that moves beside it (it's corner to corner with the dragged
/// one) follows too, so the line stays straight and a dragged corner doesn't end up over it. One that can't be resized
/// just stays.</item>
/// <item>Nothing that moves ever ends up over a window it started clear of: the dragged edge stops where the two
/// meet (snapping has already brought it there), and dragging that edge again, now flush, moves the two together. A
/// corner dragged towards a window that's diagonal from it stops whichever of its two edges has gone less far in, so
/// the other still moves.</item>
/// <item>Dragged on its own (Ctrl on Windows, ⌘ on the Mac), an edge moves nothing else and stops only at the player and
/// at locked windows.</item>
/// </list>
/// The player keeps its shape, so only its left or right edge is followed (its right one when its top or bottom is
/// dragged); the apps move what's under it as its height changes.
/// Shared by both apps' snappers, which work in their own units (pixels on Windows, points on the Mac), so every
/// distance here is in whatever units it's given. tools/LayoutCheck checks it.
/// </summary>
public sealed class EdgeDrag
{
    private enum LinkKind
    {
        /// <summary>Its edge is on the dragged edge's line, on the same side: it goes with it.</summary>
        Along,

        /// <summary>It's flush against the line from the other side, beside something that moves: it gives way.</summary>
        Facing,

        /// <summary>It ends on the line from the other side with nothing that moves beside it: it follows, to keep the line straight.</summary>
        Courtesy,
    }

    private readonly record struct Link(int Window, EdgeSide Own, EdgeSide Driver, LinkKind Kind);

    private readonly IReadOnlyList<EdgeWindow> _windows;
    private readonly int _dragged;
    private readonly double _flush;
    private readonly bool _alone;
    private readonly List<EdgeSide> _drivers = new();
    private readonly List<Link> _links = new();
    private readonly HashSet<int> _linked = new();
    private readonly List<(int Window, double By)> _stopped = new();

    /// <param name="windows">Every window that's shown (not minimized, not filling its screen), the dragged one included, as the drag begins.</param>
    /// <param name="dragged">The index of the window whose edge is dragged.</param>
    /// <param name="across">The left or right edge, if one of them is dragged.</param>
    /// <param name="down">The top or bottom edge, if one of them is dragged.</param>
    /// <param name="flush">Edges this close are the same edge (places are rounded to whole pixels).</param>
    /// <param name="alone">Only this window is resized (Ctrl or ⌘ is held).</param>
    public EdgeDrag(IReadOnlyList<EdgeWindow> windows, int dragged, EdgeSide? across, EdgeSide? down, double flush = 2, bool alone = false)
    {
        _windows = windows;
        _dragged = dragged;
        _flush = flush;
        _alone = alone;
        if (windows[dragged].Role == EdgeRole.Player)
        {
            // It keeps its shape, so a side edge always moves; what's under it follows its bottom edge in the apps.
            _drivers.Add(across is EdgeSide.Left ? EdgeSide.Left : EdgeSide.Right);
        }
        else
        {
            if (across is EdgeSide.Left or EdgeSide.Right)
            {
                _drivers.Add(across.Value);
            }

            if (down is EdgeSide.Top or EdgeSide.Bottom)
            {
                _drivers.Add(down.Value);
            }
        }

        if (!alone)
        {
            FindLinks();
        }
    }

    /// <summary>The windows that move with the dragged edges (so nothing snaps to them meanwhile).</summary>
    public IReadOnlyCollection<int> Linked => _linked;

    /// <summary>
    /// After <see cref="Fit"/>: the windows that stopped an edge short of where it was dragged to, and by how far it was
    /// dragged on past each (so the apps can say a locked one is locked).
    /// </summary>
    public IReadOnlyList<(int Window, double By)> Stopped => _stopped;

    /// <summary>Each window that moves with a dragged edge: which of its edges, with which dragged edge, for the checks.</summary>
    public IEnumerable<(int Window, EdgeSide Own, EdgeSide Driver, bool GivesWay)> Links =>
        _links.Select(link => (link.Window, link.Own, link.Driver, link.Kind != LinkKind.Along));

    private void FindLinks()
    {
        var self = _windows[_dragged].At;
        var player = _windows[_dragged].Role == EdgeRole.Player;
        var group = Group();
        foreach (var side in _drivers)
        {
            var line = Edge(self, side);
            var opposite = Opposite(side);

            // The windows whose own edge is on the line go with it, all of them or none.
            var along = group.Where(index => Math.Abs(Edge(_windows[index].At, side) - line) <= _flush).ToList();
            if (along.Any(index => !(_windows[index].Role == EdgeRole.Resizable || player && _windows[index].Role == EdgeRole.FitsPlayer)))
            {
                along.Clear();
            }

            var front = along.Select(index => _windows[index].At).Prepend(self).ToList();

            // The windows that end on the line from the other side. Those beside something that moves have to give way,
            // all of them or none; the rest follow if they can.
            var ending = group.Where(index => Math.Abs(Edge(_windows[index].At, opposite) - line) <= _flush).ToList();
            var facing = ending.Where(index => front.Any(mover => Across(mover, _windows[index].At, side))).ToList();
            var courtesy = ending.Except(facing).Where(index => _windows[index].Role == EdgeRole.Resizable).ToList();
            if (facing.Any(index => _windows[index].Role != EdgeRole.Resizable))
            {
                facing.Clear();
            }

            // One that's also flush against a window on the line that isn't moving stays docked to that.
            bool Pinned(int index) => group.Any(third => third != index
                && Math.Abs(Edge(_windows[third].At, side) - line) <= _flush
                && Across(_windows[third].At, _windows[index].At, side)
                && !along.Contains(third));

            foreach (var index in along)
            {
                Add(new Link(index, side, side, LinkKind.Along));
            }

            foreach (var index in facing.Where(index => !Pinned(index)))
            {
                Add(new Link(index, opposite, side, LinkKind.Facing));
            }

            foreach (var index in courtesy.Where(index => !Pinned(index)))
            {
                Add(new Link(index, opposite, side, LinkKind.Courtesy));
            }
        }
    }

    private void Add(Link link)
    {
        if (!_links.Any(other => other.Window == link.Window && other.Own == link.Own))
        {
            _links.Add(link);
            _linked.Add(link.Window);
        }
    }

    /// <summary>The windows docked to the dragged one, directly or through others.</summary>
    private List<int> Group()
    {
        var group = new List<int> { _dragged };
        var others = Enumerable.Range(0, _windows.Count).Where(index => index != _dragged).ToList();
        for (var i = 0; i < group.Count; i++)
        {
            foreach (var other in others.ToList())
            {
                if (Touching(_windows[group[i]].At, _windows[other].At, _flush))
                {
                    group.Add(other);
                    others.Remove(other);
                }
            }
        }

        group.RemoveAt(0);
        return group;
    }

    /// <summary>
    /// Where the dragged window may be, given where the mouse (and snapping) would have it, with where each window
    /// that moves with it goes added to <paramref name="moves"/>. Edges that aren't being dragged are left as given.
    /// </summary>
    public TileRect Fit(TileRect wanted, List<EdgeMove> moves)
    {
        _stopped.Clear();
        var start = _windows[_dragged].At;
        var deltas = _drivers.Select(side => Edge(wanted, side) - Edge(start, side)).ToArray();

        // The line stops where the first window on it reaches its smallest size.
        for (var driver = 0; driver < _drivers.Count; driver++)
        {
            foreach (var link in _links.Where(link => link.Driver == _drivers[driver]))
            {
                var room = Room(link);
                deltas[driver] = link.Own is EdgeSide.Left or EdgeSide.Top ? Math.Min(deltas[driver], room) : Math.Max(deltas[driver], -room);
            }
        }

        // And nothing that moves ends up over a window it wasn't over: the dragged edge that took it there comes back
        // until the two just meet. Where either dragged edge of a corner could part them, it's the one that's gone
        // less far in, so the other goes on.
        var before = _windows.Select(window => window.At).ToArray();
        var moving = _linked.Append(_dragged).ToList();
        for (var pass = 0; pass < 8 * _windows.Count + 8; pass++)
        {
            var now = Places(deltas);
            var hit = Collision(before, now, moving);
            if (hit is not { } pair)
            {
                break;
            }

            var best = -1;
            var bestBack = double.MaxValue;
            for (var driver = 0; driver < _drivers.Count; driver++)
            {
                var back = In(before[pair.First], before[pair.Second], now[pair.First], now[pair.Second], _drivers[driver] is EdgeSide.Left or EdgeSide.Right);
                if (back > Math.Abs(deltas[driver]) + 0.001 || back >= bestBack)
                {
                    continue;
                }

                var trial = deltas.ToArray();
                trial[driver] = TowardsStart(trial[driver], back);
                var then = Places(trial);
                if (!Over(before[pair.First], before[pair.Second], then[pair.First], then[pair.Second]))
                {
                    best = driver;
                    bestBack = back;
                }
            }

            if (best < 0)
            {
                // Neither edge parts them by itself: both stay where they began, where nothing was over anything new.
                Array.Clear(deltas);
                break;
            }

            deltas[best] = TowardsStart(deltas[best], bestBack);
            foreach (var index in new[] { pair.First, pair.Second })
            {
                if (index != _dragged && !_links.Any(link => link.Window == index && link.Driver == _drivers[best]))
                {
                    _stopped.Add((index, bestBack));
                }
            }
        }

        var fitted = wanted;
        for (var driver = 0; driver < _drivers.Count; driver++)
        {
            fitted = With(fitted, _drivers[driver], Edge(start, _drivers[driver]) + deltas[driver]);
        }

        foreach (var link in _links)
        {
            moves.Add(new EdgeMove(link.Window, link.Own, Edge(_windows[link.Window].At, link.Own) + deltas[_drivers.IndexOf(link.Driver)]));
        }

        return fitted;
    }

    private static double TowardsStart(double delta, double back) => delta > 0 ? Math.Max(0, delta - back) : Math.Min(0, delta + back);

    /// <summary>
    /// Where every window is with the dragged edges moved this far. The dragged window's other edges are where they
    /// began (the player's height follows its width, and the apps move what's under it as it does).
    /// </summary>
    private TileRect[] Places(double[] deltas)
    {
        var places = _windows.Select(window => window.At).ToArray();
        for (var driver = 0; driver < _drivers.Count; driver++)
        {
            places[_dragged] = With(places[_dragged], _drivers[driver], Edge(_windows[_dragged].At, _drivers[driver]) + deltas[driver]);
        }

        foreach (var link in _links)
        {
            places[link.Window] = With(places[link.Window], link.Own, Edge(_windows[link.Window].At, link.Own) + deltas[_drivers.IndexOf(link.Driver)]);
        }

        return places;
    }

    /// <summary>The first window that's moved and is now over another that it wasn't over as the drag began, if any.</summary>
    private (int First, int Second)? Collision(TileRect[] before, TileRect[] now, List<int> moving)
    {
        foreach (var first in moving)
        {
            for (var second = 0; second < _windows.Count; second++)
            {
                if (second == first || moving.Contains(second) && second < first)
                {
                    continue;
                }

                // Dragged on its own, an edge may go over anything but the player and a locked window.
                if (_alone && _windows[second].Role is not (EdgeRole.Player or EdgeRole.Locked))
                {
                    continue;
                }

                if (Over(before[first], before[second], now[first], now[second]))
                {
                    return (first, second);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// True when two windows are over each other now and weren't as the drag began. Two that only touched then, a
    /// sliver over each other (places are rounded to whole pixels), may stay that sliver over.
    /// </summary>
    private bool Over(TileRect a, TileRect b, TileRect aNow, TileRect bNow)
    {
        var across = Overlap(a.Left, a.Right, b.Left, b.Right);
        var down = Overlap(a.Top, a.Bottom, b.Top, b.Bottom);
        if (across > _flush && down > _flush)
        {
            return false;
        }

        return Overlap(aNow.Left, aNow.Right, bNow.Left, bNow.Right) - Sliver(across) > 0.01
            && Overlap(aNow.Top, aNow.Bottom, bNow.Top, bNow.Bottom) - Sliver(down) > 0.01;
    }

    private double Sliver(double overlap) => overlap > 0 && overlap <= _flush ? overlap : 0;

    /// <summary>
    /// How far two windows that are now over each other have gone into each other across (or down), from the sides
    /// they began on: how far back an edge moving that way has to come to part them. Two that began one over the
    /// other (or side by side, for down) can't be parted that way at all.
    /// </summary>
    private double In(TileRect a, TileRect b, TileRect aNow, TileRect bNow, bool across)
    {
        var began = across ? Overlap(a.Left, a.Right, b.Left, b.Right) : Overlap(a.Top, a.Bottom, b.Top, b.Bottom);
        if (began > _flush)
        {
            return double.MaxValue;
        }

        var first = across ? a.Left + a.Right <= b.Left + b.Right : a.Top + a.Bottom <= b.Top + b.Bottom;
        var gone = across
            ? (first ? aNow.Right - bNow.Left : bNow.Right - aNow.Left)
            : (first ? aNow.Bottom - bNow.Top : bNow.Bottom - aNow.Top);
        return gone - Sliver(began);
    }

    /// <summary>How far a linked window's moving edge can go inwards before the window's at its smallest.</summary>
    private double Room(Link link)
    {
        var window = _windows[link.Window];
        return Math.Max(0, link.Own is EdgeSide.Left or EdgeSide.Right ? window.At.Width - window.MinWidth : window.At.Height - window.MinHeight);
    }

    /// <summary>True when the two overlap along the line of this side (so they'd meet across it, rather than corner to corner).</summary>
    private bool Across(TileRect a, TileRect b, EdgeSide side) => side is EdgeSide.Left or EdgeSide.Right
        ? Overlap(a.Top, a.Bottom, b.Top, b.Bottom) > _flush
        : Overlap(a.Left, a.Right, b.Left, b.Right) > _flush;

    private static double Overlap(double from, double to, double otherFrom, double otherTo) => Math.Min(to, otherTo) - Math.Max(from, otherFrom);

    /// <summary>True when the two are docked: side by side or one over the other, with their edges meeting.</summary>
    public static bool Touching(TileRect a, TileRect b, double tolerance)
    {
        var overlapX = a.Left < b.Right && b.Left < a.Right;
        var overlapY = a.Top < b.Bottom && b.Top < a.Bottom;
        var sideBySide = overlapY && (Math.Abs(a.Right - b.Left) <= tolerance || Math.Abs(b.Right - a.Left) <= tolerance);
        var stacked = overlapX && (Math.Abs(a.Bottom - b.Top) <= tolerance || Math.Abs(b.Bottom - a.Top) <= tolerance);
        return sideBySide || stacked;
    }

    public static double Edge(TileRect rect, EdgeSide side) => side switch
    {
        EdgeSide.Left => rect.Left,
        EdgeSide.Top => rect.Top,
        EdgeSide.Right => rect.Right,
        _ => rect.Bottom,
    };

    public static EdgeSide Opposite(EdgeSide side) => side switch
    {
        EdgeSide.Left => EdgeSide.Right,
        EdgeSide.Right => EdgeSide.Left,
        EdgeSide.Top => EdgeSide.Bottom,
        _ => EdgeSide.Top,
    };

    /// <summary><paramref name="rect"/> with one edge moved, its other edges where they were.</summary>
    public static TileRect With(TileRect rect, EdgeSide side, double value) => side switch
    {
        EdgeSide.Left => new TileRect(value, rect.Top, rect.Right - value, rect.Height),
        EdgeSide.Top => new TileRect(rect.Left, value, rect.Width, rect.Bottom - value),
        EdgeSide.Right => new TileRect(rect.Left, rect.Top, value - rect.Left, rect.Height),
        _ => new TileRect(rect.Left, rect.Top, rect.Width, value - rect.Top),
    };
}
