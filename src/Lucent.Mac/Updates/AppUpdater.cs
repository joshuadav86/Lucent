using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Lucent.Settings;
using Velopack;
using Velopack.Sources;

namespace Lucent.Mac.Updates;

/// <summary>
/// Keeps an installed Lucent up to date from its releases on GitHub: the newest stable release (a
/// "Lucent 1.0" and so on), or, for people who choose every build, the "Latest build" release that
/// each change to main replaces. Until there's a stable release, everyone follows the latest build.
/// It checks shortly after startup and then every four hours while Lucent runs, downloads a newer build in
/// the background, and installs it when Lucent closes, or straight away with a restart if asked. With
/// <see cref="InstallAutomatically"/> off it only installs with that restart. Options
/// can also check on demand with <see cref="CheckNowAsync"/>. The Mac builds are
/// their own Velopack channels (osx-arm64 and osx-x64, set when CI packs them), so each Mac gets the
/// build for its own chip. Lucent.app from the plain zip isn't installed and never updates.
/// </summary>
public sealed partial class AppUpdater
{
    // The repository kept its old name when the app became Lucent. GitHub redirects the old name if the
    // repository is ever renamed, so this can stay as it is.
    private const string RepositoryUrl = "https://github.com/joshuadav86/Lucid";

    // GitHub answers this with the newest release that isn't a pre-release, or "not found" if there's none.
    private const string StableReleaseUrl = "https://api.github.com/repos/joshuadav86/Lucid/releases/latest";

    // The "Latest build" release, which names the commit it was built from.
    private const string EveryBuildReleaseUrl = "https://api.github.com/repos/joshuadav86/Lucid/releases/tags/latest";

    // The changes between two commits.
    private const string CompareUrl = "https://api.github.com/repos/joshuadav86/Lucid/compare/";

