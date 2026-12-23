using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Lucent.Layout;
using Lucent.Settings;
using Lucent.Windows;

namespace Lucent;

// Layouts saved by name (right-click › Layouts in any of Lucent's windows): "Save current layout…" keeps
// which windows are open, where each is and how big, the locks, the link, the player's size, and whether
// Lucent's full screen or a single window (with how its panels are arranged), and picking the layout from the
// same menu (or pressing its number, 1 to 9) puts them all back that way. Kept in the settings
// (AppSettings.Layouts, SavedLayouts in Lucent.Core).
public partial class MainWindow
{
    private void SetUpSavedLayouts()
    {
        SavedLayoutsMenu.Layouts = () => _settings.Layouts;
        SavedLayoutsMenu.Open = OpenLayout;
        SavedLayoutsMenu.Save = SaveLayout;
        SavedLayoutsMenu.Rename = RenameLayout;
        SavedLayoutsMenu.Delete = DeleteLayout;
    }

    /// <summary>The number on a key (1 to 9, on the top row or the number pad), for opening a saved layout.</summary>
    private static int? LayoutNumber(Key key) => key switch
    {
        >= Key.D1 and <= Key.D9 => key - Key.D0,
        >= Key.NumPad1 and <= Key.NumPad9 => key - Key.NumPad0,
        _ => null,
    };

