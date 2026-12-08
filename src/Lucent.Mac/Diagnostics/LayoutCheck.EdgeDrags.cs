using Avalonia;
using Avalonia.Controls;
using Lucent.Layout;
using Lucent.Mac.Windows;

namespace Lucent.Mac;

/// <summary>
/// Part of the layout check: edges dragged with the windows apart (2026-12-08, Joshua's recordings: the player's edge
/// slid the equalizer and the queue under the analyzer instead of resizing it, a corner resized one of the two windows
/// against it, and the queue wouldn't dock flush under the equalizer). With the player, the equalizer, the queue, the
/// visuals, and the analyzer tidied round the player, the snapper is driven as the mouse drives it
/// (<see cref="WindowSnapper.DragEdgeForCheckAsync"/>, <see cref="WindowSnapper.DragForCheckAsync"/>):
/// the line between two windows, one over the other, is dragged and dragged back (both move, they stay flush, and
/// nothing else does); the same line is dragged with ⌘ held (only that window moves); the player's side edge,
/// with windows beside its column, is dragged out and back (the equalizer and the queue keep its width, every window
/// beside the column gives way, and nothing ends up over anything), then towards a window beside it that's locked
/// (the player stays its size, during the drag and after it); the queue's corner is dragged towards the
/// equalizer over it and the windows beside it (nothing ends up over anything, and the equalizer stays as it is);
/// the queue is pulled a little way off and dropped (it's back where it was), and then left a few points off and a
/// few narrower and nudged (it ends right under the equalizer, at its width). After each, no window is over another.
/// On a screen under 1900 by 950 (the Apple silicon runners' is 1024 wide) there's no room for the queue under the
/// equalizer, so it's left out, with what's dragged against it; the line between the visuals and the analyzer and the
/// player's edge are still dragged, where those windows are laid out that way. The Windows app checks the same, and
/// tools/LayoutCheck checks the rules themselves on every layout.
/// </summary>
internal static partial class LayoutCheck
{
    private static async Task<List<string>> CheckEdgeDragsAsync(MainWindow main)
    {
        const string label = "edge drags";
        Doing(label);
        var lines = new List<string>();
        var screen = Placement.WorkArea(main);
        var roomy = screen.Width >= 1900 && screen.Height >= 950;

        if (SingleWindow.IsOn())
        {
            SingleWindow.Toggle?.Invoke();
            await Task.Delay(TimeSpan.FromSeconds(2));
        }

        // The player, the equalizer, the queue, the visuals, and the analyzer, tidied round the player. On a small
        // screen the queue has no room under the equalizer, so it stays closed.
        var open = roomy
            ? new[] { TileKind.Equalizer, TileKind.Queue, TileKind.Visuals, TileKind.Analyzer }
            : new[] { TileKind.Equalizer, TileKind.Visuals, TileKind.Analyzer };
        var toggled = open.Where(kind => main.OpenWindow(kind) is null)
            .Concat(new[] { TileKind.Queue, TileKind.Library, TileKind.Artwork }.Where(kind => !open.Contains(kind) && main.OpenWindow(kind) is not null))
            .ToList();
        foreach (var kind in toggled)
        {
            main.ToggleWindowOf(kind);
        }

        await Task.Delay(TimeSpan.FromMilliseconds(1500));
        main.NormalPlayerSize();
        main.ArrangeAll();
        await Task.Delay(TimeSpan.FromSeconds(2));
        var snapper = main.EdgeSnapper;
        lines.Add($"{label}: to start with, on a screen of {Describe(screen)}: {DescribeShown(main)}");

        var queue = roomy ? main.OpenWindow(TileKind.Queue) : null;
        if (main.OpenWindow(TileKind.Equalizer) is not { } equalizer || roomy && queue is null
            || main.OpenWindow(TileKind.Visuals) is not { } visuals || main.OpenWindow(TileKind.Analyzer) is not { } analyzer)
        {
            lines.Add($"MISMATCH {label}: the equalizer, the queue, the visuals, or the analyzer didn't open");
            return lines;
        }

        // On a small screen a window with no room against the block opens over another, or the windows aren't laid out
        // as this needs: that part is let off there, and a mismatch only where there's room for them all.
        string Unmet(string what) => $"{(roomy ? "MISMATCH" : "ok")} {label}: {what}{(roomy ? string.Empty : ", which a screen this small is let off")}";

        Dictionary<Window, Rect> PlacesNow() => ShownWindows(main).ToDictionary(entry => entry.Window, entry => entry.At);
        string NameFor(Window window) => window == main ? "player" : window.Title ?? "window";
        string DescribeAll(Dictionary<Window, Rect> at) => string.Join(", ", at.Select(entry => $"{NameFor(entry.Key)} {Describe(entry.Value)}"));

        // Every window but the ones named is where it was.
        List<string> OthersStayed(string name, Dictionary<Window, Rect> before, Dictionary<Window, Rect> after, params Window[] moved)
        {
            var found = new List<string>();
            foreach (var (window, was) in before.Where(entry => !moved.Contains(entry.Key)))
            {
                if (!after.TryGetValue(window, out var now) || !Near(now, was, 2, 2))
                {
                    found.Add($"MISMATCH {name}: the {NameFor(window)} was at {Describe(was)} and is {(now.Width > 0 ? "at " + Describe(now) : "not shown")}, but it isn't on that line");
                }
            }

            return found;
        }

        // No window is over another.
        List<string> NothingOver(string name, Dictionary<Window, Rect> at)
        {
            var found = new List<string>();
            var shown = at.ToList();
            for (var i = 0; i < shown.Count; i++)
            {
                for (var j = i + 1; j < shown.Count; j++)
                {
                    var overlap = shown[i].Value.Intersect(shown[j].Value);
                    if (overlap.Width > 4 && overlap.Height > 4)
                    {
                        found.Add($"MISMATCH {name}: the {NameFor(shown[i].Key)} and the {NameFor(shown[j].Key)} overlap by {overlap.Width:0} x {overlap.Height:0}");
                    }
                }
            }

            if (found.Count == 0)
            {
                found.Add($"ok {name}: no window is over another");
            }

            return found;
        }

        // ---- The line between two windows, one over the other ----
        var places = PlacesNow();
        var (upper, lower) = Touch(places[visuals].Bottom, places[analyzer].Y) && Across(places[visuals], places[analyzer]) ? (visuals, analyzer)
            : Touch(places[analyzer].Bottom, places[visuals].Y) && Across(places[visuals], places[analyzer]) ? (analyzer, visuals)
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
            Doing(name);
            var before = PlacesNow();
            await snapper.DragEdgeForCheckAsync(upper, null, EdgeSide.Bottom, 0, by);
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var after = PlacesNow();
            var moved = after[upper].Bottom - before[upper].Bottom;
            lines.Add($"{name}: {DescribeAll(after)}");
            lines.Add($"{(Math.Abs(moved) > 20 && Touch(after[lower].Y, after[upper].Bottom) && Touch(after[lower].Bottom, before[lower].Bottom) ? "ok" : "MISMATCH")} {name}: "
                + $"the {NameFor(upper)}'s bottom went from {before[upper].Bottom:0} to {after[upper].Bottom:0}, and the {NameFor(lower)}'s top from {before[lower].Y:0} to {after[lower].Y:0}");
            lines.AddRange(OthersStayed(name, before, after, upper, lower));
            lines.AddRange(NothingOver(name, after));

            // Back by the other window's edge: the line does the same dragged from either side of it.
            name = $"{label}: the line between the {NameFor(upper)} and the {NameFor(lower)} dragged back, by the {NameFor(lower)}'s top edge";
            Doing(name);
            await snapper.DragEdgeForCheckAsync(lower, null, EdgeSide.Top, 0, -moved);
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var back = PlacesNow();
            // Back within snapping's reach of where it was (it may catch a line of the next column on the way).
            lines.Add($"{(Math.Abs(back[upper].Bottom - before[upper].Bottom) <= 20 && Touch(back[lower].Y, back[upper].Bottom) ? "ok" : "MISMATCH")} {name}: "
                + $"the {NameFor(upper)}'s bottom is at {back[upper].Bottom:0} (it began at {before[upper].Bottom:0}), and the {NameFor(lower)}'s top at {back[lower].Y:0}");
            lines.AddRange(OthersStayed(name, before, back, upper, lower));
            lines.AddRange(NothingOver(name, back));

            // With ⌘ held, only the dragged window is resized.
            before = PlacesNow();
            upperRoom = before[upper].Height - upper.MinHeight;
            if (upperRoom >= 30)
            {
                name = $"{label}: the {NameFor(upper)}'s bottom edge dragged up on its own (⌘ held)";
                Doing(name);
                await snapper.DragEdgeForCheckAsync(upper, null, EdgeSide.Bottom, 0, -Math.Min(48, upperRoom), alone: true);
                await Task.Delay(TimeSpan.FromMilliseconds(1500));
                after = PlacesNow();
                lines.Add($"{(before[upper].Bottom - after[upper].Bottom > 20 && Near(after[lower], before[lower], 2, 2) ? "ok" : "MISMATCH")} {name}: "
                    + $"its bottom went from {before[upper].Bottom:0} to {after[upper].Bottom:0}, and the {NameFor(lower)} is at {Describe(after[lower])} (it was at {Describe(before[lower])})");
                lines.AddRange(OthersStayed(name, before, after, upper));
                await snapper.DragEdgeForCheckAsync(upper, null, EdgeSide.Bottom, 0, before[upper].Bottom - after[upper].Bottom, alone: true);
                await Task.Delay(TimeSpan.FromMilliseconds(1500));
            }
        }

