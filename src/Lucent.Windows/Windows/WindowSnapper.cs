using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Lucent.Layout;

namespace Lucent.Windows;

/// <summary>
/// Makes Lucent's windows behave like Winamp's: their edges snap to each other and to the
/// edges of the screen, and dragging the player window carries every window docked to it.
/// An edge that can sit against a window it's beside snaps there before it snaps level with some other window's
/// edge. Drop a window beside others with one corner lined up and the other corner nearly lined up,
/// and it stretches to line that one up too, and an edge left a sliver from its neighbour's goes onto it
/// (<see cref="WindowSnap"/>). Resizing a window resizes the windows docked to it
/// along that edge: the edge between two windows moves both, an outside edge shared by several
/// windows moves them all, and no edge ends up over a window it started clear of (<see cref="EdgeDrag"/>).
/// Hold Ctrl while resizing to resize just the one window. Both sets of rules are shared with the Mac app.
/// A window that's locked (<see cref="WindowLocks"/>) stays where it is: it can't be dragged or resized,
/// and nothing carries or resizes it along with another. With <see cref="MoveEveryWindow"/> on, dragging
/// the player carries every window, docked to it or not.
/// Drag a window by its title bar and drop it with the mouse well inside another, and the two swap places
/// and sizes (<see cref="WindowSwap"/>); an outline over the other window shows when a drop will swap.
/// The player and the windows it carries snap as one group, and no title bar can be dragged up off the top
/// of the screen. A window dropped just short of another (a gap a little wider than snapping reaches)
/// closes the gap and docks. Two windows count as docked when their edges are within 2 pixels at 100% scaling,
/// and as many more as the screen is scaled up (4 at 175%), so a window a pixel or two off still resizes with its
/// neighbours. Dragging the player away from a locked window that's docked to it (or linked)
/// outlines the locked window, saying it's locked, and trying to drag a locked window says so too.
/// Works on the raw window rectangles (physical pixels) while Windows moves them.
/// </summary>
/// <remarks>
/// Windows works out each step of a drag from where the window was after the previous step, so
/// snapping that rectangle directly makes a window stick: once it has jumped to an edge, every small
/// mouse movement lands it back inside the snap distance and it jumps back again. So the snapper
/// works out where the window would be without snapping (from how far the mouse has moved since
/// the drag began) and snaps that. Pull the mouse further than the snap distance and the window lets go.
/// </remarks>
public sealed class WindowSnapper
{
    private const int WM_SIZING = 0x0214;
    private const int WM_MOVING = 0x0216;
    private const int WM_ENTERSIZEMOVE = 0x0231;
    private const int WM_EXITSIZEMOVE = 0x0232;
    private const int WM_DPICHANGED = 0x02E0;
    private const int WM_SYSCOMMAND = 0x0112;
    private const int WM_NCRBUTTONUP = 0x00A5;
    private const int HTCAPTION = 2;

    private const int SC_SIZE = 0xF000;
    private const int SC_MOVE = 0xF010;

    private const int WMSZ_LEFT = 1;
    private const int WMSZ_RIGHT = 2;
    private const int WMSZ_TOP = 3;
    private const int WMSZ_TOPLEFT = 4;
    private const int WMSZ_TOPRIGHT = 5;
    private const int WMSZ_BOTTOM = 6;
    private const int WMSZ_BOTTOMLEFT = 7;
    private const int WMSZ_BOTTOMRIGHT = 8;

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int VK_CONTROL = 0x11;
    private const int VK_LBUTTON = 0x01;
    private const uint GW_HWNDNEXT = 2;

    /// <summary>How close (in pixels at 100% scaling) an edge has to come before it snaps.</summary>
    private const double SnapDistance = 16;

    /// <summary>How far (in pixels at 100% scaling) a dropped window will stretch to line up its other corner.</summary>
    private const double CornerDistance = 40;

    /// <summary>
    /// How far (in pixels at 100% scaling) a window can be pushed into another before it slides over it.
    /// Up to this, it stays against that window's edge instead, so windows don't end up overlapping by accident.
    /// </summary>
    private const double OverlapDistance = 64;

    /// <summary>
    /// How wide a gap (in pixels at 100% scaling) a window dropped beside another closes, docking to it. Wider
    /// than the snap distance, since a window let go of just outside that would otherwise sit a sliver away.
    /// </summary>
    private const double DropDistance = 32;

    /// <summary>How far (in pixels at 100% scaling) the mouse moves on a locked window's title bar before it says it's locked.</summary>
    private const double LockedNudge = 4;

    private readonly Window _main;
    private readonly List<Window> _windows = new();

    /// <summary>The windows it snaps, less those that are panels in the single window (they're out of sight, their insides lent to it).</summary>
    private IEnumerable<Window> Live => _windows.Where(window => !SingleWindow.Holds(window));
    private readonly List<Carried> _carried = new();

    /// <summary>
    /// Where each window the player carries was as the drag began, against the player's top left corner (in
    /// pixels): so the group snaps by its outside edges, and stays on the screen, as one.
    /// </summary>
    private readonly List<Rect> _carriedOffsets = new();

    /// <summary>Locked windows the player's being dragged away from (docked to it, or linked), outlined while it moves.</summary>
    private readonly List<IntPtr> _leftBehind = new();

    private readonly List<SwapHighlight> _lockOutlines = new();

    /// <summary>Where the player is right now during a drag that carries other windows, and its scale there.</summary>
    private Rect _carrierRect;
    private double _carrierScale = 1;
    private IntPtr _moving;
    private Point _startCursor;
    private Rect _startRect;
    private Rect _startMargins;
    private bool _resized;

    /// <summary>True while a dropped group is lined up again around the player (<see cref="Settle"/>).</summary>
    private bool _settling;

    /// <summary>True while Windows is moving or resizing a locked window, which is held where it started.</summary>
    private bool _held;

    /// <summary>True once this resize has said a locked window is stopping it, so it's said only once.</summary>
    private bool _saidLocked;

    /// <summary>
    /// The resize in hand: which windows move with the dragged edges, and where each stops (the rules are
    /// <see cref="EdgeDrag"/>'s). Worked out when the resize starts.
    /// </summary>
    private EdgeDrag? _edgeDrag;

    /// <summary>The shown windows as the resize began, the resized one first, in the order <see cref="_edgeDrag"/> knows them.</summary>
    private readonly List<(IntPtr Handle, Rect Margins)> _edgeWindows = new();

    /// <summary>For the layout check, which has no mouse: where the mouse is taken to be, and whether Ctrl is taken to be held.</summary>
    private Point? _checkCursor;
    private bool? _checkAlone;

    /// <summary>The window the one being dragged swaps with if it's dropped now, if any.</summary>
    private IntPtr _swapWith;

    /// <summary>Lucent's windows from front to back as the drag began, so the one in front decides where they overlap.</summary>
    private readonly List<IntPtr> _frontToBack = new();

    private SwapHighlight? _highlight;

