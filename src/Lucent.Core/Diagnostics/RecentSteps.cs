using System.IO;
using System.Text;
using Lucent.Settings;

namespace Lucent.Diagnostics;

/// <summary>
/// The last few things Lucent did (the visual it showed, the kind of file it played, full screen on or off), so
/// a crash report says what was going on even when the crash left no stack, as one inside Windows or a driver
/// does. Kept in "Crash reports\steps.txt" so the steps survive the crash, and read back on the next start.
/// Only kept while crash reports are on. No file names or paths go in: a step names a kind of file, not the file.
/// </summary>
public static class RecentSteps
{
    // Enough to see what led up to a crash; a short file, rewritten only on the steps worth knowing.
    private const int Limit = 20;

    private static readonly object Gate = new();
    private static readonly List<string> Steps = new();
    private static bool _started;

    private static string FilePath => Path.Combine(AppDataFolder.Path, "Crash reports", "steps.txt");

    /// <summary>The steps the run before this one took, for a crash the operating system recorded in it.</summary>
    public static string LastRun { get; private set; } = string.Empty;

    /// <summary>The steps this run has taken so far.</summary>
    public static string ThisRun
    {
        get
        {
            lock (Gate)
            {
                return string.Join('\n', Steps);
            }
        }
    }

    /// <summary>Keeps the last run's steps aside and starts this run's. Called by <see cref="CrashReporter.Start"/>.</summary>
    internal static void Start()
    {
        lock (Gate)
        {
            if (_started)
            {
                return;
            }

            _started = true;
            try
            {
                LastRun = File.Exists(FilePath) ? File.ReadAllText(FilePath, Encoding.UTF8).Trim() : string.Empty;
            }
            catch (Exception)
            {
                LastRun = string.Empty;
            }
        }

        Note("Lucent started");
    }

    /// <summary>Notes a step, such as "Visual: Lotus Bloom". Does nothing while crash reports are off.</summary>
    public static void Note(string step)
    {
        if (!_started || !CrashReporter.Enabled)
        {
            return;
        }

        try
        {
            lock (Gate)
            {
                Steps.Add($"{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}Z {step}");
                if (Steps.Count > Limit)
                {
                    Steps.RemoveRange(0, Steps.Count - Limit);
                }

                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, string.Join('\n', Steps), Encoding.UTF8);
            }
        }
        catch (Exception)
        {
            // Keeping track of steps must never get in the way of taking them.
        }
    }

    /// <summary>The kind of file at <paramref name="path"/>, by its extension ("FLAC file"), never its name.</summary>
    public static string KindOfFile(string path)
    {
        var extension = Path.GetExtension(path).TrimStart('.');
        return extension.Length is > 0 and <= 8 && extension.All(char.IsLetterOrDigit)
            ? $"{extension.ToUpperInvariant()} file"
            : "file";
    }
}
