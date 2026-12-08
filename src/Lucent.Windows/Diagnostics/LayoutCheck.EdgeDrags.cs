using System.Windows;
using System.Windows.Media;
using Lucent.Layout;
using Lucent.Windows;

namespace Lucent;

/// <summary>
/// Part of the layout check: edges dragged with the windows apart (2026-12-08, Joshua's recordings: the player's edge
/// slid the equalizer and the queue under the analyzer instead of resizing it, a corner resized one of the two windows
/// against it, and the queue wouldn't dock flush under the equalizer). With the player, the equalizer, the queue, the
/// visuals, and the analyzer tidied round the player, the snapper is driven as the mouse drives it
/// (<see cref="WindowSnapper.DragEdgeForCheck"/>, <see cref="WindowSnapper.DragForCheck"/>):
/// the line between two windows, one over the other, is dragged and dragged back (both move, they stay flush, and
/// nothing else does); the same line is dragged with Ctrl held (only that window moves); the player's side edge,
/// with windows beside its column, is dragged out and back (the equalizer and the queue keep its width, every window
/// beside the column gives way, and nothing ends up over anything); the queue's corner is dragged towards the
/// equalizer over it and the windows beside it (nothing ends up over anything, and the equalizer stays as it is);
/// the queue is pulled a little way off and dropped (it's back where it was), and then left a few pixels off and a
/// few narrower and nudged (it ends right under the equalizer, at its width). After each, no window is over another.
/// On a screen under 1900 by 950 the windows don't all fit side by side, so nothing's dragged. The Mac app checks
/// the same, and tools/LayoutCheck checks the rules themselves on every layout.
/// </summary>
public partial class MainWindow
{
    private async Task<List<string>> CheckEdgeDragsAsync()
    {
        const string label = "edge drags";
        var lines = new List<string>();
        var screen = ScreenArea.Of(this);
        if (screen.Width < 1900 || screen.Height < 950)
        {
            lines.Add($"ok {label}: on a screen of {Describe(screen)} the windows don't all fit side by side, so no edge is dragged");
            return lines;
        }

        if (InSingleWindow)
        {
            LeaveSingleWindow();
            await Task.Delay(TimeSpan.FromSeconds(2));
        }

        // The player, the equalizer, the queue, the visuals, and the analyzer, tidied round the player.
        var toggled = new[] { TileKind.Equalizer, TileKind.Queue, TileKind.Visuals, TileKind.Analyzer }.Where(kind => OpenWindow(kind) is null)
            .Concat(new[] { TileKind.Library, TileKind.Artwork }.Where(kind => OpenWindow(kind) is not null))
            .ToList();
        foreach (var kind in toggled)
        {
            ToggleWindowOf(kind);
        }

        await Task.Delay(TimeSpan.FromMilliseconds(1500));
        NormalPlayerSize();
        ArrangeAll();
        await Task.Delay(TimeSpan.FromSeconds(2));
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int Pixels(double units) => (int)Math.Round(units * scale);
        lines.Add($"{label}: to start with, on a screen of {Describe(screen)}: {DescribeAll(PlacesNow())}");

        if (OpenWindow(TileKind.Equalizer) is not { } equalizer || OpenWindow(TileKind.Queue) is not { } queue
            || OpenWindow(TileKind.Visuals) is not { } visuals || OpenWindow(TileKind.Analyzer) is not { } analyzer)
        {
            lines.Add($"MISMATCH {label}: the equalizer, the queue, the visuals, or the analyzer didn't open");
            return lines;
        }

        // ---- The line between two windows, one over the other ----
        var places = PlacesNow();
        var (upper, lower) = Touch(places[visuals].Bottom, places[analyzer].Top) && Across(places[visuals], places[analyzer]) ? (visuals, analyzer)
            : Touch(places[analyzer].Bottom, places[visuals].Top) && Across(places[visuals], places[analyzer]) ? (analyzer, visuals)
            : ((Window?)null, (Window?)null);
        if (upper is null || lower is null)
        {
            lines.Add($"MISMATCH {label}: the visuals and the analyzer aren't one over the other, so the line between them can't be dragged");
        }
        else
        {
            var name = $"{label}: the line between the {NameFor(upper)} and the {NameFor(lower)} dragged down";
            var before = PlacesNow();
            _snapper.DragEdgeForCheck(upper, null, EdgeSide.Bottom, 0, Pixels(48));
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var after = PlacesNow();
            var moved = after[upper].Bottom - before[upper].Bottom;
            lines.Add($"{name}: {DescribeAll(after)}");
            lines.Add($"{(moved > 20 && Touch(after[lower].Top, after[upper].Bottom) && Touch(after[lower].Bottom, before[lower].Bottom) ? "ok" : "MISMATCH")} {name}: "
                + $"the {NameFor(upper)}'s bottom went from {before[upper].Bottom:0} to {after[upper].Bottom:0}, and the {NameFor(lower)}'s top from {before[lower].Top:0} to {after[lower].Top:0}");
            lines.AddRange(OthersStayed(name, before, after, upper, lower));
            lines.AddRange(NothingOver(name, after));

            name = $"{label}: the line between the {NameFor(upper)} and the {NameFor(lower)} dragged back";
            _snapper.DragEdgeForCheck(upper, null, EdgeSide.Bottom, 0, -Pixels(moved));
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var back = PlacesNow();
            // Back within snapping's reach of where it was (it may catch a line of the next column on the way).
            lines.Add($"{(Math.Abs(back[upper].Bottom - before[upper].Bottom) <= 20 && Touch(back[lower].Top, back[upper].Bottom) ? "ok" : "MISMATCH")} {name}: "
                + $"the {NameFor(upper)}'s bottom is at {back[upper].Bottom:0} (it began at {before[upper].Bottom:0}), and the {NameFor(lower)}'s top at {back[lower].Top:0}");
            lines.AddRange(OthersStayed(name, before, back, upper, lower));
            lines.AddRange(NothingOver(name, back));

            // With Ctrl held, only the dragged window is resized.
            name = $"{label}: the {NameFor(upper)}'s bottom edge dragged up on its own (Ctrl held)";
            before = PlacesNow();
            _snapper.DragEdgeForCheck(upper, null, EdgeSide.Bottom, 0, -Pixels(48), alone: true);
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            after = PlacesNow();
            lines.Add($"{(before[upper].Bottom - after[upper].Bottom > 20 && Near(after[lower], before[lower], 2, 2) ? "ok" : "MISMATCH")} {name}: "
                + $"its bottom went from {before[upper].Bottom:0} to {after[upper].Bottom:0}, and the {NameFor(lower)} is at {Describe(after[lower])} (it was at {Describe(before[lower])})");
            lines.AddRange(OthersStayed(name, before, after, upper));
            _snapper.DragEdgeForCheck(upper, null, EdgeSide.Bottom, 0, Pixels(before[upper].Bottom - after[upper].Bottom), alone: true);
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
        }

        ArrangeAll();
        await Task.Delay(TimeSpan.FromSeconds(2));

        // ---- The player's side edge, with windows beside its column (the first recording) ----
        places = PlacesNow();
        var column = new[] { (Window)this, equalizer, queue };
        var stacked = Touch(places[equalizer].Top, places[this].Bottom) && Touch(places[queue].Top, places[equalizer].Bottom)
            && Touch(places[equalizer].Left, places[this].Left) && Touch(places[equalizer].Right, places[this].Right)
            && Touch(places[queue].Left, places[this].Left) && Touch(places[queue].Right, places[this].Right);
        List<Window> Beside(Dictionary<Window, Rect> at, bool right) => at.Where(entry => !entry.Value.IsEmpty && !column.Contains(entry.Key)
            && column.Any(member => Touch(right ? entry.Value.Left : entry.Value.Right, right ? at[member].Right : at[member].Left) && Down(entry.Value, at[member])))
            .Select(entry => entry.Key).ToList();
        var onRight = Beside(places, right: true).Count > 0;
        var beside = Beside(places, onRight);
        if (!stacked || beside.Count == 0)
        {
            lines.Add($"MISMATCH {label}: the equalizer and the queue aren't stacked under the player at its width with windows beside them, so the player's edge can't be dragged against them");
        }
        else
        {
            var side = onRight ? "right" : "left";
            var name = $"{label}: the player's {side} edge dragged out, against the {string.Join(" and the ", beside.Select(NameFor))}";
            var before = PlacesNow();
            _snapper.DragEdgeForCheck(this, onRight ? EdgeSide.Right : EdgeSide.Left, null, onRight ? Pixels(64) : -Pixels(64), 0);
            await Task.Delay(TimeSpan.FromMilliseconds(2500));
            var after = PlacesNow();
            var grew = after[this].Width - before[this].Width;
            lines.Add($"{name}: {DescribeAll(after)}");
            lines.Add($"{(grew > 20 ? "ok" : "MISMATCH")} {name}: the player went from {before[this].Width:0} to {after[this].Width:0} wide");
            double Edge(Rect place) => onRight ? place.Right : place.Left;
            double Facing(Rect place) => onRight ? place.Left : place.Right;
            foreach (var under in new[] { equalizer, queue })
            {
                lines.Add($"{(Touch(Edge(after[under]), Edge(after[this])) && Touch(after[under].Width, after[this].Width) ? "ok" : "MISMATCH")} {name}: "
                    + $"the {NameFor(under)} is at {Describe(after[under])}, the player at {Describe(after[this])}");
            }

            foreach (var window in beside)
            {
                lines.Add($"{(Touch(Facing(after[window]), Edge(after[this])) ? "ok" : "MISMATCH")} {name}: the {NameFor(window)} gave way, "
                    + $"its {(onRight ? "left" : "right")} edge from {Facing(before[window]):0} to {Facing(after[window]):0} (the player's {side} edge is at {Edge(after[this]):0})");
            }

            lines.AddRange(NothingOver(name, after));
            lines.AddRange(CheckFlush(name, after));

            name = $"{label}: the player's {side} edge dragged back";
            _snapper.DragEdgeForCheck(this, onRight ? EdgeSide.Right : EdgeSide.Left, null, onRight ? -Pixels(grew) : Pixels(grew), 0);
            await Task.Delay(TimeSpan.FromMilliseconds(2500));
            var back = PlacesNow();
            lines.Add($"{name}: {DescribeAll(back)}");
            lines.Add($"{(Math.Abs(back[this].Width - before[this].Width) <= 4 ? "ok" : "MISMATCH")} {name}: the player is {back[this].Width:0} wide again (it began {before[this].Width:0})");
            foreach (var window in beside)
            {
                lines.Add($"{(Touch(Facing(back[window]), Edge(back[this])) ? "ok" : "MISMATCH")} {name}: the {NameFor(window)} came back with it, "
                    + $"its {(onRight ? "left" : "right")} edge at {Facing(back[window]):0} (the player's {side} edge is at {Edge(back[this]):0})");
            }

            lines.AddRange(NothingOver(name, back));
            lines.AddRange(CheckFlush(name, back));
        }

        NormalPlayerSize();
        ArrangeAll();
        await Task.Delay(TimeSpan.FromSeconds(2));

        // ---- The queue's corner, towards the equalizer over it and the windows beside it ----
        places = PlacesNow();
        {
            var name = $"{label}: the queue's top {(onRight ? "right" : "left")} corner dragged up and out";
            var before = PlacesNow();
            _snapper.DragEdgeForCheck(queue, onRight ? EdgeSide.Right : EdgeSide.Left, EdgeSide.Top, onRight ? Pixels(56) : -Pixels(56), -Pixels(56));
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var after = PlacesNow();
            lines.Add($"{name}: {DescribeAll(after)}");
            lines.Add($"{(Near(after[equalizer], before[equalizer], 2, 2) && Near(after[this], before[this], 2, 2) && Touch(after[queue].Top, after[equalizer].Bottom) ? "ok" : "MISMATCH")} {name}: "
                + $"the equalizer is at {Describe(after[equalizer])} (it was at {Describe(before[equalizer])}), and the queue's top at {after[queue].Top:0}");
            lines.AddRange(NothingOver(name, after));
        }

        ArrangeAll();
        await Task.Delay(TimeSpan.FromSeconds(2));

        // ---- The queue pulled off its place and dropped (the second recording) ----
        places = PlacesNow();
        if (!Touch(places[queue].Top, places[equalizer].Bottom) || !Across(places[queue], places[equalizer]))
        {
            lines.Add($"MISMATCH {label}: the queue isn't under the equalizer, so it can't be dropped back there");
        }
        else
        {
            var name = $"{label}: the queue dragged 9 across and 11 down by its title bar, and dropped";
            var home = places[queue];
            _snapper.DragForCheck(queue, Pixels(9), Pixels(11));
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var now = OnScreen(queue);
            lines.Add($"{(Near(now, home, 1.5, 1.5) ? "ok" : "MISMATCH")} {name}: it's at {Describe(now)} (it was at {Describe(home)})");

            // Left a few pixels off and a few narrower (as a drop used to leave it), the next nudge puts it right.
            name = $"{label}: the queue, 6 under the equalizer and 6 narrower, nudged";
            PutAside(queue, home.Left + 3, home.Top + 6, home.Width - 6, home.Height - 6);
            await Task.Delay(TimeSpan.FromSeconds(1));
            _snapper.DragForCheck(queue, Pixels(2), Pixels(2));
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            now = OnScreen(queue);
            var over = OnScreen(equalizer);
            lines.Add($"{(Math.Abs(now.Top - over.Bottom) <= 1.5 && Math.Abs(now.Left - over.Left) <= 1.5 && Math.Abs(now.Right - over.Right) <= 1.5 ? "ok" : "MISMATCH")} {name}: "
                + $"it's at {Describe(now)}, the equalizer at {Describe(over)}");
            lines.AddRange(NothingOver(name, PlacesNow()));
        }

        // The windows that were open before, back together round the player, for the checks after this one.
        foreach (var kind in toggled)
        {
            ToggleWindowOf(kind);
        }

        await Task.Delay(TimeSpan.FromSeconds(1));
        RememberPlaces(byHand: null);
        ArrangeAll();
        await Task.Delay(TimeSpan.FromSeconds(2));
        return lines;
    }

