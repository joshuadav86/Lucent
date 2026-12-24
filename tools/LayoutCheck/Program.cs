using Lucent.Layout;

// Usage: dotnet run --project tools/LayoutCheck
// Lays Lucent's windows out full screen (FullScreenLayout, what Shift+F11 does in both apps) on the
// screens people have, at every Windows scaling from 100% to 200% and on Mac screens, with a few sets of
// windows open, the player at its usual size and bigger, and some windows locked. Then checks, for each:
//   - every window it placed is on the screen, at its smallest size or more (the player and equalizer
//     at exactly their own size), and none is over another or over a locked window;
//   - a locked window isn't moved;
//   - the space under the player and equalizer isn't left empty when the queue's closed and another
//     window could fill it;
//   - nothing is left out on a screen big enough for everything (the windows' smallest sizes say what
//     that is), so each set of windows fits from the screens listed in Fits below.
//   - windows swapped while full screen only trade places that fit them, and the player never moves.
//   - all of that again for each tidy layout (Tidy layout, Shift+D), and each press of Tidy layout
//     moves something while there's another tidy layout to go to.
//   - "Player on the left, queue beside it" puts the queue in a column of its own right of the player's,
//     with the art or library under the player, whenever there's room, and the windows then fill the
//     screen with no gaps.
//   - Tidy layout outside full screen (FullScreenLayout.TidyAround) with the player in a few spots and
//     the other windows scattered, some far away or huge, and some locked: every window on the screen,
//     at its smallest or more, none over another or a locked one; the windows in one block docked
//     together; the player left where it is unless the block had to move to stay on the screen; no window
//     blown up (wider than two players, or the widest window's smallest, with room to grow); and
//     pressing it round every layout twice gives the same layouts both times.
//   - layouts saved by name (SavedLayouts, right-click › Layouts): saving under a name that's taken replaces
//     that layout and keeps its key, renaming can't take another layout's name, names are tidied, the keys
//     1 to 9 go to the first nine, and a layout saved on a screen that's gone moves onto the player's screen
//     whole, keeping its shape.
//   - single window (SingleWindowLayout, U): for each set of panels (editors stay windows of their own) and
//     each layout, the smallest body really is the smallest any panel layout fits; the body it grows to
//     fits every panel, or is the most it may grow to; laid out there, every panel is placed inside the
//     body, at its smallest size or more (the player and equalizer at their own), none over another, and
//     locks make no difference; and the window put round the open windows lands on the screen. Every
//     divider between panels dragged as far as it goes either way (and all at once) keeps all of that true,
//     stops where its room runs out, and never makes the player narrower or any taller or shorter than it is;
//     the equalizer only folds, the line under it dragged up making it shorter (down to what it folds to, never
//     taller than its own height) and the panels under it taller. The line beside the player's column, with
//     nothing on the column's other side to carry it between, makes the column wider (the player and equalizer
//     stretching, the panels beside it giving way) and comes back no further than the player's own width; a
//     classic skin's player and equalizer, which don't stretch, get no such line. Laid out again as windows (as
//     they go when single window ends), every panel's still placed as above, the player and the equalizer at
//     their own size, the panels filling the same space. With the library squeezed between the equalizer and the
//     art (as on a laptop), the line under the equalizer folds it all the way, the library growing by as much.
//     With the library under the player and the visuals, video and analyzer beside them filling a 4K screen
//     (2026-12-07), the line beside the player's column drags out, and the player can be made bigger where it is
//     (the line under it dragged down, SingleWindowLayout.RoomToGrow) as far as every panel still fits with the
//     same ones under the player.
//     The player and the equalizer then stretched sideways over any empty space beside them leave no empty block
//     beside either, move nothing else, and with nothing beside the player it runs the whole width.
//   - separate windows (DockedBlock, checked in DockedBlockCheck.cs): a window that opens docks onto the player's
//     block, filling a gap in it or taking its usual place with its neighbours making room, so the block stays one
//     clean rectangle, on the screen, with nothing over anything; and a window that closes gives its room back.
//   - separate windows (EdgeDrag and WindowSnap, checked in EdgeDragCheck.cs): an edge or corner that's dragged
//     takes the windows on its line along and the ones against it give way, all of them or none, down to their
//     smallest, with nothing ending over a window it began clear of; and a window dropped a little off its place
//     ends docked again on every side it was.
//   - the tour of where things are (Tour, checked in TourCheck.cs): its cards hold together however Lucent is set
//     up, and its card lands on the sheet, clear of what the tip points at whenever there's room beside it.
//   - screens with different scaling (ScreenScales, checked in ScreenScalesCheck.cs): a saved window place is found
//     on the right screen by the scaling it was saved with, and places kept by the Lucent that Windows stretched
//     land on the same pixels in each screen's own units.
// Prints each layout, and exits with 1 if anything's wrong.
var problems = new List<string>();
var checkedCount = 0;
var carriedLines = 0;
var foldLines = 0;
var widenLines = 0;
var grownPlayers = 0;

// Screens in pixels, and the taskbar (Windows) or menu bar and Dock (Mac) taken off their height.
var windowsScreens = new (int Width, int Height)[] { (1366, 768), (1920, 1080), (1920, 1200), (2560, 1440), (2880, 1800), (3440, 1440), (3840, 2160) };
var windowsScales = new[] { 1.0, 1.25, 1.5, 1.75, 2.0 };
var macScreens = new (int Width, int Height)[] { (1280, 800), (1440, 900), (1512, 982), (1728, 1117), (1920, 1080), (2560, 1440) };

var areas = new List<(string Name, TileRect Area)>();
foreach (var (width, height) in windowsScreens)
{
    // Windows only offers scalings that leave the screen at least about 600 units tall.
    foreach (var scale in windowsScales.Where(scale => height / scale >= 600))
    {
        // Windows' taskbar is 48 units tall at any scaling.
        areas.Add(($"Windows {width}x{height} at {scale:P0}", new TileRect(0, 0, width / scale, height / scale - 48)));
    }
}

foreach (var (width, height) in macScreens)
{
    // In points. The menu bar (taller with a notch) and the Dock.
    areas.Add(($"Mac {width}x{height} points", new TileRect(0, 25, width, height - 25 - 70)));
}

foreach (var playerScale in new[] { 1.0, 1.5 })
{
    foreach (var (setName, windows) in Sets(playerScale))
    {
        foreach (var (areaName, area) in areas)
        {
            Check($"{areaName}, player at {playerScale:P0}, {setName}", area, windows);
            foreach (var style in FullScreenLayout.TidyStyles)
            {
                Check($"{areaName}, player at {playerScale:P0}, {setName}, {style}", area, windows, style);
            }

            CheckTidy($"{areaName}, player at {playerScale:P0}, {setName}", area, windows);
            CheckTidyAround($"{areaName}, player at {playerScale:P0}, {setName}", area, windows);
        }

        // The player locked a third of the way across, and the queue locked in the bottom-right corner.
        foreach (var (areaName, area) in areas.Where(entry => entry.Area.Width >= 1500))
        {
            var playerAt = new TileRect(area.Left + area.Width / 3, area.Top + 40, windows[0].Width, windows[0].Height);
            foreach (var style in FullScreenLayout.TidyStyles.Prepend(TileStyle.AsTheyAre))
            {
                Check($"{areaName}, player at {playerScale:P0}, {setName}, player locked, {style}", area,
                    windows.Select(window => window.Kind == TileKind.Player ? window with { LockedAt = playerAt } : window).ToList(), style);
                if (windows.Any(window => window.Kind == TileKind.Queue))
                {
                    var queueAt = new TileRect(area.Right - 520, area.Bottom - 320, 520, 320);
                    Check($"{areaName}, player at {playerScale:P0}, {setName}, queue locked, {style}", area,
                        windows.Select(window => window.Kind == TileKind.Queue ? window with { LockedAt = queueAt } : window).ToList(), style);
                }
            }
        }
    }
}

// Windows swapped while full screen (dragged onto each other, WindowSwap) trade the places the layout gave
// them, but only when each fits the other's place: so nothing ends up below its smallest size, the player
// and equalizer keep theirs, and the places are the same ones, just traded, so nothing overlaps.
var swaps = new List<List<string>> { new() { "Artwork", "Library" }, new() { "Queue", "Visuals" }, new() { "Analyzer", "Artwork" }, new() { "Player", "Queue" } };
foreach (var (setName, windows) in Sets(1.0))
{
    foreach (var (areaName, area) in areas)
    {
        checkedCount++;
        var swapped = FullScreenLayout.Arrange(area, windows);
        var placesBefore = swapped.Places.Values.OrderBy(place => place.Left).ThenBy(place => place.Top).ToList();
        var playerPlace = swapped.Places.GetValueOrDefault("Player");
        WindowSwap.Apply(swapped, windows, swaps);
        var placesAfter = swapped.Places.Values.OrderBy(place => place.Left).ThenBy(place => place.Top).ToList();
        var swapName = $"{areaName}, {setName}, swapped";
        if (!placesBefore.SequenceEqual(placesAfter))
        {
            problems.Add($"{swapName}: swapping changed the places instead of trading them.");
        }

        if (swapped.Places.GetValueOrDefault("Player") != playerPlace)
        {
            problems.Add($"{swapName}: the player was swapped, but it sizes itself.");
        }

        foreach (var (key, place) in swapped.Places)
        {
            var window = windows.Single(candidate => candidate.Key == key);
            if (place.Width < window.MinWidth - 0.5 || place.Height < window.MinHeight - 0.5)
            {
                problems.Add($"{swapName}: {key} is {place.Width:0}x{place.Height:0}, smaller than its smallest, {window.MinWidth}x{window.MinHeight}.");
            }
        }
    }
}

