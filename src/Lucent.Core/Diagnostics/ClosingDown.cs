using System.Diagnostics;

namespace Lucent.Diagnostics;

/// <summary>
/// Keeps an error thrown while Lucent's process is already ending from counting as a crash. By then every
/// window has closed and everything is saved, but the frameworks still tidy up after themselves, and that
/// can fail through no fault of Lucent's: WPF's text code throws DllNotFoundException when Windows is
/// shutting down or signing out and won't load another library. Left alone, the error ends the process
/// as a crash, which Windows records, may show a message about, and Lucent then reports.
/// </summary>
public static class ClosingDown
{
    private static volatile bool _closing;
    private static bool _watching;

    /// <summary>Whether the process is past the point where Lucent's own code has finished.</summary>
    public static bool Closing => _closing;

    /// <summary>
    /// Call it before any window framework loads, so this hears that the process is ending before the
    /// framework's own tidying up runs. From then on an unhandled error while closing is passed to
    /// <paramref name="log"/> (errors.log) and the process ends quietly instead of crashing.
    /// </summary>
    public static void Watch(Action<Exception> log)
    {
        if (_watching)
        {
            return;
        }

        _watching = true;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => _closing = true;
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (!_closing)
            {
                return;
            }

            try
            {
                if (e.ExceptionObject is Exception exception)
                {
                    log(exception);
                }
            }
            catch (Exception)
            {
                // The process is ending either way.
            }

            try
            {
                // Nothing is left to do but end, and returning from here would end it as a crash.
                Process.GetCurrentProcess().Kill();
            }
            catch (Exception)
            {
                // Then it ends the way it was going to.
            }
        };
    }
}
