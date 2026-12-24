using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Lucent.Layout;
using Lucent.Windows;

namespace Lucent;

/// <summary>
/// For CI: with LUCENT_LAYOUT_CHECK set to a file, Lucent (opening as a single window, as it does the first time)
/// opens the queue, library, and artwork beside the equalizer and visuals, switches single window off, and checks
/// each window opened just where its panel was: nothing overlapping, nothing outside where the single window was,
/// the player at its own size, and the equalizer no wider than its panel. Then it does it again, and again after
/// the windows were spread out and stretched on their own (as an older layout left them). It writes down where
/// every window was just after switching and a few times as they settled (the ones along the bottom ending flush
/// with the shortest column, so the windows make one clean block), then ok or MISMATCH for each check,
/// and PASSED or FAILED, and quits. On the way it picks every skin with the windows apart and in a single window
/// (each window and panel staying where it was), and takes the single window full screen and back before and
/// after. Then, with the queue closed, it drags the line under the equalizer up as far as it goes (the equalizer folds
/// and the library under it grows; its insides fit its panel, through a skin change too) and switches single window off
/// from there, the equalizer its own height again. With the equalizer and the artwork closed too, the library right under
/// the player, it drags the line beside the player's column out and the line under the player down (CheckPlayerLinesAsync),
/// takes the window back from filling the screen (CheckBackFromFillAsync), and switches single window off. Last, it lays the panels out "Player on the left, queue beside it"
/// filling the screen and switches single window off from there. With just the equalizer and queue, it makes the single
/// window too short for all three, so one waits out of sight, and switches single window off: every window has a place,
/// flush with the rest (CheckOutOfSightAsync). Then it picks a classic skin with every window out in a
/// single window, which stays one with each panel in the skin, and gets its width back after narrowing to the player's
/// column (CheckClassicAsync). Then, as separate windows, the queue, library, artwork, and analyzer open one at a time,
/// each docked onto the player's block and the block still flush, and close again (CheckSeparateWindowsAsync). Then
/// edges between them are dragged, the windows on each line resizing together, and the queue is dropped back under the
/// equalizer (CheckEdgeDragsAsync). The Mac app checks the same in its own LayoutCheck.
/// Before any of that, in the single window it opened as, the tour of where things are is gone through card by card
/// (CheckTourAsync): its card on its sheet each time, with something lit for every tip to point at.
/// Last of all, the visuals and the analyzer go full screen and must cover the taskbar (CheckFullScreenCoversTaskbarAsync).
/// </summary>
public partial class MainWindow
{
    /// <summary>True when Lucent was opened to run the layout check.</summary>
    internal static bool LayoutCheckIsAsked => Environment.GetEnvironmentVariable("LUCENT_LAYOUT_CHECK") is { Length: > 0 };

    private void RunLayoutCheckIfAsked()
    {
        if (Environment.GetEnvironmentVariable("LUCENT_LAYOUT_CHECK") is { Length: > 0 } file)
        {
            _ = RunLayoutCheckAsync(file);
        }
    }

    private async Task RunLayoutCheckAsync(string file)
    {
        var lines = new List<string>();
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(4));
            lines.Add($"screen {Describe(ScreenArea.Of(this))} at {VisualTreeHelper.GetDpi(this).DpiScaleX * 100:0}%");
            lines.Add($"{(ScreenArea.DrawsAtOwnScale(this) ? "ok" : "MISMATCH")} Lucent is drawn at its screen's own scaling, not stretched to it by Windows");
            lines.Add($"{(InSingleWindow ? "ok" : "MISMATCH")} Lucent opened as a single window the first time");
            if (!InSingleWindow)
            {
                EnterSingleWindow();
                await Task.Delay(TimeSpan.FromSeconds(2));
            }

            foreach (var window in new ToolWindow[] { _queue, _libraryWindow, _visuals }.Where(window => !window.IsVisible))
            {
                ToggleWindow(window);
            }

            if (!ArtworkWindow.IsOpen)
            {
                ToggleArtwork();
            }

            if (EqualizerWindow.Current is not { IsVisible: true })
            {
                OpenEqualizer();
            }

            await Task.Delay(TimeSpan.FromSeconds(3));
            // The tour of where things are, over the single window as a new install sees it (MainWindow.Tour.cs).
            lines.AddRange(await CheckTourAsync());
            lines.AddRange(await CheckLeavingSingleWindowAsync("first time"));

            EnterSingleWindow();
            await Task.Delay(TimeSpan.FromSeconds(3));
            lines.AddRange(await CheckLeavingSingleWindowAsync("second time"));

            // Spread out and stretched as windows of their own: the visuals big, the equalizer as wide as it goes.
            var screen = ScreenArea.Of(this);
            Place(_visuals, screen.Left + screen.Width * 0.45, screen.Top + 20, screen.Width * 0.5, screen.Height * 0.8);
            Place(_libraryWindow, screen.Left + 10, screen.Top + screen.Height * 0.5, 420, screen.Height * 0.45);
            EqualizerWindow.Current?.FitTo(PlayerWidth * 2.2);
            await Task.Delay(TimeSpan.FromSeconds(2));
            EnterSingleWindow();
            await Task.Delay(TimeSpan.FromSeconds(3));
            lines.AddRange(await CheckLeavingSingleWindowAsync("after the windows were spread out"));

            // Every skin picked with the windows apart, then in a single window (where picking Linework once squeezed
            // the window, hiding panels and keeping it from filling the screen), then single window off after them.
            lines.AddRange(await CheckSkinsAsync("as separate windows"));
            // A classic skin picked with the windows apart tidies them round the player (CheckClassicTidyAsync).
            lines.AddRange(await CheckClassicTidyAsync());
            EnterSingleWindow();
            await Task.Delay(TimeSpan.FromSeconds(3));
            lines.AddRange(await CheckFillAsync("before changing skins"));
            lines.AddRange(await CheckSkinsAsync("in a single window"));
            lines.AddRange(await CheckFillAsync("after changing skins"));
            lines.AddRange(await CheckLeavingSingleWindowAsync("after changing skins"));

            // With the analyzer out too, as people with every window have it, single window off while it fills the
            // screen (where on the Mac the queue, analyzer, and art once came back tucked under the windows above).
            if (!AnalyzerWindow.IsOpen)
            {
                ToggleAnalyzer();
            }

            await Task.Delay(TimeSpan.FromSeconds(1));
            EnterSingleWindow();
            await Task.Delay(TimeSpan.FromSeconds(3));
            ToggleLucentFullScreen();
            await Task.Delay(TimeSpan.FromSeconds(2));
            lines.AddRange(await CheckLeavingSingleWindowAsync("while it fills the screen"));