        main.ArrangeAll();
        await Task.Delay(TimeSpan.FromSeconds(2));

        // ---- The player's side edge, with windows beside its column (the first recording) ----
        places = PlacesNow();
        var column = new Window?[] { main, equalizer, queue }.OfType<Window>().ToArray();
        var stacked = Touch(places[equalizer].Y, places[main].Bottom)
            && Touch(places[equalizer].X, places[main].X) && Touch(places[equalizer].Right, places[main].Right)
            && (queue is null || Touch(places[queue].Y, places[equalizer].Bottom)
                && Touch(places[queue].X, places[main].X) && Touch(places[queue].Right, places[main].Right));
        List<Window> Beside(Dictionary<Window, Rect> at, bool right) => at.Where(entry => !column.Contains(entry.Key)
            && column.Any(member => Touch(right ? entry.Value.X : entry.Value.Right, right ? at[member].Right : at[member].X) && Down(entry.Value, at[member])))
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
            Doing(name);
            var before = PlacesNow();
            await snapper.DragEdgeForCheckAsync(main, onRight ? EdgeSide.Right : EdgeSide.Left, null, onRight ? 64 : -64, 0);
            await Task.Delay(TimeSpan.FromMilliseconds(2500));
            var after = PlacesNow();
            var grew = after[main].Width - before[main].Width;
            lines.Add($"{name}: {DescribeAll(after)}");
            lines.Add($"{(grew > 20 ? "ok" : "MISMATCH")} {name}: the player went from {before[main].Width:0} to {after[main].Width:0} wide");
            double Edge(Rect place) => onRight ? place.Right : place.X;
            double Facing(Rect place) => onRight ? place.X : place.Right;
            foreach (var under in column.Skip(1))
            {
                lines.Add($"{(Touch(Edge(after[under]), Edge(after[main])) && Touch(after[under].Width, after[main].Width) ? "ok" : "MISMATCH")} {name}: "
                    + $"the {NameFor(under)} is at {Describe(after[under])}, the player at {Describe(after[main])}");
            }

