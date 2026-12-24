using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Lucent.Layout;

namespace Lucent.Windows;

/// <summary>
/// The tour of where things are (<see cref="Tour"/>): a see-through sheet laid over Lucent that dims it, leaves
/// what each tip points at lit with a line round it, and shows the tip on a card beside it. It's a window of
/// its own because the visuals are drawn in a window of theirs inside the player's, which nothing of the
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
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;

    private readonly Func<IReadOnlyList<TourStep>> _write;
    private IReadOnlyList<TourStep> _steps;
    private readonly Func<Rect> _area;
    private readonly Func<TourSpot, Rect?> _find;
    private readonly Path _dim = new() { Fill = new SolidColorBrush(Color.FromArgb(0x99, 5, 5, 10)) };
    private readonly Canvas _layer = new();
    private readonly List<Border> _rings = new();
    private readonly Border _card;
    private readonly TextBlock _heading = new() { FontSize = 10.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBlock _title = new() { FontSize = 18, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock _body = new() { FontSize = 13, LineHeight = 19.5, TextWrapping = TextWrapping.Wrap, Opacity = 0.86, Margin = new Thickness(0, 0, 0, 12) };
    private readonly WrapPanel _keys = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _skip;
    private readonly Button _back;
    private readonly Button _next;
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private int _index;
    private string _laid = "";

    /// <param name="owner">The player, which the sheet stays over.</param>
    /// <param name="steps">Writes the cards, the welcome first, for how Lucent is set up now.</param>
    /// <param name="area">Where the sheet goes: a rectangle of the screen, in pixels.</param>
    /// <param name="find">Where a thing a tip points at is on the screen, in pixels, or null while it isn't showing.</param>
    public TourWindow(Window owner, Func<IReadOnlyList<TourStep>> steps, Func<Rect> area, Func<TourSpot, Rect?> find)
    {
        _write = steps;
        _steps = steps();
        _area = area;
        _find = find;

        Owner = owner;
        Title = "Lucent tour";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        // All but clear, not clear: a layered window's clear pixels let the mouse through to what's under them, and a
        // window pressed through the sheet would come in front of it.
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        // Opens over the player, on the player's screen, and is put exactly in place once it has a handle.
        Left = owner.Left;
        Top = owner.Top;
        Width = Math.Max(1, owner.ActualWidth);
        Height = Math.Max(1, owner.ActualHeight);
        SetResourceReference(FontFamilyProperty, "UiFont");
        AutomationProperties.SetName(this, "Lucent tour");

        _heading.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        _title.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        _body.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        _skip = TextButton(() => End(finished: false));
        _skip.SetResourceReference(ForegroundProperty, "MutedTextBrush");
        _skip.HorizontalAlignment = HorizontalAlignment.Left;
        _back = TextButton(() => Go(-1));
        _back.Content = "Back";
        _back.Margin = new Thickness(0, 0, 8, 0);
        _next = TextButton(() => Go(1));
        _next.SetResourceReference(BackgroundProperty, "AccentBrush");
        _next.SetResourceReference(ForegroundProperty, "AccentForegroundBrush");

        var moves = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { _back, _next } };
        var buttons = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto },
            },
            Children = { _skip, _dots, moves },
        };
        Grid.SetColumn(_dots, 1);
        Grid.SetColumn(moves, 2);

        _card = new Border
        {
            Padding = new Thickness(20, 18, 20, 16),
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 0, Opacity = 0.7 },
            Child = new StackPanel { Children = { _heading, _title, _body, _keys, buttons } },
        };
        _card.SetResourceReference(Border.BackgroundProperty, "SurfaceRaisedBrush");
        _card.SetResourceReference(Border.BorderBrushProperty, "HairlineBrush");
        _layer.Children.Add(_card);
        Content = new Grid { Children = { _dim, _layer } };

        PreviewKeyDown += OnKey;
        Loaded += (_, _) =>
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

    private Button TextButton(Action click)
    {
        var button = new Button { Style = (Style)FindResource("PillButton"), Height = 28, Padding = new Thickness(12, 0, 12, 0), FontSize = 12 };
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
            Lucent.ErrorLog.Write("Tour", ex);
            _watch.Stop();
            Close();
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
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
            var name = new TextBlock { Text = key.Key, FontSize = 11.5, FontWeight = FontWeights.SemiBold };
            name.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            var cap = new Border { CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1, 1, 1, 2), Padding = new Thickness(6, 0, 6, 1), Child = name };
            cap.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
            cap.SetResourceReference(Border.BorderBrushProperty, "HairlineBrush");
            var does = new TextBlock { Text = key.Does, FontSize = 11.5, Margin = new Thickness(6, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            does.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            _keys.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6), Children = { cap, does } });
        }

        _keys.Visibility = step.Keys.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        _dots.Children.Clear();
        for (var tip = 1; tip < _steps.Count && index > 0; tip++)
        {
            var dot = new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(3, 0, 3, 0) };
            dot.SetResourceReference(Border.BackgroundProperty, tip == index ? "AccentBrush" : "HairlineBrush");
            _dots.Children.Add(dot);
        }

        _skip.Content = Tour.SkipText(index, _steps.Count);
        _skip.Visibility = _skip.Content is null ? Visibility.Hidden : Visibility.Visible;
        _back.Visibility = index > 0 ? Visibility.Visible : Visibility.Collapsed;
        _next.Content = Tour.NextText(index, _steps.Count);
        _laid = "";
        Lay();
    }

    /// <summary>Puts the sheet over its area, cuts what this tip points at out of the dimming, and places the card.</summary>
    private void Lay()
    {
        var handle = new WindowInteropHelper(this).Handle;
        var area = _area();
        if (handle == IntPtr.Zero || area.IsEmpty || area.Width < 1 || area.Height < 1)
        {
            return;
        }

        var found = _steps[_index].Spots.Select(_find).OfType<Rect>().ToList();
        // Laid out again only when something has moved: the sheet is asked about several times a second.
        var now = $"{area}|{string.Join("|", found)}|{VisualTreeHelper.GetDpi(this).DpiScaleX}";
        if (now == _laid)
        {
            return;
        }

        var scaleBefore = VisualTreeHelper.GetDpi(this).DpiScaleX;
        SetWindowPos(handle, IntPtr.Zero, (int)Math.Round(area.X), (int)Math.Round(area.Y), (int)Math.Round(area.Width), (int)Math.Round(area.Height),
            SWP_NOZORDER | SWP_NOACTIVATE);
        if (VisualTreeHelper.GetDpi(this).DpiScaleX != scaleBefore)
        {
            // It landed on a screen with other scaling, and was resized for it on the way: back to the pixels asked for.
            SetWindowPos(handle, IntPtr.Zero, (int)Math.Round(area.X), (int)Math.Round(area.Y), (int)Math.Round(area.Width), (int)Math.Round(area.Height),
                SWP_NOZORDER | SWP_NOACTIVATE);
        }

        // In the sheet's own units from here on: the screen it's on now says how many pixels each is.
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var width = area.Width / scale;
        var height = area.Height / scale;
        var whole = new Rect(0, 0, width, height);
        var spots = new List<TileRect>();
        foreach (var rect in found)
        {
            var spot = new Rect((rect.X - area.X) / scale - 5, (rect.Y - area.Y) / scale - 5, rect.Width / scale + 10, rect.Height / scale + 10);
            spot.Intersect(whole);
            if (!spot.IsEmpty && spot.Width > 2 && spot.Height > 2)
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
            ring.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            _rings.Add(ring);
            _layer.Children.Insert(0, ring);
        }

        for (var i = 0; i < _rings.Count; i++)
        {
            _rings[i].Visibility = i < spots.Count ? Visibility.Visible : Visibility.Collapsed;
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

        _card.Width = Math.Min(CardWidth, Math.Max(200, width - 2 * Tour.Gap));
        // Laid out now, so the card's height is the height of what it says on this tip.
        UpdateLayout();
        var place = Tour.PlaceCard(width, height, spots, _card.Width, _card.ActualHeight);
        Canvas.SetLeft(_card, place.Left);
        Canvas.SetTop(_card, place.Top);
        Sheet = (width, height);
        Lit = spots;
        Card = new TileRect(place.Left, place.Top, _card.Width, _card.ActualHeight);
        // Kept once the sheet is where it was asked to be, at the scaling the sums above used.
        _laid = VisualTreeHelper.GetDpi(this).DpiScaleX == scale ? now : "";
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
}
