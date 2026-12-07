using Lucent.Layout;
using Lucent.Mac.Windows;

namespace Lucent.Mac;

/// <summary>
/// Part of the layout check: the two lines that touch the player in a single window, which once wouldn't drag (2026-12-07,
/// Joshua's single window full screen with the library right under the player and the visuals beside them). The line
/// beside the player's column, dragged out, makes every panel in the column that much wider and the panels beside it that
/// much narrower, moves nothing else, and leaves no gap across the player's rows. The line under the player, dragged down,
/// makes the player bigger, with every panel still laid out inside the window and none over another. Back from filling
/// the screen with the player bigger, the window still shows every panel and is wholly on its screen. Single window is
/// then switched off from there (CheckLeavingFilledAsync), the player's column its own width again. The Windows app checks the same.
/// </summary>
internal static partial class LayoutCheck
{
    private static async Task<List<string>> CheckPlayerLinesAsync(MainWindow main, string label)
    {
        Doing($"{label}: dragging the lines beside and under the player");
        var lines = new List<string>();
        var before = main.LaidOutPanels.ToDictionary(entry => entry.Key, entry => entry.Value);
        if (!before.TryGetValue("Player", out var player))
        {
            lines.Add($"MISMATCH {label}: the player isn't a panel: {DescribePanels(before)}");
            return lines;
        }

        if (main.WidenPlayerColumn(120) is not { } widened)
        {
            // Only a column with panels both sides of it, which carry it along between them instead, has no such line, or
            // one that stops short of the panels beside it, where wider would only open more of the gap under it.
            var between = before.Values.Any(place => place.Right <= player.Left + 1) && before.Values.Any(place => place.Left >= player.Right - 1);
            var ends = SingleWindowLayout.Under(before, "Player").Select(key => before[key].Bottom).Append(player.Bottom).Max();
            var stopsShort = ends < before.Values.Max(place => place.Bottom) - 2;
            lines.Add($"{(between || stopsShort ? "ok" : "MISMATCH")} {label}: there's no line to drag out beside the player's column, which " +
                $"{(between ? "has panels both sides of it" : stopsShort ? "stops short of the panels beside it" : "has panels on one side at most and reaches as far down as they do")}: " +
                $"{DescribePanels(before)}");
        }
        else
        {
            await Task.Delay(TimeSpan.FromSeconds(1));
            var after = main.LaidOutPanels.ToDictionary(entry => entry.Key, entry => entry.Value);
            var by = Math.Abs(widened.Moved);
            lines.Add($"{(by > 1 ? "ok" : "MISMATCH")} {label}: the line between {string.Join("+", widened.Column)} and {string.Join("+", widened.Beside)} " +
                $"moved {by:0}, making the player's column wider: {DescribePanels(after)}");
            foreach (var (key, place) in before)
            {
                var expected = widened.Column.Contains(key) ? place with { Left = place.Left + Math.Min(0, widened.Moved), Width = place.Width + by }
                    : widened.Beside.Contains(key) ? place with { Left = place.Left + Math.Max(0, widened.Moved), Width = place.Width - by }
                    : place;
                var now = after.GetValueOrDefault(key);
                var same = Math.Abs(now.Left - expected.Left) <= 1 && Math.Abs(now.Top - expected.Top) <= 1
                    && Math.Abs(now.Width - expected.Width) <= 1 && Math.Abs(now.Height - expected.Height) <= 1;
                lines.Add($"{(same ? "ok" : "MISMATCH")} {label}: the {key} panel is at {DescribePanel(now)}, " +
                    $"{(widened.Column.Contains(key) ? "wider" : widened.Beside.Contains(key) ? "narrower" : "left")} from {DescribePanel(place)}");
            }

            var (across, _, width) = main.PanelWidths();
            lines.Add($"{(Math.Abs(across - width) <= 1 ? "ok" : "MISMATCH")} {label}: the panels across the player's rows fill {across:0} of the single window's {width:0}");
        }

        var widenedPanels = main.LaidOutPanels.ToDictionary(entry => entry.Key, entry => entry.Value);
        var under = SingleWindowLayout.Under(widenedPanels, "Player");
        if (main.SizePlayerByLine(1.25) is not { } sized)
        {
            lines.Add($"{(under.Count == 0 ? "ok" : "MISMATCH")} {label}: there's no line to drag under the player, with " +
                $"{(under.Count == 0 ? "nothing" : string.Join(" and ", under))} under it: {DescribePanels(widenedPanels)}");
            return lines;
        }

        await Task.Delay(TimeSpan.FromSeconds(1.5));
        var grown = main.LaidOutPanels.ToDictionary(entry => entry.Key, entry => entry.Value);
        var body = main.SingleWindowBody;
        var times = sized.To / sized.From;
        // A body with room to spare for it (a full HD screen at 100%) must let the player grow; a small one may have none.
        var roomy = body.Width >= 1400 && body.Height >= 900;
        lines.Add($"{(times > 1.005 || !roomy ? "ok" : "MISMATCH")} {label}: the line under the player (over the {string.Join(" and ", under)}) made it " +
            $"{times:0.00} times its size, from {sized.From:0.00} to {sized.To:0.00}, in a body {body.Width:0} x {body.Height:0}: {DescribePanels(grown)}");
        var (was, now2) = (widenedPanels["Player"], grown.GetValueOrDefault("Player"));
        var scaled = Math.Abs(now2.Height - was.Height * times) <= 3 && now2.Width >= was.Width - 1;
        lines.Add($"{(scaled ? "ok" : "MISMATCH")} {label}: the Player panel is at {DescribePanel(now2)}, {times:0.00} times as tall as at {DescribePanel(was)}");
        var problems = widenedPanels.Keys.Where(key => !grown.ContainsKey(key)).Select(key => $"the {key} panel went out of sight").ToList();
        problems.AddRange(grown.Where(entry => !entry.Value.IsInside(body)).Select(entry => $"the {entry.Key} panel at {DescribePanel(entry.Value)} is outside the body"));
        var keys = grown.Keys.ToList();
        for (var i = 0; i < keys.Count; i++)
        {
            for (var j = i + 1; j < keys.Count; j++)
            {
                if (grown[keys[i]].Overlaps(grown[keys[j]]))
                {
                    problems.Add($"the {keys[i]} and {keys[j]} panels overlap");
                }
            }
        }

        if (!SingleWindowLayout.Under(grown, "Player").SequenceEqual(under))
        {
            problems.Add($"the panels under the player changed from {string.Join("+", under)} to {string.Join("+", SingleWindowLayout.Under(grown, "Player"))}");
        }

        lines.Add(problems.Count == 0
            ? $"ok {label}: with the player bigger, every panel is still laid out inside the window, none over another, the same ones under the player"
            : $"MISMATCH {label}: with the player bigger, {string.Join("; ", problems)}");
        return lines;
    }

