using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lucent.Mac.Interop;
using Lucent.Layout;

namespace Lucent.Mac.Windows;

/// <summary>
/// Makes Lucent's windows behave like Winamp's: their edges snap to each other and to the
/// edges of the screen, and dragging the player window carries every window docked to it.
/// An edge that can sit against a window it's beside snaps there before it snaps level with some other window's
/// edge. Drop a window beside others with one corner lined up and the other corner nearly lined up,
/// and it stretches to line that one up too, and an edge left a sliver from its neighbour's goes onto it
/// (<see cref="WindowSnap"/>). Resizing a window resizes the windows docked to it
/// along that edge: the edge between two windows moves both, an outside edge shared by several
/// windows moves them all, and no edge ends up over a window it started clear of (<see cref="EdgeDrag"/>).
/// Hold ⌘ while resizing to resize just the one window. Both sets of rules are shared with the Windows app.
/// A window that's locked (<see cref="WindowLocks"/>) stays where it is: it can't be dragged or resized,
/// and nothing carries or resizes it along with another. With <see cref="MoveEveryWindow"/> on, dragging
/// the player carries every window, docked to it or not.
/// Drag a window by its title bar and drop it with the mouse well inside another, and the two swap places
/// and sizes (<see cref="WindowSwap"/>); an outline over the other window shows when a drop will swap.
/// The player and the windows it carries snap as one group, and no title bar can be dragged up off the top
/// of the screen. A window dropped just short of another (a gap a little wider than snapping reaches)
/// closes the gap and docks. Dragging the player away from a locked window that's docked to it (or linked)
/// outlines the locked window, saying it's locked, and trying to drag a locked window says so too.
/// </summary>
/// <remarks>
/// On Windows this works on the window messages sent while Windows moves a window. On the Mac the
/// snapper moves windows itself: a press on a window's title bar (anything marked
/// <see cref="Chrome.IsCaptionProperty"/>) starts a drag that this class follows, working out where
/// the window would be without snapping (from how far the mouse has moved since the drag began) and
/// snapping that, so a window lets go again once the mouse is pulled further than the snap distance.
/// Resizing is done by macOS from the window's edges; the snapper follows it as it happens (moving
/// the windows linked to the resized edges) and, when it ends, snaps the resized edges and brings them
/// back to where they have to stop (against a window in the way, or with a neighbour at its smallest).
/// Everything here is in the windows' own units (points), not pixels.
/// </remarks>
public sealed class WindowSnapper
{
    /// <summary>How close an edge has to come before it snaps.</summary>
    private const double SnapDistance = 16;

    /// <summary>How far a dropped window will stretch to line up its other corner.</summary>
    private const double CornerDistance = 40;

    /// <summary>
    /// How far a window can be pushed into another before it slides over it. Up to this, it stays
    /// against that window's edge instead, so windows don't end up overlapping by accident.
    /// </summary>
    private const double OverlapDistance = 64;

    /// <summary>
    /// How wide a gap a window dropped beside another closes, docking to it. Wider than the snap distance,
    /// since a window let go of just outside that would otherwise sit a sliver away.
    /// </summary>
    private const double DropDistance = 32;

    /// <summary>How far the pointer moves on a locked window's title bar before it says it's locked.</summary>
    private const double LockedNudge = 4;

    /// <summary>How long after the last size change a resize counts as finished.</summary>
    private static readonly TimeSpan ResizeSettle = TimeSpan.FromMilliseconds(300);

    private readonly Window _main;
    private readonly List<Window> _windows = new();
    private readonly List<(Window Window, double OffsetX, double OffsetY)> _carried = new();
    // On the Mac, windows that belong to the player are moved along with it by macOS; those that
    // aren't docked to it are put back where they were.
    private readonly List<(Window Window, PixelPoint Position)> _staying = new();
    private readonly Dictionary<Window, Box> _known = new();
    private readonly Dictionary<Window, Box> _startBoxes = new();
    private readonly DispatcherTimer _resizeEnd;
    private Window? _moving;
    private bool _dragging;
    private Point _startCursor;
    private Box _startRect;
    private bool _resized;
    private bool _resizeAlone;
    private Sides _resizeSides;
    private bool _adjusting;

    /// <summary>
    /// The resize in hand: which windows move with the dragged edges, and where each stops (the rules are
    /// <see cref="EdgeDrag"/>'s). Worked out when the resize starts, and again when another edge starts to move.
    /// </summary>
    private EdgeDrag? _edgeDrag;

    /// <summary>The shown windows as the resize began, the resized one first, in the order <see cref="_edgeDrag"/> knows them.</summary>
    private readonly List<Window> _edgeWindows = new();

    /// <summary>For the layout check, which has no mouse: the window whose edge it's dragging, and whether ⌘ is taken to be held.</summary>
    private Window? _checkResizing;
    private bool? _checkAlone;

    /// <summary>The window the one being dragged swaps with if it's dropped now, if any.</summary>
    private Window? _swapWith;

    /// <summary>Locked windows the player's being dragged away from (docked to it, or linked), outlined while it moves.</summary>
    private readonly List<Window> _leftBehind = new();

    private readonly List<SwapHighlight> _lockOutlines = new();

    /// <summary>A locked window whose title bar is pressed, and where the pointer was, until it's let go or it says it's locked.</summary>
    private (Window Window, Point Start)? _lockedPress;

    private SwapHighlight? _highlight;

    public WindowSnapper(Window main)
    {
        _main = main;
        _resizeEnd = new DispatcherTimer { Interval = ResizeSettle };
        _resizeEnd.Tick += (_, _) => FinishResize();
        Add(main);
    }