CheckSavedLayouts();
CheckSingleWindow();
CheckDividers();
CheckFold();
CheckWiden();
CheckFirstStartLines();
// Separate windows: a window that opens docks onto the player's block (DockedBlockCheck.cs).
checkedCount += DockedBlockCheck.Run(problems, areas,
    Sets(1.0).SelectMany(set => set.Windows).GroupBy(window => window.Key).Select(group => group.First()).ToList(), Sets(1.0));
// The tour of where things are: what it says, and where its card goes (TourCheck.cs).
checkedCount += TourCheck.Run(problems);
// Separate windows: dragging a window's edge resizes the windows flush against it, and a dropped window ends flush (EdgeDragCheck.cs).
checkedCount += EdgeDragCheck.Run(problems, areas,
    Sets(1.0).SelectMany(set => set.Windows).GroupBy(window => window.Key).Select(group => group.First()).ToList(), Sets(1.0));
// Windows whose screens differ in scaling: which screen a saved place is on, and places carried over (ScreenScalesCheck.cs).
checkedCount += ScreenScalesCheck.Run(problems);
if (carriedLines == 0)
{
    problems.Add("Single window dividers: no layout let the player's column be moved, between the library and the visuals.");
}

if (foldLines == 0)
{
    problems.Add("Single window dividers: no layout let the line under the equalizer be dragged up to fold it.");
}

if (widenLines == 0)
{
    problems.Add("Single window dividers: no layout let the line beside the player's column be dragged out to widen it.");
}

if (grownPlayers == 0)
{
    problems.Add("Single window: no layout had room for the player to be made bigger by the line under it.");
}


Console.WriteLine();
if (problems.Count > 0)
{
    foreach (var problem in problems)
    {
        Console.WriteLine($"::error::{problem}");
    }

    Console.WriteLine($"{problems.Count} problems in {checkedCount} layouts.");
    return 1;
}

Console.WriteLine($"All {checkedCount} layouts are good.");
return 0;

// Tidy layout outside full screen, from a few starting places: the player at the top left, in the middle
// and against the bottom right; the other windows scattered round it, one far off in a corner, one made
// huge; and with the visuals locked beside the player or across the screen.
void CheckTidyAround(string name, TileRect area, IReadOnlyList<TileWindow> windows)
{
    var player = windows.Single(window => window.Kind == TileKind.Player);
    if (player.Width > area.Width || player.Height > area.Height)
    {
        return;
    }

    var spots = new (string Name, double Left, double Top)[]
    {
        ("top left", area.Left + 20, area.Top + 10),
        ("middle", area.Left + (area.Width - player.Width) / 2, area.Top + (area.Height - player.Height) / 2),
        ("bottom right", area.Right - player.Width, area.Bottom - player.Height),
    };
    foreach (var (spotName, left, top) in spots)
    {
        var playerAt = new TileRect(left, top, player.Width, player.Height);
        var now = new Dictionary<string, TileRect> { [player.Key] = playerAt };
        var step = 0;
        foreach (var window in windows.Where(window => window != player))
        {
            // Scattered: one far off in the opposite corner, one stretched across most of the screen, the rest beside the player.
            now[window.Key] = (step++ % 3) switch
            {
                0 => new TileRect(area.Right - window.Width, area.Bottom - window.Height, window.Width, window.Height),
                1 => new TileRect(area.Left, area.Top, Math.Max(window.MinWidth, area.Width * 0.9), Math.Max(window.MinHeight, area.Height * 0.9)),
                _ => new TileRect(playerAt.Right, playerAt.Top, window.Width, window.Height),
            };
        }

        RunTidyAround($"{name}, tidied from the player {spotName}", area, windows, now);
        if (windows.FirstOrDefault(window => window.Kind == TileKind.Visuals) is { } visuals)
        {
            // Locked beside the player (on the screen), and locked over on the far side of the screen.
            var beside = new TileRect(Math.Min(playerAt.Right, area.Right - visuals.Width), playerAt.Top, visuals.Width, Math.Min(visuals.Height, area.Bottom - playerAt.Top));
            var far = new TileRect(playerAt.Left > area.Left + area.Width / 2 ? area.Left : area.Right - visuals.Width, area.Top, visuals.Width, visuals.Height);
            foreach (var (lockName, at) in new[] { ("beside the player", beside), ("far off", far) })
            {
                if (at.Overlaps(playerAt) || !at.IsInside(area))
                {
                    continue;
                }

                var lockedSet = windows.Select(window => window == visuals ? window with { LockedAt = at } : window).ToList();
                RunTidyAround($"{name}, tidied from the player {spotName}, visuals locked {lockName}", area, lockedSet, new Dictionary<string, TileRect>(now) { [visuals.Key] = at });
            }
        }
    }
}

void RunTidyAround(string name, TileRect area, IReadOnlyList<TileWindow> windows, Dictionary<string, TileRect> start)
{
    var player = windows.Single(window => window.Kind == TileKind.Player);
    var style = TileStyle.AsTheyAre;
    var now = new Dictionary<string, TileRect>(start);
    var firstRound = new Dictionary<TileStyle, string>();
    for (var press = 0; press < FullScreenLayout.TidyStyles.Count * 2; press++)
    {
        checkedCount++;
        var (next, result) = FullScreenLayout.TidyAround(area, windows, now, style);
        var pressName = $"{name}, press {press + 1} ({next})";
        var placed = result.Places.ToList();
        Console.WriteLine($"{pressName}: " + string.Join(", ", placed.Select(place =>
            $"{place.Key} {place.Value.Left:0},{place.Value.Top:0} {place.Value.Width:0}x{place.Value.Height:0}"))
            + (result.LeftOut.Count > 0 ? $"; left out: {string.Join(", ", result.LeftOut)}" : ""));

        var full = FullScreenLayout.Arrange(area, windows, next);
        var fullScreen = full.Places.Count == result.Places.Count && full.Places.All(entry => result.Places.GetValueOrDefault(entry.Key) == entry.Value);
        var column = Math.Max(player.Width, windows.Where(window => window.Kind == TileKind.Equalizer).Select(window => window.Width).DefaultIfEmpty(0).Max());
        var widest = Math.Max(column * 2, windows.Where(window => window.Kind != TileKind.Player).Select(window => window.MinWidth).DefaultIfEmpty(0).Max());
        var before = now[player.Key];
        foreach (var (key, place) in placed)
        {
            var window = windows.Single(candidate => candidate.Key == key);
            if (window.LockedAt is not null)
            {
                problems.Add($"{pressName}: {key} is locked, but was moved.");
            }

            if (!place.IsInside(area))
            {
                problems.Add($"{pressName}: {key} at {place} is off the screen {area}.");
            }

            if (place.Width < window.MinWidth - 0.5 || place.Height < window.MinHeight - 0.5)
            {
                problems.Add($"{pressName}: {key} is {place.Width:0}x{place.Height:0}, smaller than its smallest, {window.MinWidth}x{window.MinHeight}.");
            }

            if (window.FixedSize && window.Kind == TileKind.Player && (Math.Abs(place.Width - window.Width) > 1 || Math.Abs(place.Height - window.Height) > 1))
            {
                problems.Add($"{pressName}: the player was resized to {place.Width:0}x{place.Height:0}.");
            }

            if (window.Kind == TileKind.Equalizer && Math.Abs(place.Height - window.Height) > 1)
            {
                problems.Add($"{pressName}: the equalizer was resized to {place.Height:0} high.");
            }

            // Blown up: wider than the block lets the big windows be (two players, or the widest one's smallest
            // if that's wider, and three quarters as much again when the block has to grow to fit everything), unless nothing
            // smaller fitted and it's the full screen layout.
            if (!window.FixedSize && !fullScreen && place.Width > widest * 1.75 + 1)
            {
                problems.Add($"{pressName}: {key} is {place.Width:0} wide, more than the block allows ({widest * 1.75:0}).");
            }

            foreach (var (otherKey, other) in placed.Where(entry => string.CompareOrdinal(entry.Key, key) > 0))
            {
                if (place.Overlaps(other))
                {
                    problems.Add($"{pressName}: {key} {place} is over {otherKey} {other}.");
                }
            }

            foreach (var locked in windows.Where(candidate => candidate.LockedAt is not null && candidate.Key != key))
            {
                if (place.Overlaps(locked.LockedAt!.Value))
                {
                    problems.Add($"{pressName}: {key} {place} is over the locked {locked.Key}.");
                }
            }
        }

        if (result.Places.Count == 0)
        {
            // Nothing moved: only right when even the full screen layout would go over a locked window.
            if (!windows.Any(window => window.LockedAt is { } at && full.Places.Values.Any(place => place.Overlaps(at)) || !full.Places.Values.All(place => place.IsInside(area))))
            {
                problems.Add($"{pressName}: nothing was moved, though the full screen layout would do.");
            }

            style = next;
            continue;
        }

        if (result.LeftOut.Count > 0 && full.LeftOut.Count == 0)
        {
            problems.Add($"{pressName}: {string.Join(", ", result.LeftOut)} left out, though full screen fits everything.");
        }

        // One block: every window docked to the player, directly or through others.
        var docked = new List<TileRect>();
        if (result.Places.TryGetValue(player.Key, out var playerPlace))
        {
            docked.Add(playerPlace);
        }
        else if (player.LockedAt is { } lockedPlayer)
        {
            docked.Add(lockedPlayer);
        }

        var rest = placed.Where(entry => entry.Key != player.Key).Select(entry => entry.Value).ToList();
        for (var i = 0; i < docked.Count; i++)
        {
            foreach (var place in rest.Where(place => Touching(docked[i], place)).ToList())
            {
                docked.Add(place);
                rest.Remove(place);
            }
        }

        if (rest.Count > 0 && !fullScreen)
        {
            problems.Add($"{pressName}: {rest.Count} window(s) not docked to the rest of the block.");
        }

        // The player stays put unless the block had to move to stay on the screen or clear of a locked window.
        if (playerPlace != default && !fullScreen && (Math.Abs(playerPlace.Left - before.Left) > 1 || Math.Abs(playerPlace.Top - before.Top) > 1))
        {
            var block = placed.Select(entry => entry.Value).ToList();
            var atEdge = block.Any(place => Math.Abs(place.Left - area.Left) < 1 || Math.Abs(place.Right - area.Right) < 1
                || Math.Abs(place.Top - area.Top) < 1 || Math.Abs(place.Bottom - area.Bottom) < 1)
                || windows.Any(window => window.LockedAt is { } at && block.Any(place => Touching(place, at)));
            if (!atEdge)
            {
                problems.Add($"{pressName}: the player moved from {before} to {playerPlace}, though the block wasn't kept on the screen.");
            }
        }

        // Compared by size and place in the block, since the block can have moved (to stay on the screen).
        var blockLeft = placed.Count == 0 ? 0 : placed.Min(entry => entry.Value.Left);
        var blockTop = placed.Count == 0 ? 0 : placed.Min(entry => entry.Value.Top);
        var layout = string.Join("; ", result.Places.OrderBy(entry => entry.Key)
            .Select(entry => $"{entry.Key} {entry.Value.Left - blockLeft:0},{entry.Value.Top - blockTop:0} {entry.Value.Width:0}x{entry.Value.Height:0}"));
        if (press < FullScreenLayout.TidyStyles.Count)
        {
            firstRound[next] = layout;
        }
        else if (firstRound.TryGetValue(next, out var firstTime) && firstTime != layout)
        {
            problems.Add($"{pressName}: came out different the second time round ({firstTime} then {layout}).");
        }

        style = next;
        foreach (var (key, place) in result.Places)
        {
            now[key] = place;
        }
    }
}