    /// <summary>
    /// The single window back from filling the screen after the player was made bigger there: the size it had before (as
    /// small as it went) doesn't fit the panels any more, so it grows to (as it does when a panel opens), and it's still
    /// wholly on its screen with every panel that was shown still shown, inside it, and none over another.
    /// </summary>
    private static async Task<List<string>> CheckBackFromFillAsync(MainWindow main, string label)
    {
        Doing($"{label}: back from filling the screen");
        var lines = new List<string>();
        var filled = main.LaidOutPanels.Keys.ToList();
        main.ToggleLucentFullScreen();
        await Task.Delay(TimeSpan.FromSeconds(2));
        var back = main.LaidOutPanels.ToDictionary(entry => entry.Key, entry => entry.Value);
        var (body, frame, screen) = (main.SingleWindowBody, Placement.BoundsOf(main), Placement.WorkArea(main));
        var problems = filled.Where(key => !back.ContainsKey(key)).Select(key => $"the {key} panel went out of sight").ToList();
        problems.AddRange(back.Where(entry => !entry.Value.IsInside(body)).Select(entry => $"the {entry.Key} panel at {DescribePanel(entry.Value)} is outside the body"));
        var keys = back.Keys.ToList();
        for (var i = 0; i < keys.Count; i++)
        {
            for (var j = i + 1; j < keys.Count; j++)
            {
                if (back[keys[i]].Overlaps(back[keys[j]]))
                {
                    problems.Add($"the {keys[i]} and {keys[j]} panels overlap");
                }
            }
        }

        if (frame.X < screen.X - 4 || frame.Y < screen.Y - 4 || frame.Right > screen.Right + 4 || frame.Bottom > screen.Bottom + 4)
        {
            problems.Add($"the window at {Describe(frame)} isn't wholly on the screen, {Describe(screen)}");
        }

        lines.Add(problems.Count == 0
            ? $"ok {label}: back from filling the screen, the window at {Describe(frame)} still shows every panel, inside it and none over another: {DescribePanels(back)}"
            : $"MISMATCH {label}: back from filling the screen, {string.Join("; ", problems)}: the window at {Describe(frame)}, body {body.Width:0} x {body.Height:0}, {DescribePanels(back)}");
        return lines;
    }
}