            // With the queue closed, the library squeezed between the equalizer and the art (2026-11-10), and the line under
            // the equalizer dragged up to make the library taller, folding the equalizer; then single window off from there,
            // the equalizer its own height again and the windows under it moved down to make room for it.
            const string folded = "with the equalizer folded";
            var queueWasOpen = _queue.IsVisible;
            if (queueWasOpen)
            {
                ToggleWindow(_queue);
            }

            await Task.Delay(TimeSpan.FromSeconds(1));
            EnterSingleWindow();
            await Task.Delay(TimeSpan.FromSeconds(3));
            ToggleLucentFullScreen();
            await Task.Delay(TimeSpan.FromSeconds(2));
            lines.AddRange(await CheckFoldAsync(folded));
            lines.AddRange(await CheckLeavingSingleWindowAsync(folded));
            if (EqualizerWindow.Current is { IsVisible: true } unfolded)
            {
                // A window again, it's its own height, unfolded.
                var (needs, content) = (unfolded.HeightNeeded, unfolded.ContentHeight);
                lines.Add($"{(Math.Abs(needs - unfolded.Height) <= 2 && Math.Abs(content - unfolded.Height) <= 2 ? "ok" : "MISMATCH")} {folded}: " +
                    $"the equalizer is {unfolded.Height:0} tall, its sliders need {needs:0}, and its insides are {content:0}");
            }

            ForgetMovedLines();

            // With the equalizer and the artwork closed too, the library's right under the player and the visuals beside
            // them (2026-12-07): the line beside the player's column drags out, making the column wider, and the line
            // under the player makes the player bigger (CheckPlayerLinesAsync); back from filling the screen, the window
            // still shows every panel (CheckBackFromFillAsync); then single window off while it fills the screen again,
            // the player's column its own width, the windows beside it taking the room back, and the player the size
            // it was made, with the library under it moved down to make room for its bigger title bar.
            const string playerLines = "with the lines beside and under the player dragged";
            var equalizerWasOpen = EqualizerWindow.Current is { IsVisible: true };
            if (equalizerWasOpen)
            {
                ToggleEqualizer();
            }

            var artworkWasOpen = ArtworkWindow.IsOpen;
            if (artworkWasOpen)
            {
                ToggleArtwork();
            }

            await Task.Delay(TimeSpan.FromSeconds(1));
            EnterSingleWindow();
            await Task.Delay(TimeSpan.FromSeconds(3));
            // As small as the window goes before it fills the screen, so the size it goes back to no longer fits the
            // panels once the player's bigger, and it has to grow.
            var sizeBefore = new Rect(Left, Top, ActualWidth, ActualHeight);
            Width = MinWidth;
            Height = MinHeight;
            await Task.Delay(TimeSpan.FromSeconds(1));
            ToggleLucentFullScreen();
            await Task.Delay(TimeSpan.FromSeconds(2));
            lines.AddRange(await CheckPlayerLinesAsync(playerLines));
            lines.AddRange(await CheckBackFromFillAsync(playerLines));
            // The size it had before it was made small, which is the size the single window opens at next time: the
            // checks after this one go on from the window they'd have had without it.
            (Left, Top, Width, Height) = (sizeBefore.Left, sizeBefore.Top, sizeBefore.Width, sizeBefore.Height);
            await Task.Delay(TimeSpan.FromSeconds(1));
            ToggleLucentFullScreen();
            await Task.Delay(TimeSpan.FromSeconds(2));
            lines.AddRange(await CheckLeavingSingleWindowAsync(playerLines));
            ForgetMovedLines();
            NormalPlayerSize();
            await Task.Delay(TimeSpan.FromSeconds(1));
            if (artworkWasOpen && !ArtworkWindow.IsOpen)
            {
                ToggleArtwork();
            }

            if (equalizerWasOpen && EqualizerWindow.Current is not { IsVisible: true })
            {
                OpenEqualizer();
            }

            if (queueWasOpen && !_queue.IsVisible)
            {
                ToggleWindow(_queue);
            }

            await Task.Delay(TimeSpan.FromSeconds(1));

            // Player on the left, queue beside it (one of Tidy layout's): the art under the player and the queue in a
            // column of its own right of it, filling the screen, then single window off, the windows ending flush there too.
            const string queueBeside = "player on the left, queue beside it";
            EnterSingleWindow();
            await Task.Delay(TimeSpan.FromSeconds(3));
            var style = UseSingleWindowStyle(TileStyle.QueueBeside);
            ToggleLucentFullScreen();
            await Task.Delay(TimeSpan.FromSeconds(2));
            lines.Add(QueueBesideLine(queueBeside, LaidOutPanels, _paneArea?.ActualWidth ?? 0, _paneArea?.ActualHeight ?? 0));
            lines.AddRange(await CheckLeavingSingleWindowAsync(queueBeside));
            _settings.SingleWindowStyle = style;

            // With nothing beside the player (just the queue, with or without the equalizer), the player and the
            // equalizer stretch across the single window, and as windows again they all end flush at the player's width.
            lines.AddRange(await CheckStretchedAsync(equalizer: true));

            // A single window too short for the equalizer, which waits out of sight: as windows again it has a place too.
            lines.AddRange(await CheckOutOfSightAsync());
            lines.AddRange(await CheckStretchedAsync(equalizer: false));

            // A classic skin picked in the single window, which stays one (2026-11-14), and Lucent's own player back.
            lines.AddRange(await CheckClassicAsync());

            // Separate windows: each window that opens docks onto the player's block, and the block stays one clean
            // shape as they open and close (2026-12-08, CheckSeparateWindowsAsync).
            lines.AddRange(await CheckSeparateWindowsAsync());

            // Separate windows: an edge that's dragged takes the windows on its line with it and the ones against it
            // give way, and a window dropped near the block docks flush (2026-12-08, CheckEdgeDragsAsync).
            lines.AddRange(await CheckEdgeDragsAsync());