            foreach (var window in beside)
            {
                lines.Add($"{(Touch(Facing(after[window]), Edge(after[main])) ? "ok" : "MISMATCH")} {name}: the {NameFor(window)} gave way, "
                    + $"its {(onRight ? "left" : "right")} edge from {Facing(before[window]):0} to {Facing(after[window]):0} (the player's {side} edge is at {Edge(after[main]):0})");
            }

            lines.AddRange(NothingOver(name, after));
            if (roomy)
            {
                lines.AddRange(CheckFlush(main, name));
            }

            name = $"{label}: the player's {side} edge dragged back";
            Doing(name);
            await snapper.DragEdgeForCheckAsync(main, onRight ? EdgeSide.Right : EdgeSide.Left, null, onRight ? -grew : grew, 0);
            await Task.Delay(TimeSpan.FromMilliseconds(2500));
            var back = PlacesNow();
            lines.Add($"{name}: {DescribeAll(back)}");
            lines.Add($"{(Math.Abs(back[main].Width - before[main].Width) <= 4 ? "ok" : "MISMATCH")} {name}: the player is {back[main].Width:0} wide again (it began {before[main].Width:0})");
            foreach (var window in beside)
            {
                lines.Add($"{(Touch(Facing(back[window]), Edge(back[main])) ? "ok" : "MISMATCH")} {name}: the {NameFor(window)} came back with it, "
                    + $"its {(onRight ? "left" : "right")} edge at {Facing(back[window]):0} (the player's {side} edge is at {Edge(back[main]):0})");
            }

            lines.AddRange(NothingOver(name, back));
            if (roomy)
            {
                lines.AddRange(CheckFlush(main, name));
            }

