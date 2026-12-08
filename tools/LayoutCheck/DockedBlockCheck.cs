using Lucent.Layout;

// Separate windows (not a single window, not full screen): a window that opens always docks onto the player's block
// (DockedBlock.Open), and one that closes gives its room back (DockedBlock.Close). Checked here, on the screens and
// scalings the rest of this tool uses:
//   - from the player alone, in a few spots on the screen, the other seven windows opened one at a time in every
//     order (or a few hundred orders, on most screens): each lands wholly on the screen at its smallest size or more,
//     touching the block, over no window; the windows that were open stay at their smallest or more, on the screen,
//     over none, all still docked together; the player keeps its size, and stays put when it can't move; a
//     block that was one clean rectangle still is (unless it was only as tall as the player; and on a screen under
//     1900 by 1000, the equalizer opening with windows already stacked under the player), and no block ends up with
//     more empty space inside its outline than it had; on a screen big enough for everything, nothing is left out;
//   - the same from every tidy layout's block, for each window that layout didn't have open, and each of the
//     layout's own windows closing (not the equalizer: the apps bring the windows under it up themselves);
//   - closing each window again leaves no more empty space inside the block's outline than before it opened, with
//     nothing over another or under its smallest size, and every window still docked to the block;
//   - walks: from the player alone, with the equalizer, or with the equalizer and the visuals, ten windows opened or
//     closed at random, any of the open ones closing (not just the last to open) and opening again at the size it
//     had. Every opening is checked as above; after every close the windows are all still docked together, none over
//     another or under its smallest, and the block has no more empty space inside its outline than before. The
//     exceptions, where not one window may move and the place stays free for the next window that opens: the window
//     right under the player; a place that's boxed in (on each side of it there's nothing, a window that sizes itself,
//     or one that runs on past its corner), and then, at the bottom of a column, only if the windows stacked beside
//     the column can't all be made short enough to end where the column does now;
//   - closing the library from beside the player, with the visuals right across under both: the visuals draw back
//     to the player's width;
//   - closing the library that two windows were docked to, one over the other: the nearer moves over to the player
//     first and the other closes up behind it, neither over the other;
//   - closing the window that alone joins the player to the rest, at the top of the screen: nothing's moved outside
//     where the block was (off the screen);
//   - a window left on its own over a docked one: as the docked one closes, nothing grows or moves in under it;
//   - each window's usual place from the first layout (player, equalizer, visuals): the queue right under the
//     equalizer with the visuals running down to its bottom, the library down the left, the analyzer and the video
//     under the visuals, the artwork under the equalizer, and the equalizer itself right under the player;
//   - windows left apart from the block, and a locked player, are never moved or covered;
//   - the layout in the screenshots this was written for (4K at 175%, 2026-12-08): the artwork under the equalizer,
//     the visuals ending at the equalizer's bottom, the library on its own down the left of the screen. The queue
//     fills the corner under the visuals, and the analyzer and video then open beside and over it, all flush.
internal static class DockedBlockCheck
{
    private static readonly TileKind[] Opened =
    {
        TileKind.Equalizer, TileKind.Queue, TileKind.Library, TileKind.Visuals, TileKind.Artwork, TileKind.Analyzer, TileKind.Video,
    };