    /// <summary>Asks for a name and saves the windows as they are now under it. A name that's taken replaces that layout, after a warning.</summary>
    private void SaveLayout(Window over)
    {
        string? warned = null;
        var name = PromptWindow.Ask(over, "Save layout",
            "A name for the windows as they are now, such as Studio or Party. Your first nine layouts are on the keys 1 to 9.",
            "Save", UnusedLayoutName(), answer =>
            {
                var clean = SavedLayouts.CleanName(answer);
                if (SavedLayouts.Find(_settings.Layouts, clean) is not { } existing || string.Equals(warned, clean, StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                warned = clean;
                return $"There's already a layout called {existing.Name}. Press Save again to replace it.";
            });
        if (name is null)
        {
            return;
        }

        var layout = CurrentLayout(name);
        SavedLayouts.Save(_settings.Layouts, layout);
        _settings.Save();
        var key = SavedLayouts.KeyOf(_settings.Layouts, layout);
        Toast.Show(this, key is null ? $"Saved {layout.Name}" : $"Saved {layout.Name}. Press {key} to go back to it.");
    }

    /// <summary>"Layout 1", or the next number no layout has yet, to start the name from.</summary>
    private string UnusedLayoutName()
    {
        var number = _settings.Layouts.Count + 1;
        while (SavedLayouts.Find(_settings.Layouts, $"Layout {number}") is not null)
        {
            number++;
        }

        return $"Layout {number}";
    }

    private void RenameLayout(Window over, SavedLayout layout)
    {
        var name = PromptWindow.Ask(over, "Rename layout", "A new name for this layout.", "Rename", layout.Name,
            answer => SavedLayouts.Find(_settings.Layouts, answer) is { } other && other != layout ? "There's already a layout with that name." : null);
        if (name is not null && SavedLayouts.Rename(_settings.Layouts, layout.Name, name))
        {
            _settings.Save();
        }
    }

    private void DeleteLayout(SavedLayout layout)
    {
        if (SavedLayouts.Delete(_settings.Layouts, layout.Name))
        {
            _settings.Save();
            Toast.Show(this, $"Deleted {layout.Name}");
        }
    }

    /// <summary>The windows as they are now, as a layout to keep.</summary>
    private SavedLayout CurrentLayout(string name)
    {
        var layout = new SavedLayout
        {
            Name = name,
            Locked = _settings.LockedWindows.ToList(),
            Linked = _settings.LinkWindows,
            FullScreen = _settings.LucentFullScreen,
            FullScreenStyle = _settings.FullScreenStyle,
            FullScreenSwaps = _settings.FullScreenSwaps.Select(swap => swap.ToList()).ToList(),
            PlayerScale = _settings.PlayerScale,
        };
        if (InSingleWindow)
        {
            // A single window keeps where it is itself, and how its panels are arranged.
            SaveSingleWindowPlace();
            layout.SingleWindow = true;
            layout.SingleWindowPlace = _settings.SingleWindowPlace is { } place ? SavedLayouts.Copy(place) : null;
            layout.SingleWindowStyle = _settings.SingleWindowStyle;
            layout.SingleWindowSwaps = _settings.SingleWindowSwaps.Select(swap => swap.ToList()).ToList();
            layout.SingleWindowDividers = PanelDividers.Copy(_settings.SingleWindowDividers);
            layout.SingleWindowSizes = _settings.SingleWindowSizes.ToDictionary(entry => entry.Key, entry => SavedLayouts.Copy(entry.Value));
        }

        foreach (var (key, window) in TiledWindows())
        {
            if (InSingleWindow && _settings.Windows.TryGetValue(key, out var asWindow))
            {
                // As a single window, it keeps where the windows go back to (and the player's own place).
                layout.Windows[key] = SavedLayouts.Copy(asWindow);
            }
            else if (_settings.LucentFullScreen && _settings.WindowsBeforeFullScreen.TryGetValue(key, out var before))
            {
                // Full screen, it keeps where they go back to; opening it lays them out full screen again.
                layout.Windows[key] = SavedLayouts.Copy(before);
            }
            else if (window == _visuals && _visuals.IsFullscreen && _settings.Windows.TryGetValue(key, out var visuals))
            {
                layout.Windows[key] = SavedLayouts.Copy(visuals);
            }
            else
            {
                layout.Windows[key] = new WindowBounds
                {
                    Left = window.Left, Top = window.Top, Width = SizeOf(window).Width, Height = SizeOf(window).Height, Scale = ScreenArea.ScaleOf(window),
                };
            }
        }

        return layout;
    }

    /// <summary>
    /// Puts the windows back as a layout has them: the ones it had open opened and the rest closed (the video,
    /// the radio and editors stay as they are, as closing them would stop what's in them), each in its place,
    /// locked and linked as they were, and full screen or a single window again if it was saved that way.
    /// </summary>
    public void OpenLayout(SavedLayout layout)
    {
        LeaveSingleWindow();
        LeaveLucentFullScreen(putBack: false);
        RestoreAllWindows();
        // Every window gets the layout's place at the end, so the ones that open and close on the way aren't docked one at a time.
        _placingLayout = true;
        // Unlocked while they move; the layout's own locks go on once they're in place.
        foreach (var window in Application.Current.Windows.Cast<Window>().ToList())
        {
            WindowLocks.SetLocked(window, false);
        }

        _settings.LockedWindows.Clear();
        if (_settings.LinkWindows != layout.Linked)
        {
            ToggleLink();
        }

        _settings.FullScreenStyle = layout.FullScreenStyle;
        if (!IsClassic)
        {
            _settings.PlayerScale = layout.PlayerScale;
            ApplyPlayerSize();
        }

        var places = PlacesOnScreen(layout);
        // Kept as their places first, so the windows it opens open there rather than docking to the player.
        foreach (var (name, place) in places)
        {
            var kept = SavedLayouts.Copy(place);
            kept.Docked = false;
            kept.ByHand = true;
            _settings.Windows[name] = kept;
        }

        if (places.TryGetValue("Player", out var player))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            ScreenArea.MoveTo(this, player);
        }

        foreach (var tool in ToolWindows)
        {
            if (tool.IsVisible != layout.Windows.ContainsKey(tool.PlacementName))
            {
                ToggleWindow(tool);
            }
        }

        if (EqualizerWindow.Current is not null != layout.Windows.ContainsKey("Equalizer"))
        {
            ToggleEqualizer();
        }

        if (AnalyzerWindow.IsOpen != layout.Windows.ContainsKey("Analyzer"))
        {
            ToggleAnalyzer();
        }

        if (ArtworkWindow.IsOpen != layout.Windows.ContainsKey("Artwork"))
        {
            ToggleArtwork();
        }

        // Once the player's at its size and the windows that opened have docked (as full screen waits too).
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => FinishOpeningLayout(layout, places));
    }

