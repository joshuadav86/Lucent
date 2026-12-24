using System.Windows;
using Lucent.Layout;
using Lucent.Windows;

namespace Lucent;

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
        // CI's layout check has no one to go through it.
        if (!_settings.ShowTour || LayoutCheckIsAsked)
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

    private void OnShowTour(object sender, RoutedEventArgs e) => ShowTour();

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

        var tour = new TourWindow(this, () => Tour.Steps(mac: false, SingleWindow.IsOn(), _visuals.IsVisible), TourArea, TourSpotPlace);
        tour.Closed += (_, _) => _tour = null;
        tour.Ended += _ =>
        {
            Activate();
            Toast.Show(this, Tour.FindItAgain);
        };
        _tour = tour;
        tour.Show();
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
    /// What the tour lies over, in the screen's pixels: the single window, when Lucent is one with room for the
    /// tour's card, and otherwise the whole of the player's screen, where the separate windows are.
    /// </summary>
    private Rect TourArea()
    {
        if (PresentationSource.FromVisual(this)?.CompositionTarget is not { } target)
        {
            return Rect.Empty;
        }

        var toPixels = target.TransformToDevice;
        if (SingleWindow.IsOn() && ActualWidth >= TourWindow.SmallestWidth && ActualHeight >= TourWindow.SmallestHeight)
        {
            return new Rect(PointToScreen(new Point(0, 0)), new Size(ActualWidth * toPixels.M11, ActualHeight * toPixels.M22));
        }

        var screen = ScreenArea.Of(this);
        return new Rect(toPixels.Transform(screen.TopLeft), toPixels.Transform(screen.BottomRight));
    }

    /// <summary>Where something the tour points at is, in the screen's pixels, or null while it isn't showing.</summary>
    private Rect? TourSpotPlace(TourSpot spot) => spot switch
    {
        TourSpot.Sources => OnScreen(SourcesButton),
        TourSpot.WindowButtons => OnScreen(WindowToggles),
        TourSpot.VisualsButton => OnScreen(VisualsToggle),
        TourSpot.VisualChooser => OnScreen(_visuals.PreviousButton.Parent as FrameworkElement),
        TourSpot.VisualAuto => OnScreen(_visuals.BarRightControls),
        TourSpot.PanelTitle => TourPanel() is { } panel ? OnScreen(panel, new Rect(0, 0, panel.ActualWidth, Math.Min(34, panel.ActualHeight))) : null,
        TourSpot.PanelLine => TourPanelLine(),
        TourSpot.Options => OnScreen(OptionsButton),
        _ => null,
    };

    /// <summary>
    /// A panel (or window) whose title bar drags onto another to swap them: the queue, or else the library, the
    /// visuals, or the artwork. The player and the equalizer size themselves, so they don't swap.
    /// </summary>
    private FrameworkElement? TourPanel() =>
        new Window?[] { _queue, _libraryWindow, _visuals, ArtworkWindow.Current }
            .Where(window => window is { IsVisible: true })
            .Select(window => SingleWindow.Shown(window!))
            .FirstOrDefault(shown => shown.IsVisible && shown.ActualHeight >= 34);

    /// <summary>A line of the single window that drags: the side of that panel that has another panel past it.</summary>
    private Rect? TourPanelLine()
    {
        if (!SingleWindow.IsOn() || TourPanel() is not { } panel || panel.ActualHeight < 120 || OnScreen(panel) is not { } place || TourArea() is var area && area.IsEmpty)
        {
            return null;
        }

        var line = new Rect(0, 44, 6, panel.ActualHeight - 56);
        if (place.Right < area.Right - 24)
        {
            line.X = panel.ActualWidth - 3;
        }
        else if (place.Left > area.Left + 24)
        {
            line.X = -3;
        }
        else
        {
            return null;
        }

        return OnScreen(panel, line);
    }

    /// <summary>The part of something that's showing (all of it, unless <paramref name="part"/> says which), in the screen's pixels.</summary>
    private static Rect? OnScreen(FrameworkElement? element, Rect? part = null)
    {
        if (element is null || !element.IsVisible || element.ActualWidth < 1 || element.ActualHeight < 1 || PresentationSource.FromVisual(element) is null)
        {
            return null;
        }

        var rect = part ?? new Rect(0, 0, element.ActualWidth, element.ActualHeight);
        return new Rect(element.PointToScreen(rect.TopLeft), element.PointToScreen(rect.BottomRight));
    }
}