    public static int Run(List<string> problems, IReadOnlyList<(string Name, TileRect Area)> areas, IReadOnlyList<TileWindow> everything,
        IReadOnlyList<(string Name, List<TileWindow> Windows)> sets)
    {
        var checkedCount = 0;
        var windows = everything.Where(window => window.Kind == TileKind.Player || Opened.Contains(window.Kind)).ToDictionary(window => window.Kind, window => window);
        var player = windows[TileKind.Player];
        var orders = Orders(Opened).ToList();
        var random = new Random(20261208);
        var roomy = 0;
        foreach (var (areaName, area) in areas)
        {
            if (player.Width > area.Width || player.Height > area.Height)
            {
                continue;
            }

            // Every order on a few screens (a laptop, 1080p at two scalings, 4K at 175%, a MacBook), a sample on the rest.
            var every = areaName.StartsWith("Windows 1366x768 at 100") || areaName.StartsWith("Windows 1920x1080 at 100") || areaName.StartsWith("Windows 1920x1080 at 150")
                || areaName.StartsWith("Windows 3840x2160 at 175") || areaName == "Mac 1440x900 points";
            var tried = every ? orders : Enumerable.Range(0, 120).Select(_ => orders[random.Next(orders.Count)]).ToList();
            var spots = new (string Name, double Left, double Top)[]
            {
                ("top left", area.Left, area.Top),
                ("middle", area.Left + (area.Width - player.Width) / 2, area.Top + (area.Height - player.Height) / 3),
                ("bottom right", area.Right - player.Width, area.Bottom - player.Height),
            };
            foreach (var (spotName, left, top) in every ? spots : spots.Skip(1).Take(1))
            {
                var leftOut = 0;
                var firstLeftOut = "";
                foreach (var order in tried)
                {
                    var block = new List<DockedWindow> { Docked(player, new TileRect(left, top, player.Width, player.Height)) };
                    foreach (var kind in order)
                    {
                        checkedCount++;
                        var name = $"Separate windows, {areaName}, player {spotName}, opening {string.Join(", ", order)}: {kind}";
                        var result = DockedBlock.Open(area, block, Array.Empty<TileRect>(), windows[kind]);
                        leftOut += result.LeftOut.Count;
                        if (result.LeftOut.Count > 0 && firstLeftOut.Length == 0)
                        {
                            firstLeftOut = $"the {kind}, opening {string.Join(", ", order)}";
                        }

                        block = CheckOpened(problems, name, area, block, Array.Empty<TileRect>(), windows[kind], result, canMove: true);
                    }
                }

                // Everything fits beside the player on a big screen, whatever order it opens in.
                if (area.Width >= 2100 && area.Height >= 1100)
                {
                    roomy++;
                    if (leftOut > 0)
                    {
                        problems.Add($"Separate windows, {areaName}, player {spotName}: {leftOut} windows found no place against the block, on a screen with room for them all (first, {firstLeftOut}).");
                    }
                }
            }

            // From each tidy layout's block: every window it didn't have open, opened and then closed again.
            foreach (var (setName, set) in sets.Where(set => set.Windows.All(window => windows.ContainsKey(window.Kind))))
            {
                foreach (var style in FullScreenLayout.TidyStyles)
                {
                    var now = set.ToDictionary(window => window.Key, window => window.Kind == TileKind.Player
                        ? new TileRect(area.Left + (area.Width - player.Width) / 2, area.Top + (area.Height - player.Height) / 3, player.Width, player.Height)
                        : new TileRect(area.Left, area.Top, window.Width, window.Height));
                    var tidy = FullScreenLayout.ArrangeAround(area, set, now, style);
                    if (tidy.LeftOut.Count > 0 || tidy.Places.Count != set.Count)
                    {
                        continue;
                    }

                    var block = set.Select(window => Docked(window, tidy.Places[window.Key])).ToList();
                    foreach (var own in set.Where(window => window.Kind is not (TileKind.Player or TileKind.Equalizer)))
                    {
                        checkedCount++;
                        CheckClosed(problems, $"Separate windows, {areaName}, {setName}, {style}: closing {own.Kind}", block, own.Key, Empty(block));
                    }

                    foreach (var kind in Opened.Where(kind => set.All(window => window.Kind != kind)))
                    {
                        checkedCount++;
                        var name = $"Separate windows, {areaName}, {setName}, {style}: opening {kind}";
                        var result = DockedBlock.Open(area, block, Array.Empty<TileRect>(), windows[kind]);
                        var opened = CheckOpened(problems, name, area, block, Array.Empty<TileRect>(), windows[kind], result, canMove: true);
                        if (result.LeftOut.Count == 0 && kind != TileKind.Equalizer)
                        {
                            CheckClosed(problems, $"{name}, then closing it", opened, windows[kind].Key, Empty(block));
                        }
                    }
                }
            }
        }

        if (roomy == 0)
        {
            problems.Add("Separate windows: no screen was big enough to check that every window finds a place.");
        }

        checkedCount += CheckWalks(problems, areas, windows);
        checkedCount += CheckUsualPlaces(problems, windows);
        checkedCount += CheckApart(problems, windows);
        checkedCount += CheckScreenshots(problems, windows);
        return checkedCount;
    }

    private static DockedWindow Docked(TileWindow window, TileRect at) =>
        new(window.Key, window.Kind, at, window.FixedSize ? at.Width : window.MinWidth, window.FixedSize ? at.Height : window.MinHeight, window.FixedSize);

    private static IEnumerable<TileKind[]> Orders(TileKind[] kinds)
    {
        if (kinds.Length <= 1)
        {
            yield return kinds;
            yield break;
        }

        for (var first = 0; first < kinds.Length; first++)
        {
            foreach (var rest in Orders(kinds.Where((_, index) => index != first).ToArray()))
            {
                yield return rest.Prepend(kinds[first]).ToArray();
            }
        }
    }

    private static TileRect Outline(IEnumerable<TileRect> rects)
    {
        var all = rects.ToList();
        var (left, top) = (all.Min(rect => rect.Left), all.Min(rect => rect.Top));
        return new TileRect(left, top, all.Max(rect => rect.Right) - left, all.Max(rect => rect.Bottom) - top);
    }

    /// <summary>
    /// How much of the block's outline no window fills. The player's column stopping short of the block's bottom by less
    /// than the shortest any window can be doesn't count: the player and the equalizer don't stretch, and nothing fits there.
    /// </summary>
    private static double Empty(IReadOnlyList<DockedWindow> block)
    {
        var outline = Outline(block.Select(window => window.At));
        var empty = outline.Area - block.Sum(window => window.At.Area);
        var last = block.First(window => window.Kind == TileKind.Player);
        while (block.FirstOrDefault(window => Math.Abs(window.At.Top - last.At.Bottom) < 2 && window.At.Left < last.At.Right - 2 && window.At.Right > last.At.Left + 2) is { } next)
        {
            last = next;
        }

        var shortBy = outline.Bottom - last.At.Bottom;
        return shortBy > 0 && shortBy < 160 && last.FixedSize ? empty - last.At.Width * shortBy : empty;
    }

    private static bool Touching(TileRect a, TileRect b)
    {
        const double tolerance = 2;
        var overlapX = a.Left < b.Right - tolerance && b.Left < a.Right - tolerance;
        var overlapY = a.Top < b.Bottom - tolerance && b.Top < a.Bottom - tolerance;
        return overlapY && (Math.Abs(a.Right - b.Left) <= tolerance || Math.Abs(b.Right - a.Left) <= tolerance)
            || overlapX && (Math.Abs(a.Bottom - b.Top) <= tolerance || Math.Abs(b.Bottom - a.Top) <= tolerance);
    }

    private static bool DockedTogether(IReadOnlyList<DockedWindow> block)
    {
        var group = new List<DockedWindow> { block.First(window => window.Kind == TileKind.Player) };
        var rest = block.Where(window => window.Kind != TileKind.Player).ToList();
        for (var index = 0; index < group.Count; index++)
        {
            foreach (var window in rest.Where(window => Touching(group[index].At, window.At)).ToList())
            {
                group.Add(window);
                rest.Remove(window);
            }
        }

        return rest.Count == 0;
    }