    /// <summary>Raised when the user finishes moving or resizing one of the windows.</summary>
    public event EventHandler? MoveFinished;

    /// <summary>
    /// Raised just before <see cref="MoveFinished"/> with the window the user dragged or resized (the windows that
    /// only came along with it aren't reported), so its place can be remembered as one chosen by hand.
    /// </summary>
    public event Action<Window>? MovedByHand;

    /// <summary>True while any window is being moved or resized by hand.</summary>
    public bool IsBusy => _moving is not null;

    /// <summary>True while one of <paramref name="window"/>'s edges is being dragged.</summary>
    public bool IsResizing(Window window) => _resized && _moving == window;

    /// <summary>
    /// A window that isn't resizable on its own but takes the player's width (the equalizer, which lays itself out
    /// to it): docked under the player, its edge goes with the player's as that's dragged.
    /// </summary>
    public Func<Window, bool>? FitsPlayer { get; set; }

    /// <summary>
    /// The player's shape (its height over its width) while it keeps one: Lucent's own player as a window, which macOS
    /// holds to its shape as an edge is dragged. Null in a single window or with a classic skin.
    /// </summary>
    public Func<double?>? PlayerShape { get; set; }

    /// <summary>
    /// Called with the player's width when a resize of it ends short of where macOS let the mouse take it (a window
    /// beside it at its smallest, or a locked one, stopped it), so its scale follows.
    /// </summary>
    public Action<double>? PlayerFitted { get; set; }

    /// <summary>Every one of Lucent's windows that snaps (all of them but the swap and lock outlines).</summary>
    public IReadOnlyList<Window> Windows => _windows;

    /// <summary>The windows it snaps, less those that are panels in the single window (they're out of sight, their insides lent to it).</summary>
    private IEnumerable<Window> Live => _windows.Where(window => !SingleWindow.Holds(window));

    /// <summary>
    /// True while every window moves with the player, docked to it or not (the player's link button).
    /// Locked windows still stay put.
    /// </summary>
    public Func<bool>? MoveEveryWindow { get; set; }

    /// <summary>Raised when a window dragged onto another swaps places with it: the dragged one, then the other.</summary>
    public event Action<Window, Window>? Swapped;

    public void Add(Window window)
    {
        // The swap outline and the tour's sheet aren't among the windows: nothing snaps to them or swaps with them.
        if (_windows.Contains(window) || window is SwapHighlight or TourWindow)
        {
            return;
        }

        _windows.Add(window);
        window.Closed += (_, _) =>
        {
            _windows.Remove(window);
            _known.Remove(window);
        };
        window.AddHandler(InputElement.PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel);
        window.AddHandler(InputElement.PointerMovedEvent, OnPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        window.AddHandler(InputElement.PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        window.AddHandler(InputElement.PointerCaptureLostEvent, (_, _) => FinishMove(), RoutingStrategies.Direct | RoutingStrategies.Bubble, handledEventsToo: true);
        window.PositionChanged += (_, _) => OnBoundsChanged(window, null);
        window.Resized += (_, e) => OnBoundsChanged(window, e.Reason);
    }

    // ---- Moving ----

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Window window || e.Handled || !e.GetCurrentPoint(window).Properties.IsLeftButtonPressed
            || e.ClickCount > 1 || window.WindowState != WindowState.Normal || FullScreen.Fills(window) || !OnCaption(e.Source as Visual, window))
        {
            return;
        }

        // A panel's title bar in the single window drags the panel, to swap it with another, not the window.
        if (SingleWindow.DragPanel(e.Source as Visual ?? window, e))
        {
            e.Handled = true;
            return;
        }

        if (WindowLocks.IsLocked(window))
        {
            // Locked in place: its title bar doesn't move it (handled, so macOS doesn't either), but it says
            // why if the pointer's dragged.
            _lockedPress = (window, Cursor(window, e));
            e.Handled = true;
            return;
        }

        StartMove(window, Cursor(window, e));
        e.Pointer.Capture(window);
        // Handled, so the title bar doesn't also start the system's own window drag.
        e.Handled = true;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_lockedPress is { } press && sender == press.Window)
        {
            var at = Cursor(press.Window, e);
            if (Math.Abs(at.X - press.Start.X) > LockedNudge || Math.Abs(at.Y - press.Start.Y) > LockedNudge)
            {
                _lockedPress = null;
                Toast.Show(press.Window, $"{WindowLocks.NameOf(press.Window) ?? "This window"} is locked. Click its padlock to unlock it.");
            }
        }

        if (!_dragging || sender != _moving || _moving is not { } window)
        {
            return;
        }

