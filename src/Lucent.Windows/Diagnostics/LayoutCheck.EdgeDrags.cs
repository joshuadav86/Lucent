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
/// beside the column gives way, and nothing ends up over anything), then towards a window beside it that's locked
/// (the player stays its size, during the drag and after it); the queue's corner is dragged towards the
/// equalizer over it and the windows beside it (nothing ends up over anything, and the equalizer stays as it is);
/// the queue is pulled a little way off and dropped (it's back where it was), and then left a few pixels off and a
/// few narrower and nudged (it ends right under the equalizer, at its width). After each, no window is over another.
/// On a screen under 1900 by 950 (1080p at 150%, where window places are whole pixels at another scale than Lucent's
/// units) there's no room for the queue under the equalizer, so it's left out, with what's dragged against it; the line
/// between the visuals and the analyzer and the player's edge are still dragged, where those windows are laid out
/// that way. The Mac app checks the same, and tools/LayoutCheck checks the rules themselves on every layout.
/// </summary>
public partial class MainWindow
{
    private async Task<List<string>> CheckEdgeDragsAsync()
    {
        const string label = "edge drags";
        var lines = new List<string>();
        var screen = ScreenArea.Of(this);
        var roomy = screen.Width >= 1900 && screen.Height >= 950;

        if (InSingleWindow)
        {
            LeaveSingleWindow();
            await Task.Delay(TimeSpan.FromSeconds(2));
        }

        // The player, the equalizer, the queue, the visuals, and the analyzer, tidied round the player. On a small
        // screen the queue has no room under the equalizer, so it stays closed.
        var open = roomy
            ? new[] { TileKind.Equalizer, TileKind.Queue, TileKind.Visuals, TileKind.Analyzer }
            : new[] { TileKind.Equalizer, TileKind.Visuals, TileKind.Analyzer };
        var toggled = open.Where(kind => OpenWindow(kind) is null)
            .Concat(new[] { TileKind.Queue, TileKind.Library, TileKind.Artwork }.Where(kind => !open.Contains(kind) && OpenWindow(kind) is not null))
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

        var queue = roomy ? OpenWindow(TileKind.Queue) : null;
        if (OpenWindow(TileKind.Equalizer) is not { } equalizer || roomy && queue is null
            || OpenWindow(TileKind.Visuals) is not { } visuals || OpenWindow(TileKind.Analyzer) is not { } analyzer)
        {
            lines.Add($"MISMATCH {label}: the equalizer, the queue, the visuals, or the analyzer didn't open");
            return lines;
        }

        // On a small screen a window with no room against the block opens over another, or the windows aren't laid out
        // as this needs: that part is let off there, and a mismatch only where there's room for them all.
        static bool Began(string trace) => !trace.Contains("didn't begin") && !trace.StartsWith("not dragged");
        string Unmet(string what) => $"{(roomy ? "MISMATCH" : "ok")} {label}: {what}{(roomy ? string.Empty : ", which a screen this small is let off")}";

        // ---- The line between two windows, one over the other ----
        var places = PlacesNow();
        var (upper, lower) = Touch(places[visuals].Bottom, places[analyzer].Top) && Across(places[visuals], places[analyzer]) ? (visuals, analyzer)
            : Touch(places[analyzer].Bottom, places[visuals].Top) && Across(places[visuals], places[analyzer]) ? (analyzer, visuals)
            : ((Window?)null, (Window?)null);
        if (upper is null || lower is null)
        {
            lines.Add(Unmet("the visuals and the analyzer aren't one over the other, so the line between them isn't dragged"));
        }
        else if (Math.Max(places[lower].Height - lower.MinHeight, places[upper].Height - upper.MinHeight) < 30)
        {
            lines.Add(Unmet("the visuals and the analyzer are both as short as they go, so the line between them isn't dragged"));
        }
        else
        {
            // Whichever way there's room for: the window that gets shorter has to have it to give.
            var lowerRoom = places[lower].Height - lower.MinHeight;
            var upperRoom = places[upper].Height - upper.MinHeight;
            var by = lowerRoom >= 30 ? Math.Min(48, lowerRoom) : -Math.Min(48, upperRoom);
            var name = $"{label}: the line between the {NameFor(upper)} and the {NameFor(lower)} dragged {(by > 0 ? "down" : "up")}";
            var before = PlacesNow();
            _snapper.DragEdgeForCheck(upper, null, EdgeSide.Bottom, 0, Pixels(by));
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var after = PlacesNow();
            var moved = after[upper].Bottom - before[upper].Bottom;
            lines.Add($"{name}: {DescribeAll(after)}");
            lines.Add($"{(Math.Abs(moved) > 20 && Touch(after[lower].Top, after[upper].Bottom) && Touch(after[lower].Bottom, before[lower].Bottom) ? "ok" : "MISMATCH")} {name}: "
                + $"the {NameFor(upper)}'s bottom went from {before[upper].Bottom:0} to {after[upper].Bottom:0}, and the {NameFor(lower)}'s top from {before[lower].Top:0} to {after[lower].Top:0}");
            lines.AddRange(OthersStayed(name, before, after, upper, lower));
            lines.AddRange(NothingOver(name, after));

            // Back by the other window's edge: the line does the same dragged from either side of it.
            name = $"{label}: the line between the {NameFor(upper)} and the {NameFor(lower)} dragged back, by the {NameFor(lower)}'s top edge";
            _snapper.DragEdgeForCheck(lower, null, EdgeSide.Top, 0, -Pixels(moved));
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var back = PlacesNow();
            // Back within snapping's reach of where it was (it may catch a line of the next column on the way).
            lines.Add($"{(Math.Abs(back[upper].Bottom - before[upper].Bottom) <= 20 && Touch(back[lower].Top, back[upper].Bottom) ? "ok" : "MISMATCH")} {name}: "
                + $"the {NameFor(upper)}'s bottom is at {back[upper].Bottom:0} (it began at {before[upper].Bottom:0}), and the {NameFor(lower)}'s top at {back[lower].Top:0}");
            lines.AddRange(OthersStayed(name, before, back, upper, lower));
            lines.AddRange(NothingOver(name, back));

            // With Ctrl held, only the dragged window is resized.
            before = PlacesNow();
            upperRoom = before[upper].Height - upper.MinHeight;
            if (upperRoom >= 30)
            {
                name = $"{label}: the {NameFor(upper)}'s bottom edge dragged up on its own (Ctrl held)";
                _snapper.DragEdgeForCheck(upper, null, EdgeSide.Bottom, 0, -Pixels(Math.Min(48, upperRoom)), alone: true);
                await Task.Delay(TimeSpan.FromMilliseconds(1500));
                after = PlacesNow();
                lines.Add($"{(before[upper].Bottom - after[upper].Bottom > 20 && Near(after[lower], before[lower], 2, 2) ? "ok" : "MISMATCH")} {name}: "
                    + $"its bottom went from {before[upper].Bottom:0} to {after[upper].Bottom:0}, and the {NameFor(lower)} is at {Describe(after[lower])} (it was at {Describe(before[lower])})");
                lines.AddRange(OthersStayed(name, before, after, upper));
                _snapper.DragEdgeForCheck(upper, null, EdgeSide.Bottom, 0, Pixels(before[upper].Bottom - after[upper].Bottom), alone: true);
                await Task.Delay(TimeSpan.FromMilliseconds(1500));
            }
        }

        ArrangeAll();
        await Task.Delay(TimeSpan.FromSeconds(2));

        // ---- The player's side edge, with windows beside its column (the first recording) ----
        places = PlacesNow();
        var column = new[] { (Window?)this, equalizer, queue }.OfType<Window>().ToArray();
        var stacked = Touch(places[equalizer].Top, places[this].Bottom)
            && Touch(places[equalizer].Left, places[this].Left) && Touch(places[equalizer].Right, places[this].Right)
            && (queue is null || Touch(places[queue].Top, places[equalizer].Bottom)
                && Touch(places[queue].Left, places[this].Left) && Touch(places[queue].Right, places[this].Right));
        List<Window> Beside(Dictionary<Window, Rect> at, bool right) => at.Where(entry => !entry.Value.IsEmpty && !column.Contains(entry.Key)
            && column.Any(member => Touch(right ? entry.Value.Left : entry.Value.Right, right ? at[member].Right : at[member].Left) && Down(entry.Value, at[member])))
            .Select(entry => entry.Key).ToList();
        var onRight = Beside(places, right: true).Count > 0;
        var beside = Beside(places, onRight);
        if (!stacked || beside.Count == 0)
        {
            lines.Add(Unmet("the equalizer and the queue aren't stacked under the player at its width with windows beside them, so the player's edge isn't dragged against them"));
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
            foreach (var under in column.Skip(1))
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
            if (roomy)
            {
                lines.AddRange(CheckFlush(name, after));
            }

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
            if (roomy)
            {
                lines.AddRange(CheckFlush(name, back));
            }

            // Towards a locked window beside the column: the player can't grow over it, so the drag leaves it as it
            // was, and it stays that size once the drag is over (on a Mac, where the mouse takes the edge on and it's
            // brought back at the end, it was put back to where the mouse let go).
            var wall = beside[0];
            WindowLocks.SetLocked(wall, true);
            try
            {
                name = $"{label}: the player's {side} edge dragged towards the {NameFor(wall)}, locked";
                before = PlacesNow();
                _snapper.DragEdgeForCheck(this, onRight ? EdgeSide.Right : EdgeSide.Left, null, onRight ? Pixels(64) : -Pixels(64), 0);
                await Task.Delay(TimeSpan.FromMilliseconds(2500));
                after = PlacesNow();
                lines.Add($"{name}: {DescribeAll(after)}");
                lines.Add($"{(Math.Abs(after[this].Width - before[this].Width) <= 4 && Near(after[wall], before[wall], 2, 2) ? "ok" : "MISMATCH")} {name}: "
                    + $"the player is {after[this].Width:0} wide (it began {before[this].Width:0}), and the {NameFor(wall)} at {Describe(after[wall])} (it was at {Describe(before[wall])})");
                lines.AddRange(NothingOver(name, after));
            }
            finally
            {
                WindowLocks.SetLocked(wall, false);
            }
        }

        NormalPlayerSize();
        ArrangeAll();
        await Task.Delay(TimeSpan.FromSeconds(2));

        // ---- The queue's corner, towards the equalizer over it and the windows beside it ----
        if (queue is not null)
        {
            var name = $"{label}: the queue's top {(onRight ? "right" : "left")} corner dragged up and out";
            var before = PlacesNow();
            var trace = _snapper.DragEdgeForCheck(queue, onRight ? EdgeSide.Right : EdgeSide.Left, EdgeSide.Top, onRight ? Pixels(56) : -Pixels(56), -Pixels(56));
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var after = PlacesNow();
            lines.Add($"{name}: {DescribeAll(after)}");
            lines.Add($"{(Near(after[equalizer], before[equalizer], 2, 2) && Near(after[this], before[this], 2, 2) && Touch(after[queue].Top, after[equalizer].Bottom) && Began(trace) ? "ok" : "MISMATCH")} {name}: "
                + $"the equalizer is at {Describe(after[equalizer])} (it was at {Describe(before[equalizer])}), and the queue's top at {after[queue].Top:0}{(Began(trace) ? string.Empty : $" ({trace})")}");
            lines.AddRange(NothingOver(name, after));
        }

        ArrangeAll();
        await Task.Delay(TimeSpan.FromSeconds(2));

        // ---- The queue pulled off its place and dropped (the second recording) ----
        places = PlacesNow();
        if (queue is null)
        {
            lines.Add($"ok {label}: with no room for the queue under the equalizer on a screen of {Describe(screen)}, it isn't dragged or dropped");
        }
        else if (!Touch(places[queue].Top, places[equalizer].Bottom) || !Across(places[queue], places[equalizer]))
        {
            lines.Add($"MISMATCH {label}: the queue isn't under the equalizer, so it can't be dropped back there");
        }
        else
        {
            var name = $"{label}: the queue dragged 9 across and 11 down by its title bar, and dropped";
            var home = places[queue];
            var trace = _snapper.DragForCheck(queue, Pixels(9), Pixels(11));
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var now = OnScreen(queue);
            // A drag that never began leaves it there too (the queue, given its window before it was first shown, once
            // wasn't followed by the snapper at all), so that's asked as well.
            lines.Add($"{(Near(now, home, 1.5, 1.5) && Began(trace) ? "ok" : "MISMATCH")} {name}: it's at {Describe(now)} (it was at {Describe(home)}; {trace})");

            // Left a few pixels off and a few narrower (as a drop used to leave it), the next nudge puts it right.
            name = $"{label}: the queue, 6 under the equalizer and 6 narrower, nudged";
            PutAside(queue, home.Left + 3, home.Top + 6, home.Width - 6, home.Height - 6);
            await Task.Delay(TimeSpan.FromSeconds(1));
            trace = _snapper.DragForCheck(queue, Pixels(2), Pixels(2));
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            now = OnScreen(queue);
            var over = OnScreen(equalizer);
            lines.Add($"{(Math.Abs(now.Top - over.Bottom) <= 1.5 && Math.Abs(now.Left - over.Left) <= 1.5 && Math.Abs(now.Right - over.Right) <= 1.5 ? "ok" : "MISMATCH")} {name}: "
                + $"it's at {Describe(now)}, the equalizer at {Describe(over)} ({trace})");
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