    // Files on each release (build.yml makes them): the commit this Mac's build was made from, and lists of
    // the changes to main that weren't to this app (only the website, or only the Windows app), left out
    // of what's new. Downloading a release's file doesn't count against GitHub's API limit.
    private static readonly string BuildCommitFile =
        $"commit-osx-{(RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64")}.txt";
    private static readonly string[] OtherChangesFiles = ["website-changes.txt", "windows-changes.txt"];

    // Also on each release: the visuals each change took out and what replaced them, so what's new can name them.
    private const string ReplacedVisualsFile = "replaced-visuals.txt";

    // Stable releases only, and every release: the "Latest build" release is a pre-release, so
    // following it means including pre-releases. Velopack never moves to an older version, so someone
    // who goes back to stable from a newer build stays on it until a stable release passes it.
    private readonly UpdateManager _stable = new(new GithubSource(RepositoryUrl, accessToken: null, prerelease: false));
    private readonly UpdateManager _everyBuild = new(new GithubSource(RepositoryUrl, accessToken: null, prerelease: true));
    private static readonly HttpClient Http = CreateHttpClient();
    private UpdateManager? _downloadedWith;
    private VelopackAsset? _downloaded;

    // Where the downloaded build was made from (a commit or a release's tag), for what's new in it.
    private string? _downloadedFrom;
    private string? _downloadedRelease;
    private (string From, IReadOnlyList<string> Changes)? _whatsNew;
    private bool _applying;

    // The regular check and one asked for in Options take turns, so they don't download the same build twice.
    private readonly SemaphoreSlim _checking = new(1, 1);

    /// <summary>Follow every build on main rather than stable releases only.</summary>
    public bool EveryBuild { get; set; }

    /// <summary>Install a downloaded build when Lucent closes. Off, only a restart asked for installs it.</summary>
    public bool InstallAutomatically { get; set; } = true;

    // Every four hours rather than every hour: until 1.0 everyone follows every build, and on a busy night
    // of merges an hourly check brought the UPDATE button back each time. GitHub allows 60 unsigned
    // requests an hour from one address, and a check uses two or three.
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(4);

    // How long a download may go without getting any further before Lucent drops it and starts it again.
    // A connection to GitHub can go quiet without closing, and Velopack waits on it without limit: the
    // update never arrives, "Downloading…" stays up, and every later check queues behind it. There's one
    // window for each attempt, and they lengthen, so a slow connection still gets there: Velopack reports
    // only every three or four hundredths of a build (about 5 MB), and the first window has to cover
    // connecting as well.
    private static readonly TimeSpan[] StallWindows =
        [TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15)];

    /// <summary>
    /// Raised on a background thread once a newer build has downloaded and is ready to install. It's
    /// raised again if an even newer build arrives before that one is installed.
    /// </summary>
    public event Action<string>? UpdateReady;

    /// <summary>
    /// Raised on a background thread when a check asked for with <see cref="CheckNowAsync"/> finds a newer
    /// build and starts downloading it.
    /// </summary>
    public event Action<string>? Downloading;

    /// <summary>
    /// Raised on a background thread as that download goes: the version, and how far along it is, from
    /// 0 to 100. A download that had to start again goes back to 0.
    /// </summary>
    public event Action<string, int>? DownloadProgress;

    /// <summary>
    /// Raised on a background thread when the build that was ready to install is gone: a newer build's
    /// download failed, and Velopack clears out every other downloaded build when one does. A later
    /// check downloads the newest build afresh and raises <see cref="UpdateReady"/> again.
    /// </summary>
    public event Action? UpdateLost;

    /// <summary>False for Lucent run from the zip, which can't update itself.</summary>
    public bool IsInstalled => _stable.IsInstalled;

    /// <summary>The version that's downloaded and waiting to install, if there is one.</summary>
    public string? ReadyVersion => _downloaded?.Version.ToString();

    /// <summary>Checks for updates until Lucent closes. Returns at once if Lucent isn't installed.</summary>
    public async Task RunAsync()
    {
        if (!_stable.IsInstalled)
        {
            return;
        }

        // Let the first visuals compile before using the network and disk.
        await Task.Delay(TimeSpan.FromSeconds(20)).ConfigureAwait(false);
        while (!_applying)
        {
            await CheckOnceAsync().ConfigureAwait(false);
            await Task.Delay(CheckInterval).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// After switching between stable releases and every build: forgets a build already downloaded
    /// from the other one and checks again straight away.
    /// </summary>
    public void ChannelChanged()
    {
        if (_applying || !_stable.IsInstalled)
        {
            return;
        }

        _downloaded = null;
        _downloadedWith = null;
        _downloadedFrom = null;
        _downloadedRelease = null;
        _ = CheckOnceAsync();
    }

    /// <summary>
    /// Checks for a newer build now, as the regular check does, and downloads it if there is one. A
    /// download raises <see cref="UpdateReady"/> as usual.
    /// </summary>
    public async Task<UpdateCheckResult> CheckNowAsync()
    {
        if (!_stable.IsInstalled)
        {
            return new UpdateCheckResult(UpdateCheckOutcome.NotInstalled);
        }

        try
        {
            var ready = await CheckAndDownloadAsync(announceDownload: true).ConfigureAwait(false);
            return ready is null
                ? new UpdateCheckResult(UpdateCheckOutcome.UpToDate)
                : new UpdateCheckResult(UpdateCheckOutcome.Ready, ready);
        }
        catch (UpdateDownloadException ex)
        {
            ErrorLog.Write("Downloading an update", ex);
            return new UpdateCheckResult(UpdateCheckOutcome.DownloadFailed, ex.Version);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Checking for updates", ex);
            return new UpdateCheckResult(UpdateCheckOutcome.Failed);
        }
    }

    private async Task CheckOnceAsync()
    {
        try
        {
            await CheckAndDownloadAsync(announceDownload: false).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Offline, GitHub unreachable or mid-publish: try again at the next check.
        }
    }

    /// <summary>Returns the version that's downloaded and ready to install, or null if Lucent is up to date.</summary>
    private async Task<string?> CheckAndDownloadAsync(bool announceDownload)
    {
        await _checking.WaitAsync().ConfigureAwait(false);
        try
        {
            var manager = EveryBuild || !await HasStableReleaseAsync().ConfigureAwait(false) ? _everyBuild : _stable;
            var update = await manager.CheckForUpdatesAsync().ConfigureAwait(false);
            if (update is null || _applying || update.TargetFullRelease.Version == _downloaded?.Version)
            {
                return ReadyVersion;
            }

            var version = update.TargetFullRelease.Version.ToString();
            if (announceDownload)
            {
                Downloading?.Invoke(version);
            }

            await DownloadAsync(manager, update, announceDownload).ConfigureAwait(false);
            _downloaded = update.TargetFullRelease;
            _downloadedWith = manager;
            _downloadedFrom = await ReleaseSourceAsync(manager == _everyBuild).ConfigureAwait(false);
            _downloadedRelease = manager == _everyBuild ? "latest" : _downloadedFrom;
            UpdateReady?.Invoke(version);
            return version;
        }
        finally
        {
            _checking.Release();
        }
    }

    /// <summary>
    /// Downloads the update, starting it again if it stalls or the connection drops. With
    /// <paramref name="announce"/> it raises <see cref="DownloadProgress"/> as it goes. Throws
    /// <see cref="UpdateDownloadException"/> once every attempt has failed.
    /// </summary>
    private async Task DownloadAsync(UpdateManager manager, UpdateInfo update, bool announce)
    {
        var version = update.TargetFullRelease.Version.ToString();
        for (var attempt = 0; ; attempt++)
        {
            var window = StallWindows[attempt];
            using var stalled = new CancellationTokenSource(window);
            var reached = -1;
            try
            {
                await manager.DownloadUpdatesAsync(update, percent =>
                {
                    if (percent == reached)
                    {
                        return;
                    }

                    // It got further, so it hasn't stalled: the wait starts over. Once it's all here the
                    // wait ends, so the checks that follow can't be cut short. (On Windows, Velopack also
                    // leaves its own updater as it was if this was cancelled by the time it finishes.)
                    reached = percent;
                    try
                    {
                        stalled.CancelAfter(percent >= 100 ? Timeout.InfiniteTimeSpan : window);
                    }
                    catch (ObjectDisposedException)
                    {
                        // A last report after the download ended.
                    }

                    if (announce)
                    {
                        DownloadProgress?.Invoke(version, Math.Clamp(percent, 0, 100));
                    }
                }, stalled.Token).ConfigureAwait(false);
                return;
            }
            catch (Exception ex) when (attempt + 1 < StallWindows.Length && !_applying)
            {
                ForgetLostBuild();
                ErrorLog.Write("Downloading an update (it starts again)", ex);
            }
            catch (Exception ex)
            {
                ForgetLostBuild();
                throw new UpdateDownloadException(version, ex);
            }

            await Task.Delay(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            if (announce)
            {
                DownloadProgress?.Invoke(version, 0);
            }
        }
    }

    /// <summary>
    /// After a download fails: Velopack clears out every other downloaded build when one does, the build
    /// that was waiting to install included, so there's nothing ready any more and nothing to hand over
    /// when Lucent closes.
    /// </summary>
    private void ForgetLostBuild()
    {
        if (_downloaded is null)
        {
            return;
        }

        _downloaded = null;
        _downloadedWith = null;
        _downloadedFrom = null;
        _downloadedRelease = null;
        UpdateLost?.Invoke();
    }

    /// <summary>
    /// Hands the downloaded build to Velopack's updater (UpdateMac, inside Lucent.app), which waits for Lucent to exit, replaces the app with it
    /// and, if <paramref name="restart"/>, opens Lucent again. Does nothing if there's nothing to install,
    /// or when updates don't install automatically and no restart was asked for.
    /// </summary>
    public void InstallOnExit(bool restart)
    {
        if (_downloaded is null || _downloadedWith is null || _applying || (!restart && !InstallAutomatically))
        {
            return;
        }

        try
        {
            // The .pkg installs Lucent.app owned by root, so the first update after it needs an
            // administrator's password. Quietly (silent), Velopack can't ask for it: the install fails and a
            // restart opens the old build again, which made Restart and install look like it did nothing.
            // Asked for, it may ask. On close it stays quiet, and the next start asks instead. Once an update
            // has gone in this way, Lucent.app is the person's own and later updates need no password.
            _downloadedWith.WaitExitThenApplyUpdates(_downloaded, silent: !restart, restart: restart);
            _applying = true;
        }
        catch (Exception ex)
        {
            // The update stays downloaded; Velopack installs it the next time Lucent starts (unless
            // updates don't install automatically, when it waits to be asked again).
            ErrorLog.Write("Installing the update", ex);
        }
    }

    /// <summary>
    /// What's new in the downloaded build since this one: the title of each change merged in between
    /// and the visuals it replaced (<see cref="UpdateNotes"/>), newest first, leaving out changes only to
    /// the website or to the other platform's app. Empty when there's nothing downloaded, or GitHub can't say.
    /// </summary>
    public async Task<IReadOnlyList<string>> WhatsNewAsync()
    {
        if (_downloadedFrom is not { } from || AppInfo.Commit is not { } commit)
        {
            return [];
        }

        if (_whatsNew is { } known && known.From == from)
        {
            return known.Changes;
        }

        try
        {
            using var response = await Http.GetAsync(CompareUrl + commit + "..." + from).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
            var notThisApp = await OtherChangesAsync(_downloadedRelease).ConfigureAwait(false);
            var replaced = UpdateNotes.ReadReplacedVisuals(_downloadedRelease is { } release
                ? await ReleaseFileAsync(release, ReplacedVisualsFile).ConfigureAwait(false)
                : null);
            var changes = json.RootElement.GetProperty("commits").EnumerateArray()
                .Select(entry => (Commit: entry.GetProperty("sha").GetString() ?? "",
                    Title: ChangeTitle(entry.GetProperty("commit").GetProperty("message").GetString() ?? "")))
                .Where(change => change.Title is not null && !notThisApp.Contains(change.Commit))
                .Select(change => UpdateNotes.Describe(change.Title!, replaced[change.Commit]))
                .Reverse()
                .Distinct()
                .ToList();
            _whatsNew = (from, changes);
            return changes;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Finding what's new in an update", ex);
            return [];
        }
    }

    /// <summary>
    /// The commits of changes that weren't to this app, from the release's lists. Empty if the
    /// release has none (builds from before they were added) or they can't be read; those changes show then.
    /// </summary>
    private static async Task<IReadOnlySet<string>> OtherChangesAsync(string? release)
    {
        var commits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (release is null)
        {
            return commits;
        }

        foreach (var file in OtherChangesFiles)
        {
            if (await ReleaseFileAsync(release, file).ConfigureAwait(false) is { } text)
            {
                commits.UnionWith(text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
            }
        }

        return commits;
    }

    /// <summary>A small text file on a release, or null if it isn't there or can't be read.</summary>
    private static async Task<string?> ReleaseFileAsync(string release, string file)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{RepositoryUrl}/releases/download/{Uri.EscapeDataString(release)}/{file}");
            request.Headers.Accept.ParseAdd("application/octet-stream");
            using var response = await Http.SendAsync(request).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// The title of a change merged into main, or null for any other commit: the commits inside a change
    /// say how, not what. Changes are squashed into one commit titled "Title (#12)"; older ones were merge
    /// commits ("Merge pull request #12 from …", a blank line, then the title).
    /// </summary>
    private static string? ChangeTitle(string message)
    {
        var lines = message.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0)
        {
            return null;
        }

        if (lines[0].StartsWith("Merge pull request #", StringComparison.Ordinal))
        {
            return lines.Length > 1 ? lines[1] : null;
        }

        var squashed = SquashedTitle().Match(lines[0]);
        return squashed.Success ? squashed.Groups[1].Value : null;
    }

    [GeneratedRegex(@"^(.+?) \(#\d+\)$")]
    private static partial Regex SquashedTitle();

    /// <summary>
    /// The commit this app's build on the "Latest build" release was made from, or the newest stable
    /// release's tag. A change only to the other platform's app doesn't rebuild this one, so the release
    /// says which commit each build is from; older releases only name the one they were made from. Null if
    /// GitHub can't say; what's new is left out then.
    /// </summary>
    private static async Task<string?> ReleaseSourceAsync(bool everyBuild)
    {
        if (everyBuild && await ReleaseFileAsync("latest", BuildCommitFile).ConfigureAwait(false) is { } built
            && built.Trim() is { Length: 40 } commit)
        {
            return commit;
        }

        try
        {
            using var response = await Http.GetAsync(everyBuild ? EveryBuildReleaseUrl : StableReleaseUrl).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
            return json.RootElement.GetProperty(everyBuild ? "target_commitish" : "tag_name").GetString();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>True when there's at least one stable release to follow.</summary>
    private static async Task<bool> HasStableReleaseAsync()
    {
        using var response = await Http.GetAsync(StableReleaseUrl, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        // Anything else unexpected (rate limited, say) throws, and the check tries again next time.
        response.EnsureSuccessStatusCode();
        return true;
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        // GitHub's API turns away requests that don't say what's asking.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Lucent");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
}

/// <summary>What a check for updates found.</summary>
public enum UpdateCheckOutcome
{
    /// <summary>The build in use is the newest one to follow.</summary>
    UpToDate,

    /// <summary>A newer build has downloaded and is waiting to install.</summary>
    Ready,

    /// <summary>Lucent isn't installed (it was run from the zip), so it can't update itself.</summary>
    NotInstalled,

    /// <summary>GitHub couldn't be reached.</summary>
    Failed,

    /// <summary>A newer build was found, but its download stalled or failed each time it was tried.</summary>
    DownloadFailed,
}

/// <summary>An update that was found but couldn't be downloaded, after every attempt.</summary>
public sealed class UpdateDownloadException(string version, Exception inner)
    : Exception($"Lucent {version} couldn't be downloaded.", inner)
{
    /// <summary>The version that didn't arrive.</summary>
    public string Version { get; } = version;
}

/// <summary>The outcome of a check for updates, and the version waiting to install when there is one.</summary>
public sealed record UpdateCheckResult(UpdateCheckOutcome Outcome, string? Version = null);