            // Towards a locked window beside the column: the player can't grow over it, so the drag leaves it as it
            // was, and it stays that size once the drag is over (on a Mac, where the mouse takes the edge on and it's
            // brought back at the end, it was put back to where the mouse let go).
            var wall = beside[0];
            WindowLocks.SetLocked(wall, true);
            try
            {
                name = $"{label}: the player's {side} edge dragged towards the {NameFor(wall)}, locked";
                Doing(name);
                before = PlacesNow();
                await snapper.DragEdgeForCheckAsync(main, onRight ? EdgeSide.Right : EdgeSide.Left, null, onRight ? 64 : -64, 0);
                await Task.Delay(TimeSpan.FromMilliseconds(2500));
                after = PlacesNow();
                lines.Add($"{name}: {DescribeAll(after)}");
                lines.Add($"{(Math.Abs(after[main].Width - before[main].Width) <= 4 && Near(after[wall], before[wall], 2, 2) ? "ok" : "MISMATCH")} {name}: "
                    + $"the player is {after[main].Width:0} wide (it began {before[main].Width:0}), and the {NameFor(wall)} at {Describe(after[wall])} (it was at {Describe(before[wall])})");
                lines.AddRange(NothingOver(name, after));
            }
            finally
            {
                WindowLocks.SetLocked(wall, false);
            }
        }

        main.NormalPlayerSize();
        main.ArrangeAll();
        await Task.Delay(TimeSpan.FromSeconds(2));

        // ---- The queue's corner, towards the equalizer over it and the windows beside it ----
        if (queue is not null)
        {
            var name = $"{label}: the queue's top {(onRight ? "right" : "left")} corner dragged up and out";
            Doing(name);
            var before = PlacesNow();
            await snapper.DragEdgeForCheckAsync(queue, onRight ? EdgeSide.Right : EdgeSide.Left, EdgeSide.Top, onRight ? 56 : -56, -56);
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var after = PlacesNow();
            lines.Add($"{name}: {DescribeAll(after)}");
            lines.Add($"{(Near(after[equalizer], before[equalizer], 2, 2) && Near(after[main], before[main], 2, 2) && Touch(after[queue].Y, after[equalizer].Bottom) ? "ok" : "MISMATCH")} {name}: "
                + $"the equalizer is at {Describe(after[equalizer])} (it was at {Describe(before[equalizer])}), and the queue's top at {after[queue].Y:0}");
            lines.AddRange(NothingOver(name, after));
        }

        main.ArrangeAll();
        await Task.Delay(TimeSpan.FromSeconds(2));

        // ---- The queue pulled off its place and dropped (the second recording) ----
        places = PlacesNow();
        if (queue is null)
        {
            lines.Add($"ok {label}: with no room for the queue under the equalizer on a screen of {Describe(screen)}, it isn't dragged or dropped");
        }
        else if (!Touch(places[queue].Y, places[equalizer].Bottom) || !Across(places[queue], places[equalizer]))
        {
            lines.Add($"MISMATCH {label}: the queue isn't under the equalizer, so it can't be dropped back there");
        }
        else
        {
            var name = $"{label}: the queue dragged 9 across and 11 down by its title bar, and dropped";
            Doing(name);
            var home = places[queue];
            await snapper.DragForCheckAsync(queue, 9, 11);
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            var now = Placement.BoundsOf(queue);
            lines.Add($"{(Near(now, home, 1.5, 1.5) ? "ok" : "MISMATCH")} {name}: it's at {Describe(now)} (it was at {Describe(home)})");

            // Left a few points off and a few narrower (as a drop used to leave it), the next nudge puts it right.
            name = $"{label}: the queue, 6 under the equalizer and 6 narrower, nudged";
            Doing(name);
            main.PutAside(queue, home.X + 3, home.Y + 6, home.Width - 6, home.Height - 6);
            await Task.Delay(TimeSpan.FromSeconds(1));
            await snapper.DragForCheckAsync(queue, 2, 2);
            await Task.Delay(TimeSpan.FromMilliseconds(1500));
            now = Placement.BoundsOf(queue);
            var over = Placement.BoundsOf(equalizer);
            lines.Add($"{(Math.Abs(now.Y - over.Bottom) <= 1.5 && Math.Abs(now.X - over.X) <= 1.5 && Math.Abs(now.Right - over.Right) <= 1.5 ? "ok" : "MISMATCH")} {name}: "
                + $"it's at {Describe(now)}, the equalizer at {Describe(over)}");
            lines.AddRange(NothingOver(name, PlacesNow()));
        }

        // The windows that were open before, back together round the player, for the checks after this one.
        foreach (var kind in toggled)
        {
            main.ToggleWindowOf(kind);
        }

        await Task.Delay(TimeSpan.FromSeconds(1));
        main.RememberPlaces(byHand: null);
        main.ArrangeAll();
        await Task.Delay(TimeSpan.FromSeconds(2));
        return lines;
    }
}

public partial class MainWindow
{
    /// <summary>For the layout check: the snapper, to drag edges and windows as the mouse does.</summary>
    internal WindowSnapper EdgeSnapper => _snapper;
}