        ContinueMove(window, Cursor(window, e));
        e.Handled = true;
    }

    /// <summary>A window's title bar has been taken hold of, with the mouse at <paramref name="cursor"/>.</summary>
    private void StartMove(Window window, Point cursor)
    {
        _moving = window;
        _dragging = true;
        _resized = false;
        _carried.Clear();
        _staying.Clear();
        _leftBehind.Clear();
        _edgeDrag = null;
        _edgeWindows.Clear();
        _swapWith = null;
        _startCursor = cursor;
        _startRect = BoxOf(window);
        if (window == _main)
        {
            FindDocked();
        }
    }

    /// <summary>The mouse has moved to <paramref name="cursor"/> with the window's title bar held: the window follows, snapping.</summary>
    private void ContinueMove(Window window, Point cursor)
    {
        var rect = UnsnappedMove(cursor);
        var (dx, dy) = SnapMove(window, rect);
        rect = rect.Offset(dx, dy);
        if (_leftBehind.Count > 0 && !rect.Equals(_startRect))
        {
            OutlineLeftBehind();
        }

        _adjusting = true;
        try
        {
            window.MoveTo(rect.Left, rect.Top);
            if (_carried.Count > 0)
            {
                MoveTogether(rect);
            }
        }
        finally
        {
            _adjusting = false;
        }

        if (_carried.Count == 0)
        {
            FindSwap(window, cursor);
        }
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _lockedPress = null;
        if (_dragging && sender == _moving)
        {
            e.Pointer.Capture(null);
            FinishMove();
            e.Handled = true;
        }
    }

    private void FinishMove()
    {
        if (!_dragging || _moving is not { } window)
        {
            return;
        }

        _dragging = false;
        _highlight?.Hide();
        _lockOutlines.ForEach(outline => outline.Hide());
        if (!_resized && _swapWith is { } other)
        {
            Swap(window, other);
        }
        else if (!_resized && _carried.Count == 0 && !Same(BoxOf(window), _startRect))
        {
            // Only a window that was moved: a click on a title bar leaves it just as it is.
            SettleDropped(window);
        }

        _swapWith = null;

        _moving = null;
        _carried.Clear();
        _staying.Clear();
        _leftBehind.Clear();
        _edgeDrag = null;
        _edgeWindows.Clear();
        MovedByHand?.Invoke(window);
        MoveFinished?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Works out which window the one being dragged would swap with if it were dropped now (the one the
    /// mouse is well inside), and shows the outline over it, or hides the outline if there's none.
    /// </summary>
    private void FindSwap(Window window, Point cursor)
    {
        var others = OtherWindows(window).ToList();
        var target = WindowSwap.TargetAt(cursor.X, cursor.Y, Candidate(window, _startRect),
            others.Select(other => Candidate(other.Window, other.Rect)).ToList(), WindowSwap.Depth);
        _swapWith = target >= 0 ? others[target].Window : null;
        if (_swapWith is null)
        {
            _highlight?.Hide();
            return;
        }

        var rect = others[target].Rect;
        if (_highlight is null)
        {
            var highlight = new SwapHighlight();
            _main.Closed += (_, _) => highlight.Close();
            _highlight = highlight;
        }

        _highlight.ShowAt(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top, WindowLocks.NameOf(_swapWith));
    }

    /// <summary>A window as one that could swap: where it is, its smallest size, and whether it can (it's resizable and not locked).</summary>
    private SwapCandidate Candidate(Window window, Box rect) =>
        new(new TileRect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top), window.MinWidth, window.MinHeight,
            Resizable(window) && !WindowLocks.IsLocked(window));

    /// <summary>
    /// Swaps the dropped window with the one it was dropped on: it takes that window's place and size, and
    /// that window takes the place and size the dropped one had before the drag.
    /// </summary>
    private void Swap(Window window, Window other)
    {
        var start = _startRect;
        var target = BoxOf(other);
        _adjusting = true;
        try
        {
            Placement.Place(other, start.Left, start.Top, start.Right - start.Left, start.Bottom - start.Top);
            Placement.Place(window, target.Left, target.Top, target.Right - target.Left, target.Bottom - target.Top);
        }
        finally
        {
            _adjusting = false;
        }

        Swapped?.Invoke(window, other);
    }

    /// <summary>True when the press landed on a title bar, and not on a button or other control in it.</summary>
    private static bool OnCaption(Visual? source, Window window)
    {
        for (var element = source; element is not null && element != window; element = element.GetVisualParent())
        {
            if (element is Button or Slider or TextBox or ComboBox or ListBoxItem or Thumb)
            {
                return false;
            }

            if (element is Control control && Chrome.GetIsCaption(control))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Where the mouse is on the screen, in the window's units.</summary>
    private static Point Cursor(Window window, PointerEventArgs e)
    {
        var screen = window.PointToScreen(e.GetPosition(window));
        var scale = Placement.Scale(window);
        return new Point(screen.X / scale, screen.Y / scale);
    }

    /// <summary>
    /// Moves the windows docked to the player along with it, and puts back any of the player's other
    /// windows that macOS moved with it.
    /// </summary>
    private void MoveTogether(Box rect)
    {
        foreach (var (window, offsetX, offsetY) in _carried)
        {
            window.MoveTo(rect.Left + offsetX, rect.Top + offsetY);
        }

        foreach (var (window, position) in _staying)
        {
            if (window.Position != position)
            {
                window.Position = position;
            }
        }
    }

    /// <summary>Where the window being dragged would be with no snapping: where it started, plus how far the mouse has moved.</summary>
    private Box UnsnappedMove(Point cursor) => _startRect.Offset(cursor.X - _startCursor.X, cursor.Y - _startCursor.Y);

    /// <summary>
    /// Every window touching the player, or touching a window that touches it, moves with it.
    /// Hidden windows count too, so a docked window that's switched off is still docked when it's switched back on.
    /// </summary>
    private void FindDocked()
    {
        var mainRect = BoxOf(_main);
        var group = new List<(Window Window, Box Rect)> { (_main, mainRect) };
        var others = DockableWindows().ToList();
        var locked = others.Where(other => WindowLocks.IsLocked(other.Window)).ToList();
        others.RemoveAll(other => WindowLocks.IsLocked(other.Window));
        if (MoveEveryWindow?.Invoke() == true)
        {
            // Linked: they all go with the player, wherever they are.
            group.AddRange(others);
            others.Clear();
        }

        for (var i = 0; i < group.Count; i++)
        {
            foreach (var other in others.ToList())
            {
                if (Touching(group[i].Rect, other.Rect))
                {
                    group.Add(other);
                    others.Remove(other);
                }
            }
        }

        foreach (var (window, rect) in group.Skip(1))
        {
            _carried.Add((window, rect.Left - mainRect.Left, rect.Top - mainRect.Top));
        }

        // Locked windows stay where they are, docked or not.
        foreach (var (window, _) in others.Concat(locked))
        {
            _staying.Add((window, window.Position));
        }

        // The locked ones it leaves behind: shown ones docked to the group, or all shown ones when linked.
        var linked = MoveEveryWindow?.Invoke() == true;
        _leftBehind.AddRange(locked
            .Where(entry => entry.Window.IsVisible && (linked || group.Any(member => Touching(member.Rect, entry.Rect))))
            .Select(entry => entry.Window));
    }

    /// <summary>Outlines each locked window the player's leaving behind, saying it's locked.</summary>
    private void OutlineLeftBehind()
    {
        while (_lockOutlines.Count < _leftBehind.Count)
        {
            var outline = new SwapHighlight();
            _main.Closed += (_, _) => outline.Close();
            _lockOutlines.Add(outline);
        }

        for (var i = 0; i < _leftBehind.Count; i++)
        {
            var rect = BoxOf(_leftBehind[i]);
            _lockOutlines[i].ShowLocked(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top, WindowLocks.NameOf(_leftBehind[i]));
        }
    }

    /// <summary>
    /// After a window's dropped on its own (<see cref="WindowSnap.Settle"/>): a gap beside it a little wider than
    /// snapping reaches closes, so it docks instead of sitting a sliver away; with one corner lined up and the other
    /// nearly, it stretches to line that one up too; and an edge still a sliver from its neighbour's goes onto it.
    /// Only a window that can be resized is resized (not the player or the equalizer, which only move).
    /// </summary>
    private void SettleDropped(Window window)
    {
        if (window.WindowState != WindowState.Normal)
        {
            return;
        }

        var rect = BoxOf(window);
        var others = OtherWindows(window).Select(other => Tile(other.Rect)).ToList();
        var (minWidth, minHeight) = MinSize(window);
        var settled = FromTile(WindowSnap.Settle(Tile(rect), others, minWidth, minHeight, Resizable(window), Flush,
            SnapDistance, DropDistance, CornerDistance));
        if (Same(settled, rect))
        {
            return;
        }

        _adjusting = true;
        try
        {
            if (Math.Abs(settled.Right - settled.Left - (rect.Right - rect.Left)) < 0.01 && Math.Abs(settled.Bottom - settled.Top - (rect.Bottom - rect.Top)) < 0.01)
            {
                window.MoveTo(settled.Left, settled.Top);
            }
            else
            {
                Placement.Place(window, settled.Left, settled.Top, settled.Right - settled.Left, settled.Bottom - settled.Top);
            }
        }
        finally
        {
            _adjusting = false;
        }
    }

    // ---- Resizing ----

    /// <summary>
    /// Follows a window's position and size. A size change the user is making (by dragging an edge)
    /// starts or continues a resize; anything else is just remembered as where the window is.
    /// </summary>
    private void OnBoundsChanged(Window window, WindowResizeReason? reason)
    {
        if (_adjusting || _dragging)
        {
            _known[window] = BoxOf(window);
            return;
        }

        var byUser = reason == WindowResizeReason.User
            || (reason is null or WindowResizeReason.Unspecified) && _moving == window && _resized
            || reason == WindowResizeReason.Unspecified && AppKit.IsMouseDown
            || _checkResizing == window;
        if (!byUser || window.WindowState != WindowState.Normal)
        {
            if (_moving != window)
            {
                _known[window] = BoxOf(window);
            }

            return;
        }

        if (_moving != window)
        {
            BeginResize(window);
        }

        var rect = BoxOf(window);
        var sides = SidesMoved(_startRect, rect);
        if ((sides & ~_resizeSides) != Sides.None)
        {
            _resizeSides |= sides;
            BeginEdgeDrag(window);
        }

        _adjusting = true;
        try
        {
            FitEdges(window, ref rect);
        }
        finally
        {
            _adjusting = false;
        }

        _resizeEnd.Stop();
        _resizeEnd.Start();
    }

    /// <summary>A resize starts: remember where everything was, and whether ⌘ is held to resize this one alone.</summary>
    private void BeginResize(Window window)
    {
        FinishResize();
        _moving = window;
        _resized = true;
        _carried.Clear();
        _edgeDrag = null;
        _edgeWindows.Clear();
        _resizeSides = Sides.None;
        _resizeAlone = _checkAlone ?? AppKit.IsCommandDown;
        _startRect = _known.TryGetValue(window, out var known) ? known : BoxOf(window);
        _startBoxes.Clear();
        foreach (var other in Live)
        {
            // Only the resized window has moved yet; the others are where they are (a size set from code reaches
            // the remembered boxes a layout pass late).
            _startBoxes[other] = BoxOf(other);
        }

        _startBoxes[window] = _startRect;
    }

    /// <summary>The edges that have moved since the resize began.</summary>
    private static Sides SidesMoved(Box start, Box now)
    {
        var sides = Sides.None;
        if (Math.Abs(now.Left - start.Left) > 0.5)
        {
            sides |= Sides.LeftSide;
        }
        else if (Math.Abs(now.Right - start.Right) > 0.5)
        {
            sides |= Sides.RightSide;
        }

        if (Math.Abs(now.Top - start.Top) > 0.5)
        {
            sides |= Sides.TopSide;
        }
        else if (Math.Abs(now.Bottom - start.Bottom) > 0.5)
        {
            sides |= Sides.BottomSide;
        }

        return sides;
    }

    /// <summary>The resize has ended: snap the resized edges, bring the linked windows along, and remember it all.</summary>
    private void FinishResize()
    {
        _resizeEnd.Stop();
        if (!_resized || _moving is not { } window)
        {
            return;
        }

        _adjusting = true;
        try
        {
            var rect = BoxOf(window);
            // The player keeps the shape macOS held it to, so its edges aren't snapped. With no shape to keep (the single
            // window, a classic skin), they snap as any window's do, as on Windows.
            if (window != _main || PlayerShape?.Invoke() is null)
            {
                SnapSize(window, ref rect, _resizeSides);
            }

            // macOS let the edge go wherever the mouse took it: now it comes back to where it has to stop.
            FitEdges(window, ref rect);
            var current = BoxOf(window);
            if (!Same(rect, current))
            {
                Placement.Place(window, rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);

                // The player brought back short of where the mouse took it is that size from now on: its scale follows,
                // or it would be put back to the width macOS let it reach once the drag is over.
                if (window == _main && Math.Abs((rect.Right - rect.Left) - (current.Right - current.Left)) > 0.5)
                {
                    PlayerFitted?.Invoke(rect.Right - rect.Left);
                }
            }

            // A locked window in the way says it's locked, if the edge was pushed on past it.
            if (_edgeDrag is { } drag)
            {
                foreach (var (index, by) in drag.Stopped)
                {
                    if (by > LockedNudge && WindowLocks.IsLocked(_edgeWindows[index]))
                    {
                        Toast.Show(_edgeWindows[index], $"{WindowLocks.NameOf(_edgeWindows[index]) ?? "This window"} is locked. Click its padlock to unlock it.");
                        break;
                    }
                }
            }
        }
        finally
        {
            _adjusting = false;
        }

        foreach (var other in Live)
        {
            _known[other] = BoxOf(other);
        }

        // Sizes set from code reach the windows a layout pass later: remember them as they end up, so the next resize
        // begins from where its window really was.
        Dispatcher.UIThread.Post(() =>
        {
            if (_moving is null && !_dragging)
            {
                foreach (var other in Live)
                {
                    _known[other] = BoxOf(other);
                }
            }
        }, DispatcherPriority.Background);

        _moving = null;
        _resized = false;
        _edgeDrag = null;
        _edgeWindows.Clear();
        _startBoxes.Clear();
        MovedByHand?.Invoke(window);
        MoveFinished?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Works out what this resize moves besides the window itself (<see cref="EdgeDrag"/>), from where everything was
    /// as it began: the windows on the dragged edge's line go with it, the ones flush against it from the other side
    /// give way, and nothing ends up over a window it started clear of. With ⌘ held, only this window is resized.
    /// </summary>
    private void BeginEdgeDrag(Window window)
    {
        _edgeDrag = null;
        _edgeWindows.Clear();
        var windows = new List<EdgeWindow> { Edged(window, _startRect) };
        _edgeWindows.Add(window);
        foreach (var (other, rect) in OtherWindows(window))
        {
            windows.Add(Edged(other, _startBoxes.TryGetValue(other, out var box) ? box : rect));
            _edgeWindows.Add(other);
        }

        EdgeSide? across = _resizeSides.HasFlag(Sides.LeftSide) ? EdgeSide.Left : _resizeSides.HasFlag(Sides.RightSide) ? EdgeSide.Right : null;
        EdgeSide? down = _resizeSides.HasFlag(Sides.TopSide) ? EdgeSide.Top : _resizeSides.HasFlag(Sides.BottomSide) ? EdgeSide.Bottom : null;
        // Lucent's own player keeps its shape as a window (the shape macOS is holding it to, title bar and all); in a
        // single window, or with a classic skin, it has none to keep.
        double? shape = window == _main && PlayerShape?.Invoke() is not null && _startRect.Right - _startRect.Left > 0
            ? (_startRect.Bottom - _startRect.Top) / (_startRect.Right - _startRect.Left)
            : null;
        _edgeDrag = new EdgeDrag(windows, 0, across, down, Flush, _resizeAlone, shape);
    }

    /// <summary>A window as an edge drag sees it: where it is, its smallest size, and whether another window's edge may resize it.</summary>
    private EdgeWindow Edged(Window window, Box rect)
    {
        var (minWidth, minHeight) = MinSize(window);
        var role = window == _main ? EdgeRole.Player
            : WindowLocks.IsLocked(window) ? EdgeRole.Locked
            : FollowsPlayer(window) ? EdgeRole.FitsPlayer
            : Resizable(window) ? EdgeRole.Resizable
            : EdgeRole.Fixed;
        return new EdgeWindow(Tile(rect), minWidth, minHeight, role);
    }

    /// <summary>The smallest a window goes. A classic skin's playlist sets none on its window: it's the smallest its frame can be drawn.</summary>
    private static (double Width, double Height) MinSize(Window window) => window is QueueWindow { ClassicSmallest: { } classic }
        ? (classic.Width, classic.Height)
        : (window.MinWidth, window.MinHeight);

    /// <summary>
    /// Holds the resized window's dragged edges back where a window on their line is at its smallest, or where
    /// something would end up over a window it started clear of (<paramref name="rect"/> comes back as where the
    /// window may be), and moves the windows that resize with it.
    /// </summary>
    private void FitEdges(Window window, ref Box rect)
    {
        if (_edgeDrag is not { } drag)
        {
            return;
        }

        // Held to another width, the player's height follows (it keeps its shape).
        var moves = new List<EdgeMove>();
        rect = FromTile(drag.Fit(Tile(rect), moves));
        foreach (var linked in moves.GroupBy(move => move.Window))
        {
            // The edges that don't follow stay where they are now: where the resize found them, unless
            // something else moved them since (the windows under the player follow its bottom edge).
            var other = _edgeWindows[linked.Key];
            var now = BoxOf(other);
            var target = now;
            foreach (var move in linked)
            {
                Set(ref target, move.Edge, move.To);
            }

            if (!Same(target, now))
            {
                Placement.Place(other, target.Left, target.Top, target.Right - target.Left, target.Bottom - target.Top);
            }
        }
    }

    /// <summary>True for a window that's resizing along with the one being resized (so its edges aren't snapped to meanwhile).</summary>
    private bool ResizesAlong(Window window) =>
        _edgeDrag is { } drag && drag.Linked.Any(index => _edgeWindows[index] == window);

    /// <summary>Edges this close are the same edge.</summary>
    private const double Flush = 2;

    private static TileRect Tile(Box rect) => new(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);

    private static Box FromTile(TileRect rect) => new() { Left = rect.Left, Top = rect.Top, Right = rect.Right, Bottom = rect.Bottom };

    private static bool Same(Box a, Box b) =>
        Math.Abs(a.Left - b.Left) < 0.01 && Math.Abs(a.Top - b.Top) < 0.01 && Math.Abs(a.Right - b.Right) < 0.01 && Math.Abs(a.Bottom - b.Bottom) < 0.01;

    /// <summary>
    /// True for a window another window's resize can resize along with it. Not the player: it keeps its
    /// shape, so only dragging its own edges resizes it.
    /// </summary>
    private bool Resizable(Window window) => window != _main && window.CanResize;

    private bool FollowsPlayer(Window window) => !WindowLocks.IsLocked(window) && FitsPlayer?.Invoke(window) == true;

    private static void Set(ref Box rect, EdgeSide side, double value)
    {
        switch (side)
        {
            case EdgeSide.Left:
                rect.Left = value;
                break;
            case EdgeSide.Top:
                rect.Top = value;
                break;
            case EdgeSide.Right:
                rect.Right = value;
                break;
            default:
                rect.Bottom = value;
                break;
        }
    }

    [Flags]
    private enum Sides
    {
        None = 0,
        LeftSide = 1,
        TopSide = 2,
        RightSide = 4,
        BottomSide = 8,
    }

    // ---- Snapping ----

    private static bool Touching(Box a, Box b) => EdgeDrag.Touching(Tile(a), Tile(b), Flush);

    /// <summary>The visible Lucent windows other than this one (and the ones it's carrying or resizing).</summary>
    private IEnumerable<(Window Window, Box Rect)> OtherWindows(Window self)
    {
        foreach (var window in Live)
        {
            if (window == self || !window.IsVisible || window.WindowState != WindowState.Normal || FullScreen.Fills(window)
                || _carried.Any(carried => carried.Window == window) || ResizesAlong(window))
            {
                continue;
            }

            yield return (window, BoxOf(window));
        }
    }

    /// <summary>Lucent's other windows that could be docked to the player, shown or hidden.</summary>
    private IEnumerable<(Window Window, Box Rect)> DockableWindows()
    {
        foreach (var window in Live)
        {
            if (window != _main && window.PlatformImpl is not null && window.WindowState == WindowState.Normal && !FullScreen.Fills(window))
            {
                yield return (window, BoxOf(window));
            }
        }
    }

    /// <summary>
    /// How far to move the dragged window so its edges snap (<see cref="WindowSnap.Offset"/>): up against a window
    /// it's beside or an edge of the screen first, else level with another window's edge. The player and the windows
    /// it carries snap as one, by whichever of their edges is nearest.
    /// </summary>
    private (double Dx, double Dy) SnapMove(Window window, Box rect)
    {
        // Each of them snaps to the other windows, and to the edges of the screen it's on itself.
        var members = Members(rect).ToList();
        var targets = OtherWindows(window).Select(other => new SnapTarget(Tile(other.Rect), false)).ToList();
        var screens = members.Select(member => (TileRect?)Tile(WorkArea(window, member))).ToList();
        var (snapX, snapY) = WindowSnap.Offset(members.Select(Tile).ToList(), targets, SnapDistance, screens);
        var (dx, dy) = KeepApart(window, rect, snapX, snapY);
        return (dx, KeepOnScreen(window, rect, dy));
    }

    /// <summary>The window being dragged, and the windows it carries where they'd be beside it there.</summary>
    private IEnumerable<Box> Members(Box rect)
    {
        yield return rect;
        foreach (var (window, offsetX, offsetY) in _carried)
        {
            var box = BoxOf(window);
            yield return new Box
            {
                Left = rect.Left + offsetX,
                Top = rect.Top + offsetY,
                Right = rect.Left + offsetX + box.Right - box.Left,
                Bottom = rect.Top + offsetY + box.Bottom - box.Top,
            };
        }
    }

    /// <summary>
    /// How far down to move the dragged window (and what it carries) so none of their tops goes above the
    /// top of the screen it's on (under the menu bar), where its title bar couldn't be reached.
    /// </summary>
    private double KeepOnScreen(Window window, Box rect, double dy)
    {
        foreach (var member in Members(rect))
        {
            var moved = member.Offset(0, dy);
            var work = Placement.WorkAreaAt(window, new Rect(moved.Left, moved.Top, Math.Max(1, moved.Right - moved.Left), Math.Max(1, moved.Bottom - moved.Top)));
            if (moved.Top < work.Top)
            {
                dy += work.Top - moved.Top;
            }
        }

        return dy;
    }

    /// <summary>
    /// When the window has been pushed a little way into another of Lucent's windows, moves it back
    /// out against that window's nearest edge. Pushed further in than that, it's meant to go over it.
    /// </summary>
    private (double Dx, double Dy) KeepApart(Window window, Box rect, double dx, double dy)
    {
        var resist = OverlapDistance;
        var others = OtherWindows(window).Select(other => other.Rect).ToList();

        // Pushing out of one window can land in the one beside it, so look twice.
        for (var pass = 0; pass < 2; pass++)
        {
            var moved = rect.Offset(dx, dy);
            if (others.Where(other => Overlapping(moved, other)).Cast<Box?>().FirstOrDefault() is not { } into)
            {
                break;
            }

            var best = (X: 0.0, Y: 0.0);
            var bestDistance = resist + 1;
            foreach (var (x, y) in new[] { (into.Left - moved.Right, 0.0), (into.Right - moved.Left, 0.0), (0.0, into.Top - moved.Bottom), (0.0, into.Bottom - moved.Top) })
            {
                var distance = Math.Abs(x) + Math.Abs(y);
                var outside = moved.Offset(x, y);
                if (distance < bestDistance && !others.Any(other => Overlapping(outside, other)))
                {
                    best = (x, y);
                    bestDistance = distance;
                }
            }

            if (bestDistance > resist)
            {
                break;
            }

            dx += best.X;
            dy += best.Y;
        }

        return (dx, dy);
    }

    /// <summary>True when the rectangles cover some of the same area, more than the slack allowed for edges that touch.</summary>
    private static bool Overlapping(Box a, Box b) =>
        a.Left < b.Right - Flush && b.Left < a.Right - Flush && a.Top < b.Bottom - Flush && b.Top < a.Bottom - Flush;

    /// <summary>
    /// Snaps the dragged edges to the lines of the windows that aren't resizing along, and of the screen. Where they
    /// stop (at a window in the way, or with a neighbour at its smallest) is <see cref="FitEdges"/>'s.
    /// </summary>
    private void SnapSize(Window window, ref Box rect, Sides edges)
    {
        var reach = SnapDistance;
        var left = edges.HasFlag(Sides.LeftSide);
        var right = !left && edges.HasFlag(Sides.RightSide);
        var top = edges.HasFlag(Sides.TopSide);
        var bottom = !top && edges.HasFlag(Sides.BottomSide);

        var bestX = reach + 1;
        var bestY = reach + 1;
        var moving = rect;
        var start = _startRect;
        var startX = left ? start.Left : start.Right;
        var startY = top ? start.Top : start.Bottom;
        foreach (var target in Targets(window, rect))
        {
            var overlapY = moving.Top < target.Bottom + reach && target.Top < moving.Bottom + reach;
            var overlapX = moving.Left < target.Right + reach && target.Left < moving.Right + reach;
            var edgeX = left ? moving.Left : moving.Right;
            var edgeY = top ? moving.Top : moving.Bottom;
            if ((left || right) && (overlapY || target.IsScreen))
            {
                ConsiderAhead(ref bestX, target.Left, edgeX, startX);
                ConsiderAhead(ref bestX, target.Right, edgeX, startX);
            }

            if ((top || bottom) && (overlapX || target.IsScreen))
            {
                ConsiderAhead(ref bestY, target.Top, edgeY, startY);
                ConsiderAhead(ref bestY, target.Bottom, edgeY, startY);
            }
        }

        if (Math.Abs(bestX) <= reach)
        {
            if (left)
            {
                rect.Left += bestX;
            }
            else if (right)
            {
                rect.Right += bestX;
            }
        }

        if (Math.Abs(bestY) <= reach)
        {
            if (top)
            {
                rect.Top += bestY;
            }
            else if (bottom)
            {
                rect.Bottom += bestY;
            }
        }

        // Never smaller than the window allows.
        if (rect.Right - rect.Left < window.MinWidth)
        {
            if (left)
            {
                rect.Left = rect.Right - window.MinWidth;
            }
            else
            {
                rect.Right = rect.Left + window.MinWidth;
            }
        }

        if (rect.Bottom - rect.Top < window.MinHeight)
        {
            if (top)
            {
                rect.Top = rect.Bottom - window.MinHeight;
            }
            else
            {
                rect.Bottom = rect.Top + window.MinHeight;
            }
        }
    }

    /// <summary>
    /// Snaps a dragged edge to a line only when the line's on the side the edge has been dragged to from
    /// where it started (or the edge started on it). An edge that started near a line on the other side
    /// would otherwise jump back against the drag as it was let go: in Lucent full screen, the edge between
    /// the visuals and the analyzer often starts just short of the line between windows in the next column.
    /// </summary>
    private static void ConsiderAhead(ref double best, double line, double edge, double start)
    {
        if (Math.Abs(line - start) < 0.5 || (Math.Abs(edge - start) >= 0.5 && (line - start > 0) == (edge - start > 0)))
        {
            Consider(ref best, line - edge);
        }
    }

    private static void Consider(ref double best, double candidate)
    {
        if (Math.Abs(candidate) < Math.Abs(best))
        {
            best = candidate;
        }
    }

    private IEnumerable<SnapLines> Targets(Window window, Box rect)
    {
        foreach (var (_, other) in OtherWindows(window))
        {
            yield return new SnapLines(other.Left, other.Top, other.Right, other.Bottom, false);
        }

        var work = WorkArea(window, rect);
        yield return new SnapLines(work.Left, work.Top, work.Right, work.Bottom, true);
    }

    /// <summary>The usable part (not the menu bar or the Dock) of the screen most of this rectangle is on.</summary>
    private static Box WorkArea(Window window, Box rect)
    {
        var work = Placement.WorkAreaAt(window, new Rect(rect.Left, rect.Top, Math.Max(1, rect.Right - rect.Left), Math.Max(1, rect.Bottom - rect.Top)));
        return new Box { Left = work.Left, Top = work.Top, Right = work.Right, Bottom = work.Bottom };
    }

    /// <summary>
    /// The part of the window you can see. Lucent's windows draw their whole frame themselves (no
    /// system title bar), so that's the window's own rectangle.
    /// </summary>
    private static Box BoxOf(Window window)
    {
        var bounds = Placement.BoundsOf(window);
        return new Box { Left = bounds.Left, Top = bounds.Top, Right = bounds.Right, Bottom = bounds.Bottom };
    }

    // ---- For the layout check (Diagnostics/LayoutCheck.EdgeDrags.cs), which has no mouse ----

    /// <summary>
    /// For the layout check: one of a window's edges (or a corner) dragged this far, in a few steps as a real drag
    /// arrives, and let go. The window's put where macOS would have it (no smaller than it goes, the player keeping
    /// its shape) and everything a real drag does then happens; only that it's the user's doing, and whether ⌘ is
    /// held, are made up.
    /// </summary>
    internal async Task DragEdgeForCheckAsync(Window window, EdgeSide? across, EdgeSide? down, double dx, double dy, bool alone = false)
    {
        if (_dragging || WindowLocks.IsLocked(window) || window.WindowState != WindowState.Normal || across is null && down is null)
        {
            return;
        }

        FinishResize();
        var start = BoxOf(window);
        _known[window] = start;
        _checkResizing = window;
        _checkAlone = alone;
        try
        {
            BeginResize(window);
            const int steps = 4;
            for (var step = 1; step <= steps; step++)
            {
                var x = dx * step / steps;
                var y = dy * step / steps;
                var rect = start;
                if (window == _main && PlayerShape?.Invoke() is not null)
                {
                    var shape = (start.Bottom - start.Top) / (start.Right - start.Left);
                    var grow = across is EdgeSide.Left ? -x : across is EdgeSide.Right ? x : (down is EdgeSide.Top ? -y : y) / shape;
                    var most = double.IsFinite(window.MaxWidth) ? window.MaxWidth : double.MaxValue;
                    var width = Math.Clamp(start.Right - start.Left + grow, Math.Min(window.MinWidth, most), most);
                    if (across is EdgeSide.Left)
                    {
                        rect.Left = rect.Right - width;
                    }
                    else
                    {
                        rect.Right = rect.Left + width;
                    }

                    if (down is EdgeSide.Top)
                    {
                        rect.Top = rect.Bottom - width * shape;
                    }
                    else
                    {
                        rect.Bottom = rect.Top + width * shape;
                    }
                }
                else
                {
                    if (across is EdgeSide.Left)
                    {
                        rect.Left = Math.Min(start.Left + x, start.Right - window.MinWidth);
                    }
                    else if (across is EdgeSide.Right)
                    {
                        rect.Right = Math.Max(start.Right + x, start.Left + window.MinWidth);
                    }

                    if (down is EdgeSide.Top)
                    {
                        rect.Top = Math.Min(start.Top + y, start.Bottom - window.MinHeight);
                    }
                    else if (down is EdgeSide.Bottom)
                    {
                        rect.Bottom = Math.Max(start.Bottom + y, start.Top + window.MinHeight);
                    }
                }

                Placement.Place(window, rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
                await Task.Delay(150);
                OnBoundsChanged(window, WindowResizeReason.User);
            }

            // The linked windows' sizes reach them a layout pass after they're set, as they do between the mouse's
            // last move and the end of a real resize.
            await Task.Delay(150);
            FinishResize();
        }
        finally
        {
            _checkResizing = null;
            _checkAlone = null;
        }
    }

    /// <summary>
    /// For the layout check: a window dragged by its title bar this far, in a few steps, and dropped. The mouse is
    /// taken to be on the middle of its title bar.
    /// </summary>
    internal async Task DragForCheckAsync(Window window, double dx, double dy)
    {
        if (_moving is not null || WindowLocks.IsLocked(window) || window.WindowState != WindowState.Normal)
        {
            return;
        }

        var at = BoxOf(window);
        var from = new Point((at.Left + at.Right) / 2, at.Top + 12);
        StartMove(window, from);
        const int steps = 4;
        for (var step = 1; step <= steps; step++)
        {
            ContinueMove(window, new Point(from.X + dx * step / steps, from.Y + dy * step / steps));
            await Task.Delay(100);
        }

        FinishMove();
    }

    private readonly record struct SnapLines(double Left, double Top, double Right, double Bottom, bool IsScreen);

    /// <summary>A rectangle by its edges, which the snapping moves one at a time.</summary>
    private record struct Box
    {
        public double Left;
        public double Top;
        public double Right;
        public double Bottom;

        public readonly Box Offset(double dx, double dy) => new()
        {
            Left = Left + dx,
            Top = Top + dy,
            Right = Right + dx,
            Bottom = Bottom + dy,
        };
    }
}
