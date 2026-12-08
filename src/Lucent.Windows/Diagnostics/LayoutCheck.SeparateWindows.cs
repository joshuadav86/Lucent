using System.Windows;
using Lucent.Layout;
using Lucent.Windows;

namespace Lucent;

/// <summary>
/// Part of the layout check: separate windows (2026-12-08, Joshua found windows opening unattached to the player,
/// floating off to the side or over another window). From the player, the equalizer, and the visuals laid out
/// together, the queue, the library, the artwork, and the analyzer open one at a time: each is shown, on the screen,
/// over no other window, and attached to the others, and the windows still end flush, one clean block. The analyzer
/// and the queue then close (the windows beside them take the room back, still flush) and the queue opens again. The
/// equalizer closes (the queue under it takes its room) and opens again, right under the player, still flush, and
/// every window is back where it was. The
/// player's minimized and brought back: every window is where it was (Windows hides the player's windows by itself
/// meanwhile, which mustn't count as closing them, so quitting while minimized still opens them all next time). A
/// window Lucent left on its own docks again the next time it opens, and so does one it left partly off the edge of
/// the screen; one the user put somewhere by hand opens there again. On a screen too small for every window to dock
/// (DockedBlock finds no place), the ones that can't are let off, and so is ending flush from then on; a screen of
/// 1900 by 950 or more has room for them all. The Mac app checks the same.
/// </summary>
public partial class MainWindow
{
    private async Task<List<string>> CheckSeparateWindowsAsync()
    {
        const string label = "separate windows";
        var lines = new List<string>();
        if (InSingleWindow)
        {
            LeaveSingleWindow();
            await Task.Delay(TimeSpan.FromSeconds(2));
        }

        // Just the player, the equalizer, and the visuals to start with, laid out together as on a first run.
        var kinds = new[] { TileKind.Queue, TileKind.Library, TileKind.Artwork, TileKind.Analyzer };
        var wereOpen = kinds.Where(kind => OpenWindow(kind) is not null).ToList();
        foreach (var kind in wereOpen)
        {
            ToggleWindowOf(kind);
        }

        var opened = new[] { TileKind.Equalizer, TileKind.Visuals }.Where(kind => OpenWindow(kind) is null).ToList();
        foreach (var kind in opened)
        {
            ToggleWindowOf(kind);
        }

        await Task.Delay(TimeSpan.FromSeconds(1));
        ArrangeAll();
        await Task.Delay(TimeSpan.FromSeconds(2));
        var screen = ScreenArea.Of(this);
        var roomy = screen.Width >= 1900 && screen.Height >= 950;
        lines.Add($"{label}: to start with, on a screen of {Describe(screen)}: {DescribeAll(PlacesNow())}");

        // D with the queue and the library closed: each is remembered as docked, so it docks as it opens wherever it
        // waits meanwhile (the library waits on the player's left, which can be past the screen's edge, or on the
        // next screen along, where it once opened again).
        foreach (var kind in new[] { TileKind.Queue, TileKind.Library })
        {
            var docks = RemembersDocked(kind);
            lines.Add($"{(docks ? "ok" : "MISMATCH")} {label}: after D, the closed {NameOfKind(kind)} {(docks ? "is" : "isn't")} remembered as docked");
        }

        // Each opens docked onto the player's block.
        var flush = true;
        foreach (var kind in kinds)
        {
            ToggleWindowOf(kind);
            var docked = DockedLast;
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            lines.AddRange(SeparateWindowLines($"{label}: the {NameOfKind(kind)} opens", OpenWindow(kind), opens: true, docked, roomy, flush &= docked));
        }

        // The analyzer closes, then the queue: the windows beside each take its room back.
        foreach (var kind in new[] { TileKind.Analyzer, TileKind.Queue })
        {
            if (OpenWindow(kind) is not null)
            {
                ToggleWindowOf(kind);
                await Task.Delay(TimeSpan.FromMilliseconds(1500));
                lines.AddRange(SeparateWindowLines($"{label}: the {NameOfKind(kind)} closes", null, opens: false, docked: true, roomy, flush));
            }
        }

        // Closing one is what counts as closing it: the queue doesn't open next time.
        var withoutQueue = WouldReopen();
        lines.Add($"{(!withoutQueue.Contains("queue") ? "ok" : "MISMATCH")} {label}: with the queue closed, open next time: {withoutQueue}");

        ToggleWindowOf(TileKind.Queue);
        var again = DockedLast;
        await Task.Delay(TimeSpan.FromMilliseconds(1500));
        lines.AddRange(SeparateWindowLines($"{label}: the queue opens again", OpenWindow(TileKind.Queue), opens: true, again, roomy, flush &= again));

        // The equalizer closes and opens again: the windows under it come up to the player (the lowest taking its
        // height), and move down again for it, so every window ends up where it was.
        if (OpenWindow(TileKind.Equalizer) is not null)
        {
            var settled = PlacesNow().Where(entry => !entry.Value.IsEmpty).ToList();
            ToggleWindowOf(TileKind.Equalizer);
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            lines.AddRange(SeparateWindowLines($"{label}: the equalizer closes", null, opens: false, docked: true, roomy, flush));
            ToggleWindowOf(TileKind.Equalizer);
            var under = DockedLast;
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            lines.AddRange(SeparateWindowLines($"{label}: the equalizer opens again", OpenWindow(TileKind.Equalizer), opens: true, under, roomy, flush &= under));

            // By name: the equalizer that opens is a new window. On a screen with no room to dock them all, the
            // windows that opened the way they used to aren't put back, which is let off like ending flush.
            var back = PlacesNow().Where(entry => !entry.Value.IsEmpty).ToList();
            var changed = settled.Select(entry => (Name: NameFor(entry.Key), Was: entry.Value, Now: back.FirstOrDefault(now => NameFor(now.Key) == NameFor(entry.Key)).Value))
                .Where(entry => entry.Now.IsEmpty || entry.Now.Width <= 0 || !Near(entry.Now, entry.Was, 4, 4))
                .Select(entry => $"the {entry.Name} was at {Describe(entry.Was)} and is {(entry.Now.IsEmpty || entry.Now.Width <= 0 ? "not shown" : "at " + Describe(entry.Now))}")
                .ToList();
            lines.Add($"{(changed.Count == 0 || !roomy || !flush ? "ok" : "MISMATCH")} {label}: the equalizer closed and opened again, "
                + (changed.Count == 0 ? $"all {settled.Count} windows where they were" : string.Join("; ", changed)));
        }

        // The player minimized and back again. Windows hides the windows that belong to it by itself meanwhile, which
        // isn't closing them: nothing's re-arranged, and they're all where they were.
        var before = PlacesNow().Where(entry => !entry.Value.IsEmpty).ToList();
        var openBefore = OpenNow();
        WindowState = WindowState.Minimized;
        await Task.Delay(TimeSpan.FromMilliseconds(1500));
        var minimized = WindowState == WindowState.Minimized;

        // Quitting from the taskbar now would save them as they are: every one of them still open, for next time.
        var reopen = WouldReopen();
        lines.Add($"{(reopen == openBefore ? "ok" : "MISMATCH")} {label}: quitting while minimized, open next time: {reopen} (open before minimizing: {openBefore})");
        WindowState = WindowState.Normal;
        await Task.Delay(TimeSpan.FromMilliseconds(2000));
        var after = PlacesNow();
        var moved = before.Where(entry => !after.TryGetValue(entry.Key, out var now) || !Near(now, entry.Value, 4, 4))
            .Select(entry => $"the {NameFor(entry.Key)} was at {Describe(entry.Value)} and is {(after.TryGetValue(entry.Key, out var now) && !now.IsEmpty ? "at " + Describe(now) : "not shown")}")
            .ToList();
        lines.Add($"{(minimized && moved.Count == 0 ? "ok" : "MISMATCH")} {label}: the player {(minimized ? "minimized" : "wouldn't minimize")} and back again, "
            + (moved.Count == 0 ? $"all {before.Count} windows where they were" : string.Join("; ", moved)));

        // A window Lucent left on its own (not the user) docks again the next time it opens.
        if (OpenWindow(TileKind.Library) is { } library && SpotApart(260, 250) is { } aside)
        {
            PutAside(library, aside.Left, aside.Top, aside.Width, aside.Height);
            await Task.Delay(TimeSpan.FromSeconds(1));
            RememberPlaces(byHand: null);
            ToggleWindowOf(TileKind.Library);
            await Task.Delay(TimeSpan.FromSeconds(1));
            ToggleWindowOf(TileKind.Library);
            var docked = DockedLast;
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var now = OnScreen(library);
            lines.Add($"{(!Near(now, aside, 4, 4) ? "ok" : "MISMATCH")} {label}: the library, left on its own at {Describe(aside)} (not by hand), opens again at {Describe(now)}");
            lines.AddRange(SeparateWindowLines($"{label}: the library docks again", library, opens: true, docked, roomy, flush &= docked));
        }

        // So does one Lucent left partly off the edge of the screen, its middle past the edge (a closed library waits
        // on the player's left after D, which on a small screen is there): that's no other screen it was left on, so
        // it doesn't open there again. Only with one screen, where past the edge is no screen for certain.
        if (OpenWindow(TileKind.Library) is { } offEdge && SystemParameters.VirtualScreenWidth <= SystemParameters.PrimaryScreenWidth + 1
            && SystemParameters.VirtualScreenHeight <= SystemParameters.PrimaryScreenHeight + 1)
        {
            PutAside(offEdge, screen.Left - 240, screen.Top + 60, 360, 300);
            await Task.Delay(TimeSpan.FromSeconds(1));
            var left = OnScreen(offEdge);
            RememberPlaces(byHand: null);
            ToggleWindowOf(TileKind.Library);
            await Task.Delay(TimeSpan.FromSeconds(1));
            ToggleWindowOf(TileKind.Library);
            var docked = DockedLast;
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var now = OnScreen(offEdge);
            var onScreen = now.Left >= screen.Left - 4 && now.Top >= screen.Top - 4 && now.Right <= screen.Right + 4 && now.Bottom <= screen.Bottom + 4;
            // Docked, it's wholly on the screen. With no room to dock (a small screen), it opened the way it used to,
            // which is only checked for not being where it was left.
            var good = !Near(now, left, 4, 4) && (onScreen || !docked && !roomy);
            lines.Add($"{(good ? "ok" : "MISMATCH")} {label}: the library, left partly off the screen at {Describe(left)} (not by hand), opens again at {Describe(now)}");
            lines.AddRange(SeparateWindowLines($"{label}: the library docks again from off the screen", offEdge, opens: true, docked, roomy, flush &= docked));
        }

        // One the user put somewhere by hand opens there again.
        if (OpenWindow(TileKind.Artwork) is { } artwork && SpotApart(260, 250) is { } byHand)
        {
            PutAside(artwork, byHand.Left, byHand.Top, byHand.Width, byHand.Height);
            await Task.Delay(TimeSpan.FromSeconds(1));
            RememberPlaces(byHand: artwork);
            ToggleWindowOf(TileKind.Artwork);
            await Task.Delay(TimeSpan.FromSeconds(1));
            ToggleWindowOf(TileKind.Artwork);
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var now = OpenWindow(TileKind.Artwork) is { } reopened ? OnScreen(reopened) : Rect.Empty;
            lines.Add($"{(Near(now, byHand, 4, 4) ? "ok" : "MISMATCH")} {label}: the artwork, put at {Describe(byHand)} by hand, opens again at {(now.IsEmpty ? "(not shown)" : Describe(now))}");
        }

        // The windows that were open before, back together round the player, for the checks after this one.
        foreach (var kind in kinds.Where(kind => OpenWindow(kind) is not null != wereOpen.Contains(kind)).Concat(opened))
        {
            ToggleWindowOf(kind);
        }

        await Task.Delay(TimeSpan.FromSeconds(1));
        ArrangeAll();
        await Task.Delay(TimeSpan.FromSeconds(2));
        return lines;
    }

    private static string NameOfKind(TileKind kind) => kind.ToString().ToLowerInvariant();

    /// <summary>
    /// After a window opens or closes with the windows apart: the one that opened is shown, and (docked onto the player's
    /// block) every window is on the screen, none is over another, the one that opened is against another, and they
    /// end flush. A window DockedBlock had no room for is only a mismatch on a roomy screen.
    /// </summary>
    /// <param name="opens">A window was meant to open (so none to show for it is a mismatch), not close.</param>
    private List<string> SeparateWindowLines(string name, Window? opened, bool opens, bool docked, bool roomy, bool flush)
    {
        var lines = new List<string>();
        var places = PlacesNow();
        lines.Add($"{name}: {DescribeAll(places)}");
        if (opens && (opened is null || !places.TryGetValue(opened, out var at) || at.IsEmpty))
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

        var screen = ScreenArea.Of(this);
        var shown = places.Where(entry => !entry.Value.IsEmpty).ToList();
        for (var i = 0; i < shown.Count; i++)
        {
            var (window, place) = shown[i];
            if (place.Left < screen.Left - 4 || place.Top < screen.Top - 4 || place.Right > screen.Right + 4 || place.Bottom > screen.Bottom + 4)
            {
                lines.Add($"MISMATCH {name}: the {NameFor(window)} at {Describe(place)} isn't wholly on the screen, {Describe(screen)}");
            }

            for (var j = i + 1; j < shown.Count; j++)
            {
                var overlap = Rect.Intersect(place, shown[j].Value);
                if (!overlap.IsEmpty && overlap.Width > 4 && overlap.Height > 4)
                {
                    lines.Add($"MISMATCH {name}: the {NameFor(window)} and the {NameFor(shown[j].Key)} overlap by {overlap.Width:0} x {overlap.Height:0}");
                }
            }
        }

        if (opened is not null)
        {
            var mine = places[opened];
            var attached = shown.Any(entry => entry.Key != opened
                && ((Touch(mine.Left, entry.Value.Right) || Touch(mine.Right, entry.Value.Left)) && Down(mine, entry.Value)
                    || (Touch(mine.Top, entry.Value.Bottom) || Touch(mine.Bottom, entry.Value.Top)) && Across(mine, entry.Value)));
            lines.Add($"{(attached ? "ok" : "MISMATCH")} {name}: it's at {Describe(mine)}, {(attached ? "against" : "not against")} another window");
        }

        lines.AddRange(CheckFlush(name, places));
        return lines;
    }

    /// <summary>
    /// A place on the screen that's on its own: none of its edges near an edge of a window that's shown, so it isn't
    /// docked to any of them (it may be over them). Null if there's none, which there always is.
    /// </summary>
    private Rect? SpotApart(double width, double height)
    {
        var screen = ScreenArea.Of(this);
        var others = PlacesNow().Values.Where(place => !place.IsEmpty).ToList();
        bool Clear(double edge, IEnumerable<double> edges) => edges.All(other => Math.Abs(edge - other) > 8);
        for (var step = 0; step < 40; step++)
        {
            var spot = new Rect(screen.Left + 13 + step * 17, screen.Top + 11 + step * 7, width, height);
            if (spot.Right > screen.Right || spot.Bottom > screen.Bottom)
            {
                break;
            }

            if (Clear(spot.Left, others.SelectMany(other => new[] { other.Left, other.Right }))
                && Clear(spot.Right, others.SelectMany(other => new[] { other.Left, other.Right }))
                && Clear(spot.Top, others.SelectMany(other => new[] { other.Top, other.Bottom }))
                && Clear(spot.Bottom, others.SelectMany(other => new[] { other.Top, other.Bottom })))
            {
                return spot;
            }
        }

        return null;
    }
}