    public WindowSnapper(Window main)
    {
        _main = main;
        Add(main);
    }

    /// <summary>
    /// True while a window is being dragged (not resized). The snapper places the windows then, so
    /// nothing else should move or resize them until the drag ends.
    /// </summary>
    public bool IsDragging => _moving != IntPtr.Zero && !_resized && !_held;

    /// <summary>True while any window is being moved or resized by hand.</summary>
    public bool IsBusy => _moving != IntPtr.Zero;

    /// <summary>True while one of <paramref name="window"/>'s edges is being dragged.</summary>
    public bool IsResizing(Window window) => _moving != IntPtr.Zero && _resized && !_held && _moving == Handle(window);

    /// <summary>
    /// A window that isn't resizable on its own but takes the player's width (the equalizer, which lays itself out
    /// to it): docked under the player, its edge goes with the player's as that's dragged.
    /// </summary>
    public Func<Window, bool>? FitsPlayer { get; set; }

    /// <summary>Raised when the user finishes moving or resizing one of the windows.</summary>
    public event EventHandler? MoveFinished;

    /// <summary>
    /// Raised just before <see cref="MoveFinished"/> with the window the user dragged or resized (the windows that
    /// only came along with it aren't reported), so its place can be remembered as one chosen by hand.
    /// </summary>
    public event Action<Window>? MovedByHand;

    /// <summary>
    /// The player's shape (its height over its width), which it keeps while an edge is dragged, since it
    /// scales as a whole. Null while the player can't be resized.
    /// </summary>
    public Func<double?>? PlayerShape { get; set; }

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
        window.Closed += (_, _) => _windows.Remove(window);
        // By its handle, not by the window: a window given its handle before it's first shown (the queue or the library
        // when Lucent starts with it closed) isn't its source's root yet, so looking the source up from the window finds
        // nothing, and the window would never snap, dock when dropped, or resize its neighbours.
        if (Handle(window) is var handle && handle != IntPtr.Zero && HwndSource.FromHwnd(handle) is { } source)
        {
            source.AddHook(WndProc);
        }
        else
        {
            window.SourceInitialized += (_, _) => HwndSource.FromHwnd(Handle(window))?.AddHook(WndProc);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            // A right-click on a title bar: Lucent's own menu, with "Full screen Lucent", instead of Windows' one.
            case WM_NCRBUTTONUP when wParam.ToInt64() == HTCAPTION
                && HwndSource.FromHwnd(hwnd)?.RootVisual is Window titled && LucentFullScreen.ShowWindowMenu(titled):
                handled = true;
                break;
            // A locked window doesn't start moving or resizing at all (its title bar and edges do nothing), but
            // says why if the mouse is dragged.
            case WM_SYSCOMMAND when (wParam.ToInt64() & 0xFFF0) is SC_MOVE or SC_SIZE && IsLocked(hwnd):
                handled = true;
                WatchLockedDrag(hwnd);
                break;
            case WM_ENTERSIZEMOVE when IsLocked(hwnd):
                // Something got it moving anyway: it's held where it is until it lets go.
                _moving = hwnd;
                _held = true;
                GetWindowRect(hwnd, out _startRect);
                break;
            case WM_MOVING or WM_SIZING when hwnd == _moving && _held:
                Marshal.StructureToPtr(_startRect, lParam, false);
                break;
            case WM_EXITSIZEMOVE when hwnd == _moving && _held:
                _moving = IntPtr.Zero;
                _held = false;
                break;
            case WM_ENTERSIZEMOVE:
                BeginDrag(hwnd);
                break;
            case WM_MOVING when hwnd == _moving:
                Marshal.StructureToPtr(Moved(hwnd, Marshal.PtrToStructure<Rect>(lParam)), lParam, false);
                break;
            case WM_SIZING when hwnd == _moving:
                Marshal.StructureToPtr(Sized(hwnd, wParam.ToInt32()), lParam, false);
                break;
            case WM_DPICHANGED when (_moving != IntPtr.Zero || _settling) && _carried.Count > 0:
                OnDpiChanged(hwnd, wParam, lParam);
                break;
            case WM_EXITSIZEMOVE:
                EndDrag(hwnd);
                break;
        }

