using System.Windows;
using System.Windows.Threading;
using Lucent.Layout;
using Lucent.Windows;

namespace Lucent;

// Where the windows around the player go back to. As Lucent starts, they all go back exactly as they
// were. Later, a window that opens docks onto the player's block wherever the player is by then
// (MainWindow.Docking.cs), unless it was put somewhere by hand, apart from the block: dragged or resized
// there, swapped there, placed there by a saved layout, or left on another screen than the player's. Then
// it goes back to that spot, until D or Reset to default layout puts everything back together. A locked
// window always goes back to its spot, and nothing else moves it (WindowLocks). With the windows linked,
// every window moves with the player, docked or not.
public partial class MainWindow
{
    private void SetUpWindowPlaces()
    {
        WindowLocks.Settings = _settings;
        _snapper.MoveEveryWindow = () => _settings.LinkWindows;
        LinkToggle.IsChecked = _settings.LinkWindows;
        LinkMenuItem.IsChecked = _settings.LinkWindows;
    }

    private void OnToggleLink(object sender, RoutedEventArgs e) => ToggleLink();

    /// <summary>Links the windows to the player, so they all move with it, docked or not, or unlinks them (J).</summary>
    private void ToggleLink()
    {
        _settings.LinkWindows = !_settings.LinkWindows;
        _settings.Save();
        LinkToggle.IsChecked = _settings.LinkWindows;
        LinkMenuItem.IsChecked = _settings.LinkWindows;
    }

    /// <summary>
    /// Puts a window back where it was left, if it was put there by hand, apart from the player's block,
    /// or it's locked there, or Lucent is just starting (when everything goes back as it was). Returns
    /// false when it should dock to the player instead: it was docked, Lucent left it where it was (not
    /// the user), or it's never been placed. A place on another screen than the player's counts as put
    /// there by hand: Lucent only docks windows on the player's own screen, and places remembered before
    /// they said whose doing they were must still keep a window on its second screen.
    /// </summary>
    /// <param name="evenDocked">Back where it was whatever put it there (leaving single window, which puts the player back too).</param>
    private bool OpenWhereLeft(Window window, bool evenDocked = false)
    {
        if (WindowLocks.NameOf(window) is not { } name || Saved(name) is not { } saved
            || !((saved.ByHand || OnAnotherScreen(saved)) && !saved.Docked) && !_openingWindows && !evenDocked && !WindowLocks.IsLocked(window))
        {
            return false;
        }

        if (window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip)
        {
            Place(window, saved.Left, saved.Top, saved.Width, saved.Height);
        }
        else if (!WindowLocks.Holds(window))
        {
            // A window that sizes itself (the equalizer) only goes back to where it was.
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = saved.Left;
            window.Top = saved.Top;
        }

        return true;
    }

    /// <summary>The equalizer, the analyzer, the artwork and the video, whichever are open: their places are remembered too.</summary>
    private static IEnumerable<Window> SmallWindows =>
        new Window?[] { EqualizerWindow.Current, AnalyzerWindow.Current, ArtworkWindow.Current, VideoWindow.Current }.OfType<Window>();

    /// <summary>
    /// The player and the shown windows docked to it (touching it, or touching a window that's docked to
    /// it), as they are on the screen now.
    /// </summary>
    private List<Rect> DockedGroup()
    {
        static Rect Bounds(Window window) => new(window.Left, window.Top, window.ActualWidth, window.ActualHeight);
        var player = Bounds(this);
        var group = new List<Rect> { player };
        var rest = Application.Current.Windows.Cast<Window>()
            .Where(other => other != this && other.Owner == this && other is not TourWindow && other.IsVisible && other.WindowState == WindowState.Normal
                && !(other == _visuals && _visuals.IsFullscreen))
            .Select(Bounds)
            .ToList();
        for (var i = 0; i < group.Count; i++)
        {
            foreach (var rect in rest.ToList())
            {
                if (Touches(group[i], rect))
                {
                    group.Add(rect);
                    rest.Remove(rect);
                }
            }
        }

        return group;
    }

    /// <summary>Opens the analyzer and the artwork again if they were open when Lucent closed.</summary>
    private void ReopenSmallWindows()
    {
        if (_settings.ShowAnalyzer && !AnalyzerWindow.IsOpen)
        {
            ToggleAnalyzer();
        }

        if (_settings.ShowArtwork && !ArtworkWindow.IsOpen)
        {
            ToggleArtwork();
        }
    }

    /// <summary>A small window that's just opened (the equalizer, the analyzer, the artwork): where it's left is remembered as it closes.</summary>
    private void RememberWhenClosed(Window window) => window.Closing += (_, _) =>
    {
        if (!IsShuttingDown)
        {
            SavePlacements();
            // The windows docked round it take up the room it leaves, and their new places are remembered too.
            if (LeaveBlock(window))
            {
                SavePlacements();
            }
        }
    };

    /// <summary>
    /// Reset to default layout: the windows as Lucent opens them the very first time. The player at its usual
    /// size, the equalizer and the visuals, laid out together in the middle of the player's screen and then put in a single window, with the
    /// queue, the library, the analyzer and the artwork closed, every window unlocked, and Lucent out of full
    /// screen. The video, the radio and any editors stay open (closing them would stop what's in them) and
    /// dock back on beside the rest.
    /// </summary>
    public void ResetLayout()
    {
        LeaveSingleWindow();
        LeaveLucentFullScreen(putBack: false);
        RestoreAllWindows();
        if (_visuals.IsFullscreen)
        {
            _visuals.ToggleFullscreen();
        }

        // They're all laid out together below, so the ones that open and close here aren't docked one at a time.
        _placingLayout = true;
        ForgetPlacedByHand();

        foreach (var window in Application.Current.Windows.Cast<Window>().ToList())
        {
            WindowLocks.SetLocked(window, false);
        }

        _settings.LockedWindows.Clear();
        _settings.FullScreenStyle = TileStyle.AsTheyAre;
        // The single window laid out afresh too, round the windows as they're arranged below.
        _settings.SingleWindowPlace = null;
        _settings.SingleWindowStyle = TileStyle.AsTheyAre;
        _settings.SingleWindowSwaps.Clear();
        _settings.SingleWindowDividers.Clear();
        _settings.SingleWindowSizes.Clear();
        if (!IsClassic)
        {
            _settings.PlayerScale = 1;
            ApplyPlayerSize();
            // The equalizer back to the usual player's width too, rather than the one it was last fitted to.
            EqualizerWindow.Current?.FitTo(PlayerWidth);
        }

        _queue.Hide();
        _libraryWindow.Hide();
        if (AnalyzerWindow.IsOpen)
        {
            ToggleAnalyzer();
        }

        if (ArtworkWindow.IsOpen)
        {
            ToggleArtwork();
        }

        if (OpenEqualizerWindow is null)
        {
            OpenEqualizer();
        }

        _visuals.Show();
        _placingLayout = false;

        // Once the player's at its usual size and the equalizer's open, as on the first run.
        Dispatcher.InvokeAsync(() =>
        {
            ArrangeFirstTime();
            SavePlacements();
            Dispatcher.InvokeAsync(() =>
            {
                RedockSmallWindows();
                // As on the first run, they go into a single window; U takes them out as separate windows, as arranged.
                if (!IsClassic)
                {
                    EnterSingleWindow();
                }
            }, DispatcherPriority.Background);
            // Said once the windows have settled: shown while the player was still changing size, it could open
            // in the corner of the screen and stay there.
            Toast.Show(this, "Default layout");
        }, DispatcherPriority.Background);
    }
}
