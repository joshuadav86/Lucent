using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lucent.Layout;
using Lucent.Mac.Editor;
using Lucent.Mac.Interop;
using Lucent.Mac.Windows;
using Lucent.Settings;

namespace Lucent.Mac;

// Single window (U, Window › Single Window, or "Single window" on a right-click in any of Lucent's windows):
// every open window shown as a panel inside the player's window, with the player's title bar across the top
// as the only one. The panels are laid out as Lucent full screen lays the windows out (SingleWindowLayout in
// Lucent.Core, checked by tools/LayoutCheck), in the window instead of across the screen, so Tidy layout
// (Shift+D) goes through the same balanced layouts. Resizing the window lays them out again to fit.
//
// The windows stay open, out of sight (ordered out, as the windows are while the player's in the Dock), and
// lend their insides to a panel; everything that asks whether one is open still gets the right answer, and
// opening or closing one (its button, its key, its own close button) adds or takes away its panel. Its keys
// and dropped files are handed on to it. A panel going full screen on its own (the visuals' F11, say) is
// taken out to be a window for as long as it's full screen. Switching single window off gives every window
// its insides back where it was before. Editors, Record and dialogs stay windows of their own. With a classic
// skin on, each panel keeps its skin (MainWindow.ClassicSingleWindow.cs); docking (D), fill (G), shrink (K), Lucent full screen,
// saved layouts and Reset to default layout switch it off. Lucent opens as a single window again if it was
// closed as one.
public partial class MainWindow
{
    /// <summary>A window shown as a panel in the single window: what was lent from it, to give back.</summary>
    private sealed class Pane
    {
        public Pane(Window window, Border box, Control content, List<IStyle> styles, SizeToContent sizing)
        {
            Window = window;
            Box = box;
            Content = content;
            Styles = styles;
            Sizing = sizing;
        }

        public Window Window { get; }

        /// <summary>The panel, which the window's insides are in.</summary>
        public Border Box { get; }

        public Control Content { get; }

        /// <summary>The window's own styles, which go with its insides.</summary>
        public List<IStyle> Styles { get; }

        public SizeToContent Sizing { get; }

        /// <summary>The window's buttons that are only for a window on its own, hidden while it's a panel.</summary>
        public List<Control> Hidden { get; } = new();

        /// <summary>The size it would like to be: its size as a window at first, then its panel's last size.</summary>
        public Size Wanted { get; set; }
    }

    private readonly Dictionary<Window, Pane> _panes = new();

    /// <summary>Windows taken out of the single window for their own full screen, to go back in after.</summary>
    private readonly HashSet<Window> _takenOut = new();

    private Grid? _singleFrame;
    private Border? _header;
    private Canvas? _paneArea;
    private bool _retilingSoon;
    private bool _growSoon;

    /// <summary>Where the single window was before it filled the screen (Shift+F11 or a double-click on its title bar), to go back to.</summary>
    private Rect? _singleBeforeFill;

    /// <summary>
    /// Only while single window is ending with a panel out of sight: where the window would be, grown to fit every panel,
    /// which is where the panels were just laid out (<see cref="LayOutGrownToLeave"/>) for the windows to go to.
    /// </summary>
    private TileRect? _grownToLeave;

    /// <summary>How big the player was when the single window went to fill the screen.</summary>
    private double? _scaleBeforeFill;

    /// <summary>
    /// Single window has just ended: the player shrinking back from the single window's size isn't a resize
    /// for the windows round it to follow, as they go back to their own places (see OnPlayerSizeChanged).
    /// </summary>
    private bool _sizeFromSingleWindow;

    private bool InSingleWindow => _singleFrame is not null;

    /// <summary>
    /// The player and the equalizer when they're stretched across the single window (nothing beside them) or their
    /// column's been made wider (the line beside it dragged out), where they'd be at their own width, by key: their
    /// windows go there when single window ends.
    /// </summary>
    private readonly Dictionary<string, TileRect> _unstretched = new();

    /// <summary>The player's width, for the equalizer under it: in the single window the window's much wider than the player.</summary>
    internal double PlayerColumnWidth => InSingleWindow ? PlayerPaneWidth : Bounds.Width;

    private double PlayerPaneWidth => IsClassic ? ClassicPlayerWidth : PlayerWidth * PlayerScale;

    private void SetUpSingleWindow()
    {
        SingleWindow.IsOn = () => InSingleWindow;
        SingleWindow.Toggle = ToggleSingleWindow;
        SingleWindow.PaneOf = window => _panes.TryGetValue(window, out var pane) ? pane.Box : null;
        SingleWindow.TakeOut = TakeOutOfSingleWindow;
        SingleWindow.PutBack = PutBackInSingleWindow;
        SingleWindow.DragPanel = StartPanelDrag;
        // A window opened while it's on becomes a panel, and one closed takes its panel with it.
        IsVisibleProperty.Changed.AddClassHandler<Window>((window, _) => OnWindowShownOrHidden(window));
    }

    private void OnToggleSingleWindow(object? sender, RoutedEventArgs e) => ToggleSingleWindow();

    public void ToggleSingleWindow()
    {
        if (InSingleWindow)
        {
            LeaveSingleWindow();
        }
        else
        {
            EnterSingleWindow();
        }
    }

    /// <summary>Which windows become panels: the ones Lucent full screen lays out, but not editors, which stay windows.</summary>
    private static bool Hostable(Window window) => TileKindOf(window) is { } kind && kind is not (TileKind.Player or TileKind.Editor);

    private void EnterSingleWindow()
    {
        if (InSingleWindow || IsShuttingDown)
        {
            return;
        }

        LeaveLucentFullScreen(putBack: true);
        RestoreAllWindows();
        // Where every window is as a window, to go back to (nothing's saved while it's on).
        SavePlacements();
        var shown = TiledWindows().Where(entry => entry.Window == this || Hostable(entry.Window)).ToList();
        var screen = Placement.WorkArea(this);
        var screenArea = new TileRect(screen.X, screen.Y, screen.Width, screen.Height);
        var place = _settings.SingleWindowPlace is { Width: > 0, Height: > 0 } saved
            ? SingleWindowLayout.OnScreen(new TileRect(saved.Left, saved.Top, saved.Width, saved.Height), screenArea)
            : SingleWindowLayout.Around(shown.Select(entry => ToTileRect(Placement.BoundsOf(entry.Window))).ToList(), screenArea);

        // The frame: the player's title bar across the top, and the panels under it, the player's own among them.
        var playerRoot = PlayerRoot;
        Lend(this);
        WindowRoot.Children.Remove(TitleBar);
        _header = new Border { Child = TitleBar };
        _paneArea = new Canvas { ClipToBounds = true };
        Grid.SetRow(_paneArea, 1);
        _singleFrame = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Children = { _header, _paneArea } };
        playerRoot.Width = PlayerPaneWidth;
        _paneArea.Children.Add(playerRoot);
        Content = _singleFrame;
        _paneArea.SizeChanged += (_, _) => RetileSoon();
        // Linking and locking are for separate windows.
        LinkToggle.IsVisible = false;
        foreach (var lockButton in TitleButtons.Children.OfType<LockButton>())
        {
            lockButton.IsVisible = false;
        }