static bool Touching(TileRect a, TileRect b)
{
    const double tolerance = 1;
    var overlapX = a.Left < b.Right - tolerance && b.Left < a.Right - tolerance;
    var overlapY = a.Top < b.Bottom - tolerance && b.Top < a.Bottom - tolerance;
    return overlapY && (Math.Abs(a.Right - b.Left) <= tolerance || Math.Abs(b.Right - a.Left) <= tolerance)
        || overlapX && (Math.Abs(a.Bottom - b.Top) <= tolerance || Math.Abs(b.Bottom - a.Top) <= tolerance);
}

// Pressing Tidy layout again and again, from the layout as it was: each press moves something until it's
// been through every tidy layout that's different, and it comes back round to where it started.
void CheckTidy(string name, TileRect area, IReadOnlyList<TileWindow> windows)
{
    // Only the layouts that fit the most windows in count: Tidy layout passes over the others.
    var layouts = FullScreenLayout.TidyStyles.Select(style => FullScreenLayout.Arrange(area, windows, style)).ToList();
    var fewestOut = layouts.Min(result => result.LeftOut.Count);
    var different = layouts
        .Where(result => result.LeftOut.Count == fewestOut)
        .Select(result => string.Join(";", result.Places.OrderBy(entry => entry.Key).Select(entry => $"{entry.Key}={entry.Value}")))
        .Distinct()
        .Count();
    var now = FullScreenLayout.Arrange(area, windows).Places;
    var style = TileStyle.AsTheyAre;
    var seen = new List<TileStyle>();
    for (var press = 0; press < FullScreenLayout.TidyStyles.Count; press++)
    {
        var (next, result) = FullScreenLayout.Tidy(area, windows, now, style);
        if (press < different && seen.Count > 0 && seen.Contains(next))
        {
            problems.Add($"{name}: Tidy layout went back to {next} after {string.Join(", ", seen)}, with {different} different layouts to go through.");
            return;
        }

        seen.Add(next);
        style = next;
        now = result.Places;
    }
}

void Check(string name, TileRect area, IReadOnlyList<TileWindow> windows, TileStyle style = TileStyle.AsTheyAre)
{
    checkedCount++;
    var result = FullScreenLayout.Arrange(area, windows, style);
    var line = $"{name}: " + string.Join(", ", result.Places.Select(place =>
        $"{place.Key} {place.Value.Left:0},{place.Value.Top:0} {place.Value.Width:0}x{place.Value.Height:0}"));
    if (result.LeftOut.Count > 0)
    {
        line += $"; left out: {string.Join(", ", result.LeftOut)}";
    }

    Console.WriteLine(line);
    var placed = result.Places.ToList();
    foreach (var (key, place) in placed)
    {
        var window = windows.Single(candidate => candidate.Key == key);
        if (window.LockedAt is not null)
        {
            problems.Add($"{name}: {key} is locked, but was moved.");
        }

        // A player made bigger than the screen can't be helped.
        if (!place.IsInside(area) && !(window.Kind == TileKind.Player && (window.Width > area.Width || window.Height > area.Height)))
        {
            problems.Add($"{name}: {key} at {place} is off the screen {area}.");
        }

        if (window.FixedSize && window.Kind == TileKind.Player && (Math.Abs(place.Width - window.Width) > 1 || Math.Abs(place.Height - window.Height) > 1))
        {
            problems.Add($"{name}: the player was resized to {place.Width:0}x{place.Height:0}.");
        }

        if (window.Kind == TileKind.Equalizer && Math.Abs(place.Height - window.Height) > 1)
        {
            problems.Add($"{name}: the equalizer was resized to {place.Height:0} high.");
        }

        if (place.Width < window.MinWidth - 0.5 || place.Height < window.MinHeight - 0.5)
        {
            problems.Add($"{name}: {key} is {place.Width:0}x{place.Height:0}, smaller than its smallest, {window.MinWidth}x{window.MinHeight}.");
        }

        foreach (var (otherKey, other) in placed.Where(entry => string.CompareOrdinal(entry.Key, key) > 0))
        {
            if (place.Overlaps(other))
            {
                problems.Add($"{name}: {key} {place} is over {otherKey} {other}.");
            }
        }

        foreach (var locked in windows.Where(candidate => candidate.LockedAt is not null && candidate.Key != key))
        {
            if (place.Overlaps(locked.LockedAt!.Value))
            {
                problems.Add($"{name}: {key} {place} is over the locked {locked.Key}.");
            }
        }
    }

    foreach (var window in windows.Where(window => window.LockedAt is null))
    {
        if (!result.Places.ContainsKey(window.Key) && !result.LeftOut.Contains(window.Key))
        {
            problems.Add($"{name}: {window.Key} was neither placed nor left out.");
        }
    }

    // With the queue closed, something else fills the space under the player and equalizer if it can.
    if (windows.All(window => window.LockedAt is null && window.Kind != TileKind.Queue)
        && result.Places.TryGetValue("Player", out var playerPlace)
        && windows.Any(window => window.Kind is TileKind.Visuals or TileKind.Video or TileKind.Analyzer or TileKind.Radio or TileKind.Editor))
    {
        var top = playerPlace.Bottom + (result.Places.TryGetValue("Equalizer", out var eq) && eq.Left == playerPlace.Left ? eq.Height : 0);
        var space = new TileRect(playerPlace.Left, top, playerPlace.Width, area.Bottom - top);
        var couldFill = windows.Any(window => window.Kind is TileKind.Artwork or TileKind.Library or TileKind.Analyzer or TileKind.Video
            && window.MinWidth <= space.Width + 0.5 && window.MinHeight <= space.Height + 0.5
            && !(window.Kind == TileKind.Video && !windows.Any(other => other.Kind == TileKind.Visuals)));
        if (couldFill && space.Height > 0.5 && !result.Places.Values.Any(place => place.Overlaps(space)))
        {
            problems.Add($"{name}: the space under the player and equalizer, {space}, was left empty.");
        }
    }

    if (result.LeftOut.Count > 0 && Fits(windows, area))
    {
        problems.Add($"{name}: {string.Join(", ", result.LeftOut)} left out, on a screen with room for everything.");
    }

    if (style == TileStyle.QueueBeside)
    {
        CheckQueueBeside(name, area, windows, result);
    }
}

// Player on the left, queue beside it: on a screen with room (1400 x 900 or more, the player at its usual size, and no
// radio or editor, which can need the queue's room), with the art or the library to go under the player, the player's
// in the top left corner and the queue in a column of its own along its right edge from the top. Laid out that way,
// something's under the player, and the windows fill the screen with no gaps, so they end flush.
void CheckQueueBeside(string name, TileRect area, IReadOnlyList<TileWindow> windows, TileResult result)
{
    var player = windows.Single(window => window.Kind == TileKind.Player);
    var places = result.Places;
    var beside = places.TryGetValue("Player", out var playerPlace) && places.TryGetValue("Queue", out var queuePlace)
        && Math.Abs(playerPlace.Left - area.Left) < 1 && Math.Abs(playerPlace.Top - area.Top) < 1
        && Math.Abs(queuePlace.Left - playerPlace.Right) < 1 && Math.Abs(queuePlace.Top - area.Top) < 1;
    var room = area.Width >= 1400 && area.Height >= 900 && player.Width <= 520
        && windows.All(window => window.LockedAt is null && window.Kind is not (TileKind.Radio or TileKind.Editor));
    var filler = windows.Any(window => window.Kind is TileKind.Artwork or TileKind.Library);
    if (!beside)
    {
        if (room && filler && windows.Any(window => window.Kind == TileKind.Queue))
        {
            problems.Add($"{name}: the queue isn't beside the player, on a screen with room for it.");
        }

        return;
    }

    if (!places.Any(entry => entry.Value.Left < playerPlace.Right - 1 && entry.Value.Top >= playerPlace.Bottom - 1
        && windows.Single(window => window.Key == entry.Key).Kind is TileKind.Artwork or TileKind.Library or TileKind.Analyzer or TileKind.Video))
    {
        problems.Add($"{name}: the queue's beside the player, but nothing's under the player.");
    }

    if (result.LeftOut.Count == 0 && Math.Abs(places.Values.Sum(place => place.Area) - area.Area) > 4 * (area.Width + area.Height))
    {
        problems.Add($"{name}: the queue's beside the player, but the windows leave gaps ({places.Values.Sum(place => place.Area):0} of {area.Area:0}).");
    }
}

