using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Lucent.Layout;
using Path = Avalonia.Controls.Shapes.Path;

namespace Lucent.Mac.Windows;

/// <summary>
/// The tour of where things are (<see cref="Tour"/>): a see-through sheet laid over Lucent that dims it, leaves
/// what each tip points at lit with a line round it, and shows the tip on a card beside it. It's a window of
/// its own because the visuals are drawn in a Metal view inside the player's window, which nothing of the
/// player's can be drawn over. The player says where the sheet goes and where each thing is, and is asked
/// again a few times a second, so the sheet follows a window that moves or a panel that opens. The sheet
/// takes every click and key while it's up, what's lit included: the tour is looked at, then Lucent is used.
/// Esc skips, and the arrow keys go back and on.
/// </summary>
public sealed class TourWindow : Window
{
    /// <summary>The smallest sheet the card fits on with room to point: a smaller single window gets its whole screen dimmed instead.</summary>
    public const double SmallestWidth = 640;

    public const double SmallestHeight = 440;

    private const double CardWidth = 400;

    private readonly Func<IReadOnlyList<TourStep>> _write;
    private IReadOnlyList<TourStep> _steps;
    private readonly Func<Rect> _area;
    private readonly Func<TourSpot, Rect?> _find;
    private readonly Path _dim = new() { Fill = new SolidColorBrush(Color.FromArgb(0x99, 5, 5, 10)) };
    private readonly Canvas _layer = new();
    private readonly List<Border> _rings = new();
    private readonly Border _card;
    private readonly TextBlock _heading = new() { FontSize = 10.5, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBlock _title = new() { FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock _body = new() { FontSize = 13, LineHeight = 19.5, TextWrapping = TextWrapping.Wrap, Opacity = 0.86, Margin = new Thickness(0, 0, 0, 12) };
    private readonly WrapPanel _keys = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _skip;
    private readonly Button _back;
    private readonly Button _next;
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private int _index;
    private string _laid = "";

    /// <param name="steps">Writes the cards, the welcome first, for how Lucent is set up now.</param>
    /// <param name="area">Where the sheet goes: a rectangle of the screen, in the windows' units.</param>
    /// <param name="find">Where a thing a tip points at is on the screen, in the windows' units, or null while it isn't showing.</param>
    public TourWindow(Func<IReadOnlyList<TourStep>> steps, Func<Rect> area, Func<TourSpot, Rect?> find)
    {
        _write = steps;
        _steps = steps();
        _area = area;
        _find = find;

        Title = "Lucent tour";
        SystemDecorations = SystemDecorations.None;
        // All but clear, not clear, so the sheet takes the mouse over what's lit too, as it does on Windows.
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = true;
        this[!FontFamilyProperty] = new DynamicResourceExtension("UiFont");
        AutomationProperties.SetName(this, "Lucent tour");

        Paint(_heading, TextBlock.ForegroundProperty, "AccentBrush");
        Paint(_title, TextBlock.ForegroundProperty, "TextBrush");
        Paint(_body, TextBlock.ForegroundProperty, "TextBrush");

        _skip = TextButton(() => End(finished: false));
        Paint(_skip, ForegroundProperty, "MutedTextBrush");
        _skip.HorizontalAlignment = HorizontalAlignment.Left;
        _back = TextButton(() => Go(-1));
        _back.Content = "Back";
        _back.Margin = new Thickness(0, 0, 8, 0);
        _next = TextButton(() => Go(1));
        Paint(_next, BackgroundProperty, "AccentBrush");
        Paint(_next, ForegroundProperty, "AccentForegroundBrush");

        var moves = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { _back, _next } };
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { _skip, _dots, moves } };
        Grid.SetColumn(_dots, 1);
        Grid.SetColumn(moves, 2);

        _card = new Border
        {
            Padding = new Thickness(20, 18, 20, 16),
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            BoxShadow = BoxShadows.Parse("0 0 30 0 #B3000000"),
            Child = new StackPanel { Children = { _heading, _title, _body, _keys, buttons } },
        };
        Paint(_card, Border.BackgroundProperty, "SurfaceRaisedBrush");
        Paint(_card, Border.BorderBrushProperty, "HairlineBrush");
        _layer.Children.Add(_card);
        Content = new Grid { Children = { _dim, _layer } };

        // Before the card's buttons see them, so Enter and Space always go on, whichever button was last pressed.
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        Opened += (_, _) =>
        {
            Show(0);
            Activate();
            Focus();
        };
        _watch.Tick += (_, _) => Follow();
        _watch.Start();
        Closed += (_, _) => _watch.Stop();
    }