        return IntPtr.Zero;
    }

    /// <summary>A window's title bar or edge has been taken hold of.</summary>
    private void BeginDrag(IntPtr hwnd)
    {
        _moving = hwnd;
        _resized = false;
        _saidLocked = false;
        _carried.Clear();
        _carriedOffsets.Clear();
        _leftBehind.Clear();
        _edgeDrag = null;
        _edgeWindows.Clear();
        _swapWith = IntPtr.Zero;
        FindFrontToBack();
        _startCursor = Cursor();
        GetWindowRect(hwnd, out _startRect);
        _startMargins = Margins(hwnd);
        if (hwnd == Handle(_main))
        {
            FindDocked(hwnd);
        }
    }

    /// <summary>The window's being dragged by its title bar, and Windows would put it at <paramref name="proposed"/>: where it goes instead.</summary>
    private Rect Moved(IntPtr hwnd, Rect proposed)
    {
        // Dragging a maximized window restores it first, at a new size under the mouse;
        // start counting the mouse's movement again from there.
        if (proposed.Right - proposed.Left != _startRect.Right - _startRect.Left
            || proposed.Bottom - proposed.Top != _startRect.Bottom - _startRect.Top)
        {
            _startRect = proposed;
            _startCursor = Cursor();
            _startMargins = Margins(hwnd);
        }

        var rect = UnsnappedMove();
        var (dx, dy) = SnapMove(hwnd, Visible(rect, _startMargins));
        if (_leftBehind.Count > 0 && (rect.Left + dx != _startRect.Left || rect.Top + dy != _startRect.Top))
        {
            OutlineLeftBehind();
        }

        rect.Left += dx;
        rect.Right += dx;
        rect.Top += dy;
        rect.Bottom += dy;
        if (_carried.Count > 0)
        {
            _carrierRect = rect;
            _carrierScale = Scale(hwnd);
            MoveTogether(hwnd, rect);
        }
        else
        {
            FindSwap(hwnd);
        }

        return rect;
    }

    /// <summary>One of the window's edges (or a corner) is being dragged: where the window goes. The windows that resize with it are moved.</summary>
    private Rect Sized(IntPtr hwnd, int edge)
    {
        if (!_resized)
        {
            _resized = true;
            // The player found the windows docked to it to carry them, but it's being resized, not moved.
            _carried.Clear();
            BeginEdgeDrag(hwnd, edge);
        }

        var rect = Visible(UnsnappedSize(hwnd, edge), _startMargins);
        SnapSize(hwnd, ref rect, edge);
        if (hwnd == Handle(_main) && PlayerShape?.Invoke() is { } shape)
        {
            KeepShape(hwnd, ref rect, edge, shape);
        }

        FitEdges(hwnd, ref rect);
        return Outer(rect, _startMargins);
    }

    /// <summary>The window's been let go of.</summary>
    private void EndDrag(IntPtr hwnd)
    {
        _highlight?.Hide();
        _lockOutlines.ForEach(outline => outline.Hide());
        if (hwnd == _moving && !_resized && _swapWith != IntPtr.Zero)
        {
            Swap(hwnd, _swapWith);
        }
        else if (hwnd == _moving && !_resized && _carried.Count == 0 && GetWindowRect(hwnd, out var dropped) && !dropped.Equals(_startRect))
        {
            // Only a window that was moved: a click on a title bar leaves it just as it is.
            SettleDropped(hwnd);
        }

        _swapWith = IntPtr.Zero;

        if (hwnd == _moving && _carried.Count > 0)
        {
            // Put the group back together where the player was dropped, at the scale it ended up at.
            GetWindowRect(hwnd, out _carrierRect);
            _carrierScale = Scale(hwnd);
            MoveTogether(hwnd, _carrierRect);
            Settle(hwnd, _carried.ToList());
        }

        var movedByHand = hwnd == _moving ? _windows.FirstOrDefault(window => Handle(window) == hwnd) : null;
        _moving = IntPtr.Zero;
        _carried.Clear();
        _carriedOffsets.Clear();
        _leftBehind.Clear();
        _edgeDrag = null;
        _edgeWindows.Clear();
        if (movedByHand is not null)
        {
            MovedByHand?.Invoke(movedByHand);
        }

        MoveFinished?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Where the mouse is (for the layout check, where it's taken to be).</summary>
    private Point Cursor()
    {
        if (_checkCursor is { } made)
        {
            return made;
        }

        GetCursorPos(out var cursor);
        return cursor;
    }

    /// <summary>
    /// Works out which window the one being dragged would swap with if it were dropped now (the one the
    /// mouse is well inside), and shows the outline over it, or hides the outline if there's none.
    /// </summary>
    private void FindSwap(IntPtr hwnd)
    {
        var cursor = Cursor();
        var others = OtherWindows(hwnd)
            .OrderBy(other => _frontToBack.IndexOf(other.Handle) is var index and >= 0 ? index : int.MaxValue)
            .ToList();
        var target = WindowSwap.TargetAt(cursor.X, cursor.Y, Candidate(hwnd, Visible(_startRect, _startMargins)),
            others.Select(other => Candidate(other.Handle, other.Rect)).ToList(), WindowSwap.Depth * Scale(hwnd));
        _swapWith = target >= 0 ? others[target].Handle : IntPtr.Zero;
        if (_swapWith == IntPtr.Zero)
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

        _highlight.ShowAt(rect.Left, rect.Top, rect.Right, rect.Bottom, WindowLocks.NameOf(HwndSource.FromHwnd(_swapWith)?.RootVisual as Window));
    }

    /// <summary>A window as one that could swap: where it is, its smallest size, and whether it can (it's resizable and not locked).</summary>
    private SwapCandidate Candidate(IntPtr handle, Rect rect)
    {
        var min = MinSize(handle);
        return new SwapCandidate(new TileRect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top), min.Width, min.Height, Resizable(handle));
    }

    /// <summary>
    /// Swaps the dropped window with the one it was dropped on: it takes that window's place and size, and
    /// that window takes the place and size the dropped one had before the drag.
    /// </summary>
    private void Swap(IntPtr hwnd, IntPtr other)
    {
        var start = Visible(_startRect, _startMargins);
        var target = VisibleRect(other);
        var here = Outer(target, Margins(hwnd));
        var there = Outer(start, Margins(other));
        SetWindowPos(other, IntPtr.Zero, there.Left, there.Top, there.Right - there.Left, there.Bottom - there.Top, SWP_NOZORDER | SWP_NOACTIVATE);
        SetWindowPos(hwnd, IntPtr.Zero, here.Left, here.Top, here.Right - here.Left, here.Bottom - here.Top, SWP_NOZORDER | SWP_NOACTIVATE);
        if (HwndSource.FromHwnd(hwnd)?.RootVisual is Window dragged && HwndSource.FromHwnd(other)?.RootVisual is Window swapped)
        {
            Swapped?.Invoke(dragged, swapped);
        }
    }

    /// <summary>Notes the order Lucent's windows are in, front to back.</summary>
    private void FindFrontToBack()
    {
        _frontToBack.Clear();
        var ours = _windows.Select(Handle).Where(handle => handle != IntPtr.Zero).ToHashSet();
        for (var handle = GetTopWindow(IntPtr.Zero); handle != IntPtr.Zero && _frontToBack.Count < ours.Count; handle = GetWindow(handle, GW_HWNDNEXT))
        {
            if (ours.Contains(handle))
            {
                _frontToBack.Add(handle);
            }
        }
    }

    /// <summary>
    /// Moves the player and the windows docked to it in one go. Moved one at a time, the docked
    /// windows would land a moment before or after the player, so during a drag they'd seem to
    /// pull apart from it and overlap it by turns.
    /// </summary>
    /// <remarks>
    /// While the player is changing scale (<paramref name="includePlayer"/> false), only the docked
    /// windows move: Windows hasn't resized the player yet, and moving it at its old size to its new
    /// spot can put most of it back on the screen it just left, so it changes scale straight back.
    /// </remarks>
    private void MoveTogether(IntPtr hwnd, Rect rect, bool includePlayer = true)
    {
        const uint flags = SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE;
        var places = _carried.Select(carried =>
        {
            GetWindowRect(carried.Handle, out var own);
            return (carried.Handle, Place: carried.PlaceBeside(rect, _carrierScale, own.Right - own.Left, own.Bottom - own.Top, Scale(carried.Handle)));
        }).ToList();
        var batch = BeginDeferWindowPos(places.Count + 1);
        if (batch != IntPtr.Zero && includePlayer)
        {
            batch = DeferWindowPos(batch, hwnd, IntPtr.Zero, rect.Left, rect.Top, 0, 0, flags);
        }

        foreach (var (handle, place) in places)
        {
            if (batch != IntPtr.Zero)
            {
                batch = DeferWindowPos(batch, handle, IntPtr.Zero, place.X, place.Y, 0, 0, flags);
            }
        }

        if (batch != IntPtr.Zero && EndDeferWindowPos(batch))
        {
            return;
        }

        // Windows couldn't move them together; move them one by one instead.
        foreach (var (handle, place) in places)
        {
            SetWindowPos(handle, IntPtr.Zero, place.X, place.Y, 0, 0, flags);
        }
    }

    /// <summary>
    /// Once a dropped group has had time to change scale (each window does when it's moved mostly onto
    /// another screen, and WPF redraws it at its new size after that), lines it up around the player
    /// once more, so no window is left where it was put while it was still at its old size.
    /// </summary>
    private void Settle(IntPtr hwnd, List<Carried> carried)
    {
        _main.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            if (_moving != IntPtr.Zero || !GetWindowRect(hwnd, out var player))
            {
                return;
            }

            // A window that changes scale as it's moved is put beside the player as during a drag.
            _settling = true;
            _carried.AddRange(carried);
            _carrierRect = player;
            _carrierScale = Scale(hwnd);
            try
            {
                MoveTogether(hwnd, player, includePlayer: false);
            }
            finally
            {
                _carried.Clear();
                _settling = false;
            }
        }));
    }

    /// <summary>
    /// Keeps a carried group together as it crosses onto a screen with a different scale. Windows
    /// rescales each window on its own, when most of that window is over the new screen, and moves
    /// it to a spot of its own choosing; left to that, the docked windows scatter for a moment and
    /// the gaps between them open and close. So when the player changes scale, the docked windows
    /// are laid out again around it at its new scale, and when a docked window changes scale, it's
    /// put where it belongs beside the player rather than where Windows suggested.
    /// </summary>
    private void OnDpiChanged(IntPtr hwnd, IntPtr wParam, IntPtr lParam)
    {
        var suggested = Marshal.PtrToStructure<Rect>(lParam);
        var dpi = wParam.ToInt64() & 0xFFFF;
        var scale = dpi > 0 ? dpi / 96.0 : 1.0;
        if (hwnd == _moving)
        {
            // Windows keeps the player under the mouse and puts it there itself, at its new size, once
            // this message has been handled; the docked windows follow it there.
            _carrierRect = suggested;
            _carrierScale = scale;
            MoveTogether(hwnd, suggested, includePlayer: false);
            return;
        }

        var index = _carried.FindIndex(carried => carried.Handle == hwnd);
        if (index < 0)
        {
            return;
        }

        var width = suggested.Right - suggested.Left;
        var height = suggested.Bottom - suggested.Top;
        var place = _carried[index].PlaceBeside(_carrierRect, _carrierScale, width, height, scale);
        Marshal.StructureToPtr(new Rect { Left = place.X, Top = place.Y, Right = place.X + width, Bottom = place.Y + height }, lParam, false);
    }

    /// <summary>
    /// Works out what this resize moves besides the window itself (<see cref="EdgeDrag"/>): the windows on the dragged
    /// edge's line go with it, the ones flush against it from the other side give way, and nothing ends up over a
    /// window it started clear of. With Ctrl held, only this window is resized.
    /// </summary>
    private void BeginEdgeDrag(IntPtr hwnd, int edge)
    {
        _edgeDrag = null;
        _edgeWindows.Clear();
        var self = Visible(_startRect, _startMargins);
        var windows = new List<EdgeWindow> { Edged(hwnd, self) };
        _edgeWindows.Add((hwnd, _startMargins));
        foreach (var (handle, rect) in OtherWindows(hwnd))
        {
            windows.Add(Edged(handle, rect));
            _edgeWindows.Add((handle, Margins(handle)));
        }

        EdgeSide? across = edge is WMSZ_LEFT or WMSZ_TOPLEFT or WMSZ_BOTTOMLEFT ? EdgeSide.Left
            : edge is WMSZ_RIGHT or WMSZ_TOPRIGHT or WMSZ_BOTTOMRIGHT ? EdgeSide.Right
            : null;
        EdgeSide? down = edge is WMSZ_TOP or WMSZ_TOPLEFT or WMSZ_TOPRIGHT ? EdgeSide.Top
            : edge is WMSZ_BOTTOM or WMSZ_BOTTOMLEFT or WMSZ_BOTTOMRIGHT ? EdgeSide.Bottom
            : null;
        var alone = _checkAlone ?? GetKeyState(VK_CONTROL) < 0;
        // Lucent's own player keeps its shape as a window; in a single window, or with a classic skin, it has none to keep.
        var shape = hwnd == Handle(_main) ? PlayerShape?.Invoke() : null;
        _edgeDrag = new EdgeDrag(windows, 0, across, down, Flush(hwnd), alone, shape);
    }

    /// <summary>A window as an edge drag sees it: where it is, its smallest size, and whether another window's edge may resize it.</summary>
    private EdgeWindow Edged(IntPtr handle, Rect rect)
    {
        var (minWidth, minHeight) = MinSize(handle);
        var role = handle == Handle(_main) ? EdgeRole.Player
            : IsLocked(handle) ? EdgeRole.Locked
            : FollowsPlayer(handle) ? EdgeRole.FitsPlayer
            : Resizable(handle) ? EdgeRole.Resizable
            : EdgeRole.Fixed;
        return new EdgeWindow(Tile(rect), minWidth, minHeight, role);
    }

    /// <summary>
    /// Holds the resized window's dragged edges back where a window on their line is at its smallest, or where
    /// something would end up over a window it started clear of, and moves the windows that resize with it.
    /// </summary>
    private void FitEdges(IntPtr hwnd, ref Rect rect)
    {
        if (_edgeDrag is not { } drag)
        {
            return;
        }

        // Held to another width, the player's height follows (it keeps its shape).
        var moves = new List<EdgeMove>();
        rect = FromTile(drag.Fit(Tile(rect), moves));

        foreach (var window in moves.GroupBy(move => move.Window))
        {
            // The edges that don't follow stay where they are now: where the resize found them, unless
            // something else moved them since (the windows under the player follow its bottom edge).
            var (handle, margins) = _edgeWindows[window.Key];
            var now = VisibleRect(handle);
            var target = now;
            foreach (var move in window)
            {
                Set(ref target, move.Edge, (int)Math.Round(move.To));
            }

            if (!target.Equals(now))
            {
                var outer = Outer(target, margins);
                SetWindowPos(handle, IntPtr.Zero, outer.Left, outer.Top, outer.Right - outer.Left, outer.Bottom - outer.Top,
                    SWP_NOZORDER | SWP_NOACTIVATE);
            }
        }

        // A locked window in the way says it's locked, once the mouse pushes on past it.
        var nudge = LockedNudge * Scale(hwnd);
        if (!_saidLocked)
        {
            foreach (var (index, by) in drag.Stopped)
            {
                if (by > nudge && IsLocked(_edgeWindows[index].Handle))
                {
                    _saidLocked = true;
                    SayLocked(_edgeWindows[index].Handle);
                    break;
                }
            }
        }
    }

    /// <summary>True for a window that's resizing along with the one being resized (so its edges aren't snapped to meanwhile).</summary>
    private bool ResizesAlong(IntPtr handle) =>
        _edgeDrag is { } drag && drag.Linked.Any(index => _edgeWindows[index].Handle == handle);

    /// <summary>
    /// Edges this many pixels apart are the same edge: 2 at 100% scaling, and as many more as the screen is scaled up,
    /// since window places are whole pixels and Lucent sizes them in units.
    /// </summary>
    private static int Flush(IntPtr hwnd) => Math.Max(2, (int)Math.Round(2 * Scale(hwnd)));

    private static TileRect Tile(Rect rect) => new(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);

    private static Rect FromTile(TileRect rect) => new()
    {
        Left = (int)Math.Round(rect.Left),
        Top = (int)Math.Round(rect.Top),
        Right = (int)Math.Round(rect.Right),
        Bottom = (int)Math.Round(rect.Bottom),
    };

    /// <summary>
    /// True for a window another window's resize can resize along with it. Not the player: it keeps its
    /// shape, so only dragging its own edges resizes it. Nor a locked window.
    /// </summary>
    private bool Resizable(IntPtr handle) =>
        handle != Handle(_main)
        && HwndSource.FromHwnd(handle)?.RootVisual is Window { ResizeMode: ResizeMode.CanResize or ResizeMode.CanResizeWithGrip } window
        && !WindowLocks.IsLocked(window);

    private bool FollowsPlayer(IntPtr handle) =>
        HwndSource.FromHwnd(handle)?.RootVisual is Window window && !WindowLocks.IsLocked(window) && FitsPlayer?.Invoke(window) == true;

    private static bool IsLocked(IntPtr handle) => HwndSource.FromHwnd(handle)?.RootVisual is Window window && WindowLocks.IsLocked(window);

    /// <summary>
    /// Keeps the player's shape while one of its edges is dragged: the width follows the mouse (or, dragging
    /// the top or bottom, the height does and the width follows it), between the player's smallest and
    /// largest size, and the edges opposite the dragged ones stay put.
    /// </summary>
    private void KeepShape(IntPtr hwnd, ref Rect rect, int edge, double shape)
    {
        var scale = Scale(hwnd);
        var min = (int)Math.Ceiling(_main.MinWidth * scale);
        var max = double.IsInfinity(_main.MaxWidth) ? int.MaxValue : (int)Math.Floor(_main.MaxWidth * scale);
        var width = edge is WMSZ_TOP or WMSZ_BOTTOM
            ? (int)Math.Round((rect.Bottom - rect.Top) / shape)
            : rect.Right - rect.Left;
        width = Math.Clamp(width, min, Math.Max(min, max));
        var height = (int)Math.Round(width * shape);

        if (edge is WMSZ_LEFT or WMSZ_TOPLEFT or WMSZ_BOTTOMLEFT)
        {
            rect.Left = rect.Right - width;
        }
        else
        {
            rect.Right = rect.Left + width;
        }

        if (edge is WMSZ_TOP or WMSZ_TOPLEFT or WMSZ_TOPRIGHT)
        {
            rect.Top = rect.Bottom - height;
        }
        else
        {
            rect.Bottom = rect.Top + height;
        }
    }

    /// <summary>The smallest a window goes, in pixels. A classic skin's playlist sets none on its window: it's the smallest its frame can be drawn.</summary>
    private static (int Width, int Height) MinSize(IntPtr handle)
    {
        var window = HwndSource.FromHwnd(handle)?.RootVisual as Window;
        var scale = Scale(handle);
        var (width, height) = window is QueueWindow { ClassicSmallest: { } classic }
            ? (classic.Width, classic.Height)
            : (window?.MinWidth ?? 0, window?.MinHeight ?? 0);
        return ((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale));
    }

    private static void Set(ref Rect rect, EdgeSide side, int value)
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

    /// <summary>
    /// A window docked to the player during a drag, and where it sits relative to the player, in
    /// pixels at 100% scaling so that it keeps its place when the group changes scale.
    /// </summary>
    private sealed class Carried
    {
        private readonly double _left;
        private readonly double _top;
        private readonly double _right;
        private readonly double _bottom;

        public Carried(IntPtr handle, Rect offset, double scale)
        {
            Handle = handle;
            _left = offset.Left / scale;
            _top = offset.Top / scale;
            _right = offset.Right / scale;
            _bottom = offset.Bottom / scale;
        }

        public IntPtr Handle { get; }

        /// <summary>
        /// Where the window goes, at this size and its own scale, beside the player at that rectangle and
        /// scale. A window left of (or above) the player keeps its right (or bottom) edge where it was
        /// against the player; every other window keeps its left (or top) edge in place.
        /// </summary>
        /// <remarks>
        /// A window still at another scale from the player (it's mostly on another screen) is a different
        /// size from the one it'll be beside the player, so it's centred on its place instead. Lined up by
        /// an edge, it would grow or shrink away from that edge as it changed scale, and near the line
        /// between the screens that can carry most of it back to the screen it came from, so it changes
        /// back, again and again. Centred, which screen most of it is on doesn't depend on its size.
        /// </remarks>
        public (int X, int Y) PlaceBeside(Rect player, double scale, int width, int height, double ownScale)
        {
            if (Math.Abs(ownScale - scale) > 0.01)
            {
                return (player.Left + (int)Math.Round((_left + _right) / 2 * scale) - width / 2,
                    player.Top + (int)Math.Round((_top + _bottom) / 2 * scale) - height / 2);
            }

            const double tolerance = 2;
            var x = _right * scale <= tolerance
                ? player.Left + (int)Math.Round(_right * scale) - width
                : player.Left + (int)Math.Round(_left * scale);
            var y = _bottom * scale <= tolerance
                ? player.Top + (int)Math.Round(_bottom * scale) - height
                : player.Top + (int)Math.Round(_top * scale);
            return (x, y);
        }
    }

    /// <summary>Where the window being dragged would be with no snapping: where it started, plus how far the mouse has moved.</summary>
    private Rect UnsnappedMove()
    {
        var cursor = Cursor();
        var dx = cursor.X - _startCursor.X;
        var dy = cursor.Y - _startCursor.Y;
        return new Rect
        {
            Left = _startRect.Left + dx,
            Top = _startRect.Top + dy,
            Right = _startRect.Right + dx,
            Bottom = _startRect.Bottom + dy,
        };
    }

    /// <summary>The size the window would have with no snapping: the dragged edges follow the mouse, down to the window's minimum size.</summary>
    private Rect UnsnappedSize(IntPtr hwnd, int edge)
    {
        var cursor = Cursor();
        var dx = cursor.X - _startCursor.X;
        var dy = cursor.Y - _startCursor.Y;
        var scale = Scale(hwnd);
        var window = HwndSource.FromHwnd(hwnd)?.RootVisual as Window;
        var minWidth = (int)Math.Ceiling((window?.MinWidth ?? 0) * scale);
        var minHeight = (int)Math.Ceiling((window?.MinHeight ?? 0) * scale);

        var rect = _startRect;
        if (edge is WMSZ_LEFT or WMSZ_TOPLEFT or WMSZ_BOTTOMLEFT)
        {
            rect.Left = Math.Min(_startRect.Left + dx, _startRect.Right - minWidth);
        }
        else if (edge is WMSZ_RIGHT or WMSZ_TOPRIGHT or WMSZ_BOTTOMRIGHT)
        {
            rect.Right = Math.Max(_startRect.Right + dx, _startRect.Left + minWidth);
        }

        if (edge is WMSZ_TOP or WMSZ_TOPLEFT or WMSZ_TOPRIGHT)
        {
            rect.Top = Math.Min(_startRect.Top + dy, _startRect.Bottom - minHeight);
        }
        else if (edge is WMSZ_BOTTOM or WMSZ_BOTTOMLEFT or WMSZ_BOTTOMRIGHT)
        {
            rect.Bottom = Math.Max(_startRect.Bottom + dy, _startRect.Top + minHeight);
        }

        return rect;
    }

    /// <summary>
    /// Every window touching the player, or touching a window that touches it, moves with it.
    /// Hidden windows count too, so a docked window that's switched off is still docked when it's switched back on.
    /// </summary>
    private void FindDocked(IntPtr main)
    {
        GetWindowRect(main, out var mainRect);
        var group = new List<(IntPtr Handle, Rect Rect)> { (main, VisibleRect(main)) };
        var others = DockableWindows(main).Where(other => !IsLocked(other.Handle)).ToList();
        var flush = Flush(main);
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
                if (Touching(group[i].Rect, other.Rect, flush))
                {
                    group.Add(other);
                    others.Remove(other);
                }
            }
        }

        _carrierRect = mainRect;
        _carrierScale = Scale(main);
        var visibleMain = group[0].Rect;
        foreach (var (handle, visible) in group.Skip(1))
        {
            GetWindowRect(handle, out var rect);
            _carried.Add(new Carried(handle, Offset(rect, -mainRect.Left, -mainRect.Top), _carrierScale));
            _carriedOffsets.Add(Offset(visible, -visibleMain.Left, -visibleMain.Top));
        }

        // The locked windows it leaves behind: shown ones docked to the group, or all shown ones when linked.
        var linked = MoveEveryWindow?.Invoke() == true;
        foreach (var window in Live)
        {
            var handle = Handle(window);
            if (handle != IntPtr.Zero && handle != main && window.IsVisible && window.WindowState == WindowState.Normal && IsLocked(handle)
                && (linked || group.Any(member => Touching(member.Rect, VisibleRect(handle), flush))))
            {
                _leftBehind.Add(handle);
            }
        }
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
            var rect = VisibleRect(_leftBehind[i]);
            _lockOutlines[i].ShowLocked(rect.Left, rect.Top, rect.Right, rect.Bottom, WindowLocks.NameOf(HwndSource.FromHwnd(_leftBehind[i])?.RootVisual as Window));
        }
    }

    /// <summary>
    /// A press on a locked window's title bar or edge: Windows doesn't move it, and if the mouse is then
    /// dragged with the button held, a note says it's locked and how to unlock it.
    /// </summary>
    private void WatchLockedDrag(IntPtr hwnd)
    {
        if (HwndSource.FromHwnd(hwnd)?.RootVisual is not Window window)
        {
            return;
        }

        GetCursorPos(out var start);
        var reach = LockedNudge * Scale(hwnd);
        var ticks = 0;
        var timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) };
        timer.Tick += (_, _) =>
        {
            GetCursorPos(out var now);
            if (GetAsyncKeyState(VK_LBUTTON) >= 0 || ++ticks > 100)
            {
                timer.Stop();
            }
            else if (Math.Abs(now.X - start.X) > reach || Math.Abs(now.Y - start.Y) > reach)
            {
                timer.Stop();
                Toast.Show(window, $"{WindowLocks.NameOf(window) ?? "This window"} is locked. Click its padlock to unlock it.");
            }
        };
        timer.Start();
    }

    /// <summary>
    /// After a window's dropped on its own (<see cref="WindowSnap.Settle"/>): a gap beside it a little wider than
    /// snapping reaches closes, so it docks instead of sitting a sliver away; with one corner lined up and the other
    /// nearly, it stretches to line that one up too; and an edge still a sliver from its neighbour's goes onto it.
    /// Only a window that can be resized is resized (not the player or the equalizer, which only move).
    /// </summary>
    private void SettleDropped(IntPtr hwnd)
    {
        if (HwndSource.FromHwnd(hwnd)?.RootVisual is not Window { WindowState: WindowState.Normal } window)
        {
            return;
        }

        var scale = Scale(hwnd);
        var rect = VisibleRect(hwnd);
        var others = OtherWindows(hwnd).Select(other => Tile(other.Rect)).ToList();
        var (minWidth, minHeight) = MinSize(hwnd);
        var resizable = hwnd != Handle(_main) && window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;
        var settled = FromTile(WindowSnap.Settle(Tile(rect), others, minWidth, minHeight, resizable, Flush(hwnd),
            Math.Round(SnapDistance * scale), Math.Round(DropDistance * scale), Math.Round(CornerDistance * scale)));
        if (settled.Equals(rect))
        {
            return;
        }

        var outer = Outer(settled, Margins(hwnd));
        SetWindowPos(hwnd, IntPtr.Zero, outer.Left, outer.Top, outer.Right - outer.Left, outer.Bottom - outer.Top,
            SWP_NOZORDER | SWP_NOACTIVATE);
    }

    private static bool Touching(Rect a, Rect b, int tolerance) => EdgeDrag.Touching(Tile(a), Tile(b), tolerance);

    /// <summary>Why a drag for the layout check didn't start.</summary>
    private string Unstarted(IntPtr hwnd, bool noEdge) =>
        hwnd == IntPtr.Zero ? "not dragged: the window has no handle"
        : noEdge ? "not dragged: no edge given"
        : _moving != IntPtr.Zero ? "not dragged: another drag hadn't ended"
        : "not dragged: the window is locked";

    /// <summary>The visible Lucent windows other than this one (and the ones it's carrying), plus the screen it's on.</summary>
    private IEnumerable<(IntPtr Handle, Rect Rect)> OtherWindows(IntPtr self)
    {
        foreach (var window in Live)
        {
            var handle = Handle(window);
            if (handle == IntPtr.Zero || handle == self || !window.IsVisible || window.WindowState != WindowState.Normal
                || _carried.Any(carried => carried.Handle == handle) || ResizesAlong(handle))
            {
                continue;
            }

            yield return (handle, VisibleRect(handle));
        }
    }

    /// <summary>Lucent's other windows that could be docked to the player, shown or hidden.</summary>
    private IEnumerable<(IntPtr Handle, Rect Rect)> DockableWindows(IntPtr main)
    {
        foreach (var window in Live)
        {
            var handle = Handle(window);
            if (handle != IntPtr.Zero && handle != main && window.WindowState == WindowState.Normal)
            {
                yield return (handle, VisibleRect(handle));
            }
        }
    }

    /// <summary>
    /// How far to move the dragged window so its edges snap (<see cref="WindowSnap.Offset"/>): up against a window
    /// it's beside or an edge of the screen first, else level with another window's edge. The player and the windows
    /// it carries snap as one, by whichever of their edges is nearest.
    /// </summary>
    private (int Dx, int Dy) SnapMove(IntPtr hwnd, Rect rect)
    {
        var reach = (int)Math.Round(SnapDistance * Scale(hwnd));
        // Each of them snaps to the other windows, and to the edges of the screen it's on itself.
        var members = Members(rect).ToList();
        var targets = OtherWindows(hwnd).Select(other => new SnapTarget(Tile(other.Rect), false)).ToList();
        var screens = members.Select(member => WorkArea(member) is { } work ? Tile(work) : (TileRect?)null).ToList();
        var (snapX, snapY) = WindowSnap.Offset(members.Select(Tile).ToList(), targets, reach, screens);
        var (dx, dy) = KeepApart(hwnd, rect, (int)Math.Round(snapX), (int)Math.Round(snapY));
        return (dx, KeepOnScreen(rect, dy));
    }

    /// <summary>The window being dragged, and the windows it carries where they'd be beside it there.</summary>
    private IEnumerable<Rect> Members(Rect rect)
    {
        yield return rect;
        foreach (var offset in _carriedOffsets)
        {
            yield return Offset(offset, rect.Left, rect.Top);
        }
    }

    /// <summary>
    /// How far down to move the dragged window (and what it carries) so none of their tops goes above the
    /// top of the screen it's on, where its title bar (and the buttons on it) couldn't be reached.
    /// </summary>
    private int KeepOnScreen(Rect rect, int dy)
    {
        foreach (var member in Members(rect))
        {
            var moved = Offset(member, 0, dy);
            var monitor = MonitorFromRect(ref moved, MONITOR_DEFAULTTONEAREST);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info) && moved.Top < info.Work.Top)
            {
                dy += info.Work.Top - moved.Top;
            }
        }

        return dy;
    }

    /// <summary>
    /// When the window has been pushed a little way into another of Lucent's windows, moves it back
    /// out against that window's nearest edge. Pushed further in than that, it's meant to go over it.
    /// </summary>
    private (int Dx, int Dy) KeepApart(IntPtr hwnd, Rect rect, int dx, int dy)
    {
        var resist = (int)Math.Round(OverlapDistance * Scale(hwnd));
        var flush = Flush(hwnd);
        var others = OtherWindows(hwnd).Select(other => other.Rect).ToList();

        // Pushing out of one window can land in the one beside it, so look twice.
        for (var pass = 0; pass < 2; pass++)
        {
            var moved = Offset(rect, dx, dy);
            if (others.Where(other => Overlapping(moved, other, flush)).Cast<Rect?>().FirstOrDefault() is not { } into)
            {
                break;
            }

            var best = (X: 0, Y: 0);
            var bestDistance = resist + 1;
            foreach (var (x, y) in new[] { (into.Left - moved.Right, 0), (into.Right - moved.Left, 0), (0, into.Top - moved.Bottom), (0, into.Bottom - moved.Top) })
            {
                var distance = Math.Abs(x) + Math.Abs(y);
                var outside = Offset(moved, x, y);
                if (distance < bestDistance && !others.Any(other => Overlapping(outside, other, flush)))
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
    private static bool Overlapping(Rect a, Rect b, int flush) =>
        a.Left < b.Right - flush && b.Left < a.Right - flush && a.Top < b.Bottom - flush && b.Top < a.Bottom - flush;

    private static Rect Offset(Rect rect, int dx, int dy) => new()
    {
        Left = rect.Left + dx,
        Top = rect.Top + dy,
        Right = rect.Right + dx,
        Bottom = rect.Bottom + dy,
    };

    /// <summary>
    /// Snaps the dragged edges to the lines of the windows that aren't resizing along, and of the screen. Where they
    /// stop (at a window in the way, or with a neighbour at its smallest) is <see cref="FitEdges"/>'s.
    /// </summary>
    private void SnapSize(IntPtr hwnd, ref Rect rect, int edge)
    {
        var reach = (int)Math.Round(SnapDistance * Scale(hwnd));
        var left = edge is WMSZ_LEFT or WMSZ_TOPLEFT or WMSZ_BOTTOMLEFT;
        var right = edge is WMSZ_RIGHT or WMSZ_TOPRIGHT or WMSZ_BOTTOMRIGHT;
        var top = edge is WMSZ_TOP or WMSZ_TOPLEFT or WMSZ_TOPRIGHT;
        var bottom = edge is WMSZ_BOTTOM or WMSZ_BOTTOMLEFT or WMSZ_BOTTOMRIGHT;

        var bestX = reach + 1;
        var bestY = reach + 1;
        var moving = rect;
        var start = Visible(_startRect, _startMargins);
        var startX = left ? start.Left : start.Right;
        var startY = top ? start.Top : start.Bottom;
        foreach (var target in Targets(hwnd, rect))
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
    }

    /// <summary>
    /// Snaps a dragged edge to a line only when the line's on the side the mouse has taken the edge from
    /// where it started (or the edge started on it). An edge that started near a line on the other side
    /// would otherwise jump back against the drag the moment it moved, and hang there: in Lucent full
    /// screen, the edge between the visuals and the analyzer often starts just short of the line between
    /// windows in the next column.
    /// </summary>
    private static void ConsiderAhead(ref int best, int line, int edge, int start)
    {
        if (line == start || (edge != start && (line - start > 0) == (edge - start > 0)))
        {
            Consider(ref best, line - edge);
        }
    }

    /// <summary>A resize ran into a locked window: says so, and how to unlock it.</summary>
    private static void SayLocked(IntPtr handle)
    {
        if (HwndSource.FromHwnd(handle)?.RootVisual is Window window)
        {
            Toast.Show(window, $"{WindowLocks.NameOf(window) ?? "This window"} is locked. Click its padlock to unlock it.");
        }
    }

    private static void Consider(ref int best, int candidate)
    {
        if (Math.Abs(candidate) < Math.Abs(best))
        {
            best = candidate;
        }
    }

    private IEnumerable<SnapLines> Targets(IntPtr hwnd, Rect rect)
    {
        foreach (var (_, other) in OtherWindows(hwnd))
        {
            yield return new SnapLines(other.Left, other.Top, other.Right, other.Bottom, false);
        }

        if (WorkArea(rect) is { } work)
        {
            yield return new SnapLines(work.Left, work.Top, work.Right, work.Bottom, true);
        }
    }

    /// <summary>The usable part (not the taskbar) of the screen most of this rectangle is on.</summary>
    private static Rect? WorkArea(Rect rect)
    {
        var monitor = MonitorFromRect(ref rect, MONITOR_DEFAULTTONEAREST);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info) ? info.Work : null;
    }

    /// <summary>
    /// The part of the window you can see. Windows can pad a window's rectangle with invisible
    /// borders, and snapping to those would leave gaps between windows, so edges are measured here.
    /// Lucid's own windows draw their whole rectangle themselves (no Windows frame), so for those
    /// the rectangle is what you see, whatever Windows reports for the frame it would have drawn.
    /// </summary>
    private static Rect VisibleRect(IntPtr hwnd)
    {
        GetWindowRect(hwnd, out var outer);
        if (GetClientRect(hwnd, out var client)
            && client.Right - client.Left == outer.Right - outer.Left
            && client.Bottom - client.Top == outer.Bottom - outer.Top)
        {
            return outer;
        }

        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out var visible, Marshal.SizeOf<Rect>()) == 0
            && visible.Right > visible.Left && visible.Bottom > visible.Top)
        {
            return visible;
        }

        return outer;
    }

    /// <summary>How far each visible edge sits inside the window's rectangle.</summary>
    private static Rect Margins(IntPtr hwnd)
    {
        GetWindowRect(hwnd, out var outer);
        var visible = VisibleRect(hwnd);
        return new Rect
        {
            Left = visible.Left - outer.Left,
            Top = visible.Top - outer.Top,
            Right = outer.Right - visible.Right,
            Bottom = outer.Bottom - visible.Bottom,
        };
    }

    private static Rect Visible(Rect outer, Rect margins) => new()
    {
        Left = outer.Left + margins.Left,
        Top = outer.Top + margins.Top,
        Right = outer.Right - margins.Right,
        Bottom = outer.Bottom - margins.Bottom,
    };

    private static Rect Outer(Rect visible, Rect margins) => new()
    {
        Left = visible.Left - margins.Left,
        Top = visible.Top - margins.Top,
        Right = visible.Right + margins.Right,
        Bottom = visible.Bottom + margins.Bottom,
    };

    private static double Scale(IntPtr hwnd)
    {
        var dpi = GetDpiForWindow(hwnd);
        return dpi > 0 ? dpi / 96.0 : 1.0;
    }

    private static IntPtr Handle(Window window) => new WindowInteropHelper(window).Handle;

    // ---- For the layout check (Diagnostics/LayoutCheck.EdgeDrags.cs), which has no mouse ----

    /// <summary>
    /// For the layout check: one of a window's edges (or a corner) dragged this far in pixels, in a few steps as a
    /// real drag arrives, and let go. The window gets the messages Windows sends it through a real drag, so
    /// everything a real drag does happens; only where the mouse is, and whether Ctrl is held, are made up.
    /// </summary>
    internal string DragEdgeForCheck(Window window, EdgeSide? across, EdgeSide? down, int dx, int dy, bool alone = false)
    {
        var hwnd = Handle(window);
        var edge = (across, down) switch
        {
            (EdgeSide.Left, null) => WMSZ_LEFT,
            (EdgeSide.Right, null) => WMSZ_RIGHT,
            (null, EdgeSide.Top) => WMSZ_TOP,
            (null, EdgeSide.Bottom) => WMSZ_BOTTOM,
            (EdgeSide.Left, EdgeSide.Top) => WMSZ_TOPLEFT,
            (EdgeSide.Right, EdgeSide.Top) => WMSZ_TOPRIGHT,
            (EdgeSide.Left, EdgeSide.Bottom) => WMSZ_BOTTOMLEFT,
            (EdgeSide.Right, EdgeSide.Bottom) => WMSZ_BOTTOMRIGHT,
            _ => 0,
        };
        if (hwnd == IntPtr.Zero || edge == 0 || _moving != IntPtr.Zero || IsLocked(hwnd))
        {
            return Unstarted(hwnd, edge == 0);
        }

        GetCursorPos(out var from);
        return DragForCheck(hwnd, WM_SIZING, edge, from, dx, dy, alone);
    }

    /// <summary>
    /// For the layout check: a window dragged by its title bar this far in pixels, in a few steps, and dropped. The
    /// mouse is taken to be on the middle of its title bar.
    /// </summary>
    internal string DragForCheck(Window window, int dx, int dy)
    {
        var hwnd = Handle(window);
        if (hwnd == IntPtr.Zero || _moving != IntPtr.Zero || IsLocked(hwnd))
        {
            return Unstarted(hwnd, false);
        }

        GetWindowRect(hwnd, out var at);
        return DragForCheck(hwnd, WM_MOVING, 0, new Point { X = (at.Left + at.Right) / 2, Y = at.Top + 12 }, dx, dy, alone: false);
    }

    private string DragForCheck(IntPtr hwnd, int message, int edge, Point from, int dx, int dy, bool alone)
    {
        var buffer = Marshal.AllocHGlobal(Marshal.SizeOf<Rect>());
        _checkCursor = from;
        _checkAlone = alone;
        // What happened, for the check to print when a drag doesn't end as it should: whether the drag began, where
        // each step put the window, and where it ended once let go.
        static string Of(Rect rect) => $"{rect.Left},{rect.Top} {rect.Right - rect.Left} x {rect.Bottom - rect.Top}";
        GetWindowRect(hwnd, out var start);
        var trace = new List<string> { $"from {Of(start)} px" };
        void Failed(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e) =>
            trace.Add($"{e.Exception.GetType().Name}: {e.Exception.Message} {e.Exception.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}");
        if (Application.Current is { } app)
        {
            app.DispatcherUnhandledException += Failed;
        }

        try
        {
            SendMessage(hwnd, WM_ENTERSIZEMOVE, IntPtr.Zero, IntPtr.Zero);
            if (_moving != hwnd)
            {
                trace.Add("the drag didn't begin");
            }

            const int steps = 4;
            for (var step = 1; step <= steps; step++)
            {
                _checkCursor = new Point { X = from.X + dx * step / steps, Y = from.Y + dy * step / steps };
                GetWindowRect(hwnd, out var now);
                Marshal.StructureToPtr(now, buffer, false);
                SendMessage(hwnd, message, new IntPtr(edge), buffer);
                var rect = Marshal.PtrToStructure<Rect>(buffer);
                SetWindowPos(hwnd, IntPtr.Zero, rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top, SWP_NOZORDER | SWP_NOACTIVATE);
                GetWindowRect(hwnd, out var after);
                trace.Add($"step {step} asked {Of(rect)}{(after.Equals(rect) ? string.Empty : $", went to {Of(after)}")}");
            }

            SendMessage(hwnd, WM_EXITSIZEMOVE, IntPtr.Zero, IntPtr.Zero);
            GetWindowRect(hwnd, out var end);
            trace.Add($"let go at {Of(end)}{(_moving == IntPtr.Zero ? string.Empty : ", still taken as dragged")}");
            return string.Join("; ", trace);
        }
        finally
        {
            if (Application.Current is { } current)
            {
                current.DispatcherUnhandledException -= Failed;
            }

            _checkCursor = null;
            _checkAlone = null;
            Marshal.FreeHGlobal(buffer);
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

    private readonly record struct SnapLines(int Left, int Top, int Right, int Bottom, bool IsScreen);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr BeginDeferWindowPos(int count);

    [DllImport("user32.dll")]
    private static extern IntPtr DeferWindowPos(IntPtr batch, IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EndDeferWindowPos(IntPtr batch);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref Rect rect, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);


    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int key);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern IntPtr GetTopWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint command);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out Rect value, int size);
}