// A screen with room for every window: as wide as the widest row of the layout and as tall as the
// tallest column, every window at its smallest. Below this, some window may be left out, but the
// layout must still be tidy. Left out windows are listed in the output, to see how small a screen
// each set needs.
static bool Fits(IReadOnlyList<TileWindow> windows, TileRect area)
{
    if (windows.Any(window => window.LockedAt is not null))
    {
        return false;
    }

    double Min(TileKind kind, Func<TileWindow, double> size) => windows.Where(window => window.Kind == kind).Sum(size);
    var player = windows.Single(window => window.Kind == TileKind.Player);
    var column = player.Height + Min(TileKind.Equalizer, window => window.Height) + Min(TileKind.Queue, window => window.MinHeight);
    var side = Math.Max(Min(TileKind.Library, window => window.MinWidth), Min(TileKind.Artwork, window => window.MinWidth));
    var mainKinds = new[] { TileKind.Visuals, TileKind.Video, TileKind.Analyzer, TileKind.Radio, TileKind.Editor };
    var main = windows.Where(window => mainKinds.Contains(window.Kind)).ToList();
    var mainWidth = main.Count == 0 ? 0 : main.Max(window => window.MinWidth);
    // The visuals on top, the rest under them, each on a row of its own when the width's tight.
    var mainHeight = main.Sum(window => window.MinHeight);
    var sideHeight = windows.Where(window => window.Kind is TileKind.Library or TileKind.Artwork).Sum(window => window.MinHeight);
    return area.Width >= player.Width + side + mainWidth && area.Height >= Math.Max(column, Math.Max(mainHeight, sideHeight));
}

// Sets only a single window has to cope with: nothing beside the player, where it stretches across.
static List<(string Name, List<TileWindow> Windows)> SingleWindowSets(double playerScale)
{
    var all = Sets(playerScale).SelectMany(set => set.Windows).GroupBy(window => window.Key).ToDictionary(group => group.Key, group => group.First());
    return new()
    {
        ("the player alone", new() { all["Player"] }),
        ("player and queue", new() { all["Player"], all["Queue"] }),
        ("player, equalizer and queue", new() { all["Player"], all["Equalizer"], all["Queue"] }),
        ("player, equalizer and library", new() { all["Player"], all["Equalizer"], all["Library"] }),
        // The library squeezed between the equalizer and the art, beside the visuals and analyzer (2026-11-10).
        ("player, equalizer, library, artwork, visuals and analyzer, no queue",
            new() { all["Player"], all["Equalizer"], all["Library"], all["Artwork"], all["Visuals"], all["Analyzer"] }),
    };
}

// The sets of open windows checked, with their smallest sizes and their usual sizes, as in the apps' window files.
static List<(string Name, List<TileWindow> Windows)> Sets(double playerScale)
{
    // Lucent's own player and equalizer stretch sideways in the single window (a classic skin's don't).
    var player = new TileWindow("Player", TileKind.Player, 520 * playerScale, 215 * playerScale, 520 * playerScale, 215 * playerScale, FixedSize: true,
        Stretches: true);
    // The equalizer folds 144 shorter in the single window: its response curve (84) and 60 off its sliders (EqualizerWindow.MostFold).
    var equalizer = new TileWindow("Equalizer", TileKind.Equalizer, 520, 392, 520, 392, FixedSize: true, FoldsTo: 392 - 144, Stretches: true);
    var queue = new TileWindow("Queue", TileKind.Queue, 300, 160, 520, 320);
    var library = new TileWindow("Library", TileKind.Library, 280, 200, 380, 560);
    var visuals = new TileWindow("Visuals", TileKind.Visuals, 360, 240, 820, 560);
    var artwork = new TileWindow("Artwork", TileKind.Artwork, 200, 236, 420, 456);
    var analyzer = new TileWindow("Analyzer", TileKind.Analyzer, 440, 220, 760, 460);
    var radio = new TileWindow("Radio", TileKind.Radio, 620, 380, 820, 600);
    var editor = new TileWindow("Editor", TileKind.Editor, 980, 480, 1240, 700);
    var video = new TileWindow("Video", TileKind.Video, 360, 240, 820, 500);
    return new()
    {
        ("player and visuals", new() { player, visuals }),
        ("player, queue and visuals", new() { player, queue, visuals }),
        ("the usual (player, equalizer, queue, library, visuals)", new() { player, equalizer, queue, library, visuals }),
        ("player, queue, library and artwork, no visuals", new() { player, queue, library, artwork }),
        ("everything", new() { player, equalizer, queue, library, artwork, visuals, analyzer, radio, editor }),
        ("player, queue, visuals and a video", new() { player, queue, visuals, video }),
        ("everything but the editor", new() { player, equalizer, queue, library, artwork, visuals, analyzer, radio }),
        ("player, equalizer, library, visuals and analyzer, no queue", new() { player, equalizer, library, visuals, analyzer }),
        ("player, equalizer, library and visuals, no queue", new() { player, equalizer, library, visuals }),
        ("player, equalizer, library, visuals, video and analyzer, no queue", new() { player, equalizer, library, visuals, video, analyzer }),
        ("everything but the queue", new() { player, equalizer, library, artwork, visuals, analyzer, radio, editor }),
    };
}

// Single window: the windows as panels laid out in one window's body (its top left corner at 0, 0).
void CheckSingleWindow()
{
    var styles = FullScreenLayout.TidyStyles.Prepend(TileStyle.AsTheyAre).ToList();
    foreach (var playerScale in new[] { 1.0, 1.5 })
    {
        foreach (var (setName, windows) in Sets(playerScale).Concat(SingleWindowSets(playerScale)))
        {
            var panels = windows.Where(window => window.Kind != TileKind.Editor).ToList();
            foreach (var style in styles)
            {
                var name = $"single window, player at {playerScale:P0}, {setName}, {style}";
                checkedCount++;
                var (smallestWidth, smallestHeight) = SingleWindowLayout.Smallest(panels, style);
                if (!SingleWindowLayout.Fits(smallestWidth, 8000, panels, style) || !SingleWindowLayout.Fits(8000, smallestHeight, panels, style))
                {
                    problems.Add($"{name}: nothing fits at its smallest size, {smallestWidth:0}x{smallestHeight:0}.");
                }

                // Any narrower (or shorter) than its smallest by more than a step and nothing fits.
                if (smallestWidth > Math.Max(SingleWindowLayout.SmallestSide, panels.Max(panel => panel.MinWidth)) + 0.5
                    && SingleWindowLayout.Fits(smallestWidth - 9, 8000, panels, style))
                {
                    problems.Add($"{name}: everything fits narrower than its smallest width, {smallestWidth:0}.");
                }

                if (smallestHeight > Math.Max(SingleWindowLayout.SmallestSide, panels.Max(panel => panel.MinHeight)) + 0.5
                    && SingleWindowLayout.Fits(8000, smallestHeight - 9, panels, style))
                {
                    problems.Add($"{name}: everything fits shorter than its smallest height, {smallestHeight:0}.");
                }

                foreach (var (areaName, area) in areas)
                {
                    // Grown from its smallest, and from a window about the size people have, up to the screen less the title bar.
                    foreach (var (startWidth, startHeight) in new[] { (smallestWidth, smallestHeight), (1000.0, 600.0) })
                    {
                        var most = (area.Width, area.Height - 34);
                        var (width, height) = SingleWindowLayout.Grown(startWidth, startHeight, panels, style, most);
                        var grownName = $"{name}, {areaName}, grown from {startWidth:0}x{startHeight:0} to {width:0}x{height:0}";
                        if (width < startWidth - 0.5 || height < startHeight - 0.5)
                        {
                            problems.Add($"{grownName}: it shrank.");
                        }

                        var fits = SingleWindowLayout.Fits(width, height, panels, style);
                        if (!fits && (width < Math.Max(startWidth, most.Width) - 0.5 || height < Math.Max(startHeight, most.Item2) - 0.5))
                        {
                            problems.Add($"{grownName}: not everything fits, and it stopped short of the most it could grow.");
                        }

                        if (fits)
                        {
                            CheckPanels(grownName, width, height, panels, style);
                        }
                    }
                }

                // Locked windows are free to move as panels.
                var locked = panels.Select(panel => panel with { LockedAt = new TileRect(0, 0, panel.Width, panel.Height) }).ToList();
                var size = SingleWindowLayout.Grown(1200, 800, locked, style, (8000, 8000));
                CheckPanels($"{name}, every window locked", size.Width, size.Height, locked, style);
            }
        }
    }

    // A classic skin's column (player, equalizer, playlist) in a single window too short for it, as single window ends:
    // grown, it's no wider, every panel's in it one under the other at the column's width, and the playlist's no
    // shorter than its skin's smallest, however little it had.
    foreach (var zoom in new[] { 1.0, 2.0 })
    {
        foreach (var style in Enum.GetValues<TileStyle>())
        {
            foreach (var had in new[] { 0.0, 38, 116, 300 })
            {
                checkedCount++;
                var wide = 275 * zoom;
                var column = new List<TileWindow>
                {
                    new("Player", TileKind.Player, wide, 146 * zoom, wide, 146 * zoom, FixedSize: true),
                    new("Equalizer", TileKind.Equalizer, wide, 116 * zoom, wide, 116 * zoom, FixedSize: true),
                    new("Queue", TileKind.Queue, 0, 0, wide, had),
                };
                var name = $"classic column at {zoom:0}x, {style}, playlist {had:0} tall";
                var (_, shortest) = SingleWindowLayout.Smallest(column, style);
                var (width, height) = SingleWindowLayout.ColumnGrown(wide, shortest, column);
                var grown = SingleWindowLayout.Arrange(width, height, column, style, new List<List<string>>());
                if (Math.Abs(width - wide) > 0.5 || grown.LeftOut.Count > 0 || grown.Places.Count != 3)
                {
                    problems.Add($"{name}: grown to {width:0}x{height:0}, it should be {wide:0} wide with every panel in it; left out: {string.Join(", ", grown.LeftOut)}.");
                    continue;
                }

                var (player, equalizer, queue) = (grown.Places["Player"], grown.Places["Equalizer"], grown.Places["Queue"]);
                var stacked = grown.Places.Values.All(place => Math.Abs(place.Left) < 0.5 && Math.Abs(place.Width - wide) < 0.5)
                    && Math.Abs(player.Top) < 0.5 && Math.Abs(equalizer.Top - player.Bottom) < 0.5 && Math.Abs(queue.Top - equalizer.Bottom) < 0.5
                    && Math.Abs(queue.Bottom - height) < 0.5 && queue.Height >= 116 * zoom - 0.5;
                if (!stacked)
                {
                    problems.Add($"{name}: grown to {width:0}x{height:0}, the panels should be one under the other at {wide:0} wide, the playlist {116 * zoom:0} tall or more: " +
                        string.Join(", ", grown.Places.Select(entry => $"{entry.Key} {entry.Value.Left:0},{entry.Value.Top:0} {entry.Value.Width:0}x{entry.Value.Height:0}")));
                }
            }
        }
    }

    // The window put round the open windows: on the screen, whatever they were doing.
    foreach (var (areaName, area) in areas)
    {
        checkedCount++;
        var scattered = new[]
        {
            new TileRect(area.Left - 300, area.Top + 100, 520, 215),
            new TileRect(area.Right - 200, area.Bottom - 100, 820, 560),
            new TileRect(area.Left + 100, area.Top + 50, area.Width * 2, 300),
        };
        foreach (var (spot, windows) in new[] { ("scattered", scattered), ("one window", scattered.Take(1).ToArray()), ("none", Array.Empty<TileRect>()) })
        {
            var around = SingleWindowLayout.Around(windows, area);
            if (!around.IsInside(area))
            {
                problems.Add($"single window around {spot} windows, {areaName}: {around} is off the screen {area}.");
            }
        }
    }
}