    /// <summary>Checks one window's opening, and gives back the block as it is afterwards.</summary>
    private static List<DockedWindow> CheckOpened(List<string> problems, string name, TileRect area, IReadOnlyList<DockedWindow> before,
        IReadOnlyList<TileRect> apart, TileWindow opening, TileResult result, bool canMove)
    {
        if (result.LeftOut.Count > 0)
        {
            if (result.Places.Count > 0)
            {
                problems.Add($"{name}: it found no place, but windows were moved for it.");
            }

            return before.ToList();
        }

        if (!result.Places.TryGetValue(opening.Key, out var place))
        {
            problems.Add($"{name}: it was neither given a place nor left out.");
            return before.ToList();
        }

        var after = before.Select(window => result.Places.TryGetValue(window.Key, out var moved) ? window with { At = moved } : window)
            .Append(Docked(opening, place)).ToList();
        foreach (var window in after)
        {
            var was = before.FirstOrDefault(other => other.Key == window.Key);
            var isNew = was is null;
            if (!isNew && was!.At == window.At)
            {
                continue;
            }

            var (minWidth, minHeight) = isNew ? (opening.MinWidth, opening.MinHeight) : (was!.MinWidth, was.MinHeight);
            if (!window.At.IsInside(area))
            {
                problems.Add($"{name}: {window.Key} is put at {window.At}, off the screen ({area}).");
            }

            if (window.At.Width < minWidth - 0.5 || window.At.Height < minHeight - 0.5)
            {
                problems.Add($"{name}: {window.Key} is {window.At.Width:0}x{window.At.Height:0}, smaller than its smallest, {minWidth:0}x{minHeight:0}.");
            }

            if (window.FixedSize && (isNew ? Math.Abs(window.At.Width - opening.Width) > 0.5 || Math.Abs(window.At.Height - opening.Height) > 0.5
                    : Math.Abs(window.At.Width - was!.At.Width) > 0.5 || Math.Abs(window.At.Height - was.At.Height) > 0.5))
            {
                problems.Add($"{name}: {window.Key} sizes itself, but it was made {window.At.Width:0}x{window.At.Height:0}.");
            }

            if (apart.Any(other => other.Overlaps(window.At)))
            {
                problems.Add($"{name}: {window.Key} is put over a window that's apart from the block.");
            }
        }

        for (var first = 0; first < after.Count; first++)
        {
            for (var second = first + 1; second < after.Count; second++)
            {
                if (after[first].At.Overlaps(after[second].At))
                {
                    problems.Add($"{name}: {after[first].Key} ({after[first].At}) and {after[second].Key} ({after[second].At}) overlap.");
                }
            }
        }

        if (!before.Any(window => Touching(after.First(other => other.Key == window.Key).At, place)))
        {
            problems.Add($"{name}: it opened at {place}, touching none of the block's windows.");
        }

        if (DockedTogether(before) && !DockedTogether(after))
        {
            problems.Add($"{name}: the block's windows are no longer all docked together.");
        }

        // The player never moves without leave (the block moving over to make room).
        var (playerWas, playerNow) = (before.First(window => window.Kind == TileKind.Player).At, after.First(window => window.Kind == TileKind.Player).At);
        if (!canMove && playerNow != playerWas)
        {
            problems.Add($"{name}: the player can't move, but it was moved from {playerWas} to {playerNow}.");
        }

        if (Math.Abs(playerNow.Width - playerWas.Width) > 0.01 || Math.Abs(playerNow.Height - playerWas.Height) > 0.01)
        {
            problems.Add($"{name}: the player's size was changed.");
        }

        // One clean rectangle stays one, unless the block was only as tall as the player (a window beside it keeps its own
        // height then); and a ragged block never gets more ragged.
        var outline = Outline(before.Select(window => window.At));
        var slack = 2 * (outline.Width + outline.Height) + 8;
        var player = before.First(window => window.Kind == TileKind.Player);
        var shortBlock = outline.Height < opening.MinHeight - 0.5 || outline.Height < player.At.Width * 0.6;
        // On a small screen, with windows already stacked under the player, the equalizer still goes under the player and
        // those windows dock again round it, which can't always come out as one rectangle.
        var crowded = opening.Kind == TileKind.Equalizer && (area.Width < 1900 || area.Height < 1000);
        if (!shortBlock && !crowded && Empty(after) > Empty(before) + slack)
        {
            problems.Add($"{name}: the block had {Empty(before):0} square units of empty space inside its outline and now has {Empty(after):0}, so the windows don't end flush.");
        }

        return after;
    }

