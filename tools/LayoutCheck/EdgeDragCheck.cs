using Lucent.Layout;

// Separate windows (and Lucent full screen, where the same snapper runs): dragging a window's edge or corner
// (EdgeDrag), and dropping a window that was dragged by its title bar (WindowSnap). Checked here on every tidy layout
// and every full-screen layout of each set of windows, on the screens and scalings the rest of this tool uses, on
// blocks built by opening the windows one at a time in a few orders, and with one window locked or sizing itself:
//   - every edge and corner of every window that can be dragged (the player's too), dragged a little, a fair way and
//     a long way, in and out. Afterwards no window is over another that it wasn't over before; none is under its
//     smallest size; the player, the equalizer, a locked window and one that sizes itself are as they were (the
//     equalizer takes the player's width, and only as the player's own edge is dragged); the dragged edge is no further
//     than the mouse took it and never back past where it began;
//   - the line the dragged edge is part of is made of seams (windows that meet across it, joined through the windows
//     they share): the dragged window's seam moves whole, the windows on its side going along and the ones against
//     them giving way, unless one of them can't be resized, and then only the dragged edge moves; the other seams on
//     the line follow whole where they can, and one with a window that can't be resized stays whole. Whatever the
//     rule, two windows that met across the line still meet just as they did (a window docked to the equalizer never
//     comes away from it), and a line between ordinary windows does the same dragged from either of them;
//   - the player keeps its shape, and neither it nor the equalizer under it grows over a locked window;
//   - the same on a screen at 150% and at 175%, in whole pixels as the Windows app has them, where two edges that are
//     one edge in units can be a pixel apart and edges 3 or 4 pixels apart count as the same edge;
//   - dragged back the way it came, when the same windows are on the line, everything's where it began;
//   - held on its own (Ctrl or ⌘), nothing else moves, and the edge still stops at the player and at a locked window;
//   - a window pulled a few units off its place in the block (and a few units smaller) and dropped: it ends flush
//     against every window it was flush against before, over nothing (unless that took it within reach of an edge of
//     the screen, where it may dock instead);
//   - the three layouts in the recordings this was written for (4K at 175%, 2026-12-08): the player's right edge
//     dragged with the analyzer beside the equalizer and the queue (the visuals and the analyzer both give way, nothing
//     slides under either); the artwork's top left corner dragged with the analyzer beside it and the visuals
//     corner to corner (the line between them stays straight); the library's edge dragged towards the visuals
//     (it stops flush against them); and the queue dropped a few units under the equalizer, lined up with the
//     analyzer's bottom instead (it docks under the equalizer at the equalizer's width);
//   - by name (CheckNamed): the line between the visuals and the analyzer level with the line under the equalizer,
//     dragged from each of the four windows on it; the player dragged towards a locked window under it, and under the
//     equalizer; the single window, which keeps no shape, held back by a window beside it; an edge dragged under a
//     window that was lying over the block; and the player carrying a window on another screen, each snapping to the
//     edges of its own.
internal static class EdgeDragCheck
{
    /// <summary>Edges this close are the same edge: 2 in units, and more for a layout in a scaled screen's pixels, as the Windows app has it.</summary>
    private static double Flush = 2;
    private const double SnapReach = 16;
    private const double CornerReach = 40;
    private const double DropReach = 32;

    /// <summary>The most problems reported from here, so one fault doesn't bury the log.</summary>
    private const int MostProblems = 60;

    private static readonly (EdgeSide? Across, EdgeSide? Down)[] Grips =
    {
        (EdgeSide.Left, null), (EdgeSide.Right, null), (null, EdgeSide.Top), (null, EdgeSide.Bottom),
        (EdgeSide.Left, EdgeSide.Top), (EdgeSide.Right, EdgeSide.Top), (EdgeSide.Left, EdgeSide.Bottom), (EdgeSide.Right, EdgeSide.Bottom),
    };

    private static readonly double[] Distances = { 9, 70, 400 };

    private sealed record Layout(string Name, List<string> Keys, List<EdgeWindow> Windows, TileRect? Screen = null)
    {
        public double Flush { get; init; } = 2;

        /// <summary>In a scaled screen's whole pixels, where two edges that are one edge in units can be a pixel apart.</summary>
        public bool Pixels { get; init; }
    }

    private static int _reported;
    private static int _linkedDrags;
    private static int _stoppedDrags;
    private static int _cornerCourtesies;
    private static int _drops;
    private static int _seamsFromBothSides;
    private static int _pixelLayouts;

    public static int Run(List<string> problems, IReadOnlyList<(string Name, TileRect Area)> areas, IReadOnlyList<TileWindow> everything,
        IReadOnlyList<(string Name, List<TileWindow> Windows)> sets)
    {
        var checkedCount = 0;
        foreach (var layout in Layouts(areas, everything, sets))
        {
            checkedCount++;
            Flush = layout.Flush;
            CheckDrags(problems, layout);
            if (layout.Pixels)
            {
                _pixelLayouts++;
            }
            else
            {
                CheckDrops(problems, layout);
            }
        }

        Flush = 2;
        checkedCount += CheckRecorded(problems);
        checkedCount += CheckNamed(problems);

        // The checks above only mean something if the drags did something.
        if (_linkedDrags == 0)
        {
            problems.Add("Edge drags: no drag moved a second window along with the dragged edge.");
        }

        if (_stoppedDrags == 0)
        {
            problems.Add("Edge drags: no drag was stopped by a window in its way.");
        }

        if (_cornerCourtesies == 0)
        {
            problems.Add("Edge drags: no drag had a window that only ends on the line (corner to corner with the dragged one) follow it.");
        }

        if (_drops == 0)
        {
            problems.Add("Dropped windows: no window was pulled off its place and dropped.");
        }

        if (_seamsFromBothSides == 0)
        {
            problems.Add("Edge drags: no line between two windows was dragged from both of them to compare.");
        }

        if (_pixelLayouts == 0)
        {
            problems.Add("Edge drags: no layout was checked in a scaled screen's pixels.");
        }

        Console.WriteLine($"Edge drags: {_linkedDrags} moved other windows too, {_stoppedDrags} were stopped by a window, {_cornerCourtesies} had the rest of the line follow, {_seamsFromBothSides} lines dragged from both sides came out the same, {_pixelLayouts} layouts in a scaled screen's pixels. {_drops} windows dropped.");
        if (_reported > MostProblems)
        {
            problems.Add($"Edge drags and drops: {_reported - MostProblems} more problems like the ones above.");
        }

        return checkedCount;
    }

    private static void Report(List<string> problems, string problem)
    {
        if (++_reported <= MostProblems)
        {
            problems.Add(problem);
        }
    }