void CheckPanels(string name, double width, double height, IReadOnlyList<TileWindow> panels, TileStyle style)
{
    var body = new TileRect(0, 0, width, height);
    var result = SingleWindowLayout.Arrange(width, height, panels, style, new List<List<string>> { new() { "Queue", "Visuals" }, new() { "Artwork", "Library" } });
    foreach (var panel in panels.Where(panel => !result.Places.ContainsKey(panel.Key)))
    {
        problems.Add($"{name}: {panel.Key} was left out.");
    }

    CheckPlaced(name, body, result, panels);
    CheckStretched(name, body, result, panels);

    // Every divider dragged as far as it goes each way, and all of them at once: still every panel inside the
    // body, at its smallest or more, none over another, and the ones that size themselves left alone.
    var lines = PanelDividers.Lines(result.Places, panels);
    carriedLines += lines.Count(line => line.Carries.Contains("Player"));
    // A line beside a column with the player or the equalizer in it only makes the column wider: there's one only
    // while they stretch (a classic skin's are pictures), and it's the only difference that makes.
    bool Widens(DividerLine line) => !line.Across && line.Before.Concat(line.After).Any(key => panels.Single(panel => panel.Key == key).FixedSize);
    widenLines += lines.Count(Widens);
    var classicLines = PanelDividers.Lines(result.Places, panels.Select(panel => panel with { Stretches = false }).ToList());
    if (classicLines.Any(Widens) || classicLines.Count != lines.Count(line => !Widens(line)) || classicLines.Any(classic => !lines.Any(classic.Is)))
    {
        problems.Add($"{name}: with a player and equalizer that don't stretch, the lines should be the same but for the ones that widen their column.");
    }

    foreach (var line in lines)
    {
        var (least, most) = PanelDividers.Room(line, result.Places, panels);
        if (least > 0 || most < 0)
        {
            problems.Add($"{name}: the divider between {string.Join("+", line.Before)} and {string.Join("+", line.After)} has no room to stay where it is ({least:0} to {most:0}).");
        }

        if (Widens(line))
        {
            // A line that widens the player's column is only there when it can: it goes out as far as the panels beside
            // the column can give (a grip that showed but didn't move, beside a column that stopped short of them, was no use).
            var columnBefore = line.Before.Any(key => panels.Single(panel => panel.Key == key).FixedSize);
            var spare = (columnBefore ? line.After : line.Before).Min(key => result.Places[key].Width - panels.Single(panel => panel.Key == key).MinWidth);
            if (Math.Abs((columnBefore ? most : -least) - Math.Max(0, spare)) > 0.5 || Math.Abs(columnBefore ? least : most) > 0.5)
            {
                problems.Add($"{name}: the line that widens the column between {string.Join("+", line.Before)} and {string.Join("+", line.After)} " +
                    $"should go out {Math.Max(0, spare):0} (what the panels beside it can give) and in no further than it is, but goes from {least:0} to {most:0}.");
            }
        }

        foreach (var offset in new[] { -100000.0, 100000.0 })
        {
            var divider = new PanelDivider
            {
                Across = line.Across, Before = line.Before.ToList(), After = line.After.ToList(), Carried = line.Carries.ToList(), Offset = offset,
            };
            var moved = PanelDividers.Apply(result, panels, new[] { divider });
            var lineName = $"{name}, divider between {string.Join("+", line.Before)} and {string.Join("+", line.After)} moved {(offset < 0 ? "back" : "on")}";
            CheckPlaced(lineName, body, moved, panels, widened: Widens(line));
            CheckSameSpace(lineName, body, result, moved, panels);
            var expected = line.Position + line.CarriedWidth + (offset < 0 ? least : most);
            var after = moved.Places[line.After[0]];
            if (Math.Abs((line.Across ? after.Top : after.Left) - expected) > 0.5)
            {
                problems.Add($"{lineName}: it should be at {expected:0}, but is at {(line.Across ? after.Top : after.Left):0}.");
            }
        }
    }

    var all = lines.Select((line, index) => new PanelDivider
    {
        Across = line.Across, Before = line.Before.ToList(), After = line.After.ToList(), Carried = line.Carries.ToList(),
        Offset = index % 2 == 0 ? 37 : -53,
    }).ToList();
    var allMoved = PanelDividers.Apply(result, panels, all);
    CheckPlaced($"{name}, every divider moved", body, allMoved, panels, widened: lines.Any(Widens));
    CheckAsWindows($"{name}, every divider moved", body, result, allMoved, panels, all);

    // The line under the equalizer (if it folds) dragged up as far as it goes, with every other line moved too.
    var folds = lines.Where(line => line.Across && line.Before.Any(key => panels.Single(panel => panel.Key == key).FixedSize)).ToList();
    foldLines += folds.Count;
    if (folds.Count > 0)
    {
        var folded = all.Select(divider => folds.Any(line => line.Is(divider)) ? new PanelDivider
        {
            Across = divider.Across, Before = divider.Before, After = divider.After, Carried = divider.Carried, Offset = -100000,
        } : divider).ToList();
        var foldedLayout = PanelDividers.Apply(result, panels, folded);
        CheckPlaced($"{name}, equalizer folded", body, foldedLayout, panels, widened: lines.Any(Widens));
        CheckAsWindows($"{name}, equalizer folded", body, result, foldedLayout, panels, folded);
    }

    // Every line that widens a column dragged out as far as it goes, with every other line moved too.
    if (lines.Any(Widens))
    {
        var widened = all.Select(divider => lines.Any(line => Widens(line) && line.Is(divider)) ? new PanelDivider
        {
            Across = divider.Across, Before = divider.Before, After = divider.After, Carried = divider.Carried,
            Offset = divider.Before.Any(key => panels.Single(panel => panel.Key == key).FixedSize) ? 100000 : -100000,
        } : divider).ToList();
        var widenedLayout = PanelDividers.Apply(result, panels, widened);
        CheckPlaced($"{name}, player's column widened", body, widenedLayout, panels, widened: true);
        CheckAsWindows($"{name}, player's column widened", body, result, widenedLayout, panels, widened);
    }

    // The player made as big as it can be where it is (the line under it dragged down as far as it goes): every
    // panel still placed, the same ones under the player, and no bigger than 2.5 times its usual size.
    var swaps = new List<List<string>> { new() { "Queue", "Visuals" }, new() { "Artwork", "Library" } };
    var playerNow = panels.First(panel => panel.Kind == TileKind.Player);
    var mostGrown = 2.5 * 520 / playerNow.Width;
    var grows = SingleWindowLayout.RoomToGrow(width, height, panels, style, swaps, mostGrown);
    if (grows < 1 || grows > mostGrown + 0.0001)
    {
        problems.Add($"{name}: the player can grow {grows:0.###} times, which should be from 1 to {mostGrown:0.###}.");
    }
    else if (grows > 1.001)
    {
        grownPlayers++;
        // As the apps lay it out once it's that size: its height measured again and rounded up.
        var bigger = SingleWindowLayout.WithPlayerSized(panels, grows);
        var grown = SingleWindowLayout.Arrange(width, height, bigger, style, swaps);
        var grownName = $"{name}, player {grows:0.###} times bigger";
        foreach (var panel in bigger.Where(panel => !grown.Places.ContainsKey(panel.Key)))
        {
            problems.Add($"{grownName}: {panel.Key} was left out.");
        }

        CheckPlaced(grownName, body, grown, bigger);
        var (smallestWidth, smallestHeight) = SingleWindowLayout.Smallest(bigger, style);
        if (smallestWidth > width + 0.5 || smallestHeight > height + 0.5)
        {
            problems.Add($"{grownName}: the window's smallest size would be {smallestWidth:0}x{smallestHeight:0}, bigger than its body, {width:0}x{height:0}.");
        }

        if (!SingleWindowLayout.Under(grown.Places, playerNow.Key).SequenceEqual(SingleWindowLayout.Under(result.Places, playerNow.Key)))
        {
            problems.Add($"{grownName}: the panels under the player changed from {string.Join("+", SingleWindowLayout.Under(result.Places, playerNow.Key))} " +
                $"to {string.Join("+", SingleWindowLayout.Under(grown.Places, playerNow.Key))}.");
        }
    }

    // Grown as far as the apps let it, which keeps room for the player's own title bar (34, as many times taller as the
    // player is bigger): as windows, the taller player pushes what's under it down, and everything still ends inside
    // where the single window was, no window under its smallest and none over another.
    var sizeNow = playerNow.Width / 520;
    var kept = SingleWindowLayout.RoomToGrow(width, height, panels, style, swaps, mostGrown, 34, sizeNow);
    if (kept < 1 || kept > grows + 0.0001)
    {
        problems.Add($"{name}: keeping room for its title bar, the player can grow {kept:0.###} times, which should be from 1 to the {grows:0.###} it can without.");
    }
    else if (kept > 1.001)
    {
        var bigger = SingleWindowLayout.WithPlayerSized(panels, kept);
        var windows = SingleWindowLayout.Arrange(width, height, bigger, style, swaps).Places.ToDictionary(entry => entry.Key, entry => entry.Value);
        SingleWindowLayout.RoomForPlayer(windows, playerNow.Key, 34 * (sizeNow * kept - 1),
            key => bigger.Single(panel => panel.Key == key) is { FixedSize: true } ? double.PositiveInfinity : bigger.Single(panel => panel.Key == key).MinHeight);
        var asWindowsName = $"{name}, player {kept:0.###} times bigger, as windows";
        foreach (var (key, place) in windows)
        {
            var panel = bigger.Single(candidate => candidate.Key == key);
            if (place.Bottom > body.Bottom + 1 || !panel.FixedSize && place.Height < panel.MinHeight - 0.5)
            {
                problems.Add($"{asWindowsName}: {key} at {place} ends past the body {body} or is under its smallest height, {panel.MinHeight}.");
            }

            foreach (var (otherKey, other) in windows.Where(entry => string.CompareOrdinal(entry.Key, key) > 0))
            {
                if (place.Overlaps(other))
                {
                    problems.Add($"{asWindowsName}: {key} {place} is over {otherKey} {other}.");
                }
            }
        }
    }
}

