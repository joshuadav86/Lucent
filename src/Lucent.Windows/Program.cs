using NAudio.Wave;
using Velopack;
using Lucent.Audio;
using Lucent.Export;
using Lucent.Settings;

namespace Lucent;

/// <summary>
/// Starts Lucent. Velopack runs first: when the installer or an update launches Lucent.exe to set
/// up shortcuts or clean up, it does that and exits before any window opens. Uninstalling takes Lucent
/// out of Default apps.
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Velopack installs an update that downloaded but didn't install on close the next time Lucent
        // starts, unless updates are set to install only when asked.
        VelopackApp.Build()
            .SetAutoApplyOnStartup(AppSettings.Load().InstallUpdatesAutomatically)
            .OnBeforeUninstallFastCallback(_ => FileAssociations.Unregister())
            .Run();

        // The shared code leaves these to each platform. On Windows, NAudio's readers handle MP3,
        // WAV and AIFF, Media Foundation handles the rest, and MP3 is written with LAME.
        AudioReaderFactory.OpenWithSystemDecoder = path => new AudioFileReader(path);
        // A save blocked by another program names it.
        Library.TagWriter.WhoIsUsing = Library.FileUsers.Describe;
        AudioEncoder.Mp3Encoder = Mp3Writer.Encode;
        // A video's frames saved as JPEG, by WPF's encoder.
        Editor.VideoExport.EncodeJpeg = Library.CoverArt.EncodeJpeg;
        // Smaller copies of a video, by Media Foundation's encoders.
        Editor.VideoCopy.CreateWriter = VideoCopyWriter.Create;

        // Checks decoding and every visual without opening a window, for CI (see SelfTest.cs).
        if (args.Length > 0 && args[0] == "--self-test")
        {
            return SelfTest.Run(args[1..]);
        }

        // Before WPF loads: an error in its tidying up once Lucent has closed, as when Windows is shutting
        // down, is noted in errors.log and isn't a crash.
        Lucent.Diagnostics.ClosingDown.Watch(exception => ErrorLog.Write("Closing", exception));

        // Songs opened from Explorer (Lucent as the default player, or Open with). If Lucent is
        // already running, they go to it instead of opening a second one.
        var paths = args.Where(arg => !arg.StartsWith("--", StringComparison.Ordinal)).ToList();
        if (paths.Count > 0 && OpenRequests.SendToRunning(paths))
        {
            return 0;
        }

        App.StartupPaths = paths;
        AppDataFolder.CopyFromOldName();
        // Pre-1.0 builds can start everyone who updates from scratch (see FreshStart.Generation).
        FreshStart.Apply();

        var app = new App();
        ErrorLog.Watch(app);
        CrashReports.Start();
        app.InitializeComponent();
        app.Run();
        return 0;
    }
}