    /// <summary>
    /// Checks one window's closing, and gives back the block as it is afterwards. <paramref name="emptyBefore"/> is the
    /// empty space inside the block's outline that the block may have afterwards (what it had before the window opened,
    /// or before it closed).
    /// </summary>
    private static List<DockedWindow> CheckClosed(List<string> problems, string name, IReadOnlyList<DockedWindow> open, string closing, double emptyBefore)
    {
        var changes = DockedBlock.Close(open, closing, Array.Empty<TileRect>());
        var after = open.Where(window => window.Key != closing)
            .Select(window => changes.TryGetValue(window.Key, out var moved) ? window with { At = moved } : window).ToList();
        if (changes.ContainsKey(closing))
        {
            problems.Add($"{name}: the window that closed was given a place.");
        }

        var was = Outline(open.Select(other => other.At));
        foreach (var window in after.Where(window => changes.ContainsKey(window.Key)))
        {
            var before = open.First(other => other.Key == window.Key);
            if (window.At.Width < before.MinWidth - 0.5 || window.At.Height < before.MinHeight - 0.5
                || before.FixedSize && (Math.Abs(window.At.Width - before.At.Width) > 0.5 || Math.Abs(window.At.Height - before.At.Height) > 0.5))
            {
                problems.Add($"{name}: {window.Key} was made {window.At.Width:0}x{window.At.Height:0}.");
            }

            if (!window.At.IsInside(was))
            {
                problems.Add($"{name}: {window.Key} was put at {window.At}, outside where the block was.");
            }
        }

        if (after.First(window => window.Kind == TileKind.Player).At != open.First(window => window.Kind == TileKind.Player).At)
        {
            problems.Add($"{name}: the player was moved.");
        }

        for (var first = 0; first < after.Count; first++)
        {
            for (var second = first + 1; second < after.Count; second++)
            {
                if (after[first].At.Overlaps(after[second].At))
                {
                    problems.Add($"{name}: {after[first].Key} and {after[second].Key} overlap.");
                }
            }
        }

        if (DockedTogether(open) && !DockedTogether(after))
        {
            problems.Add($"{name}: the windows left are no longer all docked together ({Describe(after)}).");
        }

        // The windows left end flush, with exceptions where nothing may move at all: the window right under the player
        // (nothing's left under the player to end level with); and a place that's boxed in, so no window can grow over
        // it and leave the block clean. At the bottom of a column the windows beside it come up instead, so there it only
        // counts when those, stacked, can't all be made short enough to end where the column does now.
        var hole = open.First(window => window.Key == closing).At;
        var playerAt = open.First(window => window.Kind == TileKind.Player).At;
        var underPlayer = Math.Abs(hole.Top - playerAt.Bottom) < 2 && hole.Left < playerAt.Right - 2 && hole.Right > playerAt.Left + 2;
        var columnBottom = Math.Abs(hole.Bottom - was.Bottom) < 2
            && after.Any(window => Math.Abs(window.At.Bottom - hole.Top) < 2 && window.At.Left < hole.Right - 2 && window.At.Right > hole.Left + 2);
        var leftFree = BoxedIn(after, hole) && (!columnBottom || CannotComeUp(after, hole));
        var outline = Outline(after.Select(window => window.At));
        if (!(changes.Count == 0 && (underPlayer || leftFree)) && Empty(after) > emptyBefore + 2 * (outline.Width + outline.Height) + 8)
        {
            problems.Add($"{name}: the block had {emptyBefore:0} square units of empty space inside its outline, and {Empty(after):0} after it closed ({Describe(after)}).");
        }

        return after;
    }

    private static string Describe(IEnumerable<DockedWindow> block) =>
        string.Join(", ", block.Select(window => $"{window.Key} {window.At.Left:0},{window.At.Top:0} {window.At.Width:0}x{window.At.Height:0}"));

    /// <summary>
    /// No window can grow over <paramref name="hole"/> and leave the block clean: on each side of it there's nothing, a
    /// window that sizes itself, or a window that runs on past one of its corners.
    /// </summary>
    private static bool BoxedIn(IReadOnlyList<DockedWindow> after, TileRect hole)
    {
        bool CanTake(Func<TileRect, bool> against, Func<TileRect, (double From, double To)> span, double from, double to)
        {
            var along = after.Where(window => against(window.At) && Math.Min(span(window.At).To, to) - Math.Max(span(window.At).From, from) > 2).ToList();
            return along.Count > 0 && along.All(window => !window.FixedSize && span(window.At).From > from - 2 && span(window.At).To < to + 2)
                && along.Sum(window => span(window.At).To - span(window.At).From) > to - from - 2 * along.Count;
        }

        return !CanTake(rect => Math.Abs(rect.Bottom - hole.Top) < 2, rect => (rect.Left, rect.Right), hole.Left, hole.Right)
            && !CanTake(rect => Math.Abs(rect.Top - hole.Bottom) < 2, rect => (rect.Left, rect.Right), hole.Left, hole.Right)
            && !CanTake(rect => Math.Abs(rect.Right - hole.Left) < 2, rect => (rect.Top, rect.Bottom), hole.Top, hole.Bottom)
            && !CanTake(rect => Math.Abs(rect.Left - hole.Right) < 2, rect => (rect.Top, rect.Bottom), hole.Top, hole.Bottom);
    }

    /// <summary>
    /// With a column now ending at the top of <paramref name="hole"/> (its bottom window closed), the windows beside it
    /// that end at the block's bottom can't all end there too: some stack of them, one over another, is taller than
    /// that with every window at its smallest.
    /// </summary>
    private static bool CannotComeUp(IReadOnlyList<DockedWindow> after, TileRect hole)
    {
        var least = new Dictionary<string, double>();
        double Least(DockedWindow window)
        {
            if (least.TryGetValue(window.Key, out var known))
            {
                return known;
            }

            var over = after.Where(other => other != window && Math.Abs(other.At.Bottom - window.At.Top) < 2
                && other.At.Left < window.At.Right - 2 && other.At.Right > window.At.Left + 2).ToList();
            var from = over.Count == 0 ? window.At.Top : over.Max(Least);
            return least[window.Key] = from + (window.FixedSize ? window.At.Height : window.MinHeight);
        }

        return after.Where(window => Math.Abs(window.At.Bottom - hole.Bottom) < 2 && !(window.At.Left < hole.Right - 2 && window.At.Right > hole.Left + 2))
            .Any(window => Least(window) > hole.Top + 0.5);
    }