        // The window sizes freely now, rather than scaling the player.
        SizeToContent = SizeToContent.Manual;
        MaxWidth = double.PositiveInfinity;
        MinWidth = 0;
        CanResize = true;
        FreeShape();
        // A classic skin's player draws its own title bar: no Lucent title bar over it.
        ShowClassicInSingleWindow();
        _settings.SingleWindow = true;
        _settings.LucentFullScreen = false;

        foreach (var (_, window) in shown.Where(entry => entry.Window != this))
        {
            Host(window);
        }

        this.MoveTo(place.Left, place.Top);
        Width = place.Width;
        Height = place.Height;
        RetileSoon(grow: true);
        _settings.Save();
    }

    private void LeaveSingleWindow()
    {
        if (!InSingleWindow)
        {
            return;
        }

        SaveSingleWindowPlace();
        var filled = _singleBeforeFill is not null;
        _singleBeforeFill = null;
        _sizeFromSingleWindow = true;
        _ = ForgetSizeFromSingleWindowSoon();
        _settings.SingleWindow = false;
        // Where each panel is now, so each window opens just there and the windows look as the single window did,
        // ending flush along the bottom. With a panel out of sight, where they'd all be with the window grown to fit them.
        LayOutGrownToLeave(filled);
        var places = PanelPlaces();
        _grownToLeave = null;
        LineUpBottoms(places);
        KeepOnScreen(places, Placement.WorkArea(this));
        var giveBack = _panes.Keys.ToList();
        foreach (var window in giveBack)
        {
            GiveBack(window, show: false);
        }

        // The player as it was: its title bar back on top of it, sized by its scale.
        var playerRoot = PlayerRoot;
        _paneArea!.Children.Remove(playerRoot);
        _header!.Child = null;
        Lend(this);
        WindowRoot.Children.Insert(0, TitleBar);
        playerRoot.Width = double.NaN;
        Content = playerRoot;
        _singleFrame = null;
        _header = null;
        _paneArea = null;
        _unstretched.Clear();
        ForgetPanelDrags();
        LinkToggle.IsVisible = true;
        foreach (var lockButton in TitleButtons.Children.OfType<LockButton>())
        {
            lockButton.IsVisible = true;
        }

        MinHeight = 0;
        MaxHeight = double.PositiveInfinity;
        _classicWideWidth = null;
        _classicWidthBack = null;
        ApplyPlayerSize();
        // The classic player sizes the window to itself again.
        ShowClassicOnItsOwn();
        if (places.TryGetValue(this, out var playerPlace))
        {
            this.MoveTo(playerPlace.X, playerPlace.Y);
        }
        else if (Saved("Player") is { } player)
        {
            this.MoveTo(player.Left, player.Top);
        }

        // Each window where its panel was, docked together just as they looked. One that wasn't a panel goes where
        // it was left, or docked to the player if it's never been placed. Then back in sight.
        var placed = new List<(Window, PixelPoint)>();
        foreach (var window in giveBack.Where(window => window.IsVisible))
        {
            if (places.TryGetValue(window, out var place))
            {
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                if (window is EqualizerWindow)
                {
                    // It sizes itself: it only moves.
                    window.MoveTo(place.X, place.Y);
                }
                else
                {
                    window.SizeToContent = SizeToContent.Manual;
                    Placement.Place(window, place.X, place.Y, place.Width, place.Height);
                }
            }
            else if (!OpenWhereLeft(window, evenDocked: true))
            {
                if (window is ToolWindow tool && tool != _visuals)
                {
                    DockToPlayer(tool);
                }
                else if (window == _visuals)
                {
                    PlaceBesidePlayer(_visuals);
                }
            }

            BringBack(window, belong: false);
            // Where it's meant to be, to put it back there once it's settled: shown again, macOS can pull a window onto
            // the screen going by the size it had before (on a small screen, the visuals' own wide window was pushed off
            // its panel's place, against the far edge, before it took the panel's width).
            placed.Add((window, places.TryGetValue(window, out var meant) ? Placement.PositionAt(window, meant.X, meant.Y) : window.Position));
        }

        _ = BelongAfterLeaving(placed);
        Dispatcher.UIThread.Post(() =>
        {
            KeepPlayerShape();
            if (!InSingleWindow && !IsShuttingDown)
            {
                // Laid out from the panels, they're docked already.
                if (places.Count == 0)
                {
                    RedockSmallWindows();
                }

                SavePlacements();
            }
        }, DispatcherPriority.Background);
        _settings.Save();
    }

    /// <summary>
    /// Where each panel is on the screen now, as its window's place, for the windows to go to as the single window
    /// ends, so they look just as it did. Panels along the top reach up over the title bar, where the windows' own
    /// title bars go; the player's place is its panel with its title bar on top. Empty unless the window's on screen as usual.
    /// </summary>
    private Dictionary<Window, Rect> PanelPlaces()
    {
        var places = new Dictionary<Window, Rect>();
        // macOS counts a window filling its screen (the single window full screen) as zoomed, which is still on the
        // screen as usual: only minimized or in a full-screen space of its own does it have no places to give.
        if (_paneArea is not { Bounds.Width: > 0 } area || WindowState is not (WindowState.Normal or WindowState.Maximized))
        {
            return places;
        }

        var areaTop = Top + (area.TranslatePoint(new Point(0, 0), this) ?? new Point(0, 0)).Y;
        var changes = WindowChanges();
        foreach (var (window, pane) in _panes)
        {
            // A panel out of sight has no place: its box keeps the bounds it last had, which is no longer where anything is.
            if (!pane.Box.IsVisible || pane.Box.Bounds.Width <= 0 || pane.Box.Bounds.Height <= 0)
            {
                continue;
            }

            var at = pane.Box.TranslatePoint(new Point(0, 0), this) ?? new Point(0, 0);
            var place = new Rect(Left + at.X, Top + at.Y, pane.Box.Bounds.Width, pane.Box.Bounds.Height);
            if (KeyOf(pane) is { } key && _unstretched.TryGetValue(key, out var own))
            {
                // Stretched across with the player: its window goes back to its own width, where it'd be without the stretch.
                place = new Rect(place.X + own.Left - Canvas.GetLeft(pane.Box), place.Y, own.Width, place.Height);
            }

            if (KeyOf(pane) is { } name && changes.TryGetValue(name, out var change))
            {
                // The equalizer's its own height as a window, not folded: the windows under it move down and give up as much.
                // The player's column is its own width, not made wider: the windows beside it take the room back.
                place = new Rect(place.X + change.Left, place.Y + change.Top, Math.Max(1, place.Width + change.Width), Math.Max(1, place.Height + change.Height));
            }

            if (window is not EqualizerWindow && Math.Abs(place.Y - areaTop) < 2)
            {
                place = new Rect(place.X, Top, place.Width, place.Height + place.Y - Top);
            }

            places[window] = place;
        }

        var player = PlayerRoot.TranslatePoint(new Point(0, 0), this) ?? new Point(0, 0);
        var playerTop = Top + player.Y;
        var (playerLeft, playerWidth) = _unstretched.TryGetValue("Player", out var ownPlayer)
            ? (Left + player.X + ownPlayer.Left - Canvas.GetLeft(PlayerRoot), ownPlayer.Width)
            : (Left + player.X, PlayerRoot.Bounds.Width);
        places[this] = new Rect(playerLeft, Math.Abs(playerTop - areaTop) < 2 ? Top : playerTop - HeaderHeight,
            playerWidth, PlayerRoot.Bounds.Height + HeaderHeight);
        if (ownPlayer.Width > 0 && PlayerRoot.Bounds.Width > ownPlayer.Width && PlayerRoot.Bounds.Width >= (_grownToLeave?.Width ?? area.Bounds.Width) - 1)
        {
            // Stretched across, the player had nothing beside it, only panels under it: as windows they go back to
            // the player's own width with it, so they all end flush.
            var scale = ownPlayer.Width / PlayerRoot.Bounds.Width;
            var stretchedLeft = Left + player.X;
            foreach (var (window, pane) in _panes)
            {
                if (KeyOf(pane) is { } key && !_unstretched.ContainsKey(key) && places.TryGetValue(window, out var under))
                {
                    places[window] = new Rect(playerLeft + (under.X - stretchedLeft) * scale, under.Y, under.Width * scale, under.Height);
                }
            }
        }

        // As a window, the player's title bar is part of it and scales with it, where the single window's own doesn't:
        // a player made bigger is that much taller than its panel, and the windows under it make room for it.
        var taller = IsClassic ? 0 : HeaderHeight * (PlayerScale - 1);
        if (taller > 0.5)
        {
            var tiles = places.ToDictionary(entry => entry.Key, entry => new TileRect(entry.Value.X, entry.Value.Y, entry.Value.Width, entry.Value.Height));
            SingleWindowLayout.RoomForPlayer<Window>(tiles, this, taller, window => window is EqualizerWindow ? double.PositiveInfinity : Math.Max(window.MinHeight, 1));
            foreach (var (window, tile) in tiles)
            {
                places[window] = new Rect(tile.Left, tile.Top, tile.Width, tile.Height);
            }
        }

        if (_grownToLeave is { } grown && (Math.Abs(grown.Left - Left) > 0.5 || Math.Abs(grown.Top - Top) > 0.5))
        {
            // Grown to fit a panel that was out of sight, the window would have moved to stay on its screen: so do its panels' places.
            foreach (var window in places.Keys.ToList())
            {
                places[window] = places[window].Translate(new Vector(grown.Left - Left, grown.Top - Top));
            }
        }

        return places;
    }

    /// <summary>
    /// The player and the panels under it keep their own sizes, so their column can end above the single window's
    /// bottom, where the panels beside it run on to. As windows, those end where the column does instead, so nothing
    /// hangs below the rest: the bottom one in each stack gives up the height (down to its smallest, then the one above
    /// it). A stack that can't get that short sets where they all end instead. With nothing under the player there's no
    /// column to line up with, and the windows beside it keep their size.
    /// </summary>
    private void LineUpBottoms(Dictionary<Window, Rect> places)
    {
        if (!places.TryGetValue(this, out var player))
        {
            return;
        }

        var column = new List<Window> { this };
        var bottom = player.Bottom;
        while (places.FirstOrDefault(entry => !column.Contains(entry.Key) && Math.Abs(entry.Value.Y - bottom) < 2
                   && entry.Value.X > player.X - 2 && entry.Value.Right < player.Right + 2).Key is { } under)
        {
            column.Add(under);
            bottom = places[under].Bottom;
        }

        var lowest = places.Values.Max(place => place.Bottom);
        if (column.Count == 1 || lowest - bottom < 2
            || places.Any(entry => !column.Contains(entry.Key) && entry.Value.Bottom > bottom + 2
                && entry.Value.X < player.Right - 2 && entry.Value.Right > player.X + 2))
        {
            return;
        }

        // Each stack along the bottom, listed from the bottom up.
        var stacks = new List<List<Window>>();
        foreach (var window in places.Keys.Where(window => !column.Contains(window) && Math.Abs(places[window].Bottom - lowest) < 2).ToList())
        {
            var stack = new List<Window> { window };
            while (places.FirstOrDefault(entry => !column.Contains(entry.Key) && !stack.Contains(entry.Key)
                       && Math.Abs(entry.Value.Bottom - places[stack[^1]].Y) < 2
                       && Math.Abs(entry.Value.X - places[window].X) < 2 && Math.Abs(entry.Value.Width - places[window].Width) < 2).Key is { } above)
            {
                stack.Add(above);
            }

            stacks.Add(stack);
        }

        // They all end together: where the column does, or, if one of them can't get that short even with every window in
        // it at its smallest (a small screen with every window out), where that one can, so the stacks still end level
        // with each other and only the column, which keeps its own size, stops short.
        var end = stacks.Select(stack => lowest - stack.Sum(window => Math.Max(0, places[window].Height - Math.Max(window.MinHeight, 1))))
            .Append(bottom).Max();
        foreach (var stack in stacks)
        {
            // Up the stack from the bottom: each window gives up what it can, and the ones under it move up by as much.
            var spare = lowest - end;
            foreach (var shrinking in stack)
            {
                var place = places[shrinking];
                var take = Math.Min(spare, Math.Max(0, place.Height - Math.Max(shrinking.MinHeight, 1)));
                spare -= take;
                places[shrinking] = new Rect(place.X, place.Y, place.Width, place.Height - take);
                if (spare < 0.5)
                {
                    break;
                }
            }

            // The ones under a window that gave something up move up to meet it.
            for (var i = stack.Count - 2; i >= 0; i--)
            {
                var place = places[stack[i]];
                places[stack[i]] = new Rect(place.X, places[stack[i + 1]].Bottom, place.Width, place.Height);
            }
        }
    }

    /// <summary>
    /// If the single window hung off the edge of its screen, the windows move onto it together, keeping their places
    /// against each other (on their own, each would be pulled back on separately and land over the others). Too wide or
    /// tall for the screen even then, the ones past its far edge give up the room, down to their smallest.
    /// </summary>
    private void KeepOnScreen(Dictionary<Window, Rect> places, Rect work)
    {
        if (places.Count == 0)
        {
            return;
        }

        var block = places.Values.Aggregate((a, b) => a.Union(b));
        static double Shift(double start, double end, double low, double high) =>
            end - start > high - low ? low - start : Math.Clamp(0, low - start, high - end);
        var dx = Shift(block.X, block.Right, work.X, work.Right);
        var dy = Shift(block.Y, block.Bottom, work.Y, work.Bottom);
        foreach (var window in places.Keys.ToList())
        {
            var place = places[window];
            var (left, top, width, height) = (place.X + dx, place.Y + dy, place.Width, place.Height);
            if (window != this && window is not EqualizerWindow)
            {
                width = Math.Min(width, Math.Max(window.MinWidth, work.Right - left));
                height = Math.Min(height, Math.Max(window.MinHeight, work.Bottom - top));
            }

            places[window] = new Rect(left, top, width, height);
        }
    }

    private async Task ForgetSizeFromSingleWindowSoon()
    {
        // Long enough for the player to settle at its own size, however the system takes its time over it.
        await Task.Delay(TimeSpan.FromSeconds(2));
        _sizeFromSingleWindow = false;
    }

    /// <summary>Lucent opens as a single window if it was closed as one.</summary>
    private void ReopenSingleWindow()
    {
        if (_settings.SingleWindow)
        {
            _settings.SingleWindow = false;
            EnterSingleWindow();
        }
        else
        {
            _settings.SingleWindow = false;
        }
    }

    /// <summary>A window opened while it's on becomes a panel; one closed (or hidden) takes its panel away.</summary>
    private void OnWindowShownOrHidden(Window window)
    {
        if (!InSingleWindow || window == this || IsShuttingDown || !Hostable(window))
        {
            return;
        }

        if (window.IsVisible && !_panes.ContainsKey(window) && !_takenOut.Contains(window))
        {
            // It's still on its way to the screen: its insides go now, and it's put out of sight once it's there.
            Host(window, showing: true);
            RetileSoon(grow: true);
        }
        else if (!window.IsVisible)
        {
            _takenOut.Remove(window);
            if (_panes.ContainsKey(window))
            {
                GiveBack(window, show: false);
                RetileSoon();
            }
        }
    }

    /// <summary>Lends a window's insides to a new panel, and puts the window out of sight.</summary>
    /// <param name="showing">It's being shown now: macOS puts it on the screen at the end of that, so it's put away once it's opened.</param>
    private void Host(Window window, bool showing = false)
    {
        if (_paneArea is null || _panes.ContainsKey(window) || window.Content is not Control content)
        {
            return;
        }

        // The equalizer lays its sliders out to the player's width, as it does under the player as a window, so
        // its panel (in the player's column) shows all of them, and it's that width again when single window ends.
        (window as EqualizerWindow)?.FitTo(PlayerPaneWidth);
                var size = Placement.SizeOf(window);
        var wanted = new Size(
            size.Width > 0 ? size.Width : Math.Max(window.MinWidth, 400),
            size.Height > 0 ? size.Height : Math.Max(window.MinHeight, 300));
        var sizing = window.SizeToContent;
        // It keeps its size while its insides are away, rather than shrinking to nothing.
        if (sizing != SizeToContent.Manual)
        {
            window.SizeToContent = SizeToContent.Manual;
            window.Width = wanted.Width;
            window.Height = wanted.Height;
        }

        Lend(window);
        var styles = window.Styles.ToList();
        window.Styles.Clear();
        var box = new Border { ClipToBounds = true, DataContext = window.DataContext };
        box.Styles.AddRange(styles);
        // The window's own resources, looked up from its insides: copied, so the window still has them too.
        foreach (var key in window.Resources.Keys.ToList())
        {
            if (window.Resources.TryGetValue(key, out var value))
            {
                box.Resources[key] = value;
            }
        }

        box.Child = content;
        WatchPanelDrags(box);
        _paneArea.Children.Add(box);
        var pane = new Pane(window, box, content, styles, sizing) { Wanted = wanted };
        // The size it had as a panel last time, so it's arranged as it was (not the equalizer, which sizes itself).
        if (TileKindOf(window) != TileKind.Equalizer && KeyOf(pane) is { } name
            && _settings.SingleWindowSizes.TryGetValue(name, out var kept) && kept.Width > 0 && kept.Height > 0)
        {
            pane.Wanted = new Size(kept.Width, kept.Height);
        }

        // Out of sight, at a size, until it's laid out: the canvas would otherwise measure it with no limit, and a
        // list in it (a library or queue of thousands of songs) would make every row at once, hanging Lucent.
        box.Width = pane.Wanted.Width;
        box.Height = pane.Wanted.Height;
        box.IsVisible = false;

        // Its lock, its maximize and its keep-on-top are for a window on its own.
        pane.Hidden.AddRange(content.GetLogicalDescendants().OfType<Control>()
            .Where(control => control.IsVisible && (control is LockButton || control.Name is "MaximizeButton" or "OnTopToggle")));
        pane.Hidden.ForEach(control => control.IsVisible = false);
        _panes[window] = pane;
        if (showing)
        {
            void OnOpened(object? sender, EventArgs e)
            {
                window.Opened -= OnOpened;
                if (_panes.ContainsKey(window))
                {
                    PutAway(window);
                }
            }

            window.Opened += OnOpened;
        }
        else
        {
            PutAway(window);
        }
    }

    /// <summary>Gives a window its insides back from its panel. With <paramref name="show"/> it's put back in sight too.</summary>
    private void GiveBack(Window window, bool show)
    {
        if (!_panes.Remove(window, out var pane))
        {
            return;
        }

        pane.Hidden.ForEach(control => control.IsVisible = true);
        pane.Box.Child = null;
        _paneArea?.Children.Remove(pane.Box);
        UpdateLayout();
        pane.Box.Styles.Clear();
        window.Styles.AddRange(pane.Styles);
        window.Content = pane.Content;
        if (pane.Sizing != SizeToContent.Manual)
        {
            window.SizeToContent = pane.Sizing;
        }

        // Back to the player's width, if it was stretched across the single window with the player, and unfolded, as a
        // window sizes itself to its sliders.
        if (window is EqualizerWindow equalizer)
        {
            equalizer.Fold(0);
            equalizer.FitTo(PlayerPaneWidth);
        }

        if (show)
        {
            BringBack(window);
        }
    }

    /// <summary>
    /// Takes a window's insides away from it, so they can go in another window: Avalonia only lets go of them
    /// once its layout's caught up (otherwise they'd still be its to lay out, wherever they went).
    /// </summary>
    private static void Lend(Window window)
    {
        window.Content = null;
        foreach (var presenter in window.GetVisualDescendants().OfType<ContentPresenter>().Where(presenter => presenter.Name == "PART_ContentPresenter"))
        {
            presenter.UpdateChild();
        }

        window.UpdateLayout();
    }

    /// <summary>
    /// Takes a window off the screen without closing it, as Lucent does with the windows while the player's in the
    /// Dock. It stops belonging to the player too, so moving the single window doesn't carry it along out of sight.
    /// </summary>
    private void PutAway(Window window)
    {
        if (NativeWindow(window) is var native && native != IntPtr.Zero)
        {
            if (NativeWindow(this) is var player && player != IntPtr.Zero)
            {
                ObjC.SendVoid(player, "removeChildWindow:", native);
            }

            ObjC.SendVoid(native, "orderOut:", IntPtr.Zero);
        }
    }

    /// <summary>Puts a window put away with <see cref="PutAway"/> back on the screen, belonging to the player again unless <paramref name="belong"/> is false.</summary>
    private void BringBack(Window window, bool belong = true)
    {
        var native = NativeWindow(window);
        if (native == IntPtr.Zero)
        {
            return;
        }

        // Ordered out, it stopped belonging to the player (and moving with it); it does again, in front of it.
        if (belong)
        {
            Belong(native);
        }

        ObjC.SendVoid(native, "orderFront:", IntPtr.Zero);
    }

    /// <summary>Makes a window belong to the player again, so it moves with it and stays in front of it.</summary>
    private void Belong(IntPtr native)
    {
        if (NativeWindow(this) is var player && player != IntPtr.Zero)
        {
            ObjC.SendVoid(player, "addChildWindow:ordered:", native, 1UL);
        }
    }

    /// <summary>
    /// Once the player's settled at its own place and size after single window: each window it gave back is put
    /// where it was meant to go, if it's been carried off, and belongs to the player again. (Belonging to it any
    /// sooner, macOS can carry them along as the player's frame goes back from the single window's.)
    /// </summary>
    private async Task BelongAfterLeaving(List<(Window Window, PixelPoint At)> placed)
    {
        var left = Environment.TickCount64;
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        if (InSingleWindow || IsShuttingDown)
        {
            return;
        }

        foreach (var (window, at) in placed)
        {
            if (!window.IsVisible || SingleWindow.Holds(window) || NativeWindow(window) is var native && native == IntPtr.Zero)
            {
                continue;
            }

            // One that's been docked somewhere else meanwhile (a window opened or closed beside it) stays where that put it.
            var dockedSince = _justPut.TryGetValue(window, out var put) && put.At >= left;
            if (!dockedSince && window.Position != at)
            {
                window.Position = at;
            }

            Belong(NativeWindow(window));
        }

        SavePlacements();
    }

    /// <summary>Lets the window be any shape (the player alone keeps its shape as it's resized).</summary>
    private void FreeShape()
    {
        if (OperatingSystem.IsMacOS() && NativeWindow(this) is var native && native != IntPtr.Zero)
        {
            // Resize increments and a fixed shape can't both be set: setting one clears the other.
            ObjC.SendVoid(native, "setContentResizeIncrements:", new ObjC.CGSize { Width = 1, Height = 1 });
        }
    }

    /// <summary>Takes a panel out to be a window of its own, where its panel is, for its own full screen.</summary>
    private bool TakeOutOfSingleWindow(Window window)
    {
        if (!_panes.TryGetValue(window, out var pane))
        {
            return false;
        }

        var at = pane.Box.TranslatePoint(new Point(0, 0), this) ?? new Point(0, 0);
        var size = pane.Box.Bounds.Size;
        _takenOut.Add(window);
        GiveBack(window, show: false);
        window.SizeToContent = SizeToContent.Manual;
        Placement.Place(window, Left + at.X, Top + at.Y, size.Width, size.Height);
        BringBack(window);
        RetileSoon();
        return true;
    }

    /// <summary>Puts a window taken out for its own full screen back in its panel.</summary>
    private void PutBackInSingleWindow(Window window)
    {
        if (!_takenOut.Remove(window) || !InSingleWindow || !window.IsVisible)
        {
            return;
        }

        Host(window);
        RetileSoon();
    }

    /// <summary>Lays the panels out again soon, once whatever's opening, closing or resizing has settled.</summary>
    /// <param name="grow">Make the window bigger if the panels don't fit (a panel's just opened).</param>
    private void RetileSoon(bool grow = false)
    {
        _growSoon |= grow;
        if (_retilingSoon)
        {
            return;
        }

        _retilingSoon = true;
        Dispatcher.UIThread.Post(() =>
        {
            _retilingSoon = false;
            var growNow = _growSoon;
            _growSoon = false;
            Retile(growNow);
        }, DispatcherPriority.Background);
    }

    /// <summary>The panels, as SingleWindowLayout knows them, each with its box.</summary>
    private List<(Control Box, TileWindow Tile)> PanelTiles()
    {
        // The player keeps its own size: its width at its scale, and as tall as that makes it.
        PlayerRoot.Measure(new Size(PlayerPaneWidth, double.PositiveInfinity));
        _playerHeight = PlayerRoot.DesiredSize.Height;
        var playerSize = new Size(PlayerPaneWidth, Math.Ceiling(_playerHeight));
        var panels = new List<(Control, TileWindow)>
        {
            // Lucent's own player lays itself out across a wider panel (the line beside its column dragged out); a classic skin's is a picture.
            (PlayerRoot, new TileWindow("Player", TileKind.Player, playerSize.Width, playerSize.Height, playerSize.Width, playerSize.Height, FixedSize: true,
                Stretches: !IsClassic)),
        };
        foreach (var pane in _panes.Values)
        {
            var kind = TileKindOf(pane.Window)!.Value;
            var name = WindowLocks.NameOf(pane.Window) ?? kind.ToString();
            if (kind == TileKind.Equalizer)
            {
                // The equalizer sizes itself, as a window does to fit its sliders: to the player's width as it is now,
                // whatever its panel's is (stretched across with the player, their column made wider, or the player just
                // made bigger or smaller by the line under it), or the single window could never be made narrower again.
                // A classic skin's keeps its skin's size.
                var size = new Size(
                    !IsClassic ? PlayerPaneWidth : double.IsNaN(pane.Window.Width) ? pane.Wanted.Width : pane.Window.Width,
                    double.IsNaN(pane.Window.Height) ? pane.Wanted.Height : pane.Window.Height);
                // In the single window it can be folded shorter, by the line under it dragged up, to give the panel under it room.
                // A classic skin's equalizer is a picture, which doesn't fold.
                panels.Add((pane.Box, new TileWindow(name, kind, size.Width, size.Height, size.Width, size.Height, FixedSize: true,
                    FoldsTo: IsClassic ? 0 : Math.Max(1, size.Height - EqualizerWindow.MostFold), Stretches: !IsClassic)));
            }
            else
            {
                panels.Add((pane.Box, new TileWindow(name, kind, pane.Window.MinWidth, pane.Window.MinHeight,
                    Math.Max(pane.Wanted.Width, pane.Window.MinWidth), Math.Max(pane.Wanted.Height, pane.Window.MinHeight))));
            }
        }

        return panels;
    }

    /// <summary>The title bar's height, which the panels go under (none with a classic skin, whose player has its own).</summary>
    private double HeaderHeight => _header is { IsVisible: false } ? 0
        : _header is { Bounds.Height: > 0 } header ? header.Bounds.Height : TitleBar.Height;

    /// <summary>
    /// Lays the panels out in the window as it is now. With <paramref name="grow"/>, the window first grows
    /// (staying on its screen) if they wouldn't all fit; a panel that still doesn't fit waits, out of sight,
    /// until the window's made big enough.
    /// </summary>
    /// <param name="leaving">
    /// As single window ends with a panel out of sight: the panels are laid out as they'd be with the window grown to fit
    /// them, where <see cref="_grownToLeave"/> says it would be, but the window itself, about to be the player's again, isn't.
    /// </param>
    private void Retile(bool grow = false, bool leaving = false)
    {
        if (!InSingleWindow || _paneArea is null || IsShuttingDown)
        {
            return;
        }

        var panels = PanelTiles();
        var tiles = panels.Select(panel => panel.Tile).ToList();
        var style = _settings.SingleWindowStyle;
        var header = HeaderHeight;
        // A classic skin's column of just the player, equalizer and playlist is as wide as the player; anything else gets the
        // room back, and the panels are laid out once the window has it.
        if (!leaving && WidenFromClassicColumn(grow))
        {
            return;
        }

        var (smallestWidth, smallestHeight) = SingleWindowLayout.Smallest(tiles, style);
        if (ClassicColumnHeight(tiles) is { } column)
        {
            // Just the classic player and equalizer: no taller than them, however short that is.
            smallestHeight = Math.Min(smallestHeight, column);
        }

        if (!leaving)
        {
            MinWidth = smallestWidth;
            MinHeight = smallestHeight + header;
        }

        // As wide as it was just given back from a classic skin's column, if it hasn't taken that width yet.
        var body = new Size(Math.Max(Math.Max(_paneArea.Bounds.Width, Bounds.Width), _classicWidthBack ?? 0),
            Math.Max(_paneArea.Bounds.Height, Bounds.Height - header));
        if (WindowState == WindowState.Normal)
        {
            var screen = Placement.WorkArea(this);
            var (width, height) = grow
                ? SingleWindowLayout.Grown(body.Width, body.Height, tiles, style, (screen.Width, screen.Height - header))
                : (Math.Max(body.Width, smallestWidth), Math.Max(body.Height, smallestHeight));
            if (leaving && InClassicColumn)
            {
                // A classic skin's column stays the player's width, which the window is: only taller, for the panel out of sight.
                (width, height) = SingleWindowLayout.ColumnGrown(body.Width, body.Height, tiles);
            }

            if (width > body.Width + 0.5 || height > body.Height + 0.5)
            {
                var place = SingleWindowLayout.OnScreen(new TileRect(Left, Top, width, height + header),
                    new TileRect(screen.X, screen.Y, screen.Width, screen.Height));
                if (leaving)
                {
                    _grownToLeave = place;
                }
                else
                {
                    this.MoveTo(place.Left, place.Top);
                    Width = place.Width;
                    Height = place.Height;
                }

                body = new Size(place.Width, place.Height - header);
            }
        }

        var laidOut = SingleWindowLayout.Arrange(body.Width, body.Height, tiles, style, _settings.SingleWindowSwaps);
        if (leaving && laidOut.LeftOut.Count > 0)
        {
            // Not room for them all even grown (a screen too small for every panel): the panels stay as they are, and the
            // windows go where they are, the one left out where it was last.
            _grownToLeave = null;
            return;
        }

        // With nothing beside the player, it (and the equalizer under it) runs the whole width, so there's no empty block beside it.
        // A classic skin's are pictures that don't stretch: the window's as wide as they are instead (NarrowToClassicColumn).
        var arranged = WithDividers(laidOut, tiles);
        var layout = IsClassic ? arranged : SingleWindowLayout.Stretched(arranged, body.Width, tiles);
        if (!leaving && NarrowToClassicColumn(arranged, body))
        {
            return;
        }

        _shown = layout;
        ShowPlayerGrip();
        _unstretched.Clear();
        foreach (var (box, tile) in panels)
        {
            if (!layout.Places.TryGetValue(tile.Key, out var place))
            {
                box.IsVisible = false;
                continue;
            }

            box.IsVisible = true;
            Canvas.SetLeft(box, place.Left);
            Canvas.SetTop(box, place.Top);
            if (box != PlayerRoot)
            {
                box.Width = place.Width;
                box.Height = place.Height;
            }
            else
            {
                PlayerRoot.Width = place.Width;
            }

            if (tile.FixedSize && arranged.Places.TryGetValue(tile.Key, out var moved) && _asWindows is not null
                && _asWindows.Places.TryGetValue(tile.Key, out var own) && Math.Abs(own.Width - place.Width) > 0.5)
            {
                // Stretched across, or its column made wider: where it'd be at its own width, for its window to go to when single window ends.
                _unstretched[tile.Key] = moved with { Left = own.Left, Width = own.Width };
            }

            if (_panes.Values.FirstOrDefault(pane => pane.Box == box) is { Window: EqualizerWindow equalizer })
            {
                // The equalizer lays its sliders out across its panel, stretched or not; a new height lays the panels out again.
                // Not at every step of a drag that changes its width (the line under the player, or the one beside their
                // column): once the drag ends, as it does when the player's own edge is dragged.
                var height = equalizer.Height;
                if (_playerSizeDrag is null && _dividerDrag is null)
                {
                    equalizer.FitTo(place.Width);
                }

                // Folded by as much as the line under it was dragged up, its curve and sliders shorter to fit its panel.
                equalizer.Fold(tile.Height - place.Height);
                if (Math.Abs(equalizer.Height - height) > 0.5)
                {
                    RetileSoon();
                }
            }

            // What it'd like as the layout has it, not as a line moved by hand has it, or each layout would
            // move the line again on top of the last.
            if (!leaving && _panes.Values.FirstOrDefault(pane => pane.Box == box) is { } pane && !tile.FixedSize
                && laidOut.Places.TryGetValue(tile.Key, out var wanted))
            {
                pane.Wanted = new Size(wanted.Width, wanted.Height);
                _settings.SingleWindowSizes[tile.Key] = new WindowBounds { Width = wanted.Width, Height = wanted.Height };
            }
        }
    }

    /// <summary>
    /// As single window ends with a panel out of sight (the window was made too small for it, so it was waiting for room):
    /// the panels are laid out as they'd be with the window grown to fit them all, as it grows when a panel opens, so the
    /// windows go where those panels are. The one that was out of sight gets a place of its own, flush with the rest,
    /// where it used to open wherever it was last left, over the others. Not while the window fills the screen, which
    /// has no more room to give: there a panel left out still opens where it was left.
    /// </summary>
    private void LayOutGrownToLeave(bool filled)
    {
        _grownToLeave = null;
        if (filled || WindowState != WindowState.Normal || _paneArea is null || PanelsOutOfSight.Count == 0)
        {
            return;
        }

        Retile(grow: true, leaving: true);
        UpdateLayout();
    }

    /// <summary>The panels with no room in the window as it is, which wait out of sight until it's bigger: their names.</summary>
    internal IReadOnlyList<string> PanelsOutOfSight =>
        _panes.Values.Where(pane => !pane.Box.IsVisible).Select(pane => KeyOf(pane) ?? "panel").ToList();

    /// <summary>Tidy layout (Shift+D) in the single window: the panels in the next balanced layout, any swaps and lines moved forgotten.</summary>
    private void TidySingleWindow()
    {
        if (_paneArea is null)
        {
            return;
        }

        var panels = PanelTiles();
        // The player (and the equalizer) where they'd be at their own width, as the layouts tried put them.
        var now = panels.ToDictionary(panel => panel.Tile.Key, panel => _unstretched.TryGetValue(panel.Tile.Key, out var own) ? own : new TileRect(
            Canvas.GetLeft(panel.Box), Canvas.GetTop(panel.Box), panel.Box.Bounds.Width, panel.Box.Bounds.Height));
        var (style, _) = SingleWindowLayout.Tidy(_paneArea.Bounds.Width, _paneArea.Bounds.Height,
            panels.Select(panel => panel.Tile).ToList(), now, _settings.SingleWindowStyle);
        _settings.SingleWindowStyle = style;
        _settings.SingleWindowSwaps.Clear();
        _settings.SingleWindowDividers.Clear();
        Retile();
        Toast.Show(PlayerRoot, FullScreenLayout.NameOf(style));
    }

    /// <summary>
    /// For the layout check: the panels laid out in <paramref name="style"/>, as Tidy layout leaves them (swaps and lines
    /// moved forgotten). Gives back the layout they were in, to put back afterwards.
    /// </summary>
    internal TileStyle UseSingleWindowStyle(TileStyle style)
    {
        var was = _settings.SingleWindowStyle;
        _settings.SingleWindowStyle = style;
        _settings.SingleWindowSwaps.Clear();
        _settings.SingleWindowDividers.Clear();
        Retile();
        return was;
    }

    /// <summary>For the layout check: where each panel is laid out in the window's body, by name.</summary>
    internal IReadOnlyDictionary<string, TileRect> LaidOutPanels => _laidOut?.Places ?? new Dictionary<string, TileRect>();

    /// <summary>For the layout check: the window's body, which the panels are laid out in, its top left corner at 0, 0.</summary>
    internal TileRect SingleWindowBody => new(0, 0, _paneArea?.Bounds.Width ?? 0, _paneArea?.Bounds.Height ?? 0);

    /// <summary>
    /// Shift+F11 or a double-click on the title bar while it's a single window: the window fills its screen, or
    /// goes back to where it was.
    /// </summary>
    private void ToggleSingleWindowFill()
    {
        if (_singleBeforeFill is { } before)
        {
            _singleBeforeFill = null;
            if (_scaleBeforeFill is { } scale && PlayerScale > scale + 0.005)
            {
                // The player was made bigger (by the line under it) while the window filled the screen: back where it
                // was, the window's no smaller than the panels need now, stays on its screen, and grows if they still
                // don't all fit, as it does when a panel opens.
                var work = Placement.WorkArea(this);
                var place = SingleWindowLayout.OnScreen(new TileRect(before.X, before.Y, Math.Max(before.Width, MinWidth), Math.Max(before.Height, MinHeight)),
                    new TileRect(work.X, work.Y, work.Width, work.Height));
                before = new Rect(place.Left, place.Top, place.Width, place.Height);
                RetileSoon(grow: true);
            }

            _scaleBeforeFill = null;
            this.MoveTo(before.X, before.Y);
            Width = before.Width;
            Height = before.Height;
            return;
        }

        _singleBeforeFill = Placement.BoundsOf(this);
        _scaleBeforeFill = PlayerScale;
        // Filling the screen, even narrowed to a classic skin's column.
        MaxWidth = double.PositiveInfinity;
        MaxHeight = double.PositiveInfinity;
        var screen = Placement.WorkArea(this);
        this.MoveTo(screen.X, screen.Y);
        Width = screen.Width;
        Height = screen.Height;
    }

    /// <summary>Remembers where the single window is and its size (not while it fills the screen).</summary>
    private void SaveSingleWindowPlace()
    {
        if (!InSingleWindow || WindowState is not (WindowState.Normal or WindowState.Maximized))
        {
            return;
        }

        var bounds = _singleBeforeFill ?? Placement.BoundsOf(this);
        if (_singleBeforeFill is null && (_classicWideWidth ?? _classicWidthBack) is { } wide)
        {
            // Narrowed to a classic skin's column: the width it had before, for the room it gets back.
            bounds = bounds.WithWidth(wide);
        }

        if (bounds.Width > 0 && bounds.Height > 0)
        {
            _settings.SingleWindowPlace = new WindowBounds { Left = bounds.X, Top = bounds.Y, Width = bounds.Width, Height = bounds.Height };
        }
    }

    /// <summary>The panel a key press or a drop happened in, if it's one of the windows' insides.</summary>
    private Pane? PaneAt(object? source)
    {
        if (!InSingleWindow || source is not Visual visual)
        {
            return null;
        }

        foreach (var pane in _panes.Values)
        {
            if (pane.Box == visual || pane.Box.IsVisualAncestorOf(visual))
            {
                return pane;
            }
        }

        return null;
    }

    /// <summary>
    /// A key pressed in a panel goes to its window first, as it would if it were a window of its own (Esc closes
    /// the equalizer, F11 takes the visuals full screen, and so on). True if the window used it.
    /// </summary>
    private bool KeyForPane(KeyEventArgs e)
    {
        if (e.Handled || PaneAt(e.Source) is not { } pane)
        {
            return false;
        }

        var handed = new KeyEventArgs
        {
            RoutedEvent = KeyDownEvent,
            Key = e.Key,
            KeyModifiers = e.KeyModifiers,
            PhysicalKey = e.PhysicalKey,
            KeySymbol = e.KeySymbol,
            KeyDeviceType = e.KeyDeviceType,
            Source = e.Source,
        };
        pane.Window.RaiseEvent(handed);
        e.Handled = handed.Handled;
        return handed.Handled;
    }

    /// <summary>Music dropped on a panel goes to its window (the queue adds it, rather than playing it now). True if it took it.</summary>
    private bool DropForPane(DragEventArgs e)
    {
        if (PaneAt(e.Source) is not { Window: ToolWindow tool })
        {
            return false;
        }

        tool.TakeDrop(e);
        return true;
    }

    private static TileRect ToTileRect(Rect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);

    /// <summary>
    /// For the layout check: opens the queue, library, artwork, and analyzer, the way someone with every window out has
    /// them, and gives back a way to close again the ones it opened.
    /// </summary>
    internal Action OpenEveryWindow()
    {
        var close = new List<Action>();
        foreach (var window in new ToolWindow[] { _queue, _libraryWindow }.Where(window => !window.IsVisible))
        {
            ToggleWindow(window);
            close.Add(() =>
            {
                if (window.IsVisible)
                {
                    ToggleWindow(window);
                }
            });
        }

        if (!ArtworkWindow.IsOpen)
        {
            ToggleArtwork();
            close.Add(() =>
            {
                if (ArtworkWindow.IsOpen)
                {
                    ToggleArtwork();
                }
            });
        }

        if (!AnalyzerWindow.IsOpen)
        {
            ToggleAnalyzer();
            close.Add(() =>
            {
                if (AnalyzerWindow.IsOpen)
                {
                    ToggleAnalyzer();
                }
            });
        }

        return () => close.ForEach(action => action());
    }

    /// <summary>
    /// For the layout check: the library, artwork, equalizer, and analyzer open with the visuals and the queue closed, so the
    /// library and the art go under the equalizer, as Joshua had them. Gives back what puts the windows it closed or opened
    /// back as they were.
    /// </summary>
    internal Action OpenLibraryUnderEqualizer()
    {
        var undo = new List<Action>();
        foreach (var window in new ToolWindow[] { _libraryWindow, _visuals, _queue })
        {
            if (window.IsVisible != (window != _queue))
            {
                ToggleWindow(window);
                undo.Add(() => ToggleWindow(window));
            }
        }

        if (!ArtworkWindow.IsOpen)
        {
            ToggleArtwork();
            undo.Add(ToggleArtwork);
        }

        if (!AnalyzerWindow.IsOpen)
        {
            ToggleAnalyzer();
            undo.Add(ToggleAnalyzer);
        }

        if (EqualizerWindow.Current is not { IsVisible: true })
        {
            ToggleEqualizer();
            undo.Add(ToggleEqualizer);
        }

        return () => undo.ForEach(action => action());
    }

    /// <summary>
    /// For the layout check: the library, visuals, and analyzer open with the player, and the equalizer, artwork, and queue
    /// closed, so the library's right under the player. Gives back what puts the windows it closed or opened back as they were.
    /// </summary>
    internal Action OpenLibraryUnderPlayer()
    {
        var undo = new List<Action> { OpenLibraryUnderEqualizer() };
        if (EqualizerWindow.Current is { IsVisible: true })
        {
            ToggleEqualizer();
            undo.Insert(0, ToggleEqualizer);
        }

        if (ArtworkWindow.IsOpen)
        {
            ToggleArtwork();
            undo.Insert(0, ToggleArtwork);
        }

        return () => undo.ForEach(action => action());
    }

    /// <summary>For the layout check: where each window goes as single window ends, as <see cref="PanelPlaces"/> has it.</summary>
    internal Dictionary<Window, Rect> PlacesForWindows() => PanelPlaces();

    /// <summary>
    /// For the layout check: just the queue (and the equalizer, with <paramref name="equalizer"/>) open with the player,
    /// so nothing's beside the player. Gives back what puts the windows it closed or opened back as they were.
    /// </summary>
    internal Action OpenOnlyQueue(bool equalizer)
    {
        var undo = new List<Action>();
        foreach (var window in new ToolWindow[] { _libraryWindow, _visuals, _queue })
        {
            if (window.IsVisible != (window == _queue))
            {
                ToggleWindow(window);
                undo.Add(() => ToggleWindow(window));
            }
        }

        if (ArtworkWindow.IsOpen)
        {
            ToggleArtwork();
            undo.Add(ToggleArtwork);
        }

        if (AnalyzerWindow.IsOpen)
        {
            ToggleAnalyzer();
            undo.Add(ToggleAnalyzer);
        }

        if (EqualizerWindow.Current is { IsVisible: true } != equalizer)
        {
            ToggleEqualizer();
            undo.Add(ToggleEqualizer);
        }

        return () => undo.ForEach(action => action());
    }

    /// <summary>
    /// For the layout check: how much of the single window's width the panels fill across the player's rows, and across
    /// the equalizer's (if it's a panel), and the width of the window's body. Any less than the body is an empty block.
    /// </summary>
    internal (double Player, double? Equalizer, double Body) PanelWidths()
    {
        var boxes = new List<Control> { PlayerRoot }.Concat(_panes.Values.Select(pane => (Control)pane.Box)).Where(box => box.IsVisible).ToList();
        double Across(Control row)
        {
            var (top, bottom) = (Canvas.GetTop(row), Canvas.GetTop(row) + row.Bounds.Height);
            return boxes.Where(box => Math.Min(Canvas.GetTop(box) + box.Bounds.Height, bottom) - Math.Max(Canvas.GetTop(box), top) > 1).Sum(box => box.Bounds.Width);
        }

        return (Across(PlayerRoot),
            EqualizerWindow.Current is { } equalizer && _panes.TryGetValue(equalizer, out var pane) ? Across(pane.Box) : null,
            _paneArea?.Bounds.Width ?? 0);
    }
}
