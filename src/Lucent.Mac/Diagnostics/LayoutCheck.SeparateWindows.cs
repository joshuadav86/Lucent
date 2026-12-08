using Avalonia;
using Avalonia.Controls;
using Lucent.Layout;
using Lucent.Mac.Windows;

namespace Lucent.Mac;

/// <summary>
/// Part of the layout check: separate windows (2026-12-08, Joshua found windows opening unattached to the player,
/// floating off to the side or over another window). From the player, the equalizer, and the visuals laid out
/// together, the queue, the library, the artwork, and the analyzer open one at a time: each is shown, on the screen,
/// over no other window, and attached to the others, and the windows still end flush, one clean block. The analyzer
/// and the queue then close (the windows beside them take the room back, still flush) and the queue opens again. The
/// equalizer closes (the queue under it takes its room) and opens again, right under the player, still flush, and
/// every window is back where it was. The
/// player's minimized and brought back: every window is where it was (on Windows the system hides the player's
/// windows by itself meanwhile, which mustn't count as closing them, so quitting while minimized still opens them all
/// next time). A window Lucent left on its own docks again the next time it opens, and so does one it left partly off
/// the edge of the screen; one the user put somewhere by hand opens there again. On a screen too small for every
/// window to dock (DockedBlock finds no place), the ones that can't are let off, and so is ending flush from then on;
/// a screen of 1900 by 950 or more has room for them all. The Windows app checks the same.
/// </summary>
internal static partial class LayoutCheck
{
    private static async Task<List<string>> CheckSeparateWindowsAsync(MainWindow main)
    {
        const string label = "separate windows";
        Doing(label);
        var lines = new List<string>();
        if (SingleWindow.IsOn())
        {
            SingleWindow.Toggle?.Invoke();
            await Task.Delay(TimeSpan.FromSeconds(2));
        }

        // Just the player, the equalizer, and the visuals to start with, laid out together as on a first run.
        var kinds = new[] { TileKind.Queue, TileKind.Library, TileKind.Artwork, TileKind.Analyzer };
        var wereOpen = kinds.Where(kind => main.OpenWindow(kind) is not null).ToList();
        foreach (var kind in wereOpen)
        {
            main.ToggleWindowOf(kind);
        }

        var opened = new[] { TileKind.Equalizer, TileKind.Visuals }.Where(kind => main.OpenWindow(kind) is null).ToList();
        foreach (var kind in opened)
        {
            main.ToggleWindowOf(kind);
        }

        await Task.Delay(TimeSpan.FromSeconds(1));
        main.ArrangeAll();
        await Task.Delay(TimeSpan.FromSeconds(2));
        var screen = Placement.WorkArea(main);
        var roomy = screen.Width >= 1900 && screen.Height >= 950;
        lines.Add($"{label}: to start with, on a screen of {Describe(screen)}: {DescribeShown(main)}");

        // D with the queue and the library closed: each is remembered as docked, so it docks as it opens wherever it
        // waits meanwhile (the library waits on the player's left, which can be past the screen's edge, or on the
        // next screen along, where it once opened again).
        foreach (var kind in new[] { TileKind.Queue, TileKind.Library })
        {
            var docks = main.RemembersDocked(kind);
            lines.Add($"{(docks ? "ok" : "MISMATCH")} {label}: after D, the closed {NameOfKind(kind)} {(docks ? "is" : "isn't")} remembered as docked");
        }

        // Each opens docked onto the player's block.
        var flush = true;
        foreach (var kind in kinds)
        {
            Doing($"{label}: the {NameOfKind(kind)} opens");
            main.ToggleWindowOf(kind);
            var docked = main.DockedLast;
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            lines.AddRange(SeparateWindowLines(main, $"{label}: the {NameOfKind(kind)} opens", main.OpenWindow(kind), opens: true, docked, roomy, flush &= docked));
        }

        // The analyzer closes, then the queue: the windows beside each take its room back.
        foreach (var kind in new[] { TileKind.Analyzer, TileKind.Queue })
        {
            if (main.OpenWindow(kind) is not null)
            {
                Doing($"{label}: the {NameOfKind(kind)} closes");
                main.ToggleWindowOf(kind);
                await Task.Delay(TimeSpan.FromMilliseconds(1500));
                lines.AddRange(SeparateWindowLines(main, $"{label}: the {NameOfKind(kind)} closes", null, opens: false, docked: true, roomy, flush));
            }
        }

        Doing($"{label}: the queue opens again");
        // Closing one is what counts as closing it: the queue doesn't open next time.
        var withoutQueue = main.WouldReopen();
        lines.Add($"{(!withoutQueue.Contains("queue") ? "ok" : "MISMATCH")} {label}: with the queue closed, open next time: {withoutQueue}");

        main.ToggleWindowOf(TileKind.Queue);
        var again = main.DockedLast;
        await Task.Delay(TimeSpan.FromMilliseconds(1500));
        lines.AddRange(SeparateWindowLines(main, $"{label}: the queue opens again", main.OpenWindow(TileKind.Queue), opens: true, again, roomy, flush &= again));

        // The equalizer closes and opens again: the windows under it come up to the player (the lowest taking its
        // height), and move down again for it, so every window ends up where it was.
        if (main.OpenWindow(TileKind.Equalizer) is not null)
        {
            Doing($"{label}: the equalizer closes and opens again");
            var settled = ShownWindows(main);
            main.ToggleWindowOf(TileKind.Equalizer);
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            lines.AddRange(SeparateWindowLines(main, $"{label}: the equalizer closes", null, opens: false, docked: true, roomy, flush));
            main.ToggleWindowOf(TileKind.Equalizer);
            var under = main.DockedLast;
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            lines.AddRange(SeparateWindowLines(main, $"{label}: the equalizer opens again", main.OpenWindow(TileKind.Equalizer), opens: true, under, roomy, flush &= under));

            // By name: the equalizer that opens is a new window. On a screen with no room to dock them all, the
            // windows that opened the way they used to aren't put back, which is let off like ending flush.
            var back = ShownWindows(main);
            var changed = settled.Select(entry => (entry.Name, Was: entry.At, Now: back.FirstOrDefault(now => now.Name == entry.Name).At))
                .Where(entry => entry.Now.Width <= 0 || !Near(entry.Now, entry.Was, 4, 4))
                .Select(entry => $"the {entry.Name} was at {Describe(entry.Was)} and is {(entry.Now.Width <= 0 ? "not shown" : "at " + Describe(entry.Now))}")
                .ToList();
            lines.Add($"{(changed.Count == 0 || !roomy || !flush ? "ok" : "MISMATCH")} {label}: the equalizer closed and opened again, "
                + (changed.Count == 0 ? $"all {settled.Count} windows where they were" : string.Join("; ", changed)));
        }

        // The player minimized and back again. Its windows go out of sight with it meanwhile, which isn't closing
        // them: nothing's re-arranged, and they're all where they were.
        Doing($"{label}: the player minimized and back again");
        var before = ShownWindows(main);
        var openBefore = main.OpenNow();
        main.WindowState = WindowState.Minimized;
        await Task.Delay(TimeSpan.FromMilliseconds(2500));
        var minimized = main.WindowState == WindowState.Minimized;

        // Quitting from the Dock now would save them as they are: every one of them still open, for next time.
        var reopen = main.WouldReopen();
        lines.Add($"{(reopen == openBefore ? "ok" : "MISMATCH")} {label}: quitting while minimized, open next time: {reopen} (open before minimizing: {openBefore})");
        main.WindowState = WindowState.Normal;
        await Task.Delay(TimeSpan.FromMilliseconds(2500));
        var after = ShownWindows(main);
        var moved = before.Where(entry => !Near(after.FirstOrDefault(now => now.Window == entry.Window).At, entry.At, 4, 4))
            .Select(entry => (entry.Name, Was: entry.At, Now: after.FirstOrDefault(now => now.Window == entry.Window).At))
            .Select(entry => $"the {entry.Name} was at {Describe(entry.Was)} and is {(entry.Now.Width > 0 ? "at " + Describe(entry.Now) : "not shown")}")
            .ToList();
        lines.Add($"{(minimized && moved.Count == 0 ? "ok" : "MISMATCH")} {label}: the player {(minimized ? "minimized" : "wouldn't minimize")} and back again, "
            + (moved.Count == 0 ? $"all {before.Count} windows where they were" : string.Join("; ", moved)));

        // A window Lucent left on its own (not the user) docks again the next time it opens.
        if (main.OpenWindow(TileKind.Library) is { } library && SpotApart(main, 260, 250) is { } aside)
        {
            Doing($"{label}: the library left on its own");
            main.PutAside(library, aside.X, aside.Y, aside.Width, aside.Height);
            await Task.Delay(TimeSpan.FromSeconds(1));
            main.RememberPlaces(byHand: null);
            main.ToggleWindowOf(TileKind.Library);
            await Task.Delay(TimeSpan.FromSeconds(1));
            main.ToggleWindowOf(TileKind.Library);
            var docked = main.DockedLast;
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var now = Placement.BoundsOf(library);
            lines.Add($"{(!Near(now, aside, 4, 4) ? "ok" : "MISMATCH")} {label}: the library, left on its own at {Describe(aside)} (not by hand), opens again at {Describe(now)}");
            lines.AddRange(SeparateWindowLines(main, $"{label}: the library docks again", library, opens: true, docked, roomy, flush &= docked));
        }

        // So does one Lucent left partly off the edge of the screen, its middle past the edge (a closed library waits
        // on the player's left after D, which on a small screen is there): that's no other screen it was left on, so
        // it doesn't open there again. Only with one screen, where past the edge is no screen for certain.
        if (main.OpenWindow(TileKind.Library) is { } offEdge && main.Screens.All.Count == 1)
        {
            Doing($"{label}: the library left partly off the screen");
            main.PutAside(offEdge, screen.X - 240, screen.Y + 60, 360, 300);
            await Task.Delay(TimeSpan.FromSeconds(1));
            var left = Placement.BoundsOf(offEdge);
            main.RememberPlaces(byHand: null);
            main.ToggleWindowOf(TileKind.Library);
            await Task.Delay(TimeSpan.FromSeconds(1));
            main.ToggleWindowOf(TileKind.Library);
            var docked = main.DockedLast;
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var now = Placement.BoundsOf(offEdge);
            var onScreen = now.X >= screen.X - 4 && now.Y >= screen.Y - 4 && now.Right <= screen.Right + 4 && now.Bottom <= screen.Bottom + 4;
            // Docked, it's wholly on the screen. With no room to dock (a small screen), it opened the way it used to,
            // which is only checked for not being where it was left.
            var good = !Near(now, left, 4, 4) && (onScreen || !docked && !roomy);
            lines.Add($"{(good ? "ok" : "MISMATCH")} {label}: the library, left partly off the screen at {Describe(left)} (not by hand), opens again at {Describe(now)}");
            lines.AddRange(SeparateWindowLines(main, $"{label}: the library docks again from off the screen", offEdge, opens: true, docked, roomy, flush &= docked));
        }

        // One the user put somewhere by hand opens there again.
        if (main.OpenWindow(TileKind.Artwork) is { } artwork && SpotApart(main, 260, 250) is { } byHand)
        {
            Doing($"{label}: the artwork put somewhere by hand");
            main.PutAside(artwork, byHand.X, byHand.Y, byHand.Width, byHand.Height);
            await Task.Delay(TimeSpan.FromSeconds(1));
            main.RememberPlaces(byHand: artwork);
            main.ToggleWindowOf(TileKind.Artwork);
            await Task.Delay(TimeSpan.FromSeconds(1));
            main.ToggleWindowOf(TileKind.Artwork);
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var reopened = main.OpenWindow(TileKind.Artwork);
            var now = reopened is not null && IsOnScreen(reopened) ? Placement.BoundsOf(reopened) : default;
            lines.Add($"{(Near(now, byHand, 4, 4) ? "ok" : "MISMATCH")} {label}: the artwork, put at {Describe(byHand)} by hand, opens again at {(now.Width > 0 ? Describe(now) : "(not shown)")}");
        }

        // The windows that were open before, back together round the player, for the checks after this one.
        foreach (var kind in kinds.Where(kind => main.OpenWindow(kind) is not null != wereOpen.Contains(kind)).Concat(opened))
        {
            main.ToggleWindowOf(kind);
        }

        await Task.Delay(TimeSpan.FromSeconds(1));
        main.ArrangeAll();
        await Task.Delay(TimeSpan.FromSeconds(2));
        return lines;
    }

    private static string NameOfKind(TileKind kind) => kind.ToString().ToLowerInvariant();

    /// <summary>The player and every window of its that macOS shows, and where each is.</summary>
    private static List<(Window Window, string Name, Rect At)> ShownWindows(MainWindow main) =>
        new Window[] { main }.Concat(WindowsOf(main).Where(IsOnScreen))
            .Select(window => (Window: window, Name: window == main ? "player" : window.Title ?? "window", At: Placement.BoundsOf(window)))
            .Where(entry => entry.At.Width > 0 && entry.At.Height > 0)
            .ToList();

    private static string DescribeShown(MainWindow main) =>
        string.Join(", ", ShownWindows(main).Select(entry => $"{entry.Name} {Describe(entry.At)}"));

    /// <summary>
    /// After a window opens or closes with the windows apart: the one that opened is shown, and (docked onto the player's
    /// block) every window is on the screen, none is over another, the one that opened is against another, and they
    /// end flush. A window DockedBlock had no room for is only a mismatch on a roomy screen.
    /// </summary>
    /// <param name="opens">A window was meant to open (so none to show for it is a mismatch), not close.</param>
    private static List<string> SeparateWindowLines(MainWindow main, string name, Window? opened, bool opens, bool docked, bool roomy, bool flush)
    {
        var lines = new List<string>();
        var shown = ShownWindows(main);
        lines.Add($"{name}: " + string.Join(", ", shown.Select(entry => $"{entry.Name} {Describe(entry.At)}")));
        if (opens && (opened is null || shown.All(entry => entry.Window != opened)))
        {
            lines.Add($"MISMATCH {name}: it isn't shown");
            return lines;
        }

        if (!docked)
        {
            lines.Add($"{(roomy ? "MISMATCH" : "ok")} {name}: there's no room for it against the player's block on this screen, so it opened the way it used to");
            return lines;
        }

        if (!flush)
        {
            // A window before this one had nowhere to dock, and may be anywhere, so the block isn't looked at.
            if (opened is not null)
            {
                lines.Add($"ok {name}: docked onto the player's block");
            }

            return lines;
        }

        var screen = Placement.WorkArea(main);
        for (var i = 0; i < shown.Count; i++)
        {
            var (_, title, place) = shown[i];
            if (place.X < screen.X - 4 || place.Y < screen.Y - 4 || place.Right > screen.Right + 4 || place.Bottom > screen.Bottom + 4)
            {
                lines.Add($"MISMATCH {name}: the {title} at {Describe(place)} isn't wholly on the screen, {Describe(screen)}");
            }

            for (var j = i + 1; j < shown.Count; j++)
            {
                var overlap = place.Intersect(shown[j].At);
                if (overlap.Width > 4 && overlap.Height > 4)
                {
                    lines.Add($"MISMATCH {name}: the {title} and the {shown[j].Name} overlap by {overlap.Width:0} x {overlap.Height:0}");
                }
            }
        }

        if (opened is not null)
        {
            var mine = shown.First(entry => entry.Window == opened).At;
            var attached = shown.Any(entry => entry.Window != opened
                && ((Touch(mine.X, entry.At.Right) || Touch(mine.Right, entry.At.X)) && Down(mine, entry.At)
                    || (Touch(mine.Y, entry.At.Bottom) || Touch(mine.Bottom, entry.At.Y)) && Across(mine, entry.At)));
            lines.Add($"{(attached ? "ok" : "MISMATCH")} {name}: it's at {Describe(mine)}, {(attached ? "against" : "not against")} another window");
        }

        lines.AddRange(CheckFlush(main, name));
        return lines;
    }

    /// <summary>
    /// A place on the screen that's on its own: none of its edges near an edge of a window that's shown, so it isn't
    /// docked to any of them (it may be over them). Null if there's none, which there always is.
    /// </summary>
    private static Rect? SpotApart(MainWindow main, double width, double height)
    {
        var screen = Placement.WorkArea(main);
        var others = ShownWindows(main).Select(entry => entry.At).ToList();
        bool Clear(double edge, IEnumerable<double> edges) => edges.All(other => Math.Abs(edge - other) > 8);
        for (var step = 0; step < 40; step++)
        {
            var spot = new Rect(screen.X + 13 + step * 17, screen.Y + 11 + step * 7, width, height);
            if (spot.Right > screen.Right || spot.Bottom > screen.Bottom)
            {
                break;
            }

            if (Clear(spot.X, others.SelectMany(other => new[] { other.X, other.Right }))
                && Clear(spot.Right, others.SelectMany(other => new[] { other.X, other.Right }))
                && Clear(spot.Y, others.SelectMany(other => new[] { other.Y, other.Bottom }))
                && Clear(spot.Bottom, others.SelectMany(other => new[] { other.Y, other.Bottom })))
            {
                return spot;
            }
        }

        return null;
    }
}
