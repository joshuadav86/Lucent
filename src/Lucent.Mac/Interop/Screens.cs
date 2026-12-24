using System.Runtime.InteropServices;
using System.Threading;

namespace Lucent.Mac.Interop;

/// <summary>Whether the Mac has a screen to draw on yet, asked before any window exists.</summary>
internal static partial class Screens
{
    private const string CoreGraphicsFramework = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string CoreVideoFramework = "/System/Library/Frameworks/CoreVideo.framework/CoreVideo";

    /// <summary>How long to keep trying when the Mac has a screen but still can't time its frames.</summary>
    private static readonly TimeSpan PatienceWithAScreen = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Returns once macOS can time frames for a screen, which Avalonia needs the moment it starts: it
    /// makes a display link for the screens that are on, and when there are none (a Mac started with its
    /// lid shut and no monitor, or one with no monitor plugged in) that fails with -6661 and Lucent
    /// would close before a window opened. A Mac with no screen has nothing to show Lucent on, so
    /// Lucent waits for one and then starts as usual.
    /// </summary>
    /// <returns>How long it waited.</returns>
    public static TimeSpan WaitForOne()
    {
        var started = Environment.TickCount64;
        long? screenSeenAt = null;
        while (!CanTimeFrames())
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
                if (now - screenSeenAt.Value >= PatienceWithAScreen.TotalMilliseconds)
                {
                    break;
                }
            }

            Thread.Sleep(1000);
        }

        return TimeSpan.FromMilliseconds(Environment.TickCount64 - started);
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

    [LibraryImport(CoreVideoFramework)]
    private static partial int CVDisplayLinkCreateWithActiveCGDisplays(out IntPtr displayLink);

    [LibraryImport(CoreVideoFramework)]
    private static partial void CVDisplayLinkRelease(IntPtr displayLink);

    [LibraryImport(CoreGraphicsFramework)]
    private static partial int CGGetActiveDisplayList(uint maxDisplays, IntPtr activeDisplays, out uint displayCount);
}