    private void FinishOpeningLayout(SavedLayout layout, Dictionary<string, WindowBounds> places)
    {
        _placingLayout = false;
        if (IsShuttingDown)
        {
            return;
        }

        var open = TiledWindows();
        // The player first, then the windows around it.
        foreach (var (name, window) in open)
        {
            if (!places.TryGetValue(name, out var place))
            {
                continue;
            }

            if (SizesItself(window))
            {
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                ScreenArea.MoveTo(window, place);
            }
            else
            {
                Place(window, place);
            }
        }

        // A layout's places count as chosen by hand: a window it keeps apart from the player opens there again.
        foreach (var name in places.Keys)
        {
            if (_settings.Windows.TryGetValue(name, out var kept))
            {
                kept.ByHand = true;
            }
        }

        foreach (var name in layout.Locked)
        {
            if (open.FirstOrDefault(entry => entry.Name == name).Window is { } window)
            {
                WindowLocks.SetLocked(window, true);
            }
            else if (!_settings.LockedWindows.Contains(name))
            {
                // Locked where it's kept, for when it's opened.
                _settings.LockedWindows.Add(name);
            }
        }

        if (layout.FullScreen)
        {
            EnterLucentFullScreen();
            _settings.FullScreenSwaps = layout.FullScreenSwaps.Select(swap => swap.ToList()).ToList();
            TileWindows();
        }
        else if (layout.SingleWindow)
        {
            // Moved along with the player if the layout was moved onto the player's screen.
            _settings.SingleWindowPlace = SavedLayouts.MovedLike(layout.SingleWindowPlace, layout.Windows, places);
            _settings.SingleWindowStyle = layout.SingleWindowStyle;
            _settings.SingleWindowSwaps = layout.SingleWindowSwaps.Select(swap => swap.ToList()).ToList();
            _settings.SingleWindowDividers = PanelDividers.Copy(layout.SingleWindowDividers);
            _settings.SingleWindowSizes = layout.SingleWindowSizes.ToDictionary(entry => entry.Key, entry => SavedLayouts.Copy(entry.Value));
            // Where the windows are now is kept as it goes in, for them to go back to.
            EnterSingleWindow();
        }
        else
        {
            SavePlacements();
        }

        Toast.Show(this, layout.Name);
    }

    /// <summary>
    /// Where the layout puts each window. A layout opens on the screen the player is on now: saved with the
    /// player on another screen (or one that's not there now), the whole layout moves onto the player's screen,
    /// keeping its shape. Otherwise a window whose place is off the screens now is left out, to open docked to
    /// the player instead.
    /// </summary>
    private Dictionary<string, WindowBounds> PlacesOnScreen(SavedLayout layout)
    {
        static Rect RectOf(WindowBounds place) => new(place.Left, place.Top, place.Width, place.Height);
        var area = ScreenArea.Of(this);
        var screen = new TileRect(area.Left, area.Top, area.Width, area.Height);
        // The numbers alone don't say it's this screen, where another screen at another scaling has the same ones in its units.
        var here = ScreenArea.ScaleOf(this);
        bool OnPlayersScreen(WindowBounds place)
        {
            var scale = ScreenArea.ScaleFor(RectOf(place), place.Scale, this);
            return SavedLayouts.PlayerOn(layout.Windows, screen) && (scale <= 0 || ScreenScales.Same(scale, here));
        }

        if (layout.Windows.TryGetValue("Player", out var player) && (!IsOnScreen(RectOf(player), player.Scale) || !OnPlayersScreen(player)))
        {
            // Moved onto this screen, the places are in its units from here on.
            var moved = SavedLayouts.MovedOnto(layout.Windows, screen);
            foreach (var place in moved.Values)
            {
                place.Scale = here;
            }

            return moved;
        }

        return layout.Windows.Where(entry => IsOnScreen(RectOf(entry.Value), entry.Value.Scale))
            .ToDictionary(entry => entry.Key, entry => SavedLayouts.Copy(entry.Value));
    }
}
