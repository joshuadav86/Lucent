using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Lucent.Layout;
using Lucent.Settings;

namespace Lucent.Windows;

/// <summary>Finds the usable part (without the taskbar) of the screen a window is on.</summary>
public static class ScreenArea
{
    private const uint MONITOR_DEFAULTTONULL = 0;
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    /// <summary>The work area of the window's screen, in the same units as the window's Left and Top.</summary>
    public static Rect Of(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (handle == IntPtr.Zero
            || MonitorFromWindow(handle, MONITOR_DEFAULTTONEAREST) is var monitor && monitor == IntPtr.Zero
            || !GetMonitorInfo(monitor, ref info)
            || PresentationSource.FromVisual(window)?.CompositionTarget is not { } target)
        {
            return SystemParameters.WorkArea;
        }

        var fromDevice = target.TransformFromDevice;
        return new Rect(
            fromDevice.Transform(new Point(info.Work.Left, info.Work.Top)),
            fromDevice.Transform(new Point(info.Work.Right, info.Work.Bottom)));
    }

    /// <summary>
    /// Whether a point (in the same units as the window's Left and Top, or in those of a screen at
    /// <paramref name="scale"/> when that's given) is on a screen other than the window's own.
    /// A point past the edge of the screens altogether is on none.
    /// </summary>
    public static bool IsOnAnotherScreen(Window window, Point point, double scale = 0)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || PresentationSource.FromVisual(window)?.CompositionTarget is not { } target)
        {
            return false;
        }

        var device = scale > 0 ? new Point(point.X * scale, point.Y * scale) : target.TransformToDevice.Transform(point);
        var there = MonitorFromPoint(new NativePoint { X = (int)Math.Round(device.X), Y = (int)Math.Round(device.Y) }, MONITOR_DEFAULTTONULL);
        return there != IntPtr.Zero && there != MonitorFromWindow(handle, MONITOR_DEFAULTTONEAREST);
    }

    // ---- Screens with different scaling ----
    //
    // Lucent is drawn at each screen's own scaling (app.manifest), so where two screens' scalings differ, each
    // window's Left and Top are in its own screen's units: its pixels over that screen's scaling. A place worked
    // out from one window (the player, usually) and given to a window on a screen with another scaling would land
    // somewhere else, so those go through MoveTo, which says whose units the place is in. With one scaling on
    // every screen, which is nearly every PC, MoveTo just sets Left and Top.

    /// <summary>The scaling the window is drawn at (1.75 at 175%), or zero before it has a real window.</summary>
    public static double ScaleOf(Window? window)
    {
        var handle = window is null ? IntPtr.Zero : new WindowInteropHelper(window).Handle;
        var dpi = handle == IntPtr.Zero ? 0 : GetDpiForWindow(handle);
        return dpi > 0 ? dpi / 96.0 : 0;
    }

    /// <summary>
    /// True when the window is drawn at its own screen's scaling, which app.manifest asks Windows for. False would
    /// mean the manifest didn't reach Lucent.exe, and Windows is stretching Lucent on screens that aren't at the
    /// main screen's scaling again. For the layout check.
    /// </summary>
    public static bool DrawsAtOwnScale(Window window)
    {
        const int perMonitor = 2;
        var handle = new WindowInteropHelper(window).Handle;
        return handle != IntPtr.Zero && GetAwarenessFromDpiAwarenessContext(GetWindowDpiAwarenessContext(handle)) == perMonitor;
    }

    /// <summary>
    /// False for two windows on screens at different scalings: their places are in different units, so one can't
    /// be measured against the other (and they aren't side by side, or not wholly). True on one scaling, always.
    /// </summary>
    public static bool SameUnits(Window window, Window other) =>
        ScaleOf(window) is var scale && ScaleOf(other) is var otherScale && (scale <= 0 || otherScale <= 0 || ScreenScales.Same(scale, otherScale));

    /// <summary>Every screen: its pixels on the desktop and its scaling.</summary>
    public static IReadOnlyList<ScaledScreen> Screens()
    {
        var screens = new List<ScaledScreen>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr _, ref NativeRect _, IntPtr _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                var scale = GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1.0;
                var pixels = info.Monitor;
                screens.Add(new ScaledScreen(new TileRect(pixels.Left, pixels.Top, pixels.Right - pixels.Left, pixels.Bottom - pixels.Top), scale));
            }

            return true;
        }, IntPtr.Zero);
        return screens;
    }

    /// <summary>
    /// The scaling a saved place is measured at, for <see cref="MoveTo(Window, double, double, double)"/>: the one
    /// it was saved with if it's still on a screen at that scaling, else that of the screen it's on, the window's
    /// own or the player's first. Zero when every screen has the same scaling (the place needs no care), or when
    /// it's on none of them.
    /// </summary>
    public static double ScaleFor(Rect place, double saved, Window? window)
    {
        var screens = Screens();
        return ScreenScales.Differ(screens)
            ? ScreenScales.ScaleOf(screens, new TileRect(place.Left, place.Top, place.Width, place.Height), saved, ScaleOf(window),
                ScaleOf(Application.Current?.MainWindow))
            : 0;
    }

    /// <summary>
    /// Moves a window to a place worked out from the player's (beside it, or in the block of windows round it):
    /// the place is in the player's units, whichever screen the window is on now.
    /// </summary>
    public static void MoveTo(Window window, double left, double top) =>
        MoveTo(window, left, top, window == Application.Current?.MainWindow ? 0 : ScaleOf(Application.Current?.MainWindow));

    /// <summary>Moves a window to a place it was saved at: the place is in the units of the screen it was on then.</summary>
    public static void MoveTo(Window window, WindowBounds saved) =>
        MoveTo(window, saved.Left, saved.Top, ScaleFor(new Rect(saved.Left, saved.Top, Math.Max(0, saved.Width), Math.Max(0, saved.Height)), saved.Scale, window));

    /// <summary>
    /// Moves a window's top left to a place given in the units of a screen at <paramref name="scale"/> (zero for the
    /// window's own units, as setting Left and Top takes it). A window at another scaling is moved by its pixels;
    /// it changes scale itself as it lands, keeping its size in its own units.
    /// </summary>
    public static void MoveTo(Window window, double left, double top, double scale)
    {
        var handle = new WindowInteropHelper(window).Handle;
        // A window that fills its screen only notes the place, for when it's a window again.
        if (scale <= 0 || window.WindowState != WindowState.Normal || handle != IntPtr.Zero && ScreenScales.Same(ScaleOf(window), scale))
        {
            Unmade.Remove(window);
            window.Left = left;
            window.Top = top;
            return;
        }

        if (handle == IntPtr.Zero && !ScreenScales.Differ(Screens()))
        {
            window.Left = left;
            window.Top = top;
            return;
        }

        var x = (int)Math.Round(left * scale);
        var y = (int)Math.Round(top * scale);
        if (handle != IntPtr.Zero)
        {
            SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            return;
        }

        // Not made yet: WPF finds the screen itself as it makes the window, and takes the first whose units hold the
        // place, which can be the wrong one of two. Once it's made (still out of sight), it's put right if so.
        window.Left = left;
        window.Top = top;
        if (!Unmade.TryGetValue(window, out _))
        {
            window.SourceInitialized += PutRightOnceMade;
        }

        Unmade.AddOrUpdate(window, new Wanted(left, top, x, y));
    }

    private sealed record Wanted(double Left, double Top, int X, int Y);

    /// <summary>Windows placed before they were made, and where each should turn up, in pixels.</summary>
    private static readonly ConditionalWeakTable<Window, Wanted> Unmade = new();

    private static void PutRightOnceMade(object? sender, EventArgs e)
    {
        if (sender is not Window window)
        {
            return;
        }

        window.SourceInitialized -= PutRightOnceMade;
        var handle = new WindowInteropHelper(window).Handle;
        // Only if it's still where MoveTo put it: placed again since, by anything else, it's left alone.
        if (!Unmade.TryGetValue(window, out var wanted) || !Unmade.Remove(window) || handle == IntPtr.Zero
            || window.WindowState != WindowState.Normal
            || Math.Abs(window.Left - wanted.Left) > 1 || Math.Abs(window.Top - wanted.Top) > 1
            || !GetWindowRect(handle, out var now) || Math.Abs(now.Left - wanted.X) <= 1 && Math.Abs(now.Top - wanted.Y) <= 1)
        {
            return;
        }

        SetWindowPos(handle, IntPtr.Zero, wanted.X, wanted.Y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    /// <summary>
    /// True when enough of a place (in the units of the screen it's on; <paramref name="saved"/> is the scaling it was
    /// saved with, if that's known) is on the screens: at least <paramref name="width"/> by <paramref name="height"/> of it.
    /// </summary>
    public static bool IsOnScreen(Rect place, double width, double height, double saved = 0, Window? window = null)
    {
        if (double.IsNaN(place.Left) || double.IsNaN(place.Top) || double.IsNaN(place.Width) || double.IsNaN(place.Height))
        {
            return false;
        }

        var screens = Screens();
        if (screens.Count == 0)
        {
            return true;
        }

        var scale = screens[0].Scale;
        if (ScreenScales.Differ(screens))
        {
            scale = ScreenScales.ScaleOf(screens, new TileRect(place.Left, place.Top, place.Width, place.Height), saved, ScaleOf(window),
                ScaleOf(Application.Current?.MainWindow));
            if (scale <= 0)
            {
                return false;
            }
        }

        // All the screens together, in the place's units, as one rectangle.
        var all = new Rect(
            new Point(screens.Min(screen => screen.Pixels.Left) / scale, screens.Min(screen => screen.Pixels.Top) / scale),
            new Point(screens.Max(screen => screen.Pixels.Right) / scale, screens.Max(screen => screen.Pixels.Bottom) / scale));
        var visible = Rect.Intersect(all, place);
        return !visible.IsEmpty && visible.Width >= width && visible.Height >= height;
    }

    /// <summary>
    /// Carries the saved window places over from the Lucent that was drawn at the main screen's scaling on every
    /// screen, once: on a PC whose screens differ in scaling, a place on a screen that isn't at the main screen's
    /// was in units that Lucent no longer has. Sizes stay as they are. It waits for a start with screens that do
    /// differ (a laptop away from its second screen has nothing to tell the places by), and places saved since,
    /// which say their scaling, are left alone then.
    /// </summary>
    public static void CarryOver(AppSettings settings)
    {
        var screens = Screens();
        var shared = GetDpiForSystem() / 96.0;
        if (settings.WindowPlacesPerScreen || !ScreenScales.Differ(screens) || shared <= 0)
        {
            return;
        }

        settings.WindowPlacesPerScreen = true;

        void Carry(WindowBounds? place)
        {
            if (place is not null && place.Scale <= 0
                && ScreenScales.FromSharedScale(screens, shared, new TileRect(place.Left, place.Top, place.Width, place.Height)) is var (left, top, scale))
            {
                (place.Left, place.Top, place.Scale) = (left, top, scale);
            }
        }

        (double Left, double Top)? CarryPoint(double? left, double? top, double width, double height) =>
            left is { } x && top is { } y && ScreenScales.FromSharedScale(screens, shared, new TileRect(x, y, width, height)) is var (newLeft, newTop, _)
                ? (newLeft, newTop)
                : null;

        foreach (var place in settings.Windows.Values.Concat(settings.WindowsBeforeFullScreen.Values).Append(settings.SingleWindowPlace)
            .Concat(settings.Layouts.SelectMany(layout => layout.Windows.Values.Append(layout.SingleWindowPlace))))
        {
            Carry(place);
        }

        if (CarryPoint(settings.ArtworkWindowLeft, settings.ArtworkWindowTop, settings.ArtworkWindowWidth, settings.ArtworkWindowHeight) is var (artLeft, artTop))
        {
            (settings.ArtworkWindowLeft, settings.ArtworkWindowTop) = (artLeft, artTop);
        }

        if (CarryPoint(settings.Equalizer.WindowLeft, settings.Equalizer.WindowTop, 300, 120) is var (eqLeft, eqTop))
        {
            (settings.Equalizer.WindowLeft, settings.Equalizer.WindowTop) = (eqLeft, eqTop);
        }
    }

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;

    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, ref NativeRect rect, IntPtr data);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindowDpiAwarenessContext(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int GetAwarenessFromDpiAwarenessContext(IntPtr context);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
