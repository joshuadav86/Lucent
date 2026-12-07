using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Lucent.Layout;
using Lucent.Mac.Windows;

namespace Lucent.Mac;

// Rearranging the single window's panels by hand (MainWindow.SingleWindow.cs has the rest of it):
//   - Dragging a panel by its title bar onto another panel swaps the two, as dragging one window onto another
//     does (an outline says "Swap with …"); the swaps are kept (AppSettings.SingleWindowSwaps) and laid out
//     again whenever the panels are. Not the player or the equalizer, which size themselves.
//   - The lines between panels can be dragged to make the panels either side bigger or smaller (PanelDividers
//     in Lucent.Core), down to their smallest; the player's column is carried along between the panels either
//     side of it. Each line moved is kept (AppSettings.SingleWindowDividers) and moved again from wherever the
//     layout puts it, so it stays moved as the window's resized. The line under the equalizer folds it
//     (EqualizerWindow.Fold.cs) to give the panel under it room. The line beside the player's column, with
//     nothing on the column's other side, makes the column wider: the library or queue under the player grows
//     and the player and equalizer lay their insides out across it. Tidy layout (Shift+D) forgets the swaps and
//     the lines moved.
//   - The line under the player makes the player itself bigger or smaller, as dragging its edge does when it's
//     a window of its own: everything in it scales, from its usual size up to 2.5 times, as far as the other
//     panels still fit. Its size is kept as the player's size is (AppSettings.PlayerScale; ⌘0 puts it back).
public partial class MainWindow
{
    /// <summary>A panel being dragged by its title bar, to swap with the panel it's dropped on.</summary>
    private sealed class PanelDrag
    {
        public PanelDrag(Pane pane, string key, Point start)
        {
            Pane = pane;
            Key = key;
            Start = start;
        }

        public Pane Pane { get; }

        public string Key { get; }

        public Point Start { get; }

        /// <summary>It's moved far enough to be a drag rather than a click.</summary>
        public bool Moving { get; set; }

        /// <summary>The panel it would swap with if dropped now, or null.</summary>
        public string? Target { get; set; }
    }

    /// <summary>What a grip's for: a line, and which of its edges (0, or the far side of the column it carries).</summary>
    private sealed record GripFor(DividerLine Line, double Edge);

    /// <summary>A line between panels being dragged.</summary>
    private sealed record DividerDrag(Border Grip, DividerLine Line, Point Start, double From, double Least, double Most);

    /// <summary>
    /// The line under the player being dragged: where the drag began, the player's size and its panel's height then, and
    /// the least and most times that size it can be.
    /// </summary>
    private sealed record PlayerSizeDrag(Point Start, double Scale, double Height, double Least, double Most);

    /// <summary>How far a panel's dragged before it's a drag, not a click.</summary>
    private const double PanelDragStart = 6;

    private readonly List<Border> _grips = new();
    private PanelDrag? _panelDrag;
    private DividerDrag? _dividerDrag;
    private Border? _swapOutline;

    /// <summary>The strip over the line under the player, which makes the player bigger or smaller.</summary>
    private Border? _playerGrip;
    private PlayerSizeDrag? _playerSizeDrag;

    /// <summary>The panels and where the layout put them (before any lines were moved) when they were last laid out.</summary>
    private List<TileWindow>? _laidOutTiles;
    private TileResult? _laidOutBase;
    private TileResult? _laidOut;

    /// <summary>
    /// Where the panels would be as windows of their own, when they were last laid out: the equalizer unfolded and the
    /// player's column its own width (PanelDividers.AsWindows).
    /// </summary>
    private TileResult? _asWindows;

    /// <summary>Where the panels are shown: laid out, the lines moved, and the player and equalizer stretched over any space beside them.</summary>
    private TileResult? _shown;

    /// <summary>Hooks a new panel up to be dragged by its title bar.</summary>
    private void WatchPanelDrags(Border box)
    {
        box.PointerMoved += OnPanelDragMoved;
        box.PointerReleased += OnPanelDragReleased;
        box.PointerCaptureLost += (_, _) => EndPanelDrag(swap: false);
    }

    /// <summary>Forgets the drags and the lines' grips, as single window ends.</summary>
    private void ForgetPanelDrags()
    {
        _panelDrag = null;
        _dividerDrag = null;
        _swapOutline = null;
        _grips.Clear();
        _playerGrip = null;
        _playerSizeDrag = null;
        _laidOutTiles = null;
        _laidOutBase = null;
        _laidOut = null;
        _asWindows = null;
        _shown = null;
    }

