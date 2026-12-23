namespace Lucent.Settings;

/// <summary>A built-in visual a change took out, and the one in its place, or null if nothing took it.</summary>
public sealed record ReplacedVisual(string Old, string? New)
{
    public override string ToString() => New is null
        ? $"The {Old} visual is taken out"
        : $"The {Old} visual is replaced by {New}";
}

/// <summary>
/// Words an update's what's new. Each change shows its pull request's title, and any visual it took out is
/// named along with what replaced it, from the list each release carries (replaced-visuals.txt, made by
/// tools/ci/replaced-visuals.sh): a title like "Sixteen new visuals take the place of weaker ones" can't say.
/// </summary>
public static class UpdateNotes
{
    /// <summary>The list on a release: "commit, old name, new name" a line, with tabs between. Skips lines it can't read.</summary>
    public static ILookup<string, ReplacedVisual> ReadReplacedVisuals(string? list) => (list ?? "")
        .Split('\n', StringSplitOptions.RemoveEmptyEntries)
        .Select(line => line.TrimEnd('\r').Split('\t'))
        .Where(parts => parts.Length == 3 && parts[0].Length > 0 && parts[1].Length > 0)
        .ToLookup(parts => parts[0], parts => new ReplacedVisual(parts[1], parts[2].Length > 0 ? parts[2] : null),
            StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// What to show for a change: its title, then a line for each replaced visual the title doesn't already
    /// spell out. A title that says only "B replaces A" doesn't say they're visuals, so it's reworded.
    /// </summary>
    public static string Describe(string title, IEnumerable<ReplacedVisual> replaced)
    {
        var all = replaced.ToList();
        if (all is [{ New: { } } only]
            && (title == $"{only.New} replaces {only.Old}" || title == $"{only.New} takes the place of {only.Old}"))
        {
            return only.ToString();
        }

        var unsaid = all.Where(visual => !Says(title, visual)).ToList();
        return unsaid.Count == 0 ? title : title + ":" + string.Concat(unsaid.Select(visual => $"\n    {visual}"));
    }

    private static bool Says(string title, ReplacedVisual visual) =>
        title.Contains("visual", StringComparison.OrdinalIgnoreCase)
        && title.Contains(visual.Old, StringComparison.OrdinalIgnoreCase)
        && (visual.New is null || title.Contains(visual.New, StringComparison.OrdinalIgnoreCase));
}
