using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Lucent.Layout;
using Lucent.Mac.Windows;

namespace Lucent.Mac;

/// <summary>
/// The tour of where things are (Tour in Lucent.Core, drawn by TourWindow): opens by itself once, the first time
/// Lucent starts on a new install, and from "Show the tour" in Options. This is where the player says what the
/// tour lies over and where the things it points at are.
/// </summary>
public partial class MainWindow
{
    private TourWindow? _tour;

    /// <summary>On a first start, shows the tour once the windows have settled. It's not offered by itself again.</summary>
    private async void OfferTour()
    {
        // The screenshots and CI's layout check have no one to go through it.
        if (!_settings.ShowTour || _previewing || LayoutCheck.IsAsked)
        {
            return;
        }

        _settings.ShowTour = false;
        _settings.Save();
        await Task.Delay(TimeSpan.FromSeconds(2.5));
        if (IsLoaded && IsVisible)
        {
            ShowTour();
        }
    }

    private void OnShowTour(object? sender, RoutedEventArgs e) => ShowTour();

    private void ShowTour()
    {
        OptionsPopup.IsOpen = false;
        SourcesPopup.IsOpen = false;
        if (_tour is not null)
        {
            _tour.Activate();
            return;
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        var tour = new TourWindow(() => Tour.Steps(mac: true, SingleWindow.IsOn(), _visuals.IsVisible), TourArea, TourSpotPlace);
        tour.Closed += (_, _) => _tour = null;
        tour.Ended += _ =>
        {
            Activate();
            Toast.Show(this, Tour.FindItAgain);
        };
        _tour = tour;
        tour.Show(this);
    }

    /// <summary>
    /// For the layout check: opens the tour, goes through every card, and says for each whether the card is on the
    /// sheet and something is lit for it to point at (nothing for the welcome), then closes it.
    /// </summary>
    internal async Task<List<string>> CheckTourAsync()
    {
        var lines = new List<string>();
        ShowTour();
        await Task.Delay(TimeSpan.FromSeconds(1));
        if (_tour is not { } tour)
        {
            lines.Add("MISMATCH the tour opened");
            return lines;
        }

        for (var card = 0; card < tour.Cards; card++)
        {
            tour.Show(card);
            await Task.Delay(TimeSpan.FromMilliseconds(400));
            var place = tour.Card;
            var onSheet = place.Left >= 0 && place.Top >= 0 && place.Right <= tour.Sheet.Width + 1 && place.Bottom <= tour.Sheet.Height + 1 && place.Height > 60;
            var lit = card == 0 ? tour.Lit.Count == 0 : tour.Lit.Count > 0;
            var covered = tour.Lit.Any(spot => spot.Overlaps(place)) ? ", the card over some of it" : string.Empty;
            lines.Add($"{(onSheet && lit ? "ok" : "MISMATCH")} the tour's card {card}: at {place.Left:0},{place.Top:0} {place.Width:0} x {place.Height:0} "
                + $"on a sheet {tour.Sheet.Width:0} x {tour.Sheet.Height:0}, {tour.Lit.Count} lit{covered}");
        }

        tour.Close();
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        lines.Add($"{(_tour is null ? "ok" : "MISMATCH")} the tour closed");
        return lines;
    }

    /// <summary>
    /// What the tour lies over, in the windows' units: the single window, when Lucent is one with room for the
    /// tour's card, and otherwise the whole of the player's screen, where the separate windows are.
    /// </summary>
    private Rect TourArea()
    {
        var own = Placement.BoundsOf(this);
        return SingleWindow.IsOn() && own.Width >= TourWindow.SmallestWidth && own.Height >= TourWindow.SmallestHeight
            ? own
            : Placement.WorkArea(this);
    }

    /// <summary>Where something the tour points at is on the screen, in the windows' units, or null while it isn't showing.</summary>
    private Rect? TourSpotPlace(TourSpot spot) => spot switch
    {
        TourSpot.Sources => OnScreen(SourcesButton),
        TourSpot.WindowButtons => OnScreen(WindowToggles),
        TourSpot.VisualsButton => OnScreen(VisualsToggle),
        TourSpot.VisualChooser => OnScreen(_visuals.PreviousButton.Parent as Control),
        TourSpot.VisualAuto => OnScreen(_visuals.BarRightControls),
        TourSpot.PanelTitle => TourPanel() is { } panel ? OnScreen(panel, new Rect(0, 0, panel.Bounds.Width, Math.Min(34, panel.Bounds.Height))) : null,
        TourSpot.PanelLine => TourPanelLine(),
        TourSpot.Options => OnScreen(OptionsButton),
        _ => null,
    };

    /// <summary>
    /// A panel (or window) whose title bar drags onto another to swap them: the queue, or else the library, the
    /// visuals, or the artwork. The player and the equalizer size themselves, so they don't swap.
    /// </summary>
    private Control? TourPanel() =>
        new Window?[] { _queue, _libraryWindow, _visuals, ArtworkWindow.Current }
            .Where(window => window is { IsVisible: true })
            .Select(window => SingleWindow.Shown(window!))
            .FirstOrDefault(shown => shown.IsEffectivelyVisible && shown.Bounds.Height >= 34);

    /// <summary>A line of the single window that drags: the side of that panel that has another panel past it.</summary>
    private Rect? TourPanelLine()
    {
        if (!SingleWindow.IsOn() || TourPanel() is not { } panel || panel.Bounds.Height < 120 || OnScreen(panel) is not { } place)
        {
            return null;
        }

        var area = TourArea();
        var line = new Rect(0, 44, 6, panel.Bounds.Height - 56);
        if (place.Right < area.Right - 24)
        {
            line = line.WithX(panel.Bounds.Width - 3);
        }
        else if (place.X > area.X + 24)
        {
            line = line.WithX(-3);
        }
        else
        {
            return null;
        }

        return OnScreen(panel, line);
    }

    /// <summary>The part of something that's showing (all of it, unless <paramref name="part"/> says which), on the screen in the windows' units.</summary>
    private Rect? OnScreen(Control? control, Rect? part = null)
    {
        if (control is null || !control.IsEffectivelyVisible || control.Bounds.Width < 1 || control.Bounds.Height < 1 || control.GetVisualRoot() is null)
        {
            return null;
        }

        // A window's own corner is where it is on the screen; anything inside one is asked where it's drawn.
        var rect = part ?? new Rect(0, 0, control.Bounds.Width, control.Bounds.Height);
        var scale = Placement.Scale(this);
        var corner = control.PointToScreen(rect.TopLeft);
        return new Rect(corner.X / scale, corner.Y / scale, rect.Width, rect.Height);
    }
}