    /// <summary>The layout with the lines moved by hand moved too, kept for dragging. The panels go where it says.</summary>
    private TileResult WithDividers(TileResult layout, List<TileWindow> tiles)
    {
        var moved = PanelDividers.Apply(layout, tiles, _settings.SingleWindowDividers);
        _laidOutTiles = tiles;
        _laidOutBase = layout;
        _laidOut = moved;
        _asWindows = PanelDividers.AsWindows(layout, tiles, _settings.SingleWindowDividers);
        if (_dividerDrag is null)
        {
            ShowGrips(moved, tiles);
        }

        return moved;
    }

    /// <summary>
    /// How far each panel's place changes as the windows go when single window ends, the player and the equalizer windows
    /// that size themselves again. With the equalizer at its own height, not folded, the panels under it move down and give
    /// up just that much, so they still end where they did. With the player's column its own width, not made wider, the
    /// panels under the player are that width too and the ones beside the column take the room back, so they still meet it.
    /// Only the panels that change, by name. The player and the equalizer themselves only change in height here: where
    /// they go at their own width is kept apart (_unstretched), as they can be stretched over empty space too.
    /// </summary>
    private Dictionary<string, (double Left, double Top, double Width, double Height)> WindowChanges()
    {
        var changes = new Dictionary<string, (double Left, double Top, double Width, double Height)>();
        if (_asWindows is null || _laidOutTiles is null || _laidOut is null)
        {
            return changes;
        }

        var sizesItself = _laidOutTiles.Where(tile => tile.FixedSize).Select(tile => tile.Key).ToHashSet();
        foreach (var (key, place) in _laidOut.Places)
        {
            if (!_asWindows.Places.TryGetValue(key, out var open))
            {
                continue;
            }

            var change = sizesItself.Contains(key)
                ? (Left: 0.0, Top: open.Top - place.Top, Width: 0.0, Height: open.Height - place.Height)
                : (Left: open.Left - place.Left, Top: open.Top - place.Top, Width: open.Width - place.Width, Height: open.Height - place.Height);
            if (Math.Abs(change.Left) > 0.1 || Math.Abs(change.Top) > 0.1 || Math.Abs(change.Width) > 0.1 || Math.Abs(change.Height) > 0.1)
            {
                changes[key] = change;
            }
        }

        return changes;
    }

    /// <summary>
    /// For the layout check: the line under the equalizer dragged up as far as <paramref name="by"/> (or as far as it goes),
    /// as a drag leaves it, and the panels laid out again. Gives back the panels under it and how far the line moved, or
    /// null if there's no such line (nothing under the equalizer).
    /// </summary>
    internal (string Under, double Moved)? FoldEqualizer(double by)
    {
        if (_laidOutBase is null || _laidOutTiles?.FirstOrDefault(tile => tile.Kind == TileKind.Equalizer) is not { } equalizer)
        {
            return null;
        }

        // Moved as the last line moved, from where the layout and the other lines moved put it, as a drag does.
        bool Under(DividerLine line) => line.Across && line.Before.SequenceEqual(new[] { equalizer.Key });
        var others = _settings.SingleWindowDividers.Where(divider => !(divider.Across && divider.Before.SequenceEqual(new[] { equalizer.Key }))).ToList();
        var without = PanelDividers.Apply(_laidOutBase, _laidOutTiles, others);
        if (PanelDividers.Lines(without.Places, _laidOutTiles).FirstOrDefault(Under) is not { } line)
        {
            return null;
        }

        var (least, _) = PanelDividers.Room(line, without.Places, _laidOutTiles);
        var offset = Math.Max(-by, least);
        _settings.SingleWindowDividers = others;
        PanelDividers.Remember(_settings.SingleWindowDividers, line, offset);
        Retile();
        return (string.Join(" and ", line.After), offset);
    }