    /// <summary>How many cards there are, the welcome among them.</summary>
    public int Cards => _steps.Count;

    /// <summary>The sheet's size as it was last laid out, what's lit on the card that's showing, and where the card is, all in the sheet's units.</summary>
    public (double Width, double Height) Sheet { get; private set; }

    public IReadOnlyList<TileRect> Lit { get; private set; } = Array.Empty<TileRect>();

    public TileRect Card { get; private set; }

    /// <summary>The tour was skipped or gone through to its end (true), by whoever was looking at it: not closed along with Lucent.</summary>
    public event Action<bool>? Ended;

    /// <summary>Gives a control one of the theme's colours, which follows the theme as it changes.</summary>
    private static void Paint(AvaloniaObject control, AvaloniaProperty property, string brush) =>
        control[!property] = new DynamicResourceExtension(brush);

    private Button TextButton(Action click)
    {
        var button = new Button { Height = 28, Padding = new Thickness(12, 0, 12, 0), FontSize = 12 };
        if (Application.Current?.TryFindResource("PillButton", out var theme) == true && theme is ControlTheme pill)
        {
            button.Theme = pill;
        }

        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Keeps the sheet where Lucent is. A tour that can't be laid out goes away rather than take Lucent with it.</summary>
    private void Follow()
    {
        try
        {
            Lay();
        }
        catch (Exception ex)
        {
            Lucent.Mac.ErrorLog.Write("Tour", ex);
            _watch.Stop();
            Close();
        }
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                End(finished: false);
                break;
            case Key.Right or Key.Enter or Key.Space:
                Go(1);
                break;
            case Key.Left:
                Go(-1);
                break;
        }

        // Nothing typed here reaches the player's keys underneath.
        e.Handled = true;
    }

    private void Go(int by)
    {
        if (_index + by >= _steps.Count)
        {
            End(finished: true);
        }
        else if (_index + by >= 0)
        {
            Show(_index + by);
        }
    }

    private void End(bool finished)
    {
        Close();
        Ended?.Invoke(finished);
    }