// A line moved only trades space between the panels either side of it: stretched as the window shows them (the player
// and equalizer over any empty block beside them), the panels fill just as much of the body as before, with no gap opened.
void CheckSameSpace(string name, TileRect body, TileResult result, TileResult moved, IReadOnlyList<TileWindow> panels)
{
    static double Area(TileResult layout) => layout.Places.Values.Sum(place => place.Area);
    var before = Area(SingleWindowLayout.Stretched(result, body.Width, panels));
    var after = Area(SingleWindowLayout.Stretched(moved, body.Width, panels));
    if (Math.Abs(before - after) > 2 * body.Width)
    {
        problems.Add($"{name}: the panels fill {after:0} of the body, {before:0} before the line moved, so it opened a gap or closed one.");
    }
}

// Laid out again as windows, the way they go when single window ends, the equalizer unfolded and the player's column its
// own width: every panel placed as usual, the player and the equalizer at their own size, and the panels filling just
// the space they filled before, so they still end flush.
void CheckAsWindows(string name, TileRect body, TileResult result, TileResult moved, IReadOnlyList<TileWindow> panels, IReadOnlyList<PanelDivider> dividers)
{
    var unfolded = PanelDividers.AsWindows(result, panels, dividers);
    var unfoldedName = $"{name}, as windows";
    CheckPlaced(unfoldedName, body, unfolded, panels);
    foreach (var panel in panels.Where(panel => panel.FixedSize && unfolded.Places.ContainsKey(panel.Key)))
    {
        if (Math.Abs(unfolded.Places[panel.Key].Height - panel.Height) > 1)
        {
            problems.Add($"{unfoldedName}: {panel.Key} is {unfolded.Places[panel.Key].Height:0} tall, not its own {panel.Height:0}.");
        }

        if (Math.Abs(unfolded.Places[panel.Key].Width - result.Places[panel.Key].Width) > 1)
        {
            problems.Add($"{unfoldedName}: {panel.Key} is {unfolded.Places[panel.Key].Width:0} wide, not the {result.Places[panel.Key].Width:0} the layout gave it.");
        }
    }

    double Area(TileResult layout) => SingleWindowLayout.Stretched(layout, body.Width, panels).Places.Values.Sum(place => place.Area);
    static double Lowest(TileResult layout) => layout.Places.Values.Max(place => place.Bottom);
    if (!unfolded.Places.Keys.ToHashSet().SetEquals(moved.Places.Keys) || Math.Abs(Area(unfolded) - Area(moved)) > 2 * body.Width
        || Math.Abs(Lowest(unfolded) - Lowest(moved)) > 0.5)
    {
        problems.Add($"{unfoldedName}: the panels fill {Area(unfolded):0} down to {Lowest(unfolded):0}, in the single window {Area(moved):0} down to {Lowest(moved):0}.");
    }
}

// The library squeezed between the equalizer and the art, in a single window on a laptop (2026-11-10, Joshua's MacBook):
// the art already at its smallest, so the only way to make the library taller is the line under the equalizer, which
// folds it as far as it goes, the library growing by just as much, the art left as it was.
void CheckFold()
{
    checkedCount++;
    var all = Sets(1.0).SelectMany(set => set.Windows).GroupBy(window => window.Key).ToDictionary(group => group.Key, group => group.First());
    var panels = new List<TileWindow> { all["Player"], all["Equalizer"], all["Library"], all["Artwork"], all["Visuals"], all["Analyzer"] };
    var equalizer = all["Equalizer"];
    var name = "single window on a laptop, the library between the equalizer and the art";
    var result = SingleWindowLayout.Arrange(1728, 1044, panels, TileStyle.AsTheyAre, new List<List<string>>());
    var lines = PanelDividers.Lines(result.Places, panels);
    if (lines.FirstOrDefault(line => line.Across && line.Before.SequenceEqual(new[] { "Equalizer" }) && line.After.SequenceEqual(new[] { "Library" })) is not { } line)
    {
        problems.Add($"{name}: there's no line to drag between the equalizer and the library; lines: " +
            string.Join(", ", lines.Select(each => $"{string.Join("+", each.Before)}|{string.Join("+", each.After)}")));
        return;
    }

    var (least, most) = PanelDividers.Room(line, result.Places, panels);
    var folds = equalizer.Height - equalizer.FoldsTo;
    if (Math.Abs(least + folds) > 0.5 || Math.Abs(most) > 0.5)
    {
        problems.Add($"{name}: the line under the equalizer should go from {-folds:0} to 0, but goes from {least:0} to {most:0}.");
    }

    var dividers = new List<PanelDivider>();
    PanelDividers.Remember(dividers, line, -100000);
    var moved = PanelDividers.Apply(result, panels, dividers);
    var (was, now) = (result.Places["Library"], moved.Places["Library"]);
    if (Math.Abs(now.Height - was.Height - folds) > 0.5 || Math.Abs(now.Bottom - was.Bottom) > 0.5
        || Math.Abs(moved.Places["Equalizer"].Height - equalizer.FoldsTo) > 0.5 || moved.Places["Artwork"] != result.Places["Artwork"])
    {
        problems.Add($"{name}: folding the equalizer should make the library {folds:0} taller, from {was} to {now}, the equalizer " +
            $"{equalizer.FoldsTo:0} tall ({moved.Places["Equalizer"].Height:0}), and leave the art be.");
    }

    var unfolded = PanelDividers.AsWindows(result, panels, dividers);
    if (unfolded.Places.Any(entry => entry.Value != result.Places[entry.Key]))
    {
        problems.Add($"{name}: unfolded, the panels should be just where the layout put them.");
    }

    // Moved down again past where it started, it stops there: the equalizer's no taller than its own height.
    PanelDividers.Remember(dividers, line, 100000);
    if (PanelDividers.Apply(result, panels, dividers).Places.Any(entry => entry.Value != result.Places[entry.Key]))
    {
        problems.Add($"{name}: the line under the equalizer moved down past where the layout puts it.");
    }
}