            // The visuals and the analyzer full screen cover the taskbar too, and come back with their title bars.
            lines.AddRange(await CheckFullScreenCoversTaskbarAsync());
        }
        catch (Exception ex)
        {
            lines.Add($"MISMATCH the check failed: {ex}");
        }

        lines.Add(lines.Any(line => line.StartsWith("MISMATCH", StringComparison.Ordinal)) ? "FAILED" : "PASSED");
        await File.WriteAllLinesAsync(file, lines);
        Close();
    }

    /// <summary>
    /// With the panels laid out "Player on the left, queue beside it": the player in the top left corner, the queue in a
    /// column of its own along the player's right edge, and the art under the player. A body too small for that (the art
    /// doesn't fit under the player, or there's no room for the queue's column beside the visuals) is laid out as usual
    /// instead, so it's only a mismatch on a big one: a full HD screen at 100%.
    /// </summary>
    private static string QueueBesideLine(string label, IReadOnlyDictionary<string, TileRect> places, double width, double height)
    {
        var text = string.Join(", ", places.Select(entry => $"{entry.Key} {entry.Value.Left:0},{entry.Value.Top:0} {entry.Value.Width:0}x{entry.Value.Height:0}"));
        if (!places.TryGetValue("Player", out var player) || !places.TryGetValue("Queue", out var queue))
        {
            return $"MISMATCH {label}: the player or queue panel isn't laid out: {text}";
        }

        var beside = player.Left < 1 && player.Top < 1 && Math.Abs(queue.Left - player.Right) < 1 && queue.Top < 1
            && places.TryGetValue("Artwork", out var art) && art.Left < 1 && art.Top >= player.Bottom - 1;
        var room = width >= 1400 && height >= 900;
        return $"{(beside || !room ? "ok" : "MISMATCH")} {label}: in a body {width:0} x {height:0}, the queue is " +
            $"{(beside ? "beside the player, the art under it" : "laid out as usual")}: {text}";
    }

    /// <summary>
    /// In the single window, the line under the equalizer dragged up as far as it goes (2026-11-10: the library squeezed
    /// between the equalizer and the art couldn't be made any taller): the equalizer's panel is that much shorter and its
    /// insides fit it, the panels under it that much taller, ending where they did, and nothing else moves. Its insides
    /// still fit after a skin change, and back on Lucent's. With nothing under the equalizer (a small screen, or 150%),
    /// there's no line to drag, which is only a mismatch if something is under it.
    /// </summary>
    private async Task<List<string>> CheckFoldAsync(string label)
    {
        var lines = new List<string>();
        var before = LaidOutPanels.ToDictionary(entry => entry.Key, entry => entry.Value);
        if (EqualizerWindow.Current is not { IsVisible: true } equalizer || !before.TryGetValue("Equalizer", out var was))
        {
            lines.Add($"MISMATCH {label}: the equalizer isn't a panel: {DescribePanels(before)}");
            return lines;
        }

        var under = before.Where(entry => entry.Key != "Equalizer" && Math.Abs(entry.Value.Top - was.Bottom) < 1
            && Math.Min(entry.Value.Right, was.Right) - Math.Max(entry.Value.Left, was.Left) > 1).Select(entry => entry.Key).ToList();
        if (FoldEqualizer(EqualizerWindow.MostFold) is not { } fold)
        {
            lines.Add($"{(under.Count == 0 ? "ok" : "MISMATCH")} {label}: there's no line to drag under the equalizer, with " +
                $"{(under.Count == 0 ? "nothing" : string.Join(" and ", under))} under it: {DescribePanels(before)}");
            return lines;
        }

        await Task.Delay(TimeSpan.FromSeconds(1));
        var after = LaidOutPanels.ToDictionary(entry => entry.Key, entry => entry.Value);
        var moved = -fold.Moved;
        lines.Add($"{(moved > 1 ? "ok" : "MISMATCH")} {label}: the line under the equalizer (over the {fold.Under}) moved up {moved:0} " +
            $"of the {EqualizerWindow.MostFold:0} it folds: {DescribePanels(after)}");
        foreach (var (key, place) in before)
        {
            var expected = key == "Equalizer" ? place with { Height = place.Height - moved }
                : under.Contains(key) ? place with { Top = place.Top - moved, Height = place.Height + moved }
                : place;
            var now = after.GetValueOrDefault(key);
            var same = Math.Abs(now.Left - expected.Left) <= 1 && Math.Abs(now.Top - expected.Top) <= 1
                && Math.Abs(now.Width - expected.Width) <= 1 && Math.Abs(now.Height - expected.Height) <= 1;
            lines.Add($"{(same ? "ok" : "MISMATCH")} {label}: the {key} panel is at {DescribePanel(now)}, " +
                $"{(key == "Equalizer" ? "folded" : under.Contains(key) ? "grown" : "left")} from {DescribePanel(place)}");
        }

        foreach (var skin in new[] { "Current", "Linework", "Lucent" })
        {
            if (skin != "Current")
            {
                ChooseSkin(skin);
                await Task.Delay(TimeSpan.FromSeconds(1.5));
            }

            var panel = LaidOutPanels.GetValueOrDefault("Equalizer");
            var (content, needs, height) = (equalizer.ContentHeight, equalizer.HeightNeeded, equalizer.Height);
            var fits = Math.Abs(content - panel.Height) <= 2 && Math.Abs(needs - height) <= 2 && Math.Abs(height - moved - panel.Height) <= 2;
            lines.Add($"{(fits ? "ok" : "MISMATCH")} {label}, {(skin == "Current" ? "as it is" : skin)}: the equalizer's panel is {panel.Height:0} " +
                $"tall and its insides {content:0}; its own height is {height:0}, its sliders need {needs:0}");
        }

        return lines;
    }

    private static string DescribePanel(TileRect place) => $"{place.Left:0},{place.Top:0} {place.Width:0} x {place.Height:0}";

    private static string DescribePanels(IReadOnlyDictionary<string, TileRect> places) =>
        string.Join(", ", places.Select(entry => $"{entry.Key} {DescribePanel(entry.Value)}"));

    /// <summary>Switches single window off and checks every window went where its panel was.</summary>
    private async Task<List<string>> CheckLeavingSingleWindowAsync(string label)
    {
        var lines = new List<string>();
        if (!InSingleWindow)
        {
            lines.Add($"MISMATCH {label}: not in a single window to switch off");
            return lines;
        }

        var frame = OnScreen(this);
        var places = PanelPlaces();
        lines.Add($"{label}: single window at {Describe(frame)}, panels: " +
            string.Join(", ", places.Select(entry => $"{NameFor(entry.Key)} {Describe(entry.Value)}")));
        // A single window hanging off the screen brings the windows onto it together: sideways by just what that takes,
        // and up or down by no more than the whole of it would need (the ones along the bottom can end higher).
        var screen = ScreenArea.Of(this);
        var block = places.Count == 0 ? frame : places.Values.Aggregate((all, place) => Rect.Union(all, place));
        var dx = OntoScreen(block.Left, block.Right, screen.Left, screen.Right);
        var dyMost = OntoScreen(block.Top, block.Bottom, screen.Top, screen.Bottom);
        LeaveSingleWindow();
        var windows = places.Keys.ToList();
        foreach (var wait in new[] { 0, 300, 1500, 4000 })
        {
            await Task.Delay(wait);
            lines.Add($"{label}: after {wait} ms: " + string.Join(", ", windows.Select(window => $"{NameFor(window)} {Describe(OnScreen(window))}")));
        }

        // Each window just where its panel was, except that the ones along the bottom can end higher (by as much as the
        // shortest column stopped short of the bottom), to end flush with it, and the ones above them make room.
        var room = places.Values.Where(place => !places.Values.Any(other => other != place && Touch(place.Bottom, other.Top) && Across(place, other)))
            .Select(place => frame.Bottom - place.Bottom).DefaultIfEmpty(0).Max();
        var dy = places.TryGetValue(this, out var playerPanel) ? OnScreen(this).Top - playerPanel.Top : 0;
        var moved = dy >= Math.Min(0, dyMost) - 4 && dy <= Math.Max(0, dyMost) + 4;
        lines.Add($"{(moved ? "ok" : "MISMATCH")} {label}: the windows moved {dx:0} across and {dy:0} down, the single window " +
            $"needed {dx:0} and up to {dyMost:0} to be on the screen, {Describe(screen)}");
        foreach (var (window, place) in places)
        {
            var now = OnScreen(window);
            var to = new Rect(place.Left + dx, place.Top + dy, place.Width, place.Height);
            // As wide as its panel, unless that's past the screen's edge once moved, where it gives up the room.
            var wide = window == this || window is EqualizerWindow ? to.Width : Math.Min(to.Width, Math.Max(window.MinWidth, screen.Right - to.Left));
            bool Between(double value, double was) => value <= was + 4 && value >= Math.Min(was, screen.Bottom) - room - 4;
            var near = Math.Abs(now.Left - to.Left) <= 4 && Math.Abs(now.Width - wide) <= 4
                && Between(now.Top, to.Top) && Between(now.Bottom, to.Bottom);
            lines.Add($"{(near ? "ok" : "MISMATCH")} {label}: the {NameFor(window)} is at {Describe(now)}, its panel was at {Describe(place)}");
        }

        lines.AddRange(CheckFlush(label, places.Keys.ToDictionary(window => window, OnScreen)));

        var player = OnScreen(this);
        var playerWidth = PlayerPaneWidth;
        lines.Add($"{(Math.Abs(player.Width - playerWidth) <= 2 ? "ok" : "MISMATCH")} {label}: the player is {player.Width:0} wide, its size makes it {playerWidth:0}");
        foreach (var window in windows)
        {
            var at = OnScreen(window);
            var inside = at.Left >= frame.Left + dx - 4 && at.Top >= frame.Top + dy - 4 && at.Right <= frame.Right + dx + 4 && at.Bottom <= frame.Bottom + dy + 4;
            if (!inside)
            {
                lines.Add($"MISMATCH {label}: the {NameFor(window)} at {Describe(at)} is outside where the single window was");
            }

            if (at.Left < screen.Left - 4 || at.Top < screen.Top - 4 || at.Right > screen.Right + 4 || at.Bottom > screen.Bottom + 4)
            {
                lines.Add($"MISMATCH {label}: the {NameFor(window)} at {Describe(at)} isn't wholly on the screen, {Describe(screen)}");
            }

            foreach (var other in windows.Where(other => windows.IndexOf(other) > windows.IndexOf(window)))
            {
                var overlap = Rect.Intersect(at, OnScreen(other));
                if (!overlap.IsEmpty && overlap.Width > 4 && overlap.Height > 4)
                {
                    lines.Add($"MISMATCH {label}: the {NameFor(window)} and the {NameFor(other)} overlap by {overlap.Width:0} x {overlap.Height:0}");
                }
            }
        }

        return lines;
    }

    /// <summary>
    /// The queue and the equalizer open with the player, in a single window made too short for all three, so one waits
    /// out of sight; then single window off, where every window is shown, wholly on the screen, over no other, and they
    /// end flush (2026-12-07: the one out of sight went back to where its window last was, over the others). Then the
    /// single window gets its size back, for the rest of the check.
    /// </summary>
    private async Task<List<string>> CheckOutOfSightAsync()
    {
        const string label = "a panel out of sight";
        var lines = new List<string>();
        if (InSingleWindow)
        {
            LeaveSingleWindow();
            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        OpenOnlyQueue(equalizer: true);
        await Task.Delay(TimeSpan.FromSeconds(1));
        EnterSingleWindow();
        await Task.Delay(TimeSpan.FromSeconds(2));
        var before = new Rect(Left, Top, ActualWidth, ActualHeight);
        var screen = ScreenArea.Of(this);
        Width = Math.Min(screen.Width - 20, PlayerPaneWidth + 300);
        Height = MinHeight;
        Left = screen.Left + 10;
        Top = screen.Top + 10;
        await Task.Delay(TimeSpan.FromMilliseconds(1500));
        var hidden = PanelsOutOfSight;
        var frame = OnScreen(this);
        lines.Add($"{(hidden.Count > 0 ? "ok" : "MISMATCH")} {label}: the single window at {Describe(frame)} leaves out " +
            $"{(hidden.Count > 0 ? string.Join(", ", hidden) : "nothing, so there's nothing to check")}; panels: {DescribeAll(PanelPlaces())}");
        LeaveSingleWindow();
        await Task.Delay(TimeSpan.FromSeconds(3));
        var windows = new Window?[] { this, EqualizerWindow.Current, _queue }.OfType<Window>().ToList();
        var at = windows.ToDictionary(window => window, OnScreen);
        lines.Add($"{label}, single window off: " + string.Join(", ", at.Select(entry => $"{NameFor(entry.Key)} {(entry.Value.IsEmpty ? "hidden" : Describe(entry.Value))}")));
        foreach (var (window, place) in at)
        {
            if (place.IsEmpty)
            {
                lines.Add($"MISMATCH {label}, single window off: the {NameFor(window)} isn't shown");
                continue;
            }

            if (place.Left < screen.Left - 4 || place.Top < screen.Top - 4 || place.Right > screen.Right + 4 || place.Bottom > screen.Bottom + 4)
            {
                lines.Add($"MISMATCH {label}, single window off: the {NameFor(window)} at {Describe(place)} isn't wholly on the screen, {Describe(screen)}");
            }

            foreach (var other in windows.Where(other => windows.IndexOf(other) > windows.IndexOf(window) && !at[other].IsEmpty))
            {
                var overlap = Rect.Intersect(place, at[other]);
                if (!overlap.IsEmpty && overlap.Width > 4 && overlap.Height > 4)
                {
                    lines.Add($"MISMATCH {label}, single window off: the {NameFor(window)} and the {NameFor(other)} overlap by {overlap.Width:0} x {overlap.Height:0}");
                }
            }
        }

        var apart = at.Count == 3 && at.Values.All(place => !place.IsEmpty);
        lines.Add($"{(apart ? "ok" : "MISMATCH")} {label}, single window off: {at.Values.Count(place => !place.IsEmpty)} of the player, equalizer, and queue are shown");
        lines.AddRange(CheckFlush($"{label}, single window off", at));
        var player = OnScreen(this);
        lines.Add($"{(Math.Abs(player.Width - PlayerPaneWidth) <= 2 ? "ok" : "MISMATCH")} {label}, single window off: the player is {player.Width:0} wide, its size makes it {PlayerPaneWidth:0}");

        // The single window's size back: it's kept for next time, and the steps after this one open at it.
        EnterSingleWindow();
        await Task.Delay(TimeSpan.FromSeconds(2));
        (Left, Top, Width, Height) = (before.Left, before.Top, before.Width, before.Height);
        await Task.Delay(TimeSpan.FromSeconds(1));
        LeaveSingleWindow();
        await Task.Delay(TimeSpan.FromSeconds(1));
        return lines;
    }

    /// <summary>
    /// Just the queue (and the equalizer) open with the player, in a single window wider than the player: no empty block
    /// beside the player or the equalizer (with the queue under them, they run the whole width; on a short screen the
    /// queue goes beside them instead); then single window off, where
    /// the player's back at its own width and the queue and equalizer end flush with it.
    /// </summary>
    private async Task<List<string>> CheckStretchedAsync(bool equalizer)
    {
        var label = equalizer ? "with just the equalizer and queue" : "with just the queue";
        var lines = new List<string>();
        if (InSingleWindow)
        {
            LeaveSingleWindow();
            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        OpenOnlyQueue(equalizer);
        await Task.Delay(TimeSpan.FromSeconds(2));
        EnterSingleWindow();
        await Task.Delay(TimeSpan.FromSeconds(2));
        var screen = ScreenArea.Of(this);
        Width = Math.Min(screen.Width - 20, PlayerPaneWidth + 400);
        Left = screen.Left + 10;
        await Task.Delay(TimeSpan.FromSeconds(2));
        var (player, eq, body) = PanelWidths();
        lines.Add($"{(Math.Abs(player - body) <= 1 ? "ok" : "MISMATCH")} {label}: the panels across the player's rows fill {player:0} of the single window's {body:0}");
        if (equalizer)
        {
            lines.Add($"{(eq is { } wide && Math.Abs(wide - body) <= 1 ? "ok" : "MISMATCH")} {label}: the panels across the equalizer's rows fill {eq:0} of the single window's {body:0}");
        }

        lines.AddRange(await CheckLeavingSingleWindowAsync(label));
        if (equalizer)
        {
            var under = EqualizerWindow.Current is { IsVisible: true } open ? OnScreen(open) : Rect.Empty;
            var playerNow = OnScreen(this);
            var flush = !under.IsEmpty && Math.Abs(under.Left - playerNow.Left) <= 4 && Math.Abs(under.Width - playerNow.Width) <= 4;
            lines.Add($"{(flush ? "ok" : "MISMATCH")} {label}: the equalizer is at {Describe(under)}, the player at {Describe(playerNow)}");
        }

        return lines;
    }

    /// <summary>
    /// A classic skin in the single window (2026-11-14, Joshua asked for single window with classic skins): with every window
    /// out, Lucent Classic picked keeps it a single window, with no Lucent title bar and every panel still shown, inside it,
    /// none over another, the player's panel the classic player's width and the equalizer's the same; then full screen and
    /// back, double size and back, single window off (each window where its panel was, ending flush) and on again with the
    /// skin on. With just the equalizer and playlist, the window's a column as wide as the player, and it gets its width back
    /// as the other windows open again. Last, Lucent's own player back, still a single window with its title bar, and off.
    /// </summary>
    private async Task<List<string>> CheckClassicAsync()
    {
        const string label = "classic skin";
        var lines = new List<string>();
        if (InSingleWindow)
        {
            LeaveSingleWindow();
            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        foreach (var window in new ToolWindow[] { _queue, _libraryWindow, _visuals }.Where(window => !window.IsVisible))
        {
            ToggleWindow(window);
        }

        if (!ArtworkWindow.IsOpen)
        {
            ToggleArtwork();
        }

        if (EqualizerWindow.Current is not { IsVisible: true })
        {
            OpenEqualizer();
        }

        await Task.Delay(TimeSpan.FromSeconds(2));
        EnterSingleWindow();
        await Task.Delay(TimeSpan.FromSeconds(3));
        var count = PanelPlaces().Count;
        ChooseClassicSkin(Lucent.ClassicSkins.ClassicSkinLibrary.DefaultName);
        await Task.Delay(TimeSpan.FromSeconds(2));
        lines.AddRange(ClassicPanelLines(label, count));
        lines.AddRange(await CheckFillAsync(label));
        RunClassicCommand(Lucent.ClassicSkins.ClassicCommand.DoubleSize);
        await Task.Delay(TimeSpan.FromSeconds(2));
        lines.AddRange(ClassicPanelLines($"{label}, double size", count));
        RunClassicCommand(Lucent.ClassicSkins.ClassicCommand.DoubleSize);
        await Task.Delay(TimeSpan.FromSeconds(2));
        lines.AddRange(await CheckLeavingSingleWindowAsync(label));
        EnterSingleWindow();
        await Task.Delay(TimeSpan.FromSeconds(3));
        lines.AddRange(ClassicPanelLines($"{label}, switched on with it", count));

        // Just the player, equalizer and playlist: a column as wide as the player, nothing empty beside it, narrowed from
        // the right (the player stays where it is). The window's made a little wider than its panels need first, where the
        // screen has the room, so that the width it has back afterwards is the one it had and not just what they need.
        var screen = ScreenArea.Of(this);
        var spare = Math.Min(60, screen.Right - (Left + ActualWidth) - 10);
        if (spare > 10)
        {
            Width = ActualWidth + spare;
            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        var wide = new Rect(Left, Top, ActualWidth, ActualHeight);
        var putBack = OpenOnlyQueue(equalizer: true);
        await Task.Delay(TimeSpan.FromSeconds(3));
        var (player, _, body) = PanelWidths();
        var column = Math.Abs(body - PlayerPaneWidth) <= 2 && Math.Abs(player - body) <= 1 && Math.Abs(Left - wide.Left) <= 4;
        lines.Add($"{(column ? "ok" : "MISMATCH")} {label}, just the equalizer and playlist: the single window is at {Left:0},{Top:0} " +
            $"{ActualWidth:0} x {ActualHeight:0}, was at {Describe(wide)}; its body is {body:0} wide, the panels across the player's rows " +
            $"fill {player:0}, the player is {PlayerPaneWidth:0}; panels: {DescribeAll(PanelPlaces())}");

        // The other windows back (the artwork opened anew, framed in the skin as it opens): the window where it was, as wide.
        putBack();
        await Task.Delay(TimeSpan.FromSeconds(3));
        (_, _, body) = PanelWidths();
        // Where it was, unless it hung off the screen's right edge: then only as far left as puts it on the screen. As wide
        // as it was (2026-12-07: it came back only as wide as its panels needed).
        var expected = Math.Max(screen.Left, Math.Min(wide.Left, screen.Right - ActualWidth));
        var again = body > PlayerPaneWidth + 50 && Math.Abs(Left - expected) <= 4 && Math.Abs(ActualWidth - wide.Width) <= 4;
        lines.Add($"{(again ? "ok" : "MISMATCH")} {label}, the other windows open again: the single window is at {Left:0},{Top:0} " +
            $"{ActualWidth:0} x {ActualHeight:0}, was at {Describe(wide)}; its body is {body:0} wide, the player {PlayerPaneWidth:0}");
        lines.AddRange(ClassicPanelLines($"{label}, the other windows open again", count));

        // Lucent's own player again, still a single window, with its title bar back and every panel.
        ChooseClassicSkin(null);
        await Task.Delay(TimeSpan.FromSeconds(2));
        var shown = PanelPlaces().Count;
        var back = InSingleWindow && _header is { Visibility: Visibility.Visible } && shown >= count;
        lines.Add($"{(back ? "ok" : "MISMATCH")} {label} off: {(InSingleWindow ? "still" : "not")} a single window, " +
            $"its title bar {(_header is { Visibility: Visibility.Visible } ? "shown" : "hidden")}, {shown} panels, {count} before");
        lines.AddRange(await CheckLeavingSingleWindowAsync($"{label} off"));
        return lines;
    }

    /// <summary>
    /// With a classic skin in the single window: still one, with no Lucent title bar, at least as many panels shown as before
    /// the skin (it's no bigger), each inside it and none over another, the player's panel the classic player's width and the
    /// equalizer's as wide, its skin's own size, and the panels across the player's rows filling the window.
    /// </summary>
    private List<string> ClassicPanelLines(string label, int count)
    {
        var lines = new List<string>();
        var places = PanelPlaces();
        var frame = OnScreen(this);
        lines.Add($"{(InSingleWindow && _header is { Visibility: not Visibility.Visible } ? "ok" : "MISMATCH")} {label}: " +
            $"{(InSingleWindow ? "a single window" : "not a single window")} at {Describe(frame)}, panels: {DescribeAll(places)}");
        lines.Add($"{(places.Count >= count ? "ok" : "MISMATCH")} {label}: {places.Count} panels shown, {count} before");
        var player = places.TryGetValue(this, out var p) ? p.Width : 0;
        lines.Add($"{(Math.Abs(player - PlayerPaneWidth) <= 2 ? "ok" : "MISMATCH")} {label}: the player's panel is {player:0} wide, the classic player {PlayerPaneWidth:0}");
        if (EqualizerWindow.Current is { } equalizer && places.TryGetValue(equalizer, out var eq))
        {
            var fits = Math.Abs(eq.Width - player) <= 2 && Math.Abs(eq.Width - equalizer.Width) <= 2 && Math.Abs(eq.Height - equalizer.Height) <= 2;
            lines.Add($"{(fits ? "ok" : "MISMATCH")} {label}: the equalizer's panel is {eq.Width:0} x {eq.Height:0}, its skin {equalizer.Width:0} x {equalizer.Height:0}");
        }

        var windows = places.Keys.ToList();
        foreach (var window in windows)
        {
            if (!Near(Rect.Intersect(places[window], frame), places[window], 4, 4))
            {
                lines.Add($"MISMATCH {label}: the {NameFor(window)} at {Describe(places[window])} is outside the single window");
            }

            foreach (var other in windows.Skip(windows.IndexOf(window) + 1))
            {
                var overlap = Rect.Intersect(places[window], places[other]);
                if (!overlap.IsEmpty && overlap.Width > 4 && overlap.Height > 4)
                {
                    lines.Add($"MISMATCH {label}: the {NameFor(window)} and the {NameFor(other)} overlap by {overlap.Width:0} x {overlap.Height:0}");
                }
            }
        }

        // Across the middle of the player, it and the panels beside it fill the window's width: nothing empty, nothing past it.
        // (Not across all its rows: two panels stacked beside it, the line between them level with it, would count twice.)
        var (_, _, body) = PanelWidths();
        var middle = places.TryGetValue(this, out var own) ? own.Top + own.Height / 2 : frame.Top;
        var across = places.Values.Where(place => place.Top < middle && place.Bottom > middle).Sum(place => place.Width);
        lines.Add($"{(Math.Abs(across - body) <= 2 ? "ok" : "MISMATCH")} {label}: the panels across the player's middle fill {across:0} of the single window's {body:0}");
        return lines;
    }

    /// <summary>Each of Lucent's own skins, ending on Lucent's, which a fresh start has.</summary>
    private static readonly string[] SkinsToCheck = { "Linework", "Verdes", "Glass", "Neon", "Studio", "Lucent" };

    /// <summary>
    /// Picks each skin in turn and checks nothing moved or shrank: every window (or in a single window, the window
    /// and every panel in it) where it was, give or take what a skin's type does to a height, all of them still
    /// shown, none over another, the player at its own width, and the equalizer just tall enough for its sliders in
    /// the skin's type. Back on Lucent's skin, everything's just where it started.
    /// </summary>
    private async Task<List<string>> CheckSkinsAsync(string label)
    {
        var lines = new List<string>();
        var single = InSingleWindow;
        var frame = OnScreen(this);
        var before = PlacesNow();
        lines.Add($"skins {label}: before, " + DescribeAll(before) + (single ? $", the single window at {Describe(frame)}" : string.Empty));
        var looks = 4;
        foreach (var skin in SkinsToCheck)
        {
            ChooseSkin(skin);
            await Task.Delay(TimeSpan.FromSeconds(1.5));
            var now = PlacesNow();
            var name = $"skins {label}: {skin}";
            lines.Add($"{name}: " + DescribeAll(now) + (single ? $", the single window at {Describe(OnScreen(this))}" : string.Empty));
            if (single)
            {
                var at = OnScreen(this);
                lines.Add($"{(Near(at, frame, 4, 4) ? "ok" : "MISMATCH")} {name}: the single window is at {Describe(at)}, was at {Describe(frame)}");
            }

            // A skin's type can make the player a little taller or shorter, and what's under it moves with it.
            var heights = skin == "Lucent" ? 4 : 30;
            foreach (var (window, was) in before)
            {
                if (!now.TryGetValue(window, out var place))
                {
                    lines.Add($"MISMATCH {name}: the {NameFor(window)} {(single ? "panel" : "window")} isn't shown any more");
                    continue;
                }

                if (!Near(place, was, 4, heights))
                {
                    lines.Add($"MISMATCH {name}: the {NameFor(window)} is at {Describe(place)}, was at {Describe(was)}");
                }
            }

            var playerWidth = PlayerPaneWidth;
            var player = now.TryGetValue(this, out var p) ? p.Width : 0;
            lines.Add($"{(Math.Abs(player - playerWidth) <= 2 ? "ok" : "MISMATCH")} {name}: the player is {player:0} wide, its size makes it {playerWidth:0}");
            var windows = now.Keys.ToList();
            foreach (var window in windows)
            {
                if (single && !Near(Rect.Intersect(now[window], frame), now[window], 4, 4))
                {
                    lines.Add($"MISMATCH {name}: the {NameFor(window)} at {Describe(now[window])} is outside the single window");
                }

                foreach (var other in windows.Skip(windows.IndexOf(window) + 1))
                {
                    var overlap = Rect.Intersect(now[window], now[other]);
                    if (!overlap.IsEmpty && overlap.Width > 4 && overlap.Height > 4)
                    {
                        lines.Add($"MISMATCH {name}: the {NameFor(window)} and the {NameFor(other)} overlap by {overlap.Width:0} x {overlap.Height:0}");
                    }
                }
            }

            if (!single)
            {
                lines.AddRange(CheckFlush(name, now));
            }

            if (EqualizerWindow.Current is { IsVisible: true } equalizer)
            {
                // The equalizer takes its height after the skin's type has been measured, which a busy machine can
                // still be getting to: before calling the height wrong, the check waits and looks again. The looks are
                // shared by all the skins, so a height that stays wrong doesn't use up the check's time.
                for (; looks > 0 && Math.Abs(equalizer.HeightNeeded - equalizer.Height) > 2; looks--)
                {
                    await Task.Delay(TimeSpan.FromSeconds(1.5));
                }

                var needs = equalizer.HeightNeeded;
                lines.Add($"{(Math.Abs(needs - equalizer.Height) <= 2 ? "ok" : "MISMATCH")} {name}: the equalizer is {equalizer.Height:0} tall, its sliders need {needs:0}");
            }
        }

        return lines;
    }

    /// <summary>
    /// Full screen (Shift+F11) in a single window: the window fills its screen, every panel still in it, then goes
    /// back to just where it was.
    /// </summary>
    private async Task<List<string>> CheckFillAsync(string label)
    {
        var lines = new List<string>();
        if (!InSingleWindow)
        {
            lines.Add($"MISMATCH full screen {label}: not in a single window");
            return lines;
        }

        var before = OnScreen(this);
        var panels = PanelPlaces().Count;
        var screen = ScreenArea.Of(this);
        ToggleLucentFullScreen();
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        var filled = OnScreen(this);
        lines.Add($"{(Near(filled, screen, 4, 4) ? "ok" : "MISMATCH")} full screen {label}: the single window is at {Describe(filled)}, the screen at {Describe(screen)}");
        var shown = PanelPlaces().Count;
        lines.Add($"{(shown == panels ? "ok" : "MISMATCH")} full screen {label}: {shown} panels shown, {panels} before");
        ToggleLucentFullScreen();
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        var back = OnScreen(this);
        lines.Add($"{(Near(back, before, 4, 4) ? "ok" : "MISMATCH")} full screen {label} off: the single window is at {Describe(back)}, was at {Describe(before)}");
        return lines;
    }

    /// <summary>
    /// The windows end flush, as one block with nothing hanging past the rest: each window's outer edges (the ones no
    /// other window is against) are on the block's edges, and together they fill it. With nothing under the player,
    /// the windows beside it are taller than it can be, so that isn't checked.
    /// </summary>
    private List<string> CheckFlush(string label, Dictionary<Window, Rect> at)
    {
        var lines = new List<string>();
        var shown = at.Where(entry => !entry.Value.IsEmpty).ToList();
        if (!at.TryGetValue(this, out var player)
            || !shown.Any(entry => entry.Key != this && Touch(player.Bottom, entry.Value.Top) && Across(player, entry.Value)))
        {
            lines.Add($"{label}: nothing's under the player, so the windows beside it can't end flush with it");
            return lines;
        }

        var block = shown.Select(entry => entry.Value).Aggregate((a, b) => Rect.Union(a, b));

        // The player's column (the player and what's stacked under it) keeps its own size. When a stack beside it can't
        // get as short as it, every window in it at its smallest (a small screen with every window out), the stacks end
        // level with that one below it, and it's let off stopping short of them.
        var column = new List<Window> { this };
        while (shown.FirstOrDefault(entry => !column.Contains(entry.Key) && Touch(entry.Value.Top, at[column[^1]].Bottom)
                   && entry.Value.Left > player.Left - 4 && entry.Value.Right < player.Right + 4).Key is { } under)
        {
            column.Add(under);
        }

        bool AtSmallest(Window window)
        {
            for (Window? current = window; current is not null;)
            {
                if (at[current].Height > current.MinHeight + 2)
                {
                    return false;
                }

                var below = current;
                current = shown.FirstOrDefault(entry => entry.Key != below && !column.Contains(entry.Key) && Touch(entry.Value.Bottom, at[below].Top)
                    && Math.Abs(entry.Value.Left - at[below].Left) <= 4 && Math.Abs(entry.Value.Width - at[below].Width) <= 4).Key;
            }

            return true;
        }

        var lowest = shown.Where(entry => !column.Contains(entry.Key) && Touch(entry.Value.Bottom, block.Bottom)).Select(entry => entry.Key).ToList();
        var columnShort = at[column[^1]].Bottom < block.Bottom - 4 && lowest.Any(AtSmallest);
        if (columnShort)
        {
            lines.Add($"ok {label}: the windows beside the player's column are as short as they go, so they end level " +
                $"{block.Bottom - at[column[^1]].Bottom:0} below it");
        }

        foreach (var (window, place) in shown)
        {
            var others = shown.Where(entry => entry.Key != window).Select(entry => entry.Value).ToList();
            var off = new List<string>();
            if (!others.Any(other => Touch(place.Bottom, other.Top) && Across(place, other)) && Math.Abs(place.Bottom - block.Bottom) > 4
                && !(columnShort && column.Contains(window)))
            {
                off.Add($"its bottom is at {place.Bottom:0}, the others' at {block.Bottom:0}");
            }

            if (!others.Any(other => Touch(place.Top, other.Bottom) && Across(place, other)) && Math.Abs(place.Top - block.Top) > 4)
            {
                off.Add($"its top is at {place.Top:0}, the others' at {block.Top:0}");
            }

            if (!others.Any(other => Touch(place.Left, other.Right) && Down(place, other)) && Math.Abs(place.Left - block.Left) > 4)
            {
                off.Add($"its left is at {place.Left:0}, the others' at {block.Left:0}");
            }

            if (!others.Any(other => Touch(place.Right, other.Left) && Down(place, other)) && Math.Abs(place.Right - block.Right) > 4)
            {
                off.Add($"its right is at {place.Right:0}, the others' at {block.Right:0}");
            }

            if (off.Count > 0)
            {
                lines.Add($"MISMATCH {label}: the {NameFor(window)} isn't flush with the other windows: {string.Join(", ", off)}");
            }
        }

        var filled = shown.Sum(entry => entry.Value.Width * entry.Value.Height) / (block.Width * block.Height);
        lines.Add($"{(filled >= 0.985 ? "ok" : "MISMATCH")} {label}: the windows end flush, filling {filled:P1} of the block they make at {Describe(block)}");
        return lines;
    }

    /// <summary>Two edges together, give or take a few pixels.</summary>
    private static bool Touch(double edge, double other) => Math.Abs(edge - other) <= 4;

    /// <summary>Two places side by side across more than a few pixels (one over the other).</summary>
    private static bool Across(Rect a, Rect b) => Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left) > 4;

    /// <summary>Two places alongside each other down more than a few pixels.</summary>
    private static bool Down(Rect a, Rect b) => Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top) > 4;

    /// <summary>Where every window is: in a single window, each panel (the player's among them); otherwise each window that's shown.</summary>
    private Dictionary<Window, Rect> PlacesNow() => InSingleWindow
        ? PanelPlaces()
        : TiledWindows().Select(entry => entry.Window).ToDictionary(window => window, OnScreen);

    private static string DescribeAll(Dictionary<Window, Rect> places) =>
        string.Join(", ", places.Select(entry => $"{NameFor(entry.Key)} {Describe(entry.Value)}"));

    /// <summary>Two places within <paramref name="across"/> in left and width, and <paramref name="down"/> in top and height.</summary>
    private static bool Near(Rect a, Rect b, double across, double down) =>
        !a.IsEmpty && !b.IsEmpty && Math.Abs(a.Left - b.Left) <= across && Math.Abs(a.Width - b.Width) <= across
        && Math.Abs(a.Top - b.Top) <= down && Math.Abs(a.Height - b.Height) <= down;

    private static string NameFor(Window window) => window switch
    {
        MainWindow => "player",
        EqualizerWindow => "equalizer",
        ArtworkWindow => "artwork",
        _ => window.Title.Replace("Lucent ", string.Empty, StringComparison.Ordinal),
    };

    /// <summary>How far a span moves to be on the screen: to its near edge if it's too long for it, else just enough.</summary>
    private static double OntoScreen(double start, double end, double low, double high) =>
        end - start > high - low ? low - start : Math.Clamp(0, low - start, high - end);

    private static string Describe(Rect rect) => $"{rect.Left:0},{rect.Top:0} {rect.Width:0} x {rect.Height:0}";

    /// <summary>Where Windows has the window on the screen, in pixels at 100% scaling; empty while it's hidden.</summary>
    private static Rect OnScreen(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || !IsWindowVisible(handle) || !GetWindowRect(handle, out var rect))
        {
            return Rect.Empty;
        }

        var scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
        return new Rect(rect.Left / scale, rect.Top / scale, (rect.Right - rect.Left) / scale, (rect.Bottom - rect.Top) / scale);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "IsWindowVisible")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    /// <summary>
    /// The visuals' full screen (a double-click on them) and the analyzer's (F11) cover the whole screen, the taskbar
    /// too: the window found at the middle of the taskbar is the full screen one (2026-11-17, a Reddit report from the
    /// portable build: Lucent's window chrome clipped a maximized window to the screen less the taskbar, so the taskbar
    /// stayed on show). Each comes back with its title bar's chrome, and a panel of the single window goes back in, the
    /// single window keeping every panel it had. A machine without a taskbar has nothing to check.
    /// </summary>
    private async Task<List<string>> CheckFullScreenCoversTaskbarAsync()
    {
        var lines = new List<string>();
        var taskbar = Taskbar.Find();
        if (taskbar == IntPtr.Zero)
        {
            lines.Add("ok full screen covers the taskbar: there's no taskbar on this machine to cover");
            return lines;
        }

        if (!InSingleWindow && !_visuals.IsVisible)
        {
            ToggleWindow(_visuals);
            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        lines.Add(await CoversTaskbarAsync("the visuals", _visuals, _visuals.ToggleFullscreen, () => _visuals.IsFullscreen, taskbar));
        if (!AnalyzerWindow.IsOpen)
        {
            ToggleAnalyzer();
            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        if (AnalyzerWindow.Current is AnalyzerWindow analyzer)
        {
            lines.Add(await CoversTaskbarAsync("the analyzer", analyzer, analyzer.ToggleFullScreen, () => analyzer.IsFullScreen, taskbar));
        }

        return lines;
    }

    private async Task<string> CoversTaskbarAsync(string name, Window window, Action toggle, Func<bool> isOn, IntPtr taskbar)
    {
        var chrome = System.Windows.Shell.WindowChrome.GetWindowChrome(window);
        var panels = InSingleWindow ? PanelPlaces().Count : 0;
        toggle();
        await Task.Delay(TimeSpan.FromSeconds(2));
        var (covered, there) = Taskbar.CoveredBy(window, taskbar);
        toggle();
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        var back = !isOn() && System.Windows.Shell.WindowChrome.GetWindowChrome(window) == chrome && chrome is not null;
        var panelsBack = !InSingleWindow || PanelPlaces().Count == panels;
        return $"{(covered && back && panelsBack ? "ok" : "MISMATCH")} full screen covers the taskbar: {name} " +
            $"{(covered ? "covered it" : $"left it showing ({there} at its middle)")}, came back {(back ? "with" : "WITHOUT")} its title bar" +
            (InSingleWindow ? $", and the single window has {PanelPlaces().Count} panels (it had {panels})" : string.Empty);
    }

    /// <summary>The taskbar, and what's on top at the middle of it.</summary>
    private static class Taskbar
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left, Top, Right, Bottom;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct Point
        {
            public int X, Y;
        }

        /// <summary>The taskbar on the main screen, or zero if there's none showing.</summary>
        public static IntPtr Find()
        {
            var taskbar = FindWindow("Shell_TrayWnd", null);
            return taskbar != IntPtr.Zero && IsWindowVisible(taskbar) ? taskbar : IntPtr.Zero;
        }

        /// <summary>True if <paramref name="window"/> is what's at the middle of the taskbar, and what is if not.</summary>
        public static (bool Covered, string There) CoveredBy(Window window, IntPtr taskbar)
        {
            var handle = new WindowInteropHelper(window).Handle;
            GetWindowRect(taskbar, out var bar);
            var middle = new Point { X = (bar.Left + bar.Right) / 2, Y = (bar.Top + bar.Bottom) / 2 };
            var top = GetAncestor(WindowFromPoint(middle), 2);
            var name = new System.Text.StringBuilder(256);
            GetClassName(top, name, name.Capacity);
            return (top == handle, name.Length > 0 ? name.ToString() : "nothing");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string? title);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point point);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int size);
    }
}
