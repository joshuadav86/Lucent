using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using Lucent.Diagnostics;

namespace Lucent;

/// <summary>
/// Starts the crash reporter (Lucent.Core's <see cref="CrashReporter"/>) with what it needs from Windows: the
/// version, graphics card, errors.log, and the crashes Windows recorded in its Application event log that
/// .NET never saw, such as one inside a graphics driver.
/// </summary>
public static class CrashReports
{
    // Windows writes its own entry about a crash a moment after .NET's, once it has finished looking at it.
    private static readonly TimeSpan SameCrash = TimeSpan.FromMinutes(1);

    public static void Start() => CrashReporter.Start(new CrashReportHost
    {
        Platform = "Windows",
        Version = AppInfo.Version,
        SystemVersion = () => AppInfo.WindowsVersion,
        GraphicsCards = () => AppInfo.GraphicsCards,
        RecentErrors = ErrorLog.ReadTail,
        FindSystemCrashes = FindSystemCrashes,
    });

    /// <summary>
    /// Windows Error Reporting's "Application Error" (1000) entries for Lucent.exe: the faulting module and
    /// exception code. And .NET's own (1026), for what can't be caught, like a stack overflow. A crash in
    /// native code gets both, .NET's first, and they become one report: only Windows's says which module it was.
    /// </summary>
    private static IEnumerable<CrashReport> FindSystemCrashes(DateTime since)
    {
        var reports = new List<CrashReport>();
        try
        {
            var query = new EventLogQuery("Application", PathType.LogName,
                "*[System[(Provider[@Name='Application Error'] and EventID=1000 or Provider[@Name='.NET Runtime'] and EventID=1026)" +
                $" and TimeCreated[@SystemTime>='{since.ToUniversalTime():yyyy-MM-ddTHH:mm:ss.fffZ}']]]");
            using var reader = new EventLogReader(query);
            CrashReport? fromDotNet = null;
            for (var record = reader.ReadEvent(); record is not null && reports.Count < 10; record = reader.ReadEvent())
            {
                using (record)
                {
                    var report = record.Id == 1000 ? FromApplicationError(record) : FromDotNetRuntime(record);
                    if (report is null)
                    {
                        continue;
                    }

                    report.Time = record.TimeCreated?.ToUniversalTime() ?? DateTime.UtcNow;
                    if (record.Id == 1000 && fromDotNet is not null && report.Time - fromDotNet.Time < SameCrash)
                    {
                        report.SystemLog = fromDotNet.SystemLog;
                        reports.Remove(fromDotNet);
                    }

                    fromDotNet = record.Id == 1000 ? null : report;
                    reports.Add(report);
                }
            }
        }
        catch (Exception)
        {
            // An event log that can't be read just means only .NET's own crashes are reported.
        }

        return reports;
    }

    private static CrashReport? FromApplicationError(EventRecord record)
    {
        // Faulting application name, version, time stamp; module name, version, time stamp; exception code;
        // offset; process id; process start time.
        var values = record.Properties.Select(property => property.Value?.ToString() ?? string.Empty).ToList();
        if (values.Count < 8 || !values[0].Equals("Lucent.exe", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var module = values[3];
        var code = ExceptionCode(values[6]);
        return new CrashReport
        {
            Kind = "Native crash",
            Version = values[1],
            Uptime = values.Count > 9 && record.TimeCreated is { } crashed ? SecondsRunning(record.Properties[9].Value, crashed) : 0,
            Exceptions =
            {
                new CrashException
                {
                    Type = code,
                    Message = $"{Describe(code)} in {module} {values[4]}".Trim(),
                    Frames = { new CrashFrame { Function = $"{module}+{values[7]}", Module = module } },
                },
            },
        };
    }

    private static CrashReport? FromDotNetRuntime(EventRecord record)
    {
        var text = record.Properties.FirstOrDefault()?.Value?.ToString() ?? string.Empty;
        if (!text.Contains("Lucent.exe", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var description = text.Split('\n').FirstOrDefault(line => line.StartsWith("Description:", StringComparison.Ordinal))?
            ["Description:".Length..].Trim() ?? "The .NET runtime stopped Lucent.";
        return new CrashReport
        {
            Kind = ".NET runtime",
            Exceptions = { new CrashException { Type = ".NET Runtime", Message = CrashReportScrubber.Scrub(description) } },
            SystemLog = CrashReportScrubber.Scrub(text),
        };
    }

    /// <summary>
    /// The exception code as "0xc0000409". Windows writes it as hex without the "0x" ("c0000409"), or as a
    /// plain number; eight hex digits or fewer, even all digits ("80000003"), are hex.
    /// </summary>
    private static string ExceptionCode(string text)
    {
        var hex = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text;
        return uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code) ? $"0x{code:x8}"
            : uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out code) ? $"0x{code:x8}"
            : text;
    }

    /// <summary>
    /// How long Lucent had run when it crashed, from the event's "Faulting application start time" (a Windows
    /// file time: hex text, or a number on newer versions of Windows), or 0 when that can't be read.
    /// </summary>
    private static double SecondsRunning(object? startTime, DateTime crashed)
    {
        long fileTime;
        if (startTime is ulong number)
        {
            fileTime = (long)number;
        }
        else
        {
            var text = startTime?.ToString() ?? string.Empty;
            var hex = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text;
            _ = long.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out fileTime);
        }

        if (fileTime <= 0)
        {
            return 0;
        }

        try
        {
            var seconds = (crashed.ToUniversalTime() - DateTime.FromFileTimeUtc(fileTime)).TotalSeconds;
            return seconds is >= 0 and < 60 * 60 * 24 * 365 ? seconds : 0;
        }
        catch (ArgumentOutOfRangeException)
        {
            return 0;
        }
    }

    /// <summary>The common exception codes, in words.</summary>
    private static string Describe(string code) => code.ToLowerInvariant() switch
    {
        "0xc0000005" => "Access violation",
        "0xc00000fd" => "Stack overflow",
        "0xc0000409" => "Stack buffer overrun or fail-fast",
        "0xc0000374" => "Heap corruption",
        "0xe0434352" => ".NET exception",
        "0x80000003" => "Breakpoint",
        "0xc000001d" => "Illegal instruction",
        _ => "Crash",
    };
}
