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
/// <item>The dragged edge is part of a line through the block (the windows docked to the dragged one). The line is made
/// of seams: windows that meet across it, each joined to the next by a window they both meet. The seam the dragged
/// window is on moves as one: the windows on its side of the line go along, and the ones against them from the other
/// side give way, their facing edges following the line both ways, down to their smallest size, where the line
/// stops.</item>
/// <item>If any window on that seam can't be resized by another window's edge (the player, the equalizer, a window that
/// sizes itself, a locked window), none of it moves but the dragged edge, which stops where it meets a window.</item>
/// <item>When the dragged seam moves, the rest of the line follows it where it can (a window corner to corner with the
/// dragged one, or another seam further along), so the line stays straight and a dragged corner doesn't end up over
/// what's past it. A seam with a window on it that can't be resized stays where it is, whole: a window docked to the
/// equalizer never comes away from it because a line it's level with was dragged.</item>
/// <item>Nothing that moves ever ends up over a window it started clear of: the dragged edge stops where the two
/// meet (snapping has already brought it there), and dragging that edge again, now flush, moves the two together. A
/// corner dragged towards a window that's diagonal from it stops whichever of its two edges has gone less far in, so
/// the other still moves. A window that was lying over another as the drag began (an editor left over the block) is
/// no part of this: edges pass under it as they always did.</item>
/// <item>Dragged on its own (Ctrl on Windows, ⌘ on the Mac), an edge moves nothing else and stops only at the player and
/// at locked windows.</item>
/// </list>
/// Lucent's own player keeps its shape as a window, so only its left or right edge is followed (its right one when its
/// top or bottom is dragged) and its height follows its width. The equalizer under it always takes its width. The apps
/// move what's under it as its height changes, so here it's only kept from growing over a locked window (the equalizer
/// under it counted in, as that moves down with it).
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
    private readonly HashSet<int> _floating = new();
    private readonly double? _shape;
    private readonly bool _fromTop;
    private readonly double _rigidUnder;

    /// <param name="windows">Every window that's shown (not minimized, not filling its screen), the dragged one included, as the drag begins.</param>
    /// <param name="dragged">The index of the window whose edge is dragged.</param>
    /// <param name="across">The left or right edge, if one of them is dragged.</param>
    /// <param name="down">The top or bottom edge, if one of them is dragged.</param>
    /// <param name="flush">Edges this close are the same edge (places are rounded to whole pixels).</param>
    /// <param name="alone">Only this window is resized (Ctrl or ⌘ is held).</param>
    /// <param name="shape">
    /// For the player, when it keeps its shape (Lucent's own player as a window): its height over its width. Not in a
    /// single window or with a classic skin, where its window's edges are dragged like any other's.
    /// </param>
    public EdgeDrag(IReadOnlyList<EdgeWindow> windows, int dragged, EdgeSide? across, EdgeSide? down, double flush = 2, bool alone = false, double? shape = null)
    {
        _windows = windows;
        _dragged = dragged;
        _flush = flush;
        _alone = alone;
        if (windows[dragged].Role == EdgeRole.Player && shape is > 0)
        {
            // It keeps its shape, so a side edge always moves; what's under it follows its bottom edge in the apps.
            _shape = shape;
            _fromTop = down is EdgeSide.Top;
            _drivers.Add(across is EdgeSide.Left ? EdgeSide.Left : EdgeSide.Right);
            _rigidUnder = RigidUnder();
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

        // A window lying over another as the drag begins isn't a wall: edges pass under it. Of two windows over each
        // other, the one docked against a window it isn't over is in its place (the equalizer with the radio lying over
        // it, say) and stays a wall; only the other is lying there. Two that are both loose, or both docked, count alike.
        bool Lie(int i, int j) =>
            Overlap(windows[i].At.Left, windows[i].At.Right, windows[j].At.Left, windows[j].At.Right) > flush
            && Overlap(windows[i].At.Top, windows[i].At.Bottom, windows[j].At.Top, windows[j].At.Bottom) > flush;
        bool Docked(int i) => Enumerable.Range(0, windows.Count).Any(j => j != i && !Lie(i, j) && Touching(windows[i].At, windows[j].At, flush));
        for (var i = 0; i < windows.Count; i++)
        {
            for (var j = i + 1; j < windows.Count; j++)
            {
                if (Lie(i, j))
                {
                    var (iDocked, jDocked) = (Docked(i), Docked(j));
                    if (!iDocked || jDocked)
                    {
                        _floating.Add(i);
                    }

                    if (!jDocked || iDocked)
                    {
                        _floating.Add(j);
                    }
                }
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
        var shaped = _shape is not null;
        var group = Group();
        bool Movable(int index) => _windows[index].Role == EdgeRole.Resizable || shaped && _windows[index].Role == EdgeRole.FitsPlayer;
        foreach (var side in _drivers)
        {
            var line = Edge(self, side);
            var opposite = Opposite(side);

            // The windows on the line: on the dragged window's side of it, and ending on it from the other side.
            var same = group.Where(index => Math.Abs(Edge(_windows[index].At, side) - line) <= _flush).ToList();
            var ending = group.Where(index => !same.Contains(index) && Math.Abs(Edge(_windows[index].At, opposite) - line) <= _flush).ToList();
            bool Meet(int a, int b) => (a == _dragged || same.Contains(a)) != (b == _dragged || same.Contains(b))
                && Across(_windows[a].At, _windows[b].At, side);

            // A seam: windows that meet across the line, and whatever meets those, and so on.
            List<int> Seam(IEnumerable<int> from, ICollection<int> taken)
            {
                var seam = from.ToList();
                for (var i = 0; i < seam.Count; i++)
                {
                    foreach (var next in same.Concat(ending).Append(_dragged))
                    {
                        if (!seam.Contains(next) && !taken.Contains(next) && Meet(seam[i], next))
                        {
                            seam.Add(next);
                        }
                    }
                }

                return seam;
            }

            // The dragged window's seam. The equalizer takes the player's width whatever else happens, so it's part of it.
            var fitted = shaped ? same.Where(index => _windows[index].Role == EdgeRole.FitsPlayer).ToList() : new List<int>();
            var own = Seam(fitted.Prepend(_dragged), Array.Empty<int>());
            if (own.Any(index => index != _dragged && !Movable(index)))
            {
                // Something on it can't be resized: only the dragged edge moves (and the equalizer with the player's).
                foreach (var index in fitted)
                {
                    Add(new Link(index, side, side, LinkKind.Along));
                }

                continue;
            }

            foreach (var index in own.Where(index => index != _dragged))
            {
                Add(same.Contains(index) ? new Link(index, side, side, LinkKind.Along) : new Link(index, opposite, side, LinkKind.Facing));
            }

            // The rest of the line follows where it can, a whole seam or none of it.
            var taken = own.ToList();
            foreach (var index in same.Concat(ending))
            {
                if (taken.Contains(index))
                {
                    continue;
                }

                var seam = Seam(new[] { index }, taken);
                taken.AddRange(seam);
                if (seam.All(Movable))
                {
                    foreach (var member in seam)
                    {
                        Add(same.Contains(member) ? new Link(member, side, side, LinkKind.Along) : new Link(member, opposite, side, LinkKind.Courtesy));
                    }
                }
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

        // The player grows taller as it grows wider: no further than leaves it clear of a locked window.
        if (_shape is not null && Math.Abs(deltas[0]) > 0.001 && LockedInTheWay(deltas[0]) is { } locked)
        {
            var asked = deltas[0];
            var (clear, over) = (0.0, asked);
            for (var step = 0; step < 60 && Math.Abs(over - clear) > 0.0005; step++)
            {
                var middle = (clear + over) / 2;
                if (LockedInTheWay(middle) is null)
                {
                    clear = middle;
                }
                else
                {
                    over = middle;
                }
            }

            deltas[0] = clear;
            _stopped.Add((locked, Math.Abs(asked - clear)));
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

        // The player keeps its shape: held to another width than the mouse asked for, its height follows.
        if (_shape is { } shape && Math.Abs(fitted.Width - wanted.Width) > 0.001)
        {
            var height = fitted.Width * shape;
            fitted = _fromTop ? new TileRect(fitted.Left, wanted.Bottom - height, fitted.Width, height) : new TileRect(fitted.Left, wanted.Top, fitted.Width, height);
        }

        foreach (var link in _links)
        {
            moves.Add(new EdgeMove(link.Window, link.Own, Edge(_windows[link.Window].At, link.Own) + deltas[_drivers.IndexOf(link.Driver)]));
        }

        return fitted;
    }

    /// <summary>
    /// The player with its side edge moved this far, as tall as its shape makes it, and with the equalizer under it
    /// (which moves down as it grows) counted in: the room the two take up.
    /// </summary>
    private TileRect PlayerRoom(double delta)
    {
        var start = _windows[_dragged].At;
        var sized = With(start, _drivers[0], Edge(start, _drivers[0]) + delta);
        var height = sized.Width * (_shape ?? start.Height / start.Width);
        return _fromTop
            ? new TileRect(sized.Left, start.Bottom - height, sized.Width, height)
            : new TileRect(sized.Left, start.Top, sized.Width, height + _rigidUnder);
    }

    /// <summary>
    /// The first window in the player's way that it (and the equalizer under it) would be over with its side edge moved
    /// this far, and wasn't as the drag began: a locked window wherever it is, and, as the player grows up by its top
    /// edge, any window above it too, where the line has put it (a window beside it that gives way is out of its way).
    /// Growing down, what's under it is moved down by the apps, so only a locked one stops it.
    /// </summary>
    private int? LockedInTheWay(double delta)
    {
        var before = PlayerRoom(0);
        var now = PlayerRoom(delta);
        var places = Places(new[] { delta });
        for (var index = 0; index < _windows.Count; index++)
        {
            var role = _windows[index].Role;
            var inTheWay = role == EdgeRole.Locked
                || _fromTop && role != EdgeRole.FitsPlayer && !_floating.Contains(index);
            if (index != _dragged && inTheWay && Over(before, _windows[index].At, now, places[index], 0.000001))
            {
                return index;
            }
        }

        return null;
    }

    /// <summary>How tall the windows that size themselves to the player are, stacked right under it: they move down as it grows.</summary>
    private double RigidUnder()
    {
        var player = _windows[_dragged].At;
        var bottom = player.Bottom;
        var total = 0.0;
        for (var found = true; found;)
        {
            found = false;
            for (var index = 0; index < _windows.Count; index++)
            {
                var window = _windows[index];
                if (index != _dragged && window.Role == EdgeRole.FitsPlayer && Math.Abs(window.At.Top - bottom) <= _flush
                    && Overlap(window.At.Left, window.At.Right, player.Left, player.Right) > _flush && window.At.Height > 0)
                {
                    total += window.At.Height;
                    bottom = window.At.Bottom;
                    found = true;
                    break;
                }
            }
        }

        return total;
    }

    private static double TowardsStart(double delta, double back) => delta > 0 ? Math.Max(0, delta - back) : Math.Min(0, delta + back);

    /// <summary>
    /// Where every window is with the dragged edges moved this far. The dragged window's other edges are where they
    /// began (the player's height follows its width, and the apps move what's under it as it does; see
    /// <see cref="LockedInTheWay"/> for what it mustn't grow over).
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

                // Dragged on its own, an edge may go over anything but the player and a locked window. So may any edge
                // go under a window that was lying over another as the drag began, and so may such a window's own.
                var wall = _windows[second].Role is EdgeRole.Player or EdgeRole.Locked;
                if (!wall && (_alone || _floating.Contains(second) || _floating.Contains(first)))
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
    private bool Over(TileRect a, TileRect b, TileRect aNow, TileRect bNow, double least = 0.01)
    {
        var across = Overlap(a.Left, a.Right, b.Left, b.Right);
        var down = Overlap(a.Top, a.Bottom, b.Top, b.Bottom);
        if (across > _flush && down > _flush)
        {
            return false;
        }

        return Overlap(aNow.Left, aNow.Right, bNow.Left, bNow.Right) - Sliver(across) > least
            && Overlap(aNow.Top, aNow.Bottom, bNow.Top, bNow.Bottom) - Sliver(down) > least;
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
