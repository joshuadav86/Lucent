namespace Lucent.Settings;

/// <summary>
/// Checks that an update's what's new names each visual that was replaced and what replaced it
/// (<see cref="UpdateNotes"/>). Both apps run it in their self-tests.
/// </summary>
public static class UpdateNotesSelfTest
{
    /// <summary>Runs the checks, reporting each through <paramref name="log"/>. Returns how many failed.</summary>
    public static int Run(Action<string> log)
    {
        var replaced = UpdateNotes.ReadReplacedVisuals(
            "aaa\tPlumage\tTiddlywinks\r\nbbb\tEnamel\tSunward\nbbb\tSmoke Rings\tIndia Ink\nccc\tCornell Box\t\nnot a line\n");
        (string Commit, string Title, string Expected)[] cases =
        [
            ("aaa", "Tiddlywinks replaces Plumage", "The Plumage visual is replaced by Tiddlywinks"),
            ("AAA", "Tiddlywinks takes the place of Plumage", "The Plumage visual is replaced by Tiddlywinks"),
            ("aaa", "The Plumage visual is replaced by Tiddlywinks, boxes that keep splitting",
                "The Plumage visual is replaced by Tiddlywinks, boxes that keep splitting"),
            ("bbb", "Seven new visuals take the place of others",
                "Seven new visuals take the place of others:\n    The Enamel visual is replaced by Sunward\n    The Smoke Rings visual is replaced by India Ink"),
            ("ccc", "Fewer still lifes", "Fewer still lifes:\n    The Cornell Box visual is taken out"),
            ("ddd", "The queue can be searched", "The queue can be searched"),
        ];

        var failures = 0;
        foreach (var (commit, title, expected) in cases)
        {
            var shown = UpdateNotes.Describe(title, replaced[commit]);
            if (shown != expected)
            {
                failures++;
                log($"What's new: \"{title}\" shows as \"{shown}\", not \"{expected}\"");
            }
        }

        if (UpdateNotes.ReadReplacedVisuals(null).Count != 0)
        {
            failures++;
            log("What's new: a release without a list of replaced visuals should have none");
        }

        log(failures == 0 ? "What's new names the visuals an update replaces: OK" : $"What's new: {failures} checks failed");
        return failures;
    }
}