// The library under the player with the visuals, a video and the analyzer beside them, in a single window filling a
// 4K screen at 175% (2026-12-07, Joshua's PC): the line between the player's column and the visuals wouldn't drag, nor
// the line between the player and the library, as both touch the player. The first makes the column wider, the library
// and the player with it and the visuals and video giving way, and comes back no further than the player's own width;
// as windows again the column's the player's width. Turned round (player on the right), it drags the other way. A
// classic skin's player doesn't stretch, so there's no such line. And the player can be made bigger where it is (the
// line under it), up to 2.5 times with the screen to itself, but hardly at all in a body the library only just fits.
void CheckWiden()
{
    checkedCount++;
    var all = Sets(1.0).SelectMany(set => set.Windows).GroupBy(window => window.Key).ToDictionary(group => group.Key, group => group.First());
    var panels = new List<TileWindow> { all["Player"], all["Library"], all["Visuals"], all["Video"], all["Analyzer"] };
    var none = new List<List<string>>();
    var (width, height) = (3840 / 1.75, 2160 / 1.75 - 48 - 34);
    static string Named(IEnumerable<DividerLine> lines) => string.Join(", ", lines.Select(each => $"{string.Join("+", each.Before)}|{string.Join("+", each.After)}"));
    foreach (var style in new[] { TileStyle.AsTheyAre, TileStyle.Mirrored })
    {
        var mirrored = style == TileStyle.Mirrored;
        var name = $"single window filling a 4K screen, the library under the player, {style}";
        var result = SingleWindowLayout.Arrange(width, height, panels, style, none);
        if (!SingleWindowLayout.Under(result.Places, "Player").SequenceEqual(new[] { "Library" }))
        {
            problems.Add($"{name}: the library should be under the player: {string.Join(", ", result.Places.Select(entry => $"{entry.Key} {entry.Value}"))}");
            continue;
        }

        var lines = PanelDividers.Lines(result.Places, panels);
        var column = new[] { "Library", "Player" };
        if (lines.FirstOrDefault(line => !line.Across && (mirrored ? line.After : line.Before).SequenceEqual(column)) is not { } line)
        {
            problems.Add($"{name}: there's no line to drag between the player's column and the visuals; lines: {Named(lines)}");
            continue;
        }

        var beside = mirrored ? line.Before : line.After;
        var (least, most) = PanelDividers.Room(line, result.Places, panels);
        var room = beside.Min(key => result.Places[key].Width - panels.Single(panel => panel.Key == key).MinWidth);
        var (expectedLeast, expectedMost) = mirrored ? (-room, 0.0) : (0.0, room);
        if (Math.Abs(least - expectedLeast) > 0.5 || Math.Abs(most - expectedMost) > 0.5 || room < 300)
        {
            problems.Add($"{name}: the line beside the player's column should go from {expectedLeast:0} to {expectedMost:0}, but goes from {least:0} to {most:0}.");
        }

        var dividers = new List<PanelDivider>();
        PanelDividers.Remember(dividers, line, mirrored ? -300 : 300);
        var moved = PanelDividers.Apply(result, panels, dividers);
        foreach (var (key, was) in result.Places)
        {
            var expected = column.Contains(key) ? was with { Left = mirrored ? was.Left - 300 : was.Left, Width = was.Width + 300 }
                : beside.Contains(key) ? was with { Left = mirrored ? was.Left : was.Left + 300, Width = was.Width - 300 }
                : was;
            if (moved.Places[key] != expected)
            {
                problems.Add($"{name}: the column made 300 wider should put {key} at {expected}, not {moved.Places[key]} (from {was}).");
            }
        }

        if (SingleWindowLayout.Stretched(moved, width, panels).Places.Any(entry => entry.Value != moved.Places[entry.Key]))
        {
            problems.Add($"{name}: the column made wider leaves the player nothing to stretch over, but it moved.");
        }

        if (PanelDividers.AsWindows(result, panels, dividers).Places.Any(entry => entry.Value != result.Places[entry.Key]))
        {
            problems.Add($"{name}: as windows, the panels should be just where the layout put them, the column the player's own width.");
        }

        // Dragged the other way past where it started, it stops there: the player's no narrower than its own width.
        PanelDividers.Remember(dividers, line, mirrored ? 100000 : -100000);
        if (PanelDividers.Apply(result, panels, dividers).Places.Any(entry => entry.Value != result.Places[entry.Key]))
        {
            problems.Add($"{name}: the line beside the player's column moved in past the player's own width.");
        }

        var classic = PanelDividers.Lines(result.Places, panels.Select(panel => panel with { Stretches = false }).ToList());
        if (classic.Any(each => each.Before.Concat(each.After).Contains("Player")))
        {
            problems.Add($"{name}: a classic skin's player doesn't stretch, but there's a line beside it: {Named(classic)}");
        }

        var grows = SingleWindowLayout.RoomToGrow(width, height, panels, style, none, 2.5);
        if (Math.Abs(grows - 2.5) > 0.0001)
        {
            problems.Add($"{name}: the player should have room to be 2.5 times its size, but can only grow {grows:0.###} times.");
        }

        // In a body the library only just fits under the player (5 to spare of its 200), the player can grow by that much
        // less the point it keeps spare for rounding, and no more.
        var tight = SingleWindowLayout.RoomToGrow(1400, 420, panels.Where(panel => panel.Kind != TileKind.Analyzer).ToList(), style, none, 2.5);
        if (tight > 220.0 / 215 + 0.002 || tight < 218.0 / 215 - 0.002)
        {
            problems.Add($"{name}: in a body 420 tall, the player (215) over the library (200 at its smallest) should grow up to {219.0 / 215:0.###} times, not {tight:0.###}.");
        }

        // As windows with the player made 1.5 times bigger, its title bar is 17 taller than the single window's: the library
        // under it moves down and gives up as much, so the column ends where it did and nothing else moves.
        var windows = result.Places.ToDictionary(entry => entry.Key, entry => entry.Value);
        SingleWindowLayout.RoomForPlayer(windows, "Player", 17, key => panels.Single(panel => panel.Key == key).MinHeight);
        foreach (var (key, was) in result.Places)
        {
            var expected = key == "Player" ? was with { Height = was.Height + 17 }
                : key == "Library" ? was with { Top = was.Top + 17, Height = was.Height - 17 }
                : was;
            if (windows[key] != expected)
            {
                problems.Add($"{name}: with the player's title bar 17 taller as a window, {key} should be at {expected}, not {windows[key]}.");
            }
        }
    }
}

// The first-start layout (the player over the equalizer, the visuals beside them). In a window just as tall as the
// player's column, the line beside the column drags out. In a taller one (full screen), the column stops short of the
// visuals, so wider would only open more of the gap under the equalizer: there's no line, where once a grip showed
// that didn't move. And as windows with the player made bigger, its taller title bar pushes the equalizer down (it
// sizes itself, so the column ends lower), and the visuals, which ended level with it, run down to meet it.
void CheckFirstStartLines()
{
    checkedCount++;
    var all = Sets(1.0).SelectMany(set => set.Windows).GroupBy(window => window.Key).ToDictionary(group => group.Key, group => group.First());
    var panels = new List<TileWindow> { all["Player"], all["Equalizer"], all["Visuals"] };
    var none = new List<List<string>>();
    var column = all["Player"].Height + all["Equalizer"].Height;
    static bool Beside(DividerLine line) => !line.Across && line.Before.Concat(line.After).Contains("Player");
    foreach (var style in new[] { TileStyle.AsTheyAre, TileStyle.Mirrored })
    {
        var level = SingleWindowLayout.Arrange(1340, column, panels, style, none);
        if (PanelDividers.Lines(level.Places, panels).FirstOrDefault(Beside) is not { } line)
        {
            problems.Add($"first-start layout, {style}: in a window as tall as the player's column, there's no line beside it to drag.");
        }
        else
        {
            var (least, most) = PanelDividers.Room(line, level.Places, panels);
            if (most - least < 100)
            {
                problems.Add($"first-start layout, {style}: the line beside the player's column should have room to move, but goes from {least:0} to {most:0}.");
            }
        }

        foreach (var height in new[] { column + 40, 998, 1190 })
        {
            var tall = SingleWindowLayout.Arrange(1920, height, panels, style, none);
            if (PanelDividers.Lines(tall.Places, panels).Any(Beside))
            {
                problems.Add($"first-start layout, {style}: in a window {height} tall, the player's column stops short of the visuals, but there's a line beside it to drag.");
            }
        }

        // However far the column stops short of the window's bottom, where the visuals run on to: the visuals end where
        // the column now does if that's lower, and are left alone if they already ended lower still.
        for (var shortBy = 0; shortBy <= 21; shortBy++)
        {
            var layout = SingleWindowLayout.Arrange(1340, column + shortBy, panels, style, none);
            var windows = layout.Places.ToDictionary(entry => entry.Key, entry => entry.Value);
            SingleWindowLayout.RoomForPlayer(windows, "Player", 17, key => panels.Single(panel => panel.Key == key) is { FixedSize: true } ? double.PositiveInfinity : panels.Single(panel => panel.Key == key).MinHeight);
            foreach (var (key, was) in layout.Places)
            {
                var expected = key == "Player" ? was with { Height = was.Height + 17 }
                    : key == "Equalizer" ? was with { Top = was.Top + 17 }
                    : was with { Height = was.Height + Math.Max(0, 17 - shortBy) };
                if (windows[key] != expected)
                {
                    problems.Add($"first-start layout, {style}, the column {shortBy} short of the bottom: with the player's title bar 17 taller as a window, {key} should be at {expected}, not {windows[key]}.");
                }
            }
        }
    }
}