    /// <summary>
    /// Windows opened and closed at random, any of the open ones closing: the block stays docked together and flush all
    /// the way. A window opens again at the size it had as it closed, as in the apps.
    /// </summary>
    private static int CheckWalks(List<string> problems, IReadOnlyList<(string Name, TileRect Area)> areas, IReadOnlyDictionary<TileKind, TileWindow> windows)
    {
        var count = 0;
        var random = new Random(20261209);
        var (player, equalizer, visuals) = (windows[TileKind.Player], windows[TileKind.Equalizer], windows[TileKind.Visuals]);
        var kinds = Opened.Where(kind => kind != TileKind.Equalizer).ToArray();
        foreach (var (areaName, area) in areas)
        {
            if (player.Width > area.Width || player.Height + equalizer.Height > area.Height)
            {
                continue;
            }

            for (var walk = 0; walk < 60; walk++)
            {
                // The player alone, with the equalizer under it, or with the visuals beside the two as well (the first layout).
                var start = walk % 3;
                var visualsWidth = Math.Min(visuals.Width, area.Width - player.Width);
                var width = start == 2 && visualsWidth >= visuals.MinWidth ? player.Width + visualsWidth : player.Width;
                var height = start == 0 ? player.Height : player.Height + equalizer.Height;
                var left = Math.Round(area.Left + random.NextDouble() * (area.Width - width));
                var top = Math.Round(area.Top + random.NextDouble() * (area.Height - height));
                var block = new List<DockedWindow> { Docked(player, new TileRect(left, top, player.Width, player.Height)) };
                if (start > 0)
                {
                    block.Add(Docked(equalizer, new TileRect(left, top + player.Height, equalizer.Width, equalizer.Height)));
                }

                if (width > player.Width)
                {
                    block.Add(Docked(visuals, new TileRect(left + player.Width, top, visualsWidth, height)));
                }

                var sizes = new Dictionary<TileKind, TileRect>();
                var steps = new List<string>();
                for (var step = 0; step < 10; step++)
                {
                    count++;
                    var kind = kinds[random.Next(kinds.Length)];
                    var window = windows[kind];
                    var isOpen = block.Any(other => other.Key == window.Key);
                    steps.Add((isOpen ? "closing " : "opening ") + kind);
                    var name = $"Separate windows, {areaName}, a walk from the player{(start > 0 ? ", equalizer" : "")}{(width > player.Width ? ", visuals" : "")} at {left:0},{top:0}: {string.Join(", ", steps)}";
                    if (isOpen)
                    {
                        sizes[kind] = block.First(other => other.Key == window.Key).At;
                        block = CheckClosed(problems, name, block, window.Key, Empty(block));
                        continue;
                    }

                    var opening = sizes.TryGetValue(kind, out var last) ? window with { Width = last.Width, Height = last.Height } : window;
                    var result = DockedBlock.Open(area, block, Array.Empty<TileRect>(), opening);
                    block = CheckOpened(problems, name, area, block, Array.Empty<TileRect>(), opening, result, canMove: true);
                }
            }
        }

        return count;
    }

