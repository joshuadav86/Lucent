using System.Runtime.InteropServices;

namespace Lucent.Mac.Interop;

/// <summary>Whether the Mac has a screen to draw on yet, asked before any window exists.</summary>
internal static partial class Screens
{
    private const string CoreFoundationFramework = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string CoreGraphicsFramework = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string CoreVideoFramework = "/System/Library/Frameworks/CoreVideo.framework/CoreVideo";

    /// <summary>How long to keep trying when the Mac has a screen but still can't time its frames.</summary>
    private const long PatienceWithAScreenMs = 10_000;

    /// <summary>
    /// Returns once macOS can time frames for a screen, which Avalonia needs the moment it starts: it
    /// makes a display link for the screens that are on, and when there are none (a Mac started with its
    /// lid shut and no monitor, or one with no monitor plugged in) that fails with -6661 and Lucent
    /// would close before a window opened. A Mac with no screen has nothing to show Lucent on, so
    /// Lucent waits for one and then starts as usual.
    /// </summary>
    /// <param name="note">Told what happened, when there was any waiting, for errors.log.</param>
    public static void WaitForOne(Action<string> note)
    {
        if (CanTimeFrames())
        {
            return;
        }

        // Said before the wait, so a wait that never ends still leaves a line behind.
        note("No screen to draw on yet (the display link can't be made); waiting for one before starting.");
        var started = Environment.TickCount64;
        long? screenSeenAt = null;
        do
        {
            var now = Environment.TickCount64;
            if (ActiveCount() == 0)
            {
                screenSeenAt = null;
            }
            else
            {
                // A screen is on and the display link still fails: that's some other fault, and waiting
                // on it for good would leave Lucent running with nothing to see and nothing reported.
                screenSeenAt ??= now;
                if (now - screenSeenAt.Value >= PatienceWithAScreenMs)
                {
                    note("A screen is on but the display link still can't be made; starting anyway.");
                    return;
                }
            }

            Pause();
        }
        while (!CanTimeFrames());

        note($"A screen came on after {(Environment.TickCount64 - started) / 1000} s; starting.");
    }

    /// <summary>Makes, and lets go of, the same display link Avalonia's frame timer makes.</summary>
    private static bool CanTimeFrames()
    {
        try
        {
            if (CVDisplayLinkCreateWithActiveCGDisplays(out var link) != 0 || link == IntPtr.Zero)
            {
                return false;
            }

            CVDisplayLinkRelease(link);
            return true;
        }
        catch (Exception)
        {
            // If the question itself can't be asked, don't hold Lucent up over it.
            return true;
        }
    }

    private static uint ActiveCount()
    {
        try
        {
            return CGGetActiveDisplayList(0, IntPtr.Zero, out var count) == 0 ? count : 0;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary>
    /// A second of the main thread's run loop rather than a plain sleep: macOS tells a process that its
    /// screens changed through the run loop, so a sleeping process could go on seeing none.
    /// </summary>
    private static void Pause()
    {
        try
        {
            var library = NativeLibrary.Load(CoreFoundationFramework);
            var defaultMode = Marshal.ReadIntPtr(NativeLibrary.GetExport(library, "kCFRunLoopDefaultMode"));
            var before = Environment.TickCount64;
            CFRunLoopRunInMode(defaultMode, 1.0, 0);
            // With nothing to watch, the run loop comes straight back; don't spin.
            var left = 1000 - (Environment.TickCount64 - before);
            if (left > 0)
            {
                Thread.Sleep((int)left);
            }
        }
        catch (Exception)
        {
            Thread.Sleep(1000);
        }
    }

    [LibraryImport(CoreVideoFramework)]
    private static partial int CVDisplayLinkCreateWithActiveCGDisplays(out IntPtr displayLink);

    [LibraryImport(CoreVideoFramework)]
    private static partial void CVDisplayLinkRelease(IntPtr displayLink);

    [LibraryImport(CoreGraphicsFramework)]
    private static partial int CGGetActiveDisplayList(uint maxDisplays, IntPtr activeDisplays, out uint displayCount);

    [LibraryImport(CoreFoundationFramework)]
    private static partial int CFRunLoopRunInMode(IntPtr mode, double seconds, byte returnAfterSourceHandled);
}