// The panels that size themselves (the player and the equalizer) stretched over the empty space beside them: none
// left beside them (so with nothing beside the player it runs the whole width), nothing over anything, and every
// other panel where it was.
void CheckStretched(string name, TileRect body, TileResult result, IReadOnlyList<TileWindow> panels)
{
    var stretched = SingleWindowLayout.Stretched(result, body.Width, panels);
    foreach (var (key, place) in stretched.Places)
    {
        var panel = panels.Single(candidate => candidate.Key == key);
        if (!place.IsInside(body))
        {
            problems.Add($"{name}, stretched: {key} at {place} is outside the window's body {body}.");
        }

        if (!panel.FixedSize && place != result.Places[key])
        {
            problems.Add($"{name}, stretched: {key} moved from {result.Places[key]} to {place}.");
        }

        if (panel.FixedSize)
        {
            var was = result.Places[key];
            if (Math.Abs(place.Height - panel.Height) > 1 || Math.Abs(place.Top - was.Top) > 0.5 || place.Left > was.Left + 0.5 || place.Right < was.Right - 0.5)
            {
                problems.Add($"{name}, stretched: {key} sizes itself and only stretches sideways, but went from {was} to {place}.");
            }

            // Across its rows, the panels there fill the body's width: no empty block beside it.
            var across = stretched.Places.Values.Where(other => Math.Min(other.Bottom, place.Bottom) - Math.Max(other.Top, place.Top) > 1).Sum(other => other.Width);
            if (across < body.Width - 1)
            {
                problems.Add($"{name}, stretched: the panels beside {key} fill {across:0} of the body's {body.Width:0} width, leaving an empty block.");
            }
        }

        foreach (var (otherKey, other) in stretched.Places.Where(entry => string.CompareOrdinal(entry.Key, key) > 0))
        {
            if (place.Overlaps(other))
            {
                problems.Add($"{name}, stretched: {key} {place} is over {otherKey} {other}.");
            }
        }
    }

    // With nothing beside the player, it runs the whole width.
    var player = panels.First(panel => panel.Kind == TileKind.Player).Key;
    if (result.Places.TryGetValue(player, out var at) && !result.Places.Any(entry => entry.Key != player
            && Math.Min(entry.Value.Bottom, at.Bottom) - Math.Max(entry.Value.Top, at.Top) > 1)
        && (Math.Abs(stretched.Places[player].Left - body.Left) > 0.5 || Math.Abs(stretched.Places[player].Width - body.Width) > 0.5))
    {
        problems.Add($"{name}, stretched: nothing's beside the player, but it's at {stretched.Places[player]}, not across the body {body}.");
    }
}

void CheckPlaced(string name, TileRect body, TileResult result, IReadOnlyList<TileWindow> panels, bool widened = false)
{
    var placed = result.Places.ToList();
    foreach (var (key, place) in placed)
    {
        var panel = panels.Single(candidate => candidate.Key == key);
        if (!place.IsInside(body))
        {
            problems.Add($"{name}: {key} at {place} is outside the window's body {body}.");
        }

        // The player keeps its size, but for a line beside its column dragged out (widened), which makes it wider and never
        // narrower; the equalizer its height (it can stretch across the player's column, as full screen), or anything down
        // to what it folds to.
        var shortest = panel.FoldsTo > 0 ? panel.FoldsTo : panel.Height;
        if (panel.FixedSize && (place.Height > panel.Height + 1 || place.Height < shortest - 1
            || panel.Kind == TileKind.Player && (place.Width < panel.Width - 1 || !(widened && panel.Stretches) && place.Width > panel.Width + 1)))
        {
            problems.Add($"{name}: {key} sizes itself, but was made {place.Width:0}x{place.Height:0}.");
        }

        var smallestHeight = panel.FixedSize ? Math.Min(panel.MinHeight, shortest) : panel.MinHeight;
        if (place.Width < panel.MinWidth - 0.5 || place.Height < smallestHeight - 0.5)
        {
            problems.Add($"{name}: {key} is {place.Width:0}x{place.Height:0}, smaller than its smallest, {panel.MinWidth}x{smallestHeight}.");
        }

        foreach (var (otherKey, other) in placed.Where(entry => string.CompareOrdinal(entry.Key, key) > 0))
        {
            if (place.Overlaps(other))
            {
                problems.Add($"{name}: {key} {place} is over {otherKey} {other}.");
            }
        }
    }
}

// Dividers kept for the single window: one moved again replaces what was kept for it, as the latest.
void CheckDividers()
{
    checkedCount++;
    var dividers = new List<PanelDivider>();
    var first = new DividerLine(false, 300, 0, 600, new[] { "Library" }, new[] { "Visuals" });
    var second = new DividerLine(true, 400, 300, 900, new[] { "Visuals" }, new[] { "Analyzer" });
    PanelDividers.Remember(dividers, first, 40);
    PanelDividers.Remember(dividers, second, -20);
    PanelDividers.Remember(dividers, first, 60);
    if (dividers.Count != 2 || !second.Is(dividers[0]) || !first.Is(dividers[1]) || dividers[1].Offset != 60)
    {
        problems.Add("Single window dividers: moving one again should replace what was kept for it, as the latest moved.");
    }
}

// Layouts saved by name: the list kept in the settings, and moving a layout onto a screen.
void CheckSavedLayouts()
{
    checkedCount++;
    static Lucent.Settings.WindowBounds At(double left, double top, double width, double height) =>
        new() { Left = left, Top = top, Width = width, Height = height };
    var layouts = new List<SavedLayout>();
    SavedLayouts.Save(layouts, new SavedLayout { Name = "  Studio   desk " });
    SavedLayouts.Save(layouts, new SavedLayout { Name = "Party" });
    SavedLayouts.Save(layouts, new SavedLayout { Name = "STUDIO DESK", Linked = true });
    if (layouts.Count != 2 || layouts[0].Name != "STUDIO DESK" || !layouts[0].Linked || layouts[1].Name != "Party")
    {
        problems.Add($"Saved layouts: saving under a taken name should replace that layout where it is, got {string.Join(", ", layouts.Select(layout => layout.Name))}.");
    }

    if (SavedLayouts.KeyOf(layouts, layouts[1]) != "2" || SavedLayouts.ForKey(layouts, 2) != layouts[1] || SavedLayouts.ForKey(layouts, 3) is not null)
    {
        problems.Add("Saved layouts: the keys should be 1 for the first layout, 2 for the second, and nothing past the last.");
    }

    for (var i = 3; i <= 10; i++)
    {
        SavedLayouts.Save(layouts, new SavedLayout { Name = $"Layout {i}" });
    }

    if (SavedLayouts.KeyOf(layouts, layouts[8]) != "9" || SavedLayouts.KeyOf(layouts, layouts[9]) is not null || SavedLayouts.ForKey(layouts, 10) is not null)
    {
        problems.Add("Saved layouts: only the first nine should have keys.");
    }

    if (SavedLayouts.Rename(layouts, "Party", "studio desk") || !SavedLayouts.Rename(layouts, "Party", "party") || layouts[1].Name != "party"
        || !SavedLayouts.Rename(layouts, "party", "Night") || SavedLayouts.Rename(layouts, "Night", "   "))
    {
        problems.Add("Saved layouts: renaming should refuse another layout's name or a blank one, and allow a change of capitals.");
    }

    if (!SavedLayouts.Delete(layouts, "night") || SavedLayouts.Find(layouts, "Night") is not null || layouts.Count != 9 || SavedLayouts.Delete(layouts, "Night"))
    {
        problems.Add("Saved layouts: deleting should take that layout out, whatever its capitals, once.");
    }

    if (SavedLayouts.CleanName(new string('x', 60)).Length != SavedLayouts.MaxNameLength)
    {
        problems.Add($"Saved layouts: names should be cut to {SavedLayouts.MaxNameLength} characters.");
    }

    // Saved on a screen to the right that's since been unplugged, onto a laptop's screen, and a group bigger than the screen.
    var places = new Dictionary<string, Lucent.Settings.WindowBounds>
    {
        ["Player"] = At(2200, 100, 400, 150), ["Equalizer"] = At(2200, 250, 400, 120), ["Visuals"] = At(2600, 100, 700, 600),
    };
    foreach (var area in new[] { new TileRect(0, 25, 1440, 805), new TileRect(0, 25, 1000, 500) })
    {
        var moved = SavedLayouts.MovedOnto(places, area);
        var shift = (X: moved["Player"].Left - places["Player"].Left, Y: moved["Player"].Top - places["Player"].Top);
        if (places.Any(entry => Math.Abs(moved[entry.Key].Left - entry.Value.Left - shift.X) > 0.01 || Math.Abs(moved[entry.Key].Top - entry.Value.Top - shift.Y) > 0.01
                || moved[entry.Key].Width != entry.Value.Width || moved[entry.Key].Height != entry.Value.Height))
        {
            problems.Add("Saved layouts: a layout moved onto another screen should keep its shape.");
        }

        var left = moved.Values.Min(place => place.Left);
        var top = moved.Values.Min(place => place.Top);
        var right = moved.Values.Max(place => place.Left + place.Width);
        var bottom = moved.Values.Max(place => place.Top + place.Height);
        var fits = right - left <= area.Width && bottom - top <= area.Height;
        if (left < area.Left || top < area.Top || fits && (right > area.Right || bottom > area.Bottom))
        {
            problems.Add($"Saved layouts: a layout moved onto {area} should be on it, at least its top left, but it's at {left:0},{top:0} to {right:0},{bottom:0}.");
        }
    }

    if (places["Player"].Left != 2200)
    {
        problems.Add("Saved layouts: moving a layout onto a screen changed the saved layout itself.");
    }

    // A layout saved with the player on the right-hand screen opens on the screen the player is on now.
    var leftScreen = new TileRect(0, 25, 1440, 805);
    var rightScreen = new TileRect(1440, 0, 2560, 1415);
    if (SavedLayouts.PlayerOn(places, leftScreen) || !SavedLayouts.PlayerOn(places, rightScreen))
    {
        problems.Add("Saved layouts: a layout's player should count as on the screen its middle is on, and only that one.");
    }

    var onLeft = SavedLayouts.MovedOnto(places, leftScreen);
    var single = SavedLayouts.MovedLike(new Lucent.Settings.WindowBounds { Left = 2100, Top = 90, Width = 900, Height = 600 }, places, onLeft);
    if (single is null || Math.Abs(single.Left - (2100 + onLeft["Player"].Left - places["Player"].Left)) > 0.01
        || Math.Abs(single.Top - (90 + onLeft["Player"].Top - places["Player"].Top)) > 0.01 || single.Width != 900)
    {
        problems.Add("Saved layouts: the single window's place should move with the layout's player onto the other screen.");
    }
}