    /// <summary>Each window's usual place, from the first layout: the player with the equalizer under it and the visuals beside them.</summary>
    private static int CheckUsualPlaces(List<string> problems, IReadOnlyDictionary<TileKind, TileWindow> windows)
    {
        var area = new TileRect(0, 0, 2560, 1392);
        var (player, equalizer, visuals) = (windows[TileKind.Player], windows[TileKind.Equalizer], windows[TileKind.Visuals]);
        var playerAt = new TileRect(900, 150, player.Width, player.Height);
        var equalizerAt = new TileRect(900, playerAt.Bottom, equalizer.Width, equalizer.Height);
        var visualsAt = new TileRect(playerAt.Right, 150, 820, player.Height + equalizer.Height);
        var first = new List<DockedWindow> { Docked(player, playerAt), Docked(equalizer, equalizerAt), Docked(visuals, visualsAt) };
        var none = Array.Empty<TileRect>();
        bool Near(double a, double b) => Math.Abs(a - b) < 1;
        TileRect? Opens(TileKind kind, IReadOnlyList<DockedWindow> block, out List<DockedWindow> after)
        {
            var result = DockedBlock.Open(area, block, none, windows[kind]);
            after = CheckOpened(problems, $"Separate windows, usual places: opening {kind}", area, block, none, windows[kind], result, canMove: true);
            return result.Places.TryGetValue(windows[kind].Key, out var place) ? place : null;
        }

        TileRect At(IReadOnlyList<DockedWindow> block, TileKind kind) => block.First(window => window.Kind == kind).At;

        var queue = Opens(TileKind.Queue, first, out var withQueue);
        if (queue is not { } queueAt || !Near(queueAt.Left, playerAt.Left) || !Near(queueAt.Top, equalizerAt.Bottom) || !Near(queueAt.Width, player.Width)
            || !Near(At(withQueue, TileKind.Visuals).Bottom, queueAt.Bottom) || At(withQueue, TileKind.Player) != playerAt)
        {
            problems.Add($"Separate windows, usual places: the queue should open right under the equalizer, as wide as the player, with the visuals running down to its bottom, but it's at {queue}.");
        }

        var library = Opens(TileKind.Library, withQueue, out var withLibrary);
        var blockWas = Outline(withQueue.Select(window => window.At));
        if (library is not { } libraryAt || !Near(libraryAt.Right, blockWas.Left) || !Near(libraryAt.Top, blockWas.Top) || !Near(libraryAt.Bottom, blockWas.Bottom)
            || !Near(libraryAt.Width, windows[TileKind.Library].Width))
        {
            problems.Add($"Separate windows, usual places: the library should open down the block's left side at its own width, but it's at {library}.");
        }

        foreach (var kind in new[] { TileKind.Analyzer, TileKind.Video })
        {
            var under = Opens(kind, withLibrary, out var withUnder);
            var visualsNow = At(withUnder, TileKind.Visuals);
            if (under is not { } underAt || !Near(underAt.Left, visualsNow.Left) || !Near(underAt.Width, visualsNow.Width) || !Near(underAt.Top, visualsNow.Bottom)
                || !Near(underAt.Bottom, At(withLibrary, TileKind.Visuals).Bottom) || visualsNow.Height < At(withLibrary, TileKind.Visuals).Height * 0.6 - 1)
            {
                problems.Add($"Separate windows, usual places: the {kind} should open under the visuals, as wide as they are, in the bottom of their room, but it's at {under}.");
            }
        }

        // With no library, the artwork goes under the player's column, and the visuals run down to its bottom.
        var artwork = Opens(TileKind.Artwork, first, out var withArtwork);
        if (artwork is not { } artworkAt || !Near(artworkAt.Left, playerAt.Left) || !Near(artworkAt.Top, equalizerAt.Bottom) || !Near(artworkAt.Width, player.Width)
            || !Near(At(withArtwork, TileKind.Visuals).Bottom, artworkAt.Bottom))
        {
            problems.Add($"Separate windows, usual places: the artwork should open under the equalizer with the visuals running down to its bottom, but it's at {artwork}.");
        }

        // With the library open and tall enough, it goes under the library instead.
        var underLibrary = Opens(TileKind.Artwork, withLibrary, out var withBoth);
        var libraryNow = At(withBoth, TileKind.Library);
        if (underLibrary is not { } artAt || !Near(artAt.Left, libraryNow.Left) || !Near(artAt.Width, libraryNow.Width) || !Near(artAt.Top, libraryNow.Bottom))
        {
            problems.Add($"Separate windows, usual places: with the library open, the artwork should open under it, but it's at {underLibrary}.");
        }

        // The visuals, closed and opened again, go back down the block's right side.
        var column = new List<DockedWindow> { Docked(player, playerAt), Docked(equalizer, equalizerAt) };
        var visualsBack = Opens(TileKind.Visuals, column, out _);
        if (visualsBack is not { } backAt || !Near(backAt.Left, playerAt.Right) || !Near(backAt.Top, playerAt.Top) || !Near(backAt.Bottom, equalizerAt.Bottom)
            || !Near(backAt.Width, visuals.Width))
        {
            problems.Add($"Separate windows, usual places: the visuals should open down the block's right side, as tall as it, but they're at {visualsBack}.");
        }

        // The equalizer goes right under the player; the queue that was there moves down and gives up the height.
        var queueUnder = new TileRect(playerAt.Left, playerAt.Bottom, player.Width, 700);
        var noEqualizer = new List<DockedWindow>
        {
            Docked(player, playerAt), Docked(windows[TileKind.Queue], queueUnder), Docked(visuals, visualsAt with { Height = player.Height + 700 }),
        };
        var opened = Opens(TileKind.Equalizer, noEqualizer, out var withEqualizer);
        var queueNow = At(withEqualizer, TileKind.Queue);
        if (opened is not { } openedAt || !Near(openedAt.Left, playerAt.Left) || !Near(openedAt.Top, playerAt.Bottom)
            || !Near(queueNow.Top, openedAt.Bottom) || !Near(queueNow.Bottom, queueUnder.Bottom) || At(withEqualizer, TileKind.Visuals) != noEqualizer[2].At)
        {
            problems.Add($"Separate windows, usual places: the equalizer should open right under the player, the queue moving down under it and ending where it did, but it's at {opened} and the queue at {queueNow}.");
        }

        // Closing the queue again: the visuals come back up to the equalizer's bottom, as they were.
        var closed = DockedBlock.Close(withQueue, windows[TileKind.Queue].Key, none);
        if (!closed.TryGetValue(visuals.Key, out var visualsShorter) || !Near(visualsShorter.Bottom, equalizerAt.Bottom) || closed.Count != 1)
        {
            problems.Add("Separate windows, usual places: closing the queue under the equalizer should bring the visuals back up to the equalizer's bottom, and move nothing else.");
        }

        // Closing the analyzer under the visuals: the visuals take their room back.
        Opens(TileKind.Analyzer, first, out var withAnalyzer);
        var takenBack = DockedBlock.Close(withAnalyzer, windows[TileKind.Analyzer].Key, none);
        if (!takenBack.TryGetValue(visuals.Key, out var visualsAgain) || visualsAgain != visualsAt || takenBack.Count != 1)
        {
            problems.Add("Separate windows, usual places: closing the analyzer under the visuals should give the visuals their room back, and move nothing else.");
        }

        // Closing a queue right under the player (no equalizer): nothing's left under the player to end level with, and
        // the visuals beside it would be squeezed to a strip, so they keep their size.
        var underPlayer = DockedBlock.Close(noEqualizer, windows[TileKind.Queue].Key, none);
        if (underPlayer.Count != 0)
        {
            problems.Add("Separate windows, usual places: closing the queue right under the player should leave the visuals beside them the size they are, " +
                $"but {string.Join(", ", underPlayer.Select(entry => $"{entry.Key} goes to {entry.Value}"))}.");
        }

        // The library beside the player, the visuals right across under both: closing the library, the visuals draw
        // back to the player's width, so nothing's left sticking out.
        var acrossAt = new TileRect(playerAt.Left - 380, playerAt.Bottom, 380 + player.Width, 500);
        var withAcross = new List<DockedWindow>
        {
            Docked(player, playerAt), Docked(windows[TileKind.Library], new TileRect(playerAt.Left - 380, playerAt.Top, 380, player.Height)), Docked(visuals, acrossAt),
        };
        var drawnBack = DockedBlock.Close(withAcross, windows[TileKind.Library].Key, none);
        if (!drawnBack.TryGetValue(visuals.Key, out var narrower) || narrower != new TileRect(playerAt.Left, playerAt.Bottom, player.Width, 500) || drawnBack.Count != 1)
        {
            problems.Add("Separate windows, usual places: closing the library beside the player should draw the visuals under them both back to the player's width, " +
                $"but {string.Join(", ", drawnBack.Select(entry => $"{entry.Key} goes to {entry.Value}"))}.");
        }

        // Two windows docked only to the library, one over the other with a space between: closing the library, the
        // nearer one moves over to the player and the other closes up behind it, neither over the other.
        var hangingLibraryAt = new TileRect(playerAt.Left - 380, playerAt.Top, 380, 1000);
        var hanging = new List<DockedWindow>
        {
            Docked(player, playerAt), Docked(windows[TileKind.Library], hangingLibraryAt),
            Docked(windows[TileKind.Artwork], new TileRect(playerAt.Left, playerAt.Top + 650, player.Width, 300)),
            Docked(windows[TileKind.Analyzer], new TileRect(playerAt.Left, playerAt.Top + 300, player.Width, 300)),
        };
        var closedUp = CheckClosed(problems, "Separate windows, usual places: closing the library that two windows were docked to", hanging,
            windows[TileKind.Library].Key, Empty(hanging));
        if (!Near(At(closedUp, TileKind.Analyzer).Top, playerAt.Bottom) || !Near(At(closedUp, TileKind.Artwork).Top, At(closedUp, TileKind.Analyzer).Bottom))
        {
            problems.Add("Separate windows, usual places: closing the library that two windows were docked to should bring the analyzer up under the player and the artwork up under it, " +
                $"but they're at {Describe(closedUp)}.");
        }

        // The player joined to the rest only through the window that closes, at the top of the screen: the rest would
        // have to move up off the screen to reach it, so they stay where they are.
        var topLeft = new TileRect(0, 0, player.Width, player.Height);
        var beyond = new List<DockedWindow>
        {
            Docked(player, topLeft), Docked(windows[TileKind.Video], new TileRect(topLeft.Right, 0, 466, 357)),
            Docked(visuals, new TileRect(0, 357, topLeft.Right + 466, 363)),
            Docked(windows[TileKind.Artwork], new TileRect(topLeft.Right + 466, 0, 380, 400)),
            Docked(windows[TileKind.Queue], new TileRect(topLeft.Right + 466, 400, 380, 320)),
        };
        var offScreen = DockedBlock.Close(beyond, windows[TileKind.Video].Key, none).Where(entry => !entry.Value.IsInside(Outline(beyond.Select(window => window.At)))).ToList();
        if (offScreen.Count > 0)
        {
            problems.Add("Separate windows, usual places: closing the video between the player and the rest, at the top of the screen, should move nothing outside where the block was, " +
                $"but {string.Join(", ", offScreen.Select(entry => $"{entry.Key} goes to {entry.Value}"))}.");
        }

        // A small screen (1024 by 674, the smallest in CI) with the queue under the visuals and no room down either
        // side of the block: the library still has a place on the screen, under the visuals, which give up what they
        // can spare. (The app once opened it partly off the screen here, where it had been left waiting on the
        // player's left.)
        var small = new TileRect(0, 31, 1024, 674);
        var smallPlayer = new TileRect(20, 64, player.Width, player.Height);
        var smallEqualizer = new TileRect(20, smallPlayer.Bottom, equalizer.Width, equalizer.Height);
        var smallVisuals = new TileRect(smallPlayer.Right, 64, small.Right - 20 - smallPlayer.Right, smallEqualizer.Bottom - 64 - 160);
        var crowded = new List<DockedWindow>
        {
            Docked(player, smallPlayer), Docked(equalizer, smallEqualizer), Docked(visuals, smallVisuals),
            Docked(windows[TileKind.Queue], new TileRect(smallVisuals.Left, smallVisuals.Bottom, smallVisuals.Width, 160)),
        };
        var waiting = windows[TileKind.Library] with { Width = 474, Height = 200 };
        var onSmall = DockedBlock.Open(small, crowded, none, waiting);
        CheckOpened(problems, "Separate windows, a small screen: opening Library", small, crowded, none, waiting, onSmall, canMove: true);
        if (!onSmall.Places.TryGetValue(waiting.Key, out var waitingAt) || !waitingAt.IsInside(small))
        {
            problems.Add("Separate windows, a small screen: with the queue under the visuals and no room down either side, the library should still open on the screen, " +
                $"but {(onSmall.LeftOut.Count > 0 ? "it found no place" : $"it's at {waitingAt}")}.");
        }

        return 15;
    }

    /// <summary>Windows apart from the block, and a player that can't move.</summary>
    private static int CheckApart(List<string> problems, IReadOnlyDictionary<TileKind, TileWindow> windows)
    {
        var area = new TileRect(0, 0, 1920, 1032);
        var (player, equalizer, visuals) = (windows[TileKind.Player], windows[TileKind.Equalizer], windows[TileKind.Visuals]);
        var count = 0;

        // The block against the left of the screen: the library has no room on the left, so the block moves over for it;
        // with the player locked it can't, and the library goes somewhere else without moving anything.
        var playerAt = new TileRect(0, 100, player.Width, player.Height);
        var block = new List<DockedWindow>
        {
            Docked(player, playerAt), Docked(equalizer, new TileRect(0, playerAt.Bottom, equalizer.Width, equalizer.Height)),
            Docked(visuals, new TileRect(playerAt.Right, 100, 700, player.Height + equalizer.Height)),
        };
        foreach (var canMove in new[] { true, false })
        {
            count++;
            var name = $"Separate windows, block at the left edge, player {(canMove ? "free" : "locked")}: opening the library";
            var result = DockedBlock.Open(area, block, Array.Empty<TileRect>(), windows[TileKind.Library], canMove);
            var after = CheckOpened(problems, name, area, block, Array.Empty<TileRect>(), windows[TileKind.Library], result, canMove);
            var moved = after.First(window => window.Kind == TileKind.Player).At != playerAt;
            if (result.LeftOut.Count > 0 || moved != canMove)
            {
                problems.Add($"{name}: the library should open against the block, the block moving over for it only when the player's free.");
            }

            if (canMove && result.Places[windows[TileKind.Library].Key].Right > after.First(window => window.Kind == TileKind.Player).At.Left + 1)
            {
                problems.Add($"{name}: with the block free to move over, the library should be on its left.");
            }
        }

        // A window left on its own right where a window would open: nothing opens over it, and it isn't part of the block.
        var middle = new TileRect(600, 100, player.Width, player.Height);
        var blockInMiddle = new List<DockedWindow>
        {
            Docked(player, middle), Docked(equalizer, new TileRect(600, middle.Bottom, equalizer.Width, equalizer.Height)),
            Docked(visuals, new TileRect(middle.Right, 100, 500, player.Height + equalizer.Height)),
        };
        var apart = new[]
        {
            new TileRect(650, middle.Bottom + equalizer.Height + 40, 300, 200),
            new TileRect(100, 60, 380, 560),
        };
        foreach (var kind in new[] { TileKind.Queue, TileKind.Library, TileKind.Artwork, TileKind.Analyzer, TileKind.Video })
        {
            count++;
            var name = $"Separate windows, with windows left on their own: opening {kind}";
            var result = DockedBlock.Open(area, blockInMiddle, apart, windows[kind]);
            CheckOpened(problems, name, area, blockInMiddle, apart, windows[kind], result, canMove: true);
            if (result.LeftOut.Count > 0)
            {
                problems.Add($"{name}: it should still find a place against the block.");
            }
        }

        // A window left on its own over a docked one (locked there, say): as the docked one closes, nothing grows or
        // moves in under it.
        count++;
        var analyzerAt = new TileRect(middle.Right, middle.Bottom + equalizer.Height, 500, 300);
        var withAnalyzer = new List<DockedWindow>(blockInMiddle) { Docked(windows[TileKind.Analyzer], analyzerAt) };
        var covered = DockedBlock.Close(withAnalyzer, windows[TileKind.Analyzer].Key, new[] { new TileRect(analyzerAt.Left + 100, analyzerAt.Top + 50, 200, 150) });
        if (covered.Count != 0)
        {
            problems.Add("Separate windows, with a window left on its own over the analyzer: closing the analyzer should move nothing under that window, " +
                $"but {string.Join(", ", covered.Select(entry => $"{entry.Key} goes to {entry.Value}"))}.");
        }

        return count;
    }

    /// <summary>The layout in the screenshots (4K at 175%): everything opens flush from there.</summary>
    private static int CheckScreenshots(List<string> problems, IReadOnlyDictionary<TileKind, TileWindow> windows)
    {
        var area = new TileRect(0, 0, 2194, 1186);
        var (player, equalizer) = (windows[TileKind.Player], windows[TileKind.Equalizer]);
        var playerAt = new TileRect(365, 66, player.Width, player.Height);
        var equalizerAt = new TileRect(365, playerAt.Bottom, equalizer.Width, equalizer.Height);
        var artworkAt = new TileRect(365, equalizerAt.Bottom, player.Width, 310);
        var visualsAt = new TileRect(playerAt.Right, 66, area.Right - playerAt.Right, equalizerAt.Bottom - 66);
        var block = new List<DockedWindow>
        {
            Docked(player, playerAt), Docked(equalizer, equalizerAt), Docked(windows[TileKind.Artwork], artworkAt), Docked(windows[TileKind.Visuals], visualsAt),
        };
        // The library, down the left of the screen, three units short of the player: not docked.
        var apart = new[] { new TileRect(0, 0, 362, 1186) };
        var corner = new TileRect(visualsAt.Left, visualsAt.Bottom, visualsAt.Width, artworkAt.Bottom - visualsAt.Bottom);

        var queue = DockedBlock.Open(area, block, apart, windows[TileKind.Queue]);
        block = CheckOpened(problems, "Separate windows, the screenshots' layout: opening the queue", area, block, apart, windows[TileKind.Queue], queue, canMove: true);
        if (!queue.Places.TryGetValue(windows[TileKind.Queue].Key, out var queueAt) || queueAt != corner || queue.Places.Count != 1)
        {
            problems.Add($"Separate windows, the screenshots' layout: the queue should fill the corner under the visuals ({corner}) and move nothing, but it's at {queue.Places.GetValueOrDefault(windows[TileKind.Queue].Key)}.");
        }

        foreach (var kind in new[] { TileKind.Analyzer, TileKind.Video })
        {
            var result = DockedBlock.Open(area, block, apart, windows[kind]);
            block = CheckOpened(problems, $"Separate windows, the screenshots' layout: opening the {kind}", area, block, apart, windows[kind], result, canMove: true);
            if (result.LeftOut.Count > 0)
            {
                problems.Add($"Separate windows, the screenshots' layout: the {kind} should find a place against the block.");
            }
        }

        if (Empty(block) > 8 || block.First(window => window.Kind == TileKind.Player).At != playerAt)
        {
            problems.Add($"Separate windows, the screenshots' layout: with the queue, analyzer and video open, the block should be one clean rectangle with the player where it was, but {Empty(block):0} square units inside its outline are empty.");
        }

        return 3;
    }
}