    /// <summary>Shows one of the cards: 0 is the welcome.</summary>
    public void Show(int index)
    {
        // Written afresh for each card: a tip's words go by how Lucent is set up now, which a key or a menu can change.
        _steps = _write();
        _index = Math.Clamp(index, 0, _steps.Count - 1);
        index = _index;
        var step = _steps[index];
        _heading.Text = Tour.Heading(index, _steps.Count);
        _title.Text = step.Title;
        _body.Text = step.Body;

        _keys.Children.Clear();
        foreach (var key in step.Keys)
        {
            var name = new TextBlock { Text = key.Key, FontSize = 11.5, FontWeight = FontWeight.SemiBold };
            Paint(name, TextBlock.ForegroundProperty, "TextBrush");
            var cap = new Border { CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1, 1, 1, 2), Padding = new Thickness(6, 0, 6, 1), Child = name };
            Paint(cap, Border.BackgroundProperty, "HoverBrush");
            Paint(cap, Border.BorderBrushProperty, "HairlineBrush");
            var does = new TextBlock { Text = key.Does, FontSize = 11.5, Margin = new Thickness(6, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            Paint(does, TextBlock.ForegroundProperty, "MutedTextBrush");
            _keys.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6), Children = { cap, does } });
        }

        _keys.IsVisible = step.Keys.Count > 0;

        _dots.Children.Clear();
        for (var tip = 1; tip < _steps.Count && index > 0; tip++)
        {
            var dot = new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(3, 0, 3, 0) };
            Paint(dot, Border.BackgroundProperty, tip == index ? "AccentBrush" : "HairlineBrush");
            _dots.Children.Add(dot);
        }

        // Kept in the row while it says nothing, so the dots stay in the middle.
        _skip.Content = Tour.SkipText(index, _steps.Count);
        _skip.Opacity = _skip.Content is null ? 0 : 1;
        _skip.IsHitTestVisible = _skip.Content is not null;
        _back.IsVisible = index > 0;
        _next.Content = Tour.NextText(index, _steps.Count);
        _laid = "";
        Lay();
    }

    /// <summary>Puts the sheet over its area, cuts what this tip points at out of the dimming, and places the card.</summary>
    private void Lay()
    {
        var area = _area();
        if (area.Width < 1 || area.Height < 1)
        {
            return;
        }

        var found = _steps[_index].Spots.Select(_find).OfType<Rect>().ToList();
        // Laid out again only when something has moved: the sheet is asked about several times a second.
        // The sheet's own place counts: macOS carries it along when the player's moved, and it has to come back.
        var now = $"{area}|{string.Join("|", found)}|{(IsVisible ? Placement.BoundsOf(this).Position : default)}";
        if (now == _laid)
        {
            return;
        }

        _laid = now;
        Placement.Place(this, area.X, area.Y, area.Width, area.Height);
        var whole = new Rect(0, 0, area.Width, area.Height);
        var spots = new List<TileRect>();
        foreach (var rect in found)
        {
            var spot = new Rect(rect.X - area.X - 5, rect.Y - area.Y - 5, rect.Width + 10, rect.Height + 10).Intersect(whole);
            if (spot.Width > 2 && spot.Height > 2)
            {
                spots.Add(new TileRect(spot.X, spot.Y, spot.Width, spot.Height));
            }
        }

        // The whole sheet and each spot in one shape: where two of its pieces lie over each other nothing is filled.
        var shape = new GeometryGroup { FillRule = FillRule.EvenOdd };
        shape.Children.Add(new RectangleGeometry(whole));
        while (_rings.Count < spots.Count)
        {
            var ring = new Border { BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(8), IsHitTestVisible = false };
            Paint(ring, Border.BorderBrushProperty, "AccentBrush");
            _rings.Add(ring);
            _layer.Children.Insert(0, ring);
        }

        for (var i = 0; i < _rings.Count; i++)
        {
            _rings[i].IsVisible = i < spots.Count;
            if (i < spots.Count)
            {
                shape.Children.Add(new RectangleGeometry(new Rect(spots[i].Left, spots[i].Top, spots[i].Width, spots[i].Height), 8, 8));
                Canvas.SetLeft(_rings[i], spots[i].Left);
                Canvas.SetTop(_rings[i], spots[i].Top);
                _rings[i].Width = spots[i].Width;
                _rings[i].Height = spots[i].Height;
            }
        }

        _dim.Data = shape;

        _card.Width = Math.Min(CardWidth, Math.Max(200, area.Width - 2 * Tour.Gap));
        // Laid out now, so the card's height is the height of what it says on this tip.
        UpdateLayout();
        var place = Tour.PlaceCard(area.Width, area.Height, spots, _card.Width, _card.DesiredSize.Height);
        Canvas.SetLeft(_card, place.Left);
        Canvas.SetTop(_card, place.Top);
        Sheet = (area.Width, area.Height);
        Lit = spots;
        Card = new TileRect(place.Left, place.Top, _card.Width, _card.DesiredSize.Height);
    }
}