    /// <summary>
    /// For the layout check: the line beside the player's column (between it and the panels beside it, the visuals) dragged
    /// out as far as <paramref name="by"/> (or as far as it goes), as a drag leaves it, and the panels laid out again. Gives
    /// back the panels in the column, the ones beside it that gave way, and how far the line moved (less than 0 when the
    /// column's on the right), or null if there's no such line (the column's carried between panels either side instead).
    /// </summary>
    internal (IReadOnlyList<string> Column, IReadOnlyList<string> Beside, double Moved)? WidenPlayerColumn(double by)
    {
        if (_laidOutBase is null || _laidOutTiles is null)
        {
            return null;
        }

        static bool Beside(DividerLine line) => !line.Across && line.Carries.Count == 0 && (line.Before.Contains("Player") || line.After.Contains("Player"));
        var others = _settings.SingleWindowDividers.Where(divider => !(!divider.Across && divider.Carried.Count == 0
            && (divider.Before.Contains("Player") || divider.After.Contains("Player")))).ToList();
        var without = PanelDividers.Apply(_laidOutBase, _laidOutTiles, others);
        if (PanelDividers.Lines(without.Places, _laidOutTiles).FirstOrDefault(Beside) is not { } line)
        {
            return null;
        }

        var onLeft = line.Before.Contains("Player");
        var (least, most) = PanelDividers.Room(line, without.Places, _laidOutTiles);
        var offset = onLeft ? Math.Min(by, most) : Math.Max(-by, least);
        _settings.SingleWindowDividers = others;
        PanelDividers.Remember(_settings.SingleWindowDividers, line, offset);
        Retile();
        return (onLeft ? line.Before : line.After, onLeft ? line.After : line.Before, offset);
    }

    /// <summary>
    /// For the layout check: the line under the player dragged down until the player is <paramref name="times"/> its size
    /// (or as big as the panels leave room for), as a drag leaves it. Gives back the player's size before and after (1 is
    /// its usual size), or null if there's no line there to drag.
    /// </summary>
    internal (double From, double To)? SizePlayerByLine(double times)
    {
        if (PlayerSizes() is not { } sizes)
        {
            return null;
        }

        var from = PlayerScale;
        SizePlayerPanel(from * Math.Clamp(times, sizes.Least, sizes.Most));
        _settings.Save();
        return (from, PlayerScale);
    }

    /// <summary>For the layout check: the lines moved by hand forgotten, as Tidy layout does, and the panels laid out again.</summary>
    internal void ForgetMovedLines()
    {
        _settings.SingleWindowDividers.Clear();
        Retile();
    }

    // ---- Swapping panels ----

    /// <summary>A press on a panel's title bar: the start of dragging it onto another. False if it isn't a panel that can swap.</summary>
    private bool StartPanelDrag(Visual from, PointerPressedEventArgs e)
    {
        if (_paneArea is null || _laidOutTiles is null || PaneAt(from) is not { } pane || KeyOf(pane) is not { } key
            || _laidOutTiles.FirstOrDefault(tile => tile.Key == key) is not { FixedSize: false })
        {
            return false;
        }

        _panelDrag = new PanelDrag(pane, key, e.GetPosition(_paneArea));
        e.Pointer.Capture(pane.Box);
        return true;
    }

    private void OnPanelDragMoved(object? sender, PointerEventArgs e)
    {
        if (_panelDrag is not { } drag || sender != drag.Pane.Box || _paneArea is null || _laidOut is null || _laidOutTiles is null)
        {
            return;
        }

        var at = e.GetPosition(_paneArea);
        if (!drag.Moving)
        {
            if (Math.Abs(at.X - drag.Start.X) < PanelDragStart && Math.Abs(at.Y - drag.Start.Y) < PanelDragStart)
            {
                return;
            }

            drag.Moving = true;
            drag.Pane.Box.Opacity = 0.6;
        }

        drag.Target = SwapTargetAt(drag.Key, at);
        ShowSwapOutline(drag.Target);
    }