    private static IEnumerable<Layout> Layouts(IReadOnlyList<(string Name, TileRect Area)> areas, IReadOnlyList<TileWindow> everything,
        IReadOnlyList<(string Name, List<TileWindow> Windows)> sets)
    {
        var random = new Random(20261208);
        var opened = new[] { TileKind.Equalizer, TileKind.Queue, TileKind.Library, TileKind.Visuals, TileKind.Artwork, TileKind.Analyzer, TileKind.Video };
        var byKind = everything.Where(window => window.Kind == TileKind.Player || opened.Contains(window.Kind)).ToDictionary(window => window.Kind, window => window);
        foreach (var (areaName, area) in areas)
        {
            foreach (var (setName, set) in sets)
            {
                var player = set.First(window => window.Kind == TileKind.Player);
                if (player.Width > area.Width || player.Height > area.Height)
                {
                    continue;
                }

                foreach (var style in FullScreenLayout.TidyStyles)
                {
                    var now = set.ToDictionary(window => window.Key, window => window.Kind == TileKind.Player
                        ? new TileRect(area.Left + (area.Width - player.Width) / 2, area.Top + (area.Height - player.Height) / 3, player.Width, player.Height)
                        : new TileRect(area.Left, area.Top, window.Width, window.Height));
                    var tidy = FullScreenLayout.ArrangeAround(area, set, now, style);
                    if (tidy.LeftOut.Count == 0 && tidy.Places.Count == set.Count)
                    {
                        var layout = Make($"{areaName}, {setName}, tidy, {style}", set, tidy.Places) with { Screen = area };
                        yield return layout;

                        // The same in whole pixels on a screen at 150% and at 175%, as the Windows app sees it.
                        yield return InPixels(layout, 1.5);
                        yield return InPixels(layout, 1.75);

                        // One window locked, and one that sizes itself (a classic skin's), each a different one each time.
                        var resizable = Enumerable.Range(0, layout.Windows.Count).Where(index => layout.Windows[index].Role == EdgeRole.Resizable).ToList();
                        if (resizable.Count > 0)
                        {
                            var locked = resizable[random.Next(resizable.Count)];
                            yield return With(layout, locked, EdgeRole.Locked, "locked");
                            var fixedOne = resizable[random.Next(resizable.Count)];
                            yield return With(layout, fixedOne, EdgeRole.Fixed, "sizing itself");
                        }
                    }

                    var full = FullScreenLayout.Arrange(area, set, style);
                    if (full.LeftOut.Count == 0 && full.Places.Count == set.Count)
                    {
                        yield return Make($"{areaName}, {setName}, full screen, {style}", set, full.Places) with { Screen = area };
                    }
                }
            }

            // Blocks built a window at a time, which come out less regular than a tidy layout.
            var first = byKind[TileKind.Player];
            if (first.Width > area.Width || first.Height > area.Height)
            {
                continue;
            }

            for (var walk = 0; walk < 12; walk++)
            {
                var order = opened.OrderBy(_ => random.Next()).ToList();
                var block = new List<DockedWindow>
                {
                    new(first.Key, first.Kind, new TileRect(area.Left + (area.Width - first.Width) / 2, area.Top + (area.Height - first.Height) / 3, first.Width, first.Height),
                        first.Width, first.Height, true),
                };
                foreach (var kind in order)
                {
                    var opening = byKind[kind];
                    var result = DockedBlock.Open(area, block, Array.Empty<TileRect>(), opening);
                    if (result.LeftOut.Count > 0 || !result.Places.TryGetValue(opening.Key, out var place))
                    {
                        continue;
                    }

                    block = block.Select(window => result.Places.TryGetValue(window.Key, out var moved) ? window with { At = moved } : window)
                        .Append(new DockedWindow(opening.Key, opening.Kind, place, opening.FixedSize ? place.Width : opening.MinWidth,
                            opening.FixedSize ? place.Height : opening.MinHeight, opening.FixedSize))
                        .ToList();
                    if (block.Count >= 3)
                    {
                        yield return new Layout($"{areaName}, opened {string.Join(", ", block.Skip(1).Select(window => window.Kind))}",
                            block.Select(window => window.Key).ToList(),
                            block.Select(window => new EdgeWindow(window.At, window.MinWidth, window.MinHeight, RoleOf(window.Kind))).ToList(), area);
                    }
                }
            }
        }
    }

    private static EdgeRole RoleOf(TileKind kind) => kind switch
    {
        TileKind.Player => EdgeRole.Player,
        TileKind.Equalizer => EdgeRole.FitsPlayer,
        _ => EdgeRole.Resizable,
    };

    private static Layout Make(string name, IReadOnlyList<TileWindow> set, IReadOnlyDictionary<string, TileRect> places) =>
        new(name, set.Select(window => window.Key).ToList(), set.Select(window =>
        {
            var at = places[window.Key];
            return new EdgeWindow(at, window.FixedSize ? at.Width : window.MinWidth, window.FixedSize ? at.Height : window.MinHeight, RoleOf(window.Kind));
        }).ToList());

    /// <summary>
    /// A layout as Windows has it on a scaled screen: each window's place and its size rounded to whole pixels (as WPF
    /// places a window), so two edges that are one edge in units can end a pixel apart, and the edges that count as the
    /// same edge are as far apart as the Windows app allows at that scaling.
    /// </summary>
    private static Layout InPixels(Layout layout, double scale)
    {
        TileRect Px(TileRect at) => new(Math.Round(at.Left * scale), Math.Round(at.Top * scale), Math.Round(at.Width * scale), Math.Round(at.Height * scale));
        return new Layout($"{layout.Name}, in pixels at {scale * 100:0}%", layout.Keys,
            layout.Windows.Select(window =>
            {
                var at = Px(window.At);
                return new EdgeWindow(at, Math.Min(Math.Ceiling(window.MinWidth * scale), at.Width), Math.Min(Math.Ceiling(window.MinHeight * scale), at.Height), window.Role);
            }).ToList(),
            layout.Screen is { } screen ? Px(screen) : null)
        {
            Flush = Math.Max(2, Math.Round(2 * scale)),
            Pixels = true,
        };
    }

    private static Layout With(Layout layout, int index, EdgeRole role, string what) =>
        new($"{layout.Name}, {layout.Keys[index]} {what}", layout.Keys,
            layout.Windows.Select((window, at) => at == index ? window with { Role = role } : window).ToList(), layout.Screen);

    private static string Describe(Layout layout, IReadOnlyList<TileRect> rects) =>
        string.Join("; ", layout.Keys.Select((key, index) => $"{key} {rects[index].Left:0.#},{rects[index].Top:0.#} {rects[index].Width:0.#}x{rects[index].Height:0.#}"));

    private static string GripName((EdgeSide? Across, EdgeSide? Down) grip) =>
        grip.Across is null ? $"{grip.Down} edge".ToLowerInvariant()
        : grip.Down is null ? $"{grip.Across} edge".ToLowerInvariant()
        : $"{grip.Down} {grip.Across} corner".ToLowerInvariant();