    /// <summary>Every window but the ones named is where it was.</summary>
    private static List<string> OthersStayed(string name, Dictionary<Window, Rect> before, Dictionary<Window, Rect> after, params Window[] moved)
    {
        var lines = new List<string>();
        foreach (var (window, was) in before.Where(entry => !entry.Value.IsEmpty && !moved.Contains(entry.Key)))
        {
            if (!after.TryGetValue(window, out var now) || !Near(now, was, 2, 2))
            {
                lines.Add($"MISMATCH {name}: the {NameFor(window)} was at {Describe(was)} and is {(now.IsEmpty ? "not shown" : "at " + Describe(now))}, but it isn't on that line");
            }
        }

        return lines;
    }

    /// <summary>No window is over another.</summary>
    private static List<string> NothingOver(string name, Dictionary<Window, Rect> places)
    {
        var lines = new List<string>();
        var shown = places.Where(entry => !entry.Value.IsEmpty).ToList();
        for (var i = 0; i < shown.Count; i++)
        {
            for (var j = i + 1; j < shown.Count; j++)
            {
                var overlap = Rect.Intersect(shown[i].Value, shown[j].Value);
                if (!overlap.IsEmpty && overlap.Width > 4 && overlap.Height > 4)
                {
                    lines.Add($"MISMATCH {name}: the {NameFor(shown[i].Key)} and the {NameFor(shown[j].Key)} overlap by {overlap.Width:0} x {overlap.Height:0}");
                }
            }
        }

        if (lines.Count == 0)
        {
            lines.Add($"ok {name}: no window is over another");
        }

        return lines;
    }
}