    private void OnPanelDragReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_panelDrag is not { } drag || sender != drag.Pane.Box)
        {
            return;
        }

        e.Handled = true;
        EndPanelDrag(swap: true);
        e.Pointer.Capture(null);
    }

    private void EndPanelDrag(bool swap)
    {
        if (_panelDrag is not { } drag)
        {
            return;
        }

        _panelDrag = null;
        drag.Pane.Box.Opacity = 1;
        ShowSwapOutline(null);
        if (swap && drag.Moving && drag.Target is { } target)
        {
            WindowSwap.Remember(_settings.SingleWindowSwaps, drag.Key, target);
            _settings.Save();
            Retile();
        }
    }

    /// <summary>The panel a panel dropped here would swap with, as WindowSwap decides for windows, or null.</summary>
    private string? SwapTargetAt(string key, Point at)
    {
        if (_laidOut is null || _laidOutTiles is null || !_laidOut.Places.TryGetValue(key, out var place))
        {
            return null;
        }

        var tiles = _laidOutTiles.ToDictionary(tile => tile.Key);
        var dragged = tiles[key];
        var others = _laidOut.Places.Where(entry => entry.Key != key && tiles.ContainsKey(entry.Key)).ToList();
        var candidates = others.Select(entry => new SwapCandidate(entry.Value, tiles[entry.Key].MinWidth, tiles[entry.Key].MinHeight,
            !tiles[entry.Key].FixedSize)).ToList();
        var index = WindowSwap.TargetAt(at.X, at.Y, new SwapCandidate(place, dragged.MinWidth, dragged.MinHeight, true), candidates, WindowSwap.Depth);
        return index < 0 ? null : others[index].Key;
    }

    /// <summary>Outlines the panel a drop would swap with, saying so, or takes the outline away.</summary>
    private void ShowSwapOutline(string? target)
    {
        if (_paneArea is null)
        {
            return;
        }

        if (target is null || _laidOut is null || !_laidOut.Places.TryGetValue(target, out var place))
        {
            if (_swapOutline is not null)
            {
                _paneArea.Children.Remove(_swapOutline);
                _swapOutline = null;
            }

            return;
        }

        if (_swapOutline is null)
        {
            _swapOutline = new Border
            {
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(6),
                BorderBrush = ThemeBrush("AccentBrush") ?? Brushes.DodgerBlue,
                Background = new SolidColorBrush(Colors.Black, 0.35),
                IsHitTestVisible = false,
                ZIndex = 20,
                Child = new TextBlock
                {
                    FontSize = 15,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = ThemeBrush("TextBrush") ?? Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            _paneArea.Children.Add(_swapOutline);
        }

        ((TextBlock)_swapOutline.Child!).Text = $"Swap with {target}";
        Canvas.SetLeft(_swapOutline, place.Left);
        Canvas.SetTop(_swapOutline, place.Top);
        _swapOutline.Width = place.Width;
        _swapOutline.Height = place.Height;
    }

    /// <summary>The name a panel's laid out by.</summary>
    private static string? KeyOf(Pane pane) => WindowLocks.NameOf(pane.Window) ?? TileKindOf(pane.Window)?.ToString();

    private IBrush? ThemeBrush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var found) ? found as IBrush : null;

    // ---- Moving the lines between panels ----

    /// <summary>A strip over each line between panels that can be dragged, with the cursor for dragging it.</summary>
    private void ShowGrips(TileResult layout, List<TileWindow> tiles)
    {
        if (_paneArea is null)
        {
            return;
        }

        foreach (var old in _grips)
        {
            _paneArea.Children.Remove(old);
        }

        _grips.Clear();
        foreach (var line in PanelDividers.Lines(layout.Places, tiles))
        {
            // A line carrying the player's column along can be dragged by either of the column's edges.
            foreach (var edge in line.CarriedWidth > 0 ? new[] { 0, line.CarriedWidth } : new[] { 0.0 })
            {
                AddGrip(line, edge);
            }
        }
    }

    private void AddGrip(DividerLine line, double edge)
    {
            var grip = new Border
            {
                Background = Brushes.Transparent,
                Opacity = 0.6,
                Cursor = new Cursor(line.Across ? StandardCursorType.SizeNorthSouth : StandardCursorType.SizeWestEast),
                ZIndex = 10,
                Tag = new GripFor(line, edge),
            };
            PlaceGrip(grip, line, edge);
            grip.PointerEntered += (_, _) => grip.Background = ThemeBrush("AccentBrush") ?? Brushes.DodgerBlue;
            grip.PointerExited += (_, _) =>
            {
                if (_dividerDrag?.Grip != grip)
                {
                    grip.Background = Brushes.Transparent;
                }
            };
            grip.PointerPressed += OnGripPressed;
            grip.PointerMoved += OnGripMoved;
            grip.PointerReleased += OnGripReleased;
            grip.PointerCaptureLost += (_, _) => EndDividerDrag();
            _paneArea!.Children.Add(grip);
            _grips.Add(grip);
    }

    private static void PlaceGrip(Border grip, DividerLine line, double offset)
    {
        var half = PanelDividers.Grip / 2;
        if (line.Across)
        {
            Canvas.SetLeft(grip, line.Start);
            Canvas.SetTop(grip, line.Position + offset - half);
            grip.Width = line.End - line.Start;
            grip.Height = PanelDividers.Grip;
        }
        else
        {
            Canvas.SetLeft(grip, line.Position + offset - half);
            Canvas.SetTop(grip, line.Start);
            grip.Width = PanelDividers.Grip;
            grip.Height = line.End - line.Start;
        }
    }

    private void OnGripPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border { Tag: GripFor { Line: var shown } } grip || _paneArea is null || _laidOutBase is null || _laidOutTiles is null
            || !e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed)
        {
            return;
        }

        // Moved as the last line moved, from where it is with the others moved.
        var others = _settings.SingleWindowDividers.Where(divider => !shown.Is(divider)).ToList();
        var from = _settings.SingleWindowDividers.FirstOrDefault(shown.Is)?.Offset ?? 0;
        var without = PanelDividers.Apply(_laidOutBase, _laidOutTiles, others);
        if (PanelDividers.Lines(without.Places, _laidOutTiles).FirstOrDefault(shown.Is) is not { } line)
        {
            return;
        }

        var (least, most) = PanelDividers.Room(line, without.Places, _laidOutTiles);
        _settings.SingleWindowDividers = others;
        from = Math.Clamp(from, least, most);
        PanelDividers.Remember(_settings.SingleWindowDividers, line, from);
        _dividerDrag = new DividerDrag(grip, line, e.GetPosition(_paneArea), from, least, most);
        e.Pointer.Capture(grip);
        e.Handled = true;
    }

    private void OnGripMoved(object? sender, PointerEventArgs e)
    {
        if (_dividerDrag is not { } drag || sender != drag.Grip || _paneArea is null)
        {
            return;
        }

        var at = e.GetPosition(_paneArea);
        var offset = Math.Clamp(drag.From + (drag.Line.Across ? at.Y - drag.Start.Y : at.X - drag.Start.X), drag.Least, drag.Most);
        PanelDividers.Remember(_settings.SingleWindowDividers, drag.Line, offset);
        foreach (var grip in _grips)
        {
            if (grip.Tag is GripFor { } other && other.Line.Is(drag.Line))
            {
                PlaceGrip(grip, drag.Line, other.Edge + offset);
            }
        }

        Retile();
    }

    private void OnGripReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dividerDrag is not { } drag || sender != drag.Grip)
        {
            return;
        }

        e.Handled = true;
        e.Pointer.Capture(null);
        EndDividerDrag();
    }

    private void EndDividerDrag()
    {
        if (_dividerDrag is not { } drag)
        {
            return;
        }

        _dividerDrag = null;
        drag.Grip.Background = Brushes.Transparent;
        _settings.Save();
        // The grips again, for the lines where they are now.
        Retile();
    }

    // ---- The line under the player, which makes the player bigger or smaller ----

    /// <summary>
    /// How far the line under the player can take the player's size from what it is now, as times that size: down to its
    /// usual size, and up to 2.5 times that or as big as the other panels leave room for (SingleWindowLayout.RoomToGrow).
    /// Null when there's no such line: a classic skin's player keeps its skin's size, and with nothing under the player
    /// there's no line to drag.
    /// </summary>
    private (double Least, double Most)? PlayerSizes()
    {
        if (IsClassic || _paneArea is not { Bounds: { Width: > 0, Height: > 0 } area } || _laidOutTiles is null || _shown is null
            || SingleWindowLayout.Under(_shown.Places, "Player").Count == 0)
        {
            return null;
        }

        var scale = PlayerScale;
        var most = SingleWindowLayout.RoomToGrow(area.Width, area.Height, _laidOutTiles, _settings.SingleWindowStyle,
            _settings.SingleWindowSwaps, LargestPlayerScale / scale);
        return (1 / scale, most);
    }

    /// <summary>
    /// A strip over the line under the player, where it can be dragged: down makes the player bigger, up smaller. Not shown
    /// when it couldn't move either way (the player at its usual size with no room to grow), nor moved while it's dragged.
    /// </summary>
    private void ShowPlayerGrip()
    {
        if (_paneArea is null || _playerSizeDrag is not null)
        {
            return;
        }

        if (_shown is null || !_shown.Places.TryGetValue("Player", out var player) || PlayerSizes() is not { } sizes
            || sizes.Most - sizes.Least < 0.005)
        {
            if (_playerGrip is not null)
            {
                _playerGrip.IsVisible = false;
            }

            return;
        }

        if (_playerGrip is null)
        {
            var grip = new Border
            {
                Background = Brushes.Transparent,
                Opacity = 0.6,
                Cursor = new Cursor(StandardCursorType.SizeNorthSouth),
                ZIndex = 10,
            };
            grip.PointerEntered += (_, _) => grip.Background = ThemeBrush("AccentBrush") ?? Brushes.DodgerBlue;
            grip.PointerExited += (_, _) =>
            {
                if (_playerSizeDrag is null)
                {
                    grip.Background = Brushes.Transparent;
                }
            };
            grip.PointerPressed += OnPlayerGripPressed;
            grip.PointerMoved += OnPlayerGripMoved;
            grip.PointerReleased += OnPlayerGripReleased;
            grip.PointerCaptureLost += (_, _) => EndPlayerSizeDrag();
            _paneArea.Children.Add(grip);
            _playerGrip = grip;
        }

        _playerGrip.IsVisible = true;
        PlacePlayerGrip(player);
    }

    private void PlacePlayerGrip(TileRect player)
    {
        if (_playerGrip is null)
        {
            return;
        }

        Canvas.SetLeft(_playerGrip, player.Left);
        Canvas.SetTop(_playerGrip, player.Bottom - PanelDividers.Grip / 2);
        _playerGrip.Width = player.Width;
        _playerGrip.Height = PanelDividers.Grip;
    }

    private void OnPlayerGripPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border grip || _paneArea is null || !e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed
            || PlayerSizes() is not { } sizes
            || _laidOutTiles?.FirstOrDefault(tile => tile.Kind == TileKind.Player) is not { Height: > 0 } player)
        {
            return;
        }

        _playerSizeDrag = new PlayerSizeDrag(e.GetPosition(_paneArea), PlayerScale, player.Height, sizes.Least, sizes.Most);
        e.Pointer.Capture(grip);
        e.Handled = true;
    }

    private void OnPlayerGripMoved(object? sender, PointerEventArgs e)
    {
        if (_playerSizeDrag is not { } drag || _paneArea is null)
        {
            return;
        }

        // The player keeps its shape, so its height says how big it is.
        var by = Math.Clamp((drag.Height + e.GetPosition(_paneArea).Y - drag.Start.Y) / drag.Height, drag.Least, drag.Most);
        SizePlayerPanel(drag.Scale * by);
    }

    private void OnPlayerGripReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_playerSizeDrag is null)
        {
            return;
        }

        e.Handled = true;
        e.Pointer.Capture(null);
        EndPlayerSizeDrag();
    }

    private void EndPlayerSizeDrag()
    {
        if (_playerSizeDrag is not { } drag)
        {
            return;
        }

        _playerSizeDrag = null;
        if (_playerGrip is not null)
        {
            _playerGrip.Background = Brushes.Transparent;
        }

        _settings.Save();
        // The grips again, for the lines where they are now.
        Retile();
        var scale = PlayerScale;
        _scaleAtResizeEnd = scale;
        if (Math.Abs(scale - drag.Scale) > 0.01 && PlayerIsEnlarged)
        {
            Toast.Show(PlayerRoot, $"Player at {Math.Round(scale * 100)}%. Press {NormalSizeGesture} for normal size.");
        }
    }

    /// <summary>
    /// Makes the player's panel <paramref name="scale"/> times the player's usual size, everything in it scaled, and lays
    /// the panels out again round it at once. The line under it follows.
    /// </summary>
    private void SizePlayerPanel(double scale)
    {
        scale = Math.Clamp(scale, 1, LargestPlayerScale);
        if (!InSingleWindow || IsClassic || Math.Abs(scale - PlayerScale) < 0.0005)
        {
            return;
        }

        _settings.PlayerScale = scale;
        ScalePlayer(scale);
        PlayerRoot.Width = PlayerPaneWidth;
        Retile();
        if (_shown is not null && _shown.Places.TryGetValue("Player", out var player))
        {
            PlacePlayerGrip(player);
        }
    }
}