    /// <summary>How far two rectangles are over each other: the lesser of how far across and how far down, 0 when they aren't.</summary>
    private static double Depth(TileRect a, TileRect b)
    {
        var across = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);
        var down = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
        return across > 0 && down > 0 ? Math.Min(across, down) : 0;
    }

    /// <summary>
    /// True when two windows are over each other now and weren't before. Two whose edges were the same edge before, a
    /// sliver over each other (a tidy layout's rows can be a unit or two out between columns), may still be that sliver over.
    /// </summary>
    private static bool NewlyOver(TileRect a, TileRect b, TileRect aNow, TileRect bNow)
    {
        var across = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);
        var down = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
        if (across > Flush && down > Flush)
        {
            return false;
        }

        double Sliver(double overlap) => overlap > 0 && overlap <= Flush ? overlap : 0;
        return Math.Min(aNow.Right, bNow.Right) - Math.Max(aNow.Left, bNow.Left) - Sliver(across) > 0.5
            && Math.Min(aNow.Bottom, bNow.Bottom) - Math.Max(aNow.Top, bNow.Top) - Sliver(down) > 0.5;
    }

    private static double Overlap(TileRect a, TileRect b, EdgeSide side) => side is EdgeSide.Left or EdgeSide.Right
        ? Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top)
        : Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);

    /// <summary>Where the mouse would have the dragged window: its dragged edges moved, no smaller than its smallest. The player keeps its shape.</summary>
    private static TileRect Wanted(EdgeWindow window, (EdgeSide? Across, EdgeSide? Down) grip, double dx, double dy, bool keepsShape = true)
    {
        var start = window.At;
        if (window.Role == EdgeRole.Player && keepsShape)
        {
            // Between its normal size and two and a half times that, as wide as the mouse makes it (or as its height makes it).
            var shape = start.Height / start.Width;
            var normal = Math.Min(start.Width, window.MinWidth > 0 ? window.MinWidth : 520);
            var grow = grip.Across is EdgeSide.Left ? -dx : grip.Across is EdgeSide.Right ? dx : (grip.Down is EdgeSide.Top ? -dy : dy) / shape;
            var width = Math.Clamp(start.Width + grow, normal, normal * 2.5);
            var left = grip.Across is EdgeSide.Left ? start.Right - width : start.Left;
            var height = width * shape;
            return new TileRect(left, grip.Down is EdgeSide.Top ? start.Bottom - height : start.Top, width, height);
        }

        var edges = new[] { start.Left, start.Top, start.Right, start.Bottom };
        if (grip.Across is EdgeSide.Left)
        {
            edges[0] = Math.Min(start.Left + dx, start.Right - window.MinWidth);
        }
        else if (grip.Across is EdgeSide.Right)
        {
            edges[2] = Math.Max(start.Right + dx, start.Left + window.MinWidth);
        }

        if (grip.Down is EdgeSide.Top)
        {
            edges[1] = Math.Min(start.Top + dy, start.Bottom - window.MinHeight);
        }
        else if (grip.Down is EdgeSide.Bottom)
        {
            edges[3] = Math.Max(start.Bottom + dy, start.Top + window.MinHeight);
        }

        return new TileRect(edges[0], edges[1], edges[2] - edges[0], edges[3] - edges[1]);
    }

    /// <summary>The layout after a drag: the dragged window where it was fitted, each linked window's edge where it was sent.</summary>
    private static List<TileRect> After(Layout layout, int dragged, TileRect fit, IReadOnlyList<EdgeMove> moves)
    {
        var after = layout.Windows.Select(window => window.At).ToList();
        var start = after[dragged];
        // The player's height follows its width, and the apps move what's under it; only its sides are checked here.
        after[dragged] = layout.Windows[dragged].Role == EdgeRole.Player ? new TileRect(fit.Left, start.Top, fit.Width, start.Height) : fit;
        foreach (var move in moves)
        {
            after[move.Window] = EdgeDrag.With(after[move.Window], move.Edge, move.To);
        }

        return after;
    }

    private static List<EdgeSide> Drivers(EdgeWindow window, (EdgeSide? Across, EdgeSide? Down) grip)
    {
        if (window.Role == EdgeRole.Player)
        {
            return new List<EdgeSide> { grip.Across is EdgeSide.Left ? EdgeSide.Left : EdgeSide.Right };
        }

        var drivers = new List<EdgeSide>();
        if (grip.Across is { } across)
        {
            drivers.Add(across);
        }

        if (grip.Down is { } down)
        {
            drivers.Add(down);
        }

        return drivers;
    }

    private static void CheckDrags(List<string> problems, Layout layout)
    {
        var before = layout.Windows.Select(window => window.At).ToList();
        for (var dragged = 0; dragged < layout.Windows.Count; dragged++)
        {
            var window = layout.Windows[dragged];
            if (window.Role is not (EdgeRole.Resizable or EdgeRole.Player))
            {
                continue;
            }

            foreach (var grip in Grips)
            {
                // The player only has a width to drag: its left edge, its right one, and (the same as its right) its bottom.
                if (window.Role == EdgeRole.Player && grip is not ((EdgeSide.Left, null) or (EdgeSide.Right, null) or (null, EdgeSide.Bottom)))
                {
                    continue;
                }

                foreach (var distance in Distances)
                {
                    foreach (var (signX, signY) in new[] { (1, 1), (-1, -1), (1, -1), (-1, 1) })
                    {
                        if ((grip.Across is null || grip.Down is null) && signX != signY)
                        {
                            continue;
                        }

                        var name = $"Edge drags, {layout.Name}: the {layout.Keys[dragged]}'s {GripName(grip)} dragged {signX * distance:0}, {signY * distance:0}";
                        CheckDrag(problems, name, layout, before, dragged, grip, signX * distance, signY * distance, alone: false);
                    }
                }

                CheckDrag(problems, $"Edge drags, {layout.Name}: the {layout.Keys[dragged]}'s {GripName(grip)} dragged on its own", layout, before, dragged, grip, -150, -150, alone: true);
                CheckDrag(problems, $"Edge drags, {layout.Name}: the {layout.Keys[dragged]}'s {GripName(grip)} dragged on its own", layout, before, dragged, grip, 150, 150, alone: true);
            }
        }
    }

    private static void CheckDrag(List<string> problems, string name, Layout layout, List<TileRect> before, int dragged,
        (EdgeSide? Across, EdgeSide? Down) grip, double dx, double dy, bool alone)
    {
        var windows = layout.Windows;
        var window = windows[dragged];
        var start = window.At;
        var wanted = Wanted(window, grip, dx, dy);
        double? shape = window.Role == EdgeRole.Player ? start.Height / start.Width : null;
        var drag = new EdgeDrag(windows, dragged, grip.Across, grip.Down, Flush, alone, shape);
        var moves = new List<EdgeMove>();
        var fit = drag.Fit(wanted, moves);
        var after = After(layout, dragged, fit, moves);
        var drivers = Drivers(window, grip);
        var problemsBefore = _reported;
        string Places() => $" Before: {Describe(layout, before)}. After: {Describe(layout, after)}.";

        if (moves.Count > 0)
        {
            _linkedDrags++;
        }

        if (drag.Stopped.Count > 0)
        {
            _stoppedDrags++;
        }

        // No further than the mouse took it, and never back past where it began. Edges that aren't dragged stay.
        foreach (var side in new[] { EdgeSide.Left, EdgeSide.Top, EdgeSide.Right, EdgeSide.Bottom })
        {
            var from = EdgeDrag.Edge(start, side);
            var to = EdgeDrag.Edge(wanted, side);
            var got = EdgeDrag.Edge(fit, side);
            if (got < Math.Min(from, to) - 0.01 || got > Math.Max(from, to) + 0.01)
            {
                Report(problems, $"{name}: its {side} edge began at {from:0.#}, was dragged to {to:0.#}, and ended at {got:0.#}.{Places()}");
            }
        }

        for (var index = 0; index < windows.Count; index++)
        {
            var other = windows[index];
            var was = before[index];
            var now = after[index];
            if (now.Width < other.MinWidth - 0.5 || now.Height < other.MinHeight - 0.5)
            {
                Report(problems, $"{name}: the {layout.Keys[index]} ended {now.Width:0.#}x{now.Height:0.#}, under its smallest, {other.MinWidth:0.#}x{other.MinHeight:0.#}.{Places()}");
            }

            if (index == dragged)
            {
                continue;
            }

            var sidesOnly = other.Role == EdgeRole.FitsPlayer && window.Role == EdgeRole.Player && !alone
                && Math.Abs(now.Top - was.Top) < 0.01 && Math.Abs(now.Bottom - was.Bottom) < 0.01;
            if ((other.Role != EdgeRole.Resizable || alone) && now != was && !sidesOnly)
            {
                Report(problems, $"{name}: the {layout.Keys[index]} was moved or resized, but it {(alone ? "wasn't the one dragged" : "can't be resized by another window")}.{Places()}");
            }

            for (var second = index + 1; second < windows.Count; second++)
            {
                if (second != dragged && NewlyOver(before[index], before[second], after[index], after[second]))
                {
                    Report(problems, $"{name}: the {layout.Keys[index]} ended over the {layout.Keys[second]}.{Places()}");
                }
            }

            // On its own, an edge may go over ordinary windows, but not the player or a locked one.
            if (NewlyOver(before[index], start, after[index], after[dragged]) && (!alone || other.Role is EdgeRole.Player or EdgeRole.Locked))
            {
                Report(problems, $"{name}: it ended over the {layout.Keys[index]}.{Places()}");
            }
        }

        // The player grows taller as it grows wider, and the equalizer under it moves down: neither ends over a locked window.
        if (shape is not null)
        {
            var under = windows.Where(other => other.Role == EdgeRole.FitsPlayer && Math.Abs(other.At.Top - start.Bottom) <= Flush
                && Math.Min(other.At.Right, start.Right) - Math.Max(other.At.Left, start.Left) > Flush).Sum(other => other.At.Height);
            var fromTop = grip.Down is EdgeSide.Top;
            var roomBefore = new TileRect(start.Left, start.Top, start.Width, start.Height + (fromTop ? 0 : under));
            var roomAfter = new TileRect(fit.Left, fit.Top, fit.Width, fit.Height + (fromTop ? 0 : under));
            if (Math.Abs(fit.Height - fit.Width * shape.Value) > 0.01)
            {
                Report(problems, $"{name}: the player ended {fit.Width:0.#}x{fit.Height:0.#}, which isn't its shape (it began {start.Width:0.#}x{start.Height:0.#}).{Places()}");
            }

            for (var index = 0; index < windows.Count; index++)
            {
                if (index != dragged && windows[index].Role == EdgeRole.Locked && NewlyOver(roomBefore, before[index], roomAfter, before[index]))
                {
                    Report(problems, $"{name}: the player (with the equalizer under it) grew to {roomAfter}, over the locked {layout.Keys[index]}.{Places()}");
                }
            }
        }

        if (alone)
        {
            return;
        }

        // The line each dragged edge is part of is made of seams (windows that meet across it, joined through the
        // windows they share), and each seam moves whole or not at all.
        var group = Group(before, dragged);
        bool Movable(int index) => windows[index].Role == EdgeRole.Resizable || shape is not null && windows[index].Role == EdgeRole.FitsPlayer;
        foreach (var side in drivers)
        {
            var opposite = EdgeDrag.Opposite(side);
            var line = EdgeDrag.Edge(start, side);
            var delta = EdgeDrag.Edge(fit, side) - line;
            var same = group.Where(index => Math.Abs(EdgeDrag.Edge(before[index], side) - line) <= Flush).ToList();
            var ending = group.Where(index => !same.Contains(index) && Math.Abs(EdgeDrag.Edge(before[index], opposite) - line) <= Flush).ToList();
            var onLine = same.Concat(ending).Append(dragged).ToList();
            bool OnSame(int index) => index == dragged || same.Contains(index);
            bool Meet(int a, int b) => OnSame(a) != OnSame(b) && Overlap(before[a], before[b], side) > Flush;

            // Which seam each window on the line is on.
            var seamOf = new Dictionary<int, int>();
            foreach (var from in onLine)
            {
                if (seamOf.ContainsKey(from))
                {
                    continue;
                }

                var seam = new List<int> { from };
                seamOf[from] = from;
                for (var i = 0; i < seam.Count; i++)
                {
                    foreach (var next in onLine.Where(next => !seamOf.ContainsKey(next) && Meet(seam[i], next)).ToList())
                    {
                        seamOf[next] = from;
                        seam.Add(next);
                    }
                }
            }

            // The dragged window's: with the player, the equalizer that takes its width is part of it.
            var fitted = shape is not null ? same.Where(index => windows[index].Role == EdgeRole.FitsPlayer).ToList() : new List<int>();
            var ownSeams = fitted.Append(dragged).Select(index => seamOf[index]).ToHashSet();
            var own = onLine.Where(index => ownSeams.Contains(seamOf[index])).ToList();
            var ownMoves = own.All(index => index == dragged || Movable(index));
            var moving = new HashSet<int>();
            if (ownMoves)
            {
                foreach (var seam in onLine.GroupBy(index => seamOf[index]))
                {
                    if (ownSeams.Contains(seam.Key) || seam.All(Movable))
                    {
                        moving.UnionWith(seam);
                    }
                }
            }
            else
            {
                moving.UnionWith(fitted);
            }

            for (var index = 0; index < windows.Count; index++)
            {
                if (index == dragged)
                {
                    continue;
                }

                var sameMoved = EdgeDrag.Edge(after[index], side) - EdgeDrag.Edge(before[index], side);
                var otherMoved = EdgeDrag.Edge(after[index], opposite) - EdgeDrag.Edge(before[index], opposite);
                var goesAlong = moving.Contains(index) && same.Contains(index);
                var givesWay = moving.Contains(index) && ending.Contains(index);
                if (goesAlong && Math.Abs(sameMoved - delta) > 0.01)
                {
                    Report(problems, $"{name}: the {layout.Keys[index]}'s {side} edge is on the dragged line, which moved {delta:0.#}, but it moved {sameMoved:0.#}.{Places()}");
                }
                else if (!goesAlong && Math.Abs(sameMoved) > 0.01)
                {
                    Report(problems, $"{name}: the {layout.Keys[index]}'s {side} edge moved {sameMoved:0.#}, but it isn't on the dragged line with the windows that go along, or its part of the line can't move.{Places()}");
                }

                if (givesWay && Math.Abs(otherMoved - delta) > 0.01)
                {
                    Report(problems, $"{name}: the {layout.Keys[index]} is against the dragged line, which moved {delta:0.#}, but its {opposite} edge moved {otherMoved:0.#}.{Places()}");
                }
                else if (!givesWay && Math.Abs(otherMoved) > 0.01)
                {
                    Report(problems, $"{name}: the {layout.Keys[index]}'s {opposite} edge moved {otherMoved:0.#}, but it isn't against the dragged line, or its part of the line can't move.{Places()}");
                }
                else if (givesWay && !own.Contains(index) && Math.Abs(otherMoved) > 0.01)
                {
                    _cornerCourtesies++;
                }
            }

            // Whatever the rule: two windows that met across the line still meet just as they did. No gap opens between
            // them and neither goes into the other (a window docked to the equalizer never comes away from it). Only
            // the dragged edge itself may come away, and only from a seam that can't move.
            foreach (var a in onLine.Where(OnSame))
            {
                foreach (var e in onLine.Where(index => !OnSame(index) && Meet(a, index)))
                {
                    var apartBefore = EdgeDrag.Edge(before[e], opposite) - EdgeDrag.Edge(before[a], side);
                    var apartAfter = EdgeDrag.Edge(after[e], opposite) - EdgeDrag.Edge(after[a], side);
                    if (Math.Abs(apartAfter - apartBefore) > 0.01 && !(a == dragged && !ownMoves))
                    {
                        Report(problems, $"{name}: the {layout.Keys[a]} and the {layout.Keys[e]} met across the dragged line, and ended {apartAfter - apartBefore:0.#} apart.{Places()}");
                    }
                }
            }

            // Dragged from the window on the other side of it, a line between ordinary windows does just the same.
            if (drivers.Count == 1 && ownMoves && _reported == problemsBefore && onLine.All(index => windows[index].Role == EdgeRole.Resizable))
            {
                foreach (var e in own.Where(index => index != dragged && Meet(dragged, index) && Math.Abs(EdgeDrag.Edge(before[index], opposite) - line) < 0.01))
                {
                    var other = side is EdgeSide.Left or EdgeSide.Right ? ((EdgeSide?)opposite, (EdgeSide?)null) : ((EdgeSide?)null, (EdgeSide?)opposite);
                    var otherDrag = new EdgeDrag(windows, e, other.Item1, other.Item2, Flush);
                    var otherMoves = new List<EdgeMove>();
                    var otherFit = otherDrag.Fit(Wanted(windows[e], other, dx, dy), otherMoves);
                    var mirrored = After(layout, e, otherFit, otherMoves);
                    _seamsFromBothSides++;
                    for (var index = 0; index < windows.Count; index++)
                    {
                        if (Math.Abs(mirrored[index].Left - after[index].Left) > 0.01 || Math.Abs(mirrored[index].Top - after[index].Top) > 0.01
                            || Math.Abs(mirrored[index].Right - after[index].Right) > 0.01 || Math.Abs(mirrored[index].Bottom - after[index].Bottom) > 0.01)
                        {
                            Report(problems, $"{name}: dragged from the {layout.Keys[e]} on the other side of that line instead, the {layout.Keys[index]} ends at {mirrored[index]}, not {after[index]}.{Places()}");
                            break;
                        }
                    }
                }
            }
        }

        // Dragged back the way it came, with the same windows on the line: everything's where it began.
        // (Not a corner in pixels: taken round the corner of a neighbour it was a pixel over, it can't come back past it
        // in one go, as that pixel would be a new overlap; it stops flush, and the next drag takes it the rest.)
        if (_reported == problemsBefore && window.Role != EdgeRole.Player && fit != start && !(layout.Pixels && drivers.Count == 2))
        {
            var then = windows.Select((other, index) => other with { At = after[index] }).ToList();
            var back = new EdgeDrag(then, dragged, grip.Across, grip.Down, Flush);
            if (back.Links.OrderBy(link => link).SequenceEqual(drag.Links.OrderBy(link => link)))
            {
                var backMoves = new List<EdgeMove>();
                var returned = back.Fit(start, backMoves);
                var restored = After(new Layout(layout.Name, layout.Keys, then), dragged, returned, backMoves);
                for (var index = 0; index < windows.Count; index++)
                {
                    // In pixels, an edge that began a pixel over its neighbour's comes back flush against it instead.
                    var within = layout.Pixels ? Flush : 0.01;
                    if (Math.Abs(restored[index].Left - before[index].Left) > within || Math.Abs(restored[index].Top - before[index].Top) > within
                        || Math.Abs(restored[index].Right - before[index].Right) > within || Math.Abs(restored[index].Bottom - before[index].Bottom) > within)
                    {
                        Report(problems, $"{name}, then dragged back: the {layout.Keys[index]} is at {restored[index]}, not back at {before[index]}.{Places()}");
                    }
                }
            }
        }
    }

    /// <summary>The windows docked to this one, directly or through others (not itself).</summary>
    private static List<int> Group(IReadOnlyList<TileRect> rects, int from)
    {
        var group = new List<int> { from };
        var others = Enumerable.Range(0, rects.Count).Where(index => index != from).ToList();
        for (var i = 0; i < group.Count; i++)
        {
            foreach (var other in others.ToList())
            {
                if (EdgeDrag.Touching(rects[group[i]], rects[other], Flush))
                {
                    group.Add(other);
                    others.Remove(other);
                }
            }
        }

        group.RemoveAt(0);
        return group;
    }

    /// <summary>Where a window dragged by its title bar to <paramref name="dropped"/> ends: snapped as it's dragged, then settled as it's let go.</summary>
    private static TileRect Drop(TileRect dropped, IReadOnlyList<TileRect> others, TileRect? screen, EdgeWindow window)
    {
        var targets = others.Select(other => new SnapTarget(other, false)).ToList();
        if (screen is { } area)
        {
            targets.Add(new SnapTarget(area, true));
        }

        var (dx, dy) = WindowSnap.Offset(new[] { dropped }, targets, SnapReach);
        var snapped = new TileRect(dropped.Left + dx, dropped.Top + dy, dropped.Width, dropped.Height);
        return WindowSnap.Settle(snapped, others, window.MinWidth, window.MinHeight, window.Role == EdgeRole.Resizable, Flush, SnapReach, DropReach, CornerReach);
    }

    private static void CheckDrops(List<string> problems, Layout layout)
    {
        var nudges = new (double X, double Y)[] { (5, 0), (-5, 0), (0, 6), (0, -6), (7, -4), (-9, 11), (12, 12), (-3, -13) };
        var trims = new (double Width, double Height)[] { (0, 0), (-5, 0), (0, -7), (-6, -4) };
        var before = layout.Windows.Select(window => window.At).ToList();
        for (var index = 0; index < layout.Windows.Count; index++)
        {
            var window = layout.Windows[index];
            if (window.Role != EdgeRole.Resizable)
            {
                continue;
            }

            var at = window.At;
            var others = before.Where((_, other) => other != index).ToList();

            // The sides it's docked on: a window flush against it there, beside it for more than a sliver.
            var docked = new[] { EdgeSide.Left, EdgeSide.Top, EdgeSide.Right, EdgeSide.Bottom }.Where(side => others.Any(other =>
                Math.Abs(EdgeDrag.Edge(other, EdgeDrag.Opposite(side)) - EdgeDrag.Edge(at, side)) <= 0.01 && Overlap(at, other, side) > SnapReach + Flush)).ToList();
            if (docked.Count == 0)
            {
                continue;
            }

            foreach (var (nudgeX, nudgeY) in nudges)
            {
                foreach (var (trimWidth, trimHeight) in trims)
                {
                    if (at.Width + trimWidth < window.MinWidth || at.Height + trimHeight < window.MinHeight)
                    {
                        continue;
                    }

                    var dropped = new TileRect(at.Left + nudgeX, at.Top + nudgeY, at.Width + trimWidth, at.Height + trimHeight);

                    // Dropped within reach of an edge of the screen it wasn't at before, it may dock there instead.
                    if (layout.Screen is { } screen && new[] { EdgeSide.Left, EdgeSide.Top, EdgeSide.Right, EdgeSide.Bottom }.Any(side =>
                            Math.Abs(EdgeDrag.Edge(dropped, side) - EdgeDrag.Edge(screen, side)) <= SnapReach
                            && Math.Abs(EdgeDrag.Edge(at, side) - EdgeDrag.Edge(screen, side)) > 0.01))
                    {
                        continue;
                    }

                    _drops++;
                    var ended = Drop(dropped, others, layout.Screen, window);
                    var name = $"Dropped windows, {layout.Name}: the {layout.Keys[index]} dropped {nudgeX:0}, {nudgeY:0} from its place{(trimWidth != 0 || trimHeight != 0 ? $", {-trimWidth:0} narrower and {-trimHeight:0} shorter" : "")}";
                    foreach (var side in docked)
                    {
                        if (Math.Abs(EdgeDrag.Edge(ended, side) - EdgeDrag.Edge(at, side)) > 0.01)
                        {
                            Report(problems, $"{name}: its {side} edge was flush against a window at {EdgeDrag.Edge(at, side):0.#} and ended at {EdgeDrag.Edge(ended, side):0.#} (it was at {at}, dropped at {dropped}, ended at {ended}). Others: {string.Join("; ", others)}.");
                        }
                    }

                    if (others.Any(other => NewlyOver(at, other, ended, other)))
                    {
                        Report(problems, $"{name}: it ended over another window (it was at {at}, dropped at {dropped}, ended at {ended}). Others: {string.Join("; ", others)}.");
                    }

                    if (ended.Width < window.MinWidth - 0.5 || ended.Height < window.MinHeight - 0.5)
                    {
                        Report(problems, $"{name}: it ended {ended.Width:0.#}x{ended.Height:0.#}, under its smallest.");
                    }
                }
            }
        }
    }

    /// <summary>The layouts in the three recordings (a 3840x2160 screen at 175%, so 2194 units wide and 1186 tall over the taskbar).</summary>
    private static int CheckRecorded(List<string> problems)
    {
        var keys = new List<string> { "Player", "Equalizer", "Queue", "Visuals", "Analyzer", "Library", "Artwork" };
        EdgeWindow Window(string key, TileRect at) => key switch
        {
            "Player" => new EdgeWindow(at, at.Width, at.Height, EdgeRole.Player),
            "Equalizer" => new EdgeWindow(at, at.Width, at.Height, EdgeRole.FitsPlayer),
            "Queue" => new EdgeWindow(at, 300, 160, EdgeRole.Resizable),
            "Visuals" => new EdgeWindow(at, 360, 240, EdgeRole.Resizable),
            "Analyzer" => new EdgeWindow(at, 440, 220, EdgeRole.Resizable),
            "Library" => new EdgeWindow(at, 280, 200, EdgeRole.Resizable),
            _ => new EdgeWindow(at, 200, 236, EdgeRole.Resizable),
        };

        void Expect(string name, Layout layout, IReadOnlyList<TileRect> after, string key, EdgeSide side, double value)
        {
            var got = EdgeDrag.Edge(after[layout.Keys.IndexOf(key)], side);
            if (Math.Abs(got - value) > 0.01)
            {
                problems.Add($"{name}: the {key}'s {side} edge should end at {value:0.#}, and ended at {got:0.#}. {Describe(layout, after)}.");
            }
        }

        void NothingOver(string name, Layout layout, IReadOnlyList<TileRect> after)
        {
            for (var first = 0; first < after.Count; first++)
            {
                for (var second = first + 1; second < after.Count; second++)
                {
                    if (WindowSnap.Overlapping(after[first], after[second], Flush))
                    {
                        problems.Add($"{name}: the {layout.Keys[first]} ended over the {layout.Keys[second]}. {Describe(layout, after)}.");
                    }
                }
            }
        }

        // First recording: the player's column, the visuals over the analyzer beside it (the analyzer beside the equalizer
        // and the queue, and ending a little lower than the queue), the library over the artwork on the right.
        var first = new Layout("first recording", keys, new List<EdgeWindow>
        {
            Window("Player", new TileRect(111, 77, 520, 219)),
            Window("Equalizer", new TileRect(111, 296, 520, 393)),
            Window("Queue", new TileRect(111, 689, 520, 448)),
            Window("Visuals", new TileRect(631, 77, 986, 540)),
            Window("Analyzer", new TileRect(631, 617, 986, 529)),
            Window("Library", new TileRect(1617, 77, 549, 529)),
            Window("Artwork", new TileRect(1617, 606, 549, 531)),
        });

        // The player's right edge dragged right: the equalizer and the queue go with it, and the visuals and the analyzer
        // both give way. Before, only the visuals did (the analyzer isn't beside the player itself), so the equalizer and
        // the queue slid under the analyzer.
        {
            var name = "Edge drags, first recording: the player's right edge dragged 100 to the right";
            var drag = new EdgeDrag(first.Windows, 0, EdgeSide.Right, null, Flush, false, 219.0 / 520);
            var moves = new List<EdgeMove>();
            var fit = drag.Fit(Wanted(first.Windows[0], (EdgeSide.Right, null), 100, 0), moves);
            var after = After(first, 0, fit, moves);
            Expect(name, first, after, "Player", EdgeSide.Right, 731);
            Expect(name, first, after, "Equalizer", EdgeSide.Right, 731);
            Expect(name, first, after, "Queue", EdgeSide.Right, 731);
            Expect(name, first, after, "Visuals", EdgeSide.Left, 731);
            Expect(name, first, after, "Analyzer", EdgeSide.Left, 731);
            Expect(name, first, after, "Visuals", EdgeSide.Right, 1617);
            Expect(name, first, after, "Library", EdgeSide.Left, 1617);
            NothingOver(name, first, after);

            // And a long way: the line stops where the analyzer is at its narrowest, and nothing's covered.
            name = "Edge drags, first recording: the player's right edge dragged 700 to the right";
            moves.Clear();
            fit = drag.Fit(Wanted(first.Windows[0], (EdgeSide.Right, null), 700, 0), moves);
            after = After(first, 0, fit, moves);
            Expect(name, first, after, "Player", EdgeSide.Right, 631 + 986 - 440);
            Expect(name, first, after, "Analyzer", EdgeSide.Left, 631 + 986 - 440);
            Expect(name, first, after, "Visuals", EdgeSide.Left, 631 + 986 - 440);
            NothingOver(name, first, after);
        }

        // The line between the visuals and the analyzer, dragged down: the analyzer gives way, and nothing else moves.
        {
            var name = "Edge drags, first recording: the visuals' bottom edge dragged 80 down";
            var drag = new EdgeDrag(first.Windows, 3, null, EdgeSide.Bottom, Flush);
            var moves = new List<EdgeMove>();
            var fit = drag.Fit(Wanted(first.Windows[3], (null, EdgeSide.Bottom), 0, 80), moves);
            var after = After(first, 3, fit, moves);
            Expect(name, first, after, "Visuals", EdgeSide.Bottom, 697);
            Expect(name, first, after, "Analyzer", EdgeSide.Top, 697);
            Expect(name, first, after, "Equalizer", EdgeSide.Bottom, 689);
            NothingOver(name, first, after);
        }

        // Second recording: the queue dragged back under the equalizer. Its bottom came within reach of the analyzer's
        // bottom before its top reached the equalizer, so it lined up with the analyzer and stayed a few units under the
        // equalizer, a few units narrower than it. Now the equalizer's bottom wins, and it takes the equalizer's width.
        {
            var others = first.Windows.Where((_, index) => index != 2).Select(window => window.At).ToList();
            var screen = new TileRect(0, 0, 2194, 1186);
            foreach (var (left, top, width) in new[] { (114.0, 700.0, 514.0), (117.0, 696.0, 514.0), (108.0, 703.0, 520.0), (111.0, 699.5, 516.0), (120.0, 684.0, 505.0) })
            {
                var dropped = new TileRect(left, top, width, 448);
                var ended = Drop(dropped, others, screen, first.Windows[2]);
                var name = $"Dropped windows, second recording: the queue dropped at {dropped}";

                // Still being dragged, it's already under the equalizer: that edge wins over the analyzer's bottom line.
                var (_, down) = WindowSnap.Offset(new[] { dropped }, others.Select(other => new SnapTarget(other, false)).Append(new SnapTarget(screen, true)).ToList(), SnapReach);
                if (Math.Abs(top + down - 689) > 0.01)
                {
                    problems.Add($"{name}: as it's dragged there it should snap right under the equalizer (its top at 689), and snapped to {top + down:0.#}.");
                }
                if (Math.Abs(ended.Top - 689) > 0.01 || Math.Abs(ended.Left - 111) > 0.01 || Math.Abs(ended.Right - 631) > 0.01)
                {
                    problems.Add($"{name}: it should end right under the equalizer and as wide (111 to 631, its top at 689), and ended at {ended}.");
                }

                if (others.Any(other => WindowSnap.Overlapping(ended, other, Flush)))
                {
                    problems.Add($"{name}: it ended over another window, at {ended}.");
                }
            }
        }

        // Third recording: the queue wider than the equalizer and a sliver short of its right edge, the artwork beside
        // the analyzer and corner to corner with the visuals, the library over the artwork and apart from the visuals.
        var third = new Layout("third recording", keys, new List<EdgeWindow>
        {
            Window("Player", new TileRect(323, 80, 520, 219)),
            Window("Equalizer", new TileRect(323, 299, 520, 387)),
            Window("Queue", new TileRect(211, 686, 629, 518)),
            Window("Visuals", new TileRect(843, 80, 690, 541)),
            Window("Analyzer", new TileRect(843, 621, 690, 528)),
            Window("Library", new TileRect(1819, 80, 375, 561)),
            Window("Artwork", new TileRect(1533, 641, 661, 500)),
        });

        // The artwork's top left corner dragged up and to the left: the analyzer gives way, the visuals (corner to corner
        // with the artwork) keep the line straight, and the library over the artwork gives way upwards. Before, only the
        // analyzer moved, and the corner slid over the visuals.
        {
            var name = "Edge drags, third recording: the artwork's top left corner dragged 100 left and 60 up";
            var drag = new EdgeDrag(third.Windows, 6, EdgeSide.Left, EdgeSide.Top, Flush);
            var moves = new List<EdgeMove>();
            var fit = drag.Fit(Wanted(third.Windows[6], (EdgeSide.Left, EdgeSide.Top), -100, -60), moves);
            var after = After(third, 6, fit, moves);
            Expect(name, third, after, "Artwork", EdgeSide.Left, 1433);
            Expect(name, third, after, "Artwork", EdgeSide.Top, 581);
            Expect(name, third, after, "Analyzer", EdgeSide.Right, 1433);
            Expect(name, third, after, "Visuals", EdgeSide.Right, 1433);
            Expect(name, third, after, "Library", EdgeSide.Bottom, 581);
            Expect(name, third, after, "Library", EdgeSide.Left, 1819);
            NothingOver(name, third, after);
        }

        // The library's left edge dragged towards the visuals: it stops flush against them instead of sliding over, and
        // from there (now flush) the same edge moves the two together.
        {
            var name = "Edge drags, third recording: the library's left edge dragged 400 to the left";
            var drag = new EdgeDrag(third.Windows, 5, EdgeSide.Left, null, Flush);
            var moves = new List<EdgeMove>();
            var fit = drag.Fit(Wanted(third.Windows[5], (EdgeSide.Left, null), -400, 0), moves);
            var after = After(third, 5, fit, moves);
            Expect(name, third, after, "Library", EdgeSide.Left, 1533);
            Expect(name, third, after, "Visuals", EdgeSide.Right, 1533);
            NothingOver(name, third, after);

            name = "Edge drags, third recording: the library's left edge, now flush against the visuals, dragged 100 further";
            var then = third.Windows.Select((window, index) => window with { At = after[index] }).ToList();
            var layout = new Layout(third.Name, keys, then);
            drag = new EdgeDrag(then, 5, EdgeSide.Left, null, Flush);
            moves.Clear();
            fit = drag.Fit(Wanted(then[5], (EdgeSide.Left, null), -100, 0), moves);
            var further = After(layout, 5, fit, moves);
            Expect(name, layout, further, "Library", EdgeSide.Left, 1433);
            Expect(name, layout, further, "Visuals", EdgeSide.Right, 1433);
            NothingOver(name, layout, further);
        }

        // The queue's top right corner dragged up and to the right, towards the analyzer beside it and the equalizer over
        // it: neither edge goes over either (the equalizer sizes itself, and the analyzer is held by the line of the
        // player's column, which doesn't move).
        {
            var name = "Edge drags, third recording: the queue's top right corner dragged 80 right and 80 up";
            var drag = new EdgeDrag(third.Windows, 2, EdgeSide.Right, EdgeSide.Top, Flush);
            var moves = new List<EdgeMove>();
            var fit = drag.Fit(Wanted(third.Windows[2], (EdgeSide.Right, EdgeSide.Top), 80, -80), moves);
            var after = After(third, 2, fit, moves);
            Expect(name, third, after, "Queue", EdgeSide.Top, 686);
            Expect(name, third, after, "Equalizer", EdgeSide.Bottom, 686);
            NothingOver(name, third, after);
        }

        return 8;
    }

    /// <summary>Cases a review of the rule turned up (2026-12-08), each by name.</summary>
    private static int CheckNamed(List<string> problems)
    {
        var count = 0;
        List<TileRect> Dragged(string name, List<string> keys, List<EdgeWindow> windows, int dragged, EdgeSide? across, EdgeSide? down, double dx, double dy,
            double? shape, params (string Key, EdgeSide Side, double Value)[] expected)
        {
            count++;
            var layout = new Layout(name, keys, windows);
            var drag = new EdgeDrag(windows, dragged, across, down, Flush, false, shape);
            var moves = new List<EdgeMove>();
            var fit = drag.Fit(Wanted(windows[dragged], (across, down), dx, dy, shape is not null), moves);
            var after = windows.Select(window => window.At).ToList();
            after[dragged] = fit;
            foreach (var move in moves)
            {
                after[move.Window] = EdgeDrag.With(after[move.Window], move.Edge, move.To);
            }

            foreach (var (key, side, value) in expected)
            {
                var got = EdgeDrag.Edge(after[keys.IndexOf(key)], side);
                if (Math.Abs(got - value) > 0.01)
                {
                    problems.Add($"Edge drags, {name}: the {key}'s {side} edge should end at {value:0.#}, and ended at {got:0.#}. {Describe(layout, after)}.");
                }
            }

            return after;
        }

        // The line between the visuals and the analyzer level with the line under the equalizer (snapping puts it
        // there). The visuals and the analyzer are one seam, the equalizer and the queue another: the first moves from
        // either window, both ways, and the queue never comes away from the equalizer.
        var level = new List<string> { "Player", "Equalizer", "Queue", "Visuals", "Analyzer" };
        List<EdgeWindow> Level() => new()
        {
            new EdgeWindow(new TileRect(0, 0, 520, 200), 520, 200, EdgeRole.Player),
            new EdgeWindow(new TileRect(0, 200, 520, 250), 520, 250, EdgeRole.FitsPlayer),
            new EdgeWindow(new TileRect(0, 450, 520, 300), 300, 160, EdgeRole.Resizable),
            new EdgeWindow(new TileRect(520, 0, 800, 450), 360, 240, EdgeRole.Resizable),
            new EdgeWindow(new TileRect(520, 450, 800, 300), 440, 220, EdgeRole.Resizable),
        };
        foreach (var by in new[] { 50.0, -50.0 })
        {
            Dragged($"level lines: the analyzer's top edge dragged {by:0}", level, Level(), 4, null, EdgeSide.Top, 0, by, null,
                ("Analyzer", EdgeSide.Top, 450 + by), ("Visuals", EdgeSide.Bottom, 450 + by), ("Queue", EdgeSide.Top, 450), ("Equalizer", EdgeSide.Bottom, 450));
            Dragged($"level lines: the visuals' bottom edge dragged {by:0}", level, Level(), 3, null, EdgeSide.Bottom, 0, by, null,
                ("Analyzer", EdgeSide.Top, 450 + by), ("Visuals", EdgeSide.Bottom, 450 + by), ("Queue", EdgeSide.Top, 450), ("Equalizer", EdgeSide.Bottom, 450));
        }

        // The queue's own top edge can't move the equalizer: down, it comes away on its own (as it always could), and
        // up, it stops. The visuals and the analyzer stay as they are either way.
        Dragged("level lines: the queue's top edge dragged 50", level, Level(), 2, null, EdgeSide.Top, 0, 50, null,
            ("Queue", EdgeSide.Top, 500), ("Analyzer", EdgeSide.Top, 450), ("Visuals", EdgeSide.Bottom, 450), ("Equalizer", EdgeSide.Bottom, 450));
        Dragged("level lines: the queue's top edge dragged -50", level, Level(), 2, null, EdgeSide.Top, 0, -50, null,
            ("Queue", EdgeSide.Top, 450), ("Analyzer", EdgeSide.Top, 450), ("Visuals", EdgeSide.Bottom, 450), ("Equalizer", EdgeSide.Bottom, 450));

        // The player's right edge still takes the whole column and both windows beside it.
        Dragged("level lines: the player's right edge dragged 100", level, Level(), 0, EdgeSide.Right, null, 100, 0, 200.0 / 520,
            ("Player", EdgeSide.Right, 620), ("Equalizer", EdgeSide.Right, 620), ("Queue", EdgeSide.Right, 620), ("Visuals", EdgeSide.Left, 620), ("Analyzer", EdgeSide.Left, 620));

        // A locked equalizer right under the player: the player can't get taller, so it can't get wider either, by
        // its bottom edge or its side.
        var column = new List<string> { "Player", "Equalizer", "Queue" };
        List<EdgeWindow> Column(EdgeRole equalizer, EdgeRole queue, double gap = 0) => new()
        {
            new EdgeWindow(new TileRect(0, 0, 520, 200), 520, 200, EdgeRole.Player),
            new EdgeWindow(new TileRect(0, 200 + gap, 520, 250), 520, 250, equalizer),
            new EdgeWindow(new TileRect(0, 450 + gap, 520, 300), 300, 160, queue),
        };
        Dragged("the player's bottom edge dragged 40 towards a locked equalizer", column, Column(EdgeRole.Locked, EdgeRole.Resizable), 0, null, EdgeSide.Bottom, 0, 40, 200.0 / 520,
            ("Player", EdgeSide.Right, 520), ("Player", EdgeSide.Bottom, 200));
        Dragged("the player's right edge dragged 100 over a locked equalizer", column, Column(EdgeRole.Locked, EdgeRole.Resizable), 0, EdgeSide.Right, null, 100, 0, 200.0 / 520,
            ("Player", EdgeSide.Right, 520), ("Player", EdgeSide.Bottom, 200));

        // A locked queue under the equalizer: the equalizer moves down as the player grows, so that stops it too.
        Dragged("the player's right edge dragged 100, a locked queue under the equalizer", column, Column(EdgeRole.FitsPlayer, EdgeRole.Locked), 0, EdgeSide.Right, null, 100, 0, 200.0 / 520,
            ("Player", EdgeSide.Right, 520), ("Equalizer", EdgeSide.Right, 520));

        // With 50 between the player and a locked window under it, the player grows until it's 250 tall: 650 wide.
        Dragged("the player's right edge dragged 400, a locked window 50 under it", column, Column(EdgeRole.Locked, EdgeRole.Resizable, gap: 50), 0, EdgeSide.Right, null, 400, 0, 200.0 / 520,
            ("Player", EdgeSide.Right, 650), ("Player", EdgeSide.Bottom, 250));

        // Its top edge dragged up grows it upwards, away from what's under it: nothing stops that.
        Dragged("the player's top edge dragged 40 up over a locked equalizer", column,
            Column(EdgeRole.Locked, EdgeRole.Resizable).Select(window => window with { At = new TileRect(window.At.Left, window.At.Top + 300, window.At.Width, window.At.Height) }).ToList(),
            0, null, EdgeSide.Top, 0, -40, 200.0 / 520, ("Player", EdgeSide.Top, 260), ("Player", EdgeSide.Right, 624));

        // The single window keeps no shape: its side edge held back by a window beside it leaves its height alone, and
        // its bottom edge is dragged like any window's.
        var single = new List<string> { "Single window", "Editor" };
        List<EdgeWindow> Single() => new()
        {
            new EdgeWindow(new TileRect(0, 0, 1200, 800), 700, 400, EdgeRole.Player),
            new EdgeWindow(new TileRect(1300, 0, 300, 400), 300, 400, EdgeRole.Fixed),
        };
        Dragged("the single window's right edge dragged 400 towards a window beside it", single, Single(), 0, EdgeSide.Right, null, 400, 0, null,
            ("Single window", EdgeSide.Right, 1300), ("Single window", EdgeSide.Bottom, 800), ("Single window", EdgeSide.Top, 0));
        Dragged("the single window's bottom edge dragged 100", single, Single(), 0, null, EdgeSide.Bottom, 0, 100, null,
            ("Single window", EdgeSide.Bottom, 900), ("Single window", EdgeSide.Right, 1200));

        // A window lying over the analyzer as the drag begins isn't a wall: the line between the visuals and the
        // analyzer passes under it.
        var floating = new List<string> { "Visuals", "Analyzer", "Editor" };
        Dragged("the visuals' bottom edge dragged 80 under a window lying over the analyzer", floating, new List<EdgeWindow>
        {
            new(new TileRect(520, 0, 800, 450), 360, 240, EdgeRole.Resizable),
            new(new TileRect(520, 450, 800, 300), 440, 220, EdgeRole.Resizable),
            new(new TileRect(700, 480, 400, 150), 200, 100, EdgeRole.Resizable),
        }, 0, null, EdgeSide.Bottom, 0, 80, null, ("Visuals", EdgeSide.Bottom, 530), ("Analyzer", EdgeSide.Top, 530), ("Editor", EdgeSide.Top, 480));

        // A locked window lying there still is one.
        Dragged("the visuals' bottom edge dragged 80 towards a locked window lying over the analyzer", floating, new List<EdgeWindow>
        {
            new(new TileRect(520, 0, 800, 450), 360, 240, EdgeRole.Resizable),
            new(new TileRect(520, 450, 800, 300), 440, 220, EdgeRole.Resizable),
            new(new TileRect(700, 480, 400, 150), 200, 100, EdgeRole.Locked),
        }, 0, null, EdgeSide.Bottom, 0, 80, null, ("Visuals", EdgeSide.Bottom, 480), ("Analyzer", EdgeSide.Top, 480));

        // A window lying over the block leaves the windows it lies over walls to each other: the queue's top edge,
        // dragged up under the radio lying over it and the equalizer, stops at the equalizer.
        var under = new List<string> { "Player", "Equalizer", "Queue", "Radio" };
        Dragged("the queue's top edge dragged 60 up under a window lying over it and the equalizer", under, new List<EdgeWindow>
        {
            new(new TileRect(0, 0, 520, 200), 520, 200, EdgeRole.Player),
            new(new TileRect(0, 200, 520, 250), 520, 250, EdgeRole.FitsPlayer),
            new(new TileRect(0, 450, 520, 300), 300, 160, EdgeRole.Resizable),
            new(new TileRect(100, 380, 300, 200), 200, 100, EdgeRole.Resizable),
        }, 2, null, EdgeSide.Top, 0, -60, null, ("Queue", EdgeSide.Top, 450), ("Equalizer", EdgeSide.Bottom, 450));

        // The player's top edge dragged up towards a window right above it: it can't grow over it, so it stays.
        var above = new List<string> { "Library", "Player", "Equalizer" };
        Dragged("the player's top edge dragged 40 up towards a window above it", above, new List<EdgeWindow>
        {
            new(new TileRect(0, 0, 520, 300), 300, 160, EdgeRole.Resizable),
            new(new TileRect(0, 300, 520, 200), 520, 200, EdgeRole.Player),
            new(new TileRect(0, 500, 520, 250), 520, 250, EdgeRole.FitsPlayer),
        }, 1, null, EdgeSide.Top, 0, -40, 200.0 / 520, ("Player", EdgeSide.Top, 300), ("Player", EdgeSide.Right, 520), ("Library", EdgeSide.Bottom, 300));

        // The player carrying a window that's on the next screen: each snaps to the edges of its own screen only.
        {
            var here = new TileRect(0, 0, 1920, 1040);
            var next = new TileRect(1920, 0, 1280, 1400);
            var player = new TileRect(1500, 300, 400, 200);
            count += 2;

            // The carried window ends 5 over the bottom of the player's screen, which isn't the bottom of its own.
            var carried = new TileRect(2000, 300, 400, 735);
            var (dx, dy) = WindowSnap.Offset(new[] { player, carried }, Array.Empty<SnapTarget>(), SnapReach, new TileRect?[] { here, next });
            if (Math.Abs(dx) > 0.01 || Math.Abs(dy) > 0.01)
            {
                problems.Add($"Dragged windows, two screens: a carried window on the next screen, 5 short of the bottom of the player's screen, shouldn't snap to it, and the group moved {dx:0.#}, {dy:0.#}.");
            }

            // And 10 short of the far edge of its own, the group snaps to that.
            carried = new TileRect(2790, 300, 400, 300);
            (dx, dy) = WindowSnap.Offset(new[] { player, carried }, Array.Empty<SnapTarget>(), SnapReach, new TileRect?[] { here, next });
            if (Math.Abs(dx - 10) > 0.01 || Math.Abs(dy) > 0.01)
            {
                problems.Add($"Dragged windows, two screens: a carried window 10 short of the far edge of its own screen should take the group there (10, 0), and the group moved {dx:0.#}, {dy:0.#}.");
            }
        }

        return count;
    }
}
