using Avalonia;
using Avalonia.Controls;
using Lucent.Layout;
using Lucent.Mac.Windows;
using Lucent.Settings;

namespace Lucent.Mac;

// Separate windows: a window that opens docks onto the player's block (the player and the windows docked to it),
// its edges in line with its neighbours', and as one closes the neighbours it took its room from take it back.
// Where each goes is DockedBlock in Lucent.Core, shared with the Windows app and checked by tools/LayoutCheck. A
// window only opens somewhere else when it was put there by hand (dragged, resized or swapped apart from the
// block, placed by a saved layout, or left on another screen), when it's locked, or as Lucent starts, when
// everything goes back as it was.
public partial class MainWindow
{
    /// <summary>
    /// True while a whole layout is being put in place (a saved layout, Reset to default layout): the windows that
    /// open and close on the way aren't docked one at a time.
    /// </summary>
    private bool _placingLayout;

    /// <summary>
    /// The windows the user has just put somewhere (the one dragged or resized, and one it changed places with), until
    /// their places have been remembered.
    /// </summary>
    private readonly HashSet<Window> _movedByHand = new();

    /// <summary>
    /// Where windows have just been put, and when. A window takes a moment to be the size it's been given, and one
    /// that isn't shown yet doesn't say where it will be, so the next window to dock goes by these meanwhile.
    /// </summary>
    private readonly Dictionary<Window, (TileRect Place, long At)> _justPut = new();

    /// <summary>
    /// Whether windows dock onto the player's block one at a time now: separate windows, on the screen as usual, and
    /// not as Lucent starts, when every window goes back as it was.
    /// </summary>
    private bool DocksOneByOne => !InSingleWindow && !_settings.LucentFullScreen && !_placingLayout && !IsShuttingDown && !_openingWindows
        && IsLoaded && WindowState == WindowState.Normal;

    /// <summary>Whether a window fills its screen (zoomed, or full screen on its own), or is minimized: it's no part of the block then, and nothing's kept clear of it.</summary>
    private bool FillsScreen(Window window) => window.WindowState != WindowState.Normal || window == _visuals && _visuals.IsFullscreen || FullScreen.Fills(window);

    /// <summary>The name a window's place is kept under, which is its key in the block too.</summary>
    private static string BlockNameOf(Window window) => WindowLocks.NameOf(window) ?? TileKindOf(window).ToString()!;

    /// <summary>
    /// Where a window has just been put, while that's still where it's been asked to be: once anything else has moved
    /// or resized it (a drag, another layout), where it is counts again.
    /// </summary>
    private TileRect? JustPut(Window window) =>
        _justPut.TryGetValue(window, out var put) && Environment.TickCount64 - put.At < 400
        && Math.Abs(window.Left() - put.Place.Left) < 1 && Math.Abs(window.Top() - put.Place.Top) < 1
        && (SizesItself(window) || Math.Abs(window.Width - put.Place.Width) < 1 && Math.Abs(window.Height - put.Place.Height) < 1)
            ? put.Place
            : null;

    /// <summary>Where a window is now, or where it's just been put.</summary>
    private TileRect PlaceOf(Window window)
    {
        if (JustPut(window) is { } put)
        {
            return put;
        }

        var bounds = Placement.BoundsOf(window);
        if (window is EqualizerWindow && !double.IsNaN(window.Width) && !double.IsNaN(window.Height))
        {
            // Its size as set, which the window's bounds catch up with only once macOS has resized it.
            bounds = bounds.WithWidth(window.Width).WithHeight(window.Height);
        }

        return new TileRect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
    }

    /// <summary>
    /// The smallest a window docks at. A classic skin's playlist sets no smallest size on its window, so it's the
    /// smallest its frame can be drawn, at the skin's size; a window that's smaller than its smallest already keeps
    /// the size it is.
    /// </summary>
    private static Size SmallestOf(Window window, TileRect at)
    {
        var smallest = window is QueueWindow { ClassicSmallest: { } classic }
            ? classic
            : new Size(Math.Max(window.MinWidth, 200), Math.Max(window.MinHeight, 116));
        return new Size(Math.Min(smallest.Width, at.Width), Math.Min(smallest.Height, at.Height));
    }

    /// <summary>
    /// Whether a remembered place is on another screen than the player's: its middle is on a screen that isn't the
    /// player's. A window left there goes back there: Lucent only docks windows on the player's own screen. A place
    /// with its middle past the edge of the screens altogether is on no other screen, and the window docks like any
    /// other (a closed library waits on the player's left after D, which on a small screen is past the screen's edge).
    /// </summary>
    private bool OnAnotherScreen(WindowBounds saved)
    {
        var middle = new Point(saved.Left + saved.Width / 2, saved.Top + saved.Height / 2);
        var mine = (Screens.ScreenFromWindow(this) ?? Screens.Primary)?.Bounds;
        var scale = Placement.Scale(this);
        // A screen's right and bottom edges aren't its own (they're the next screen's first line), as on Windows.
        return Screens.All.Any(screen => screen.Bounds != mine
            && middle.X >= screen.Bounds.X / scale && middle.X < screen.Bounds.Right / scale
            && middle.Y >= screen.Bounds.Y / scale && middle.Y < screen.Bounds.Bottom / scale);
    }

    /// <summary>
    /// D and Reset to default layout put every window back together: after them no window counts as put somewhere by
    /// hand or left apart, the closed ones included, so each opens docked again. A closed window keeps what's
    /// remembered about it, and a closed library waits on the player's left, which can be past the screen's edge or
    /// on the next screen along: remembered as docked, it docks from there as it opens. The windows that are shown
    /// are remembered afresh once they're arranged.
    /// </summary>
    private void ForgetPlacedByHand()
    {
        _movedByHand.Clear();
        foreach (var (name, place) in _settings.Windows)
        {
            place.ByHand = false;
            place.Docked = name != "Player";
        }
    }

    private DockedWindow DockedOf(string name, Window window)
    {
        var at = PlaceOf(window);
        var smallest = SmallestOf(window, at);
        return SizesItself(window)
            ? new DockedWindow(name, TileKindOf(window)!.Value, at, at.Width, at.Height, FixedSize: true)
            : new DockedWindow(name, TileKindOf(window)!.Value, at, smallest.Width, smallest.Height);
    }

    /// <summary>
    /// The player's block as it is now: the player and the unlocked windows docked to it (touching it, or one that
    /// is), and apart from it every other window Lucent lays out that's shown, which nothing is put over.
    /// </summary>
    /// <param name="without">Windows left out of both: the one that's opening, and any still to dock after it.</param>
    /// <param name="leaving">A window that's closing, counted where it was even if it's hidden by now.</param>
    private (List<(Window Window, DockedWindow Docked)> Block, List<TileRect> Apart) BlockNow(IReadOnlyCollection<Window> without, Window? leaving = null)
    {
        var shown = TiledWindows()
            .Where(entry => entry.Window != this && entry.Window != leaving && !without.Contains(entry.Window) && !FillsScreen(entry.Window))
            .ToList();
        if (leaving is not null)
        {
            shown.Add((BlockNameOf(leaving), leaving));
        }

        static Rect RectOf(TileRect place) => new(place.Left, place.Top, place.Width, place.Height);
        var block = new List<(Window Window, DockedWindow Docked)> { (this, DockedOf("Player", this)) };
        var rest = shown.Where(entry => !WindowLocks.IsLocked(entry.Window)).ToList();
        for (var i = 0; i < block.Count; i++)
        {
            foreach (var (name, window) in rest.ToList())
            {
                if (Touches(RectOf(block[i].Docked.At), RectOf(PlaceOf(window))))
                {
                    block.Add((window, DockedOf(name, window)));
                    rest.Remove((name, window));
                }
            }
        }

        var apart = shown.Where(entry => block.All(docked => docked.Window != entry.Window)).Select(entry => PlaceOf(entry.Window)).ToList();
        return (block, apart);
    }

    /// <summary>
    /// Docks a window that's opening (or docking again) onto the player's block, where DockedBlock puts it, moving
    /// or resizing the windows that make room for it. False, with nothing moved, when it isn't for this to place:
    /// Lucent is a single window or full screen, the window is locked, maximized or full screen itself (it opens as
    /// it was), it's one that's never docked this way (the radio, an editor), or there's nowhere against the block it
    /// fits on this screen.
    /// </summary>
    /// <param name="stillToCome">Windows that will dock after it, so where they are now doesn't count as taken.</param>
    private bool DockIntoBlock(Window window, IReadOnlyCollection<Window>? stillToCome = null)
    {
        DockedLast = false;
        if (!DocksOneByOne || WindowLocks.Holds(window) || FillsScreen(window)
            || TileKindOf(window) is not { } kind || kind is TileKind.Player or TileKind.Radio or TileKind.Editor)
        {
            return false;
        }

        _justPut.Remove(window);
        var at = PlaceOf(window);
        if (double.IsNaN(at.Width) || double.IsNaN(at.Height) || at.Width <= 0 || at.Height <= 0)
        {
            return false;
        }

        var name = BlockNameOf(window);
        var smallest = SmallestOf(window, at);
        var opening = SizesItself(window)
            ? new TileWindow(name, kind, at.Width, at.Height, at.Width, at.Height, FixedSize: true)
            : new TileWindow(name, kind, smallest.Width, smallest.Height, at.Width, at.Height);
        var (block, apart) = BlockNow((stillToCome ?? Array.Empty<Window>()).Append(window).ToList());
        var area = Placement.WorkArea(this);
        var result = DockedBlock.Open(new TileRect(area.X, area.Y, area.Width, area.Height),
            block.Select(entry => entry.Docked).ToList(), apart, opening, canMove: !WindowLocks.IsLocked(this));
        if (result.LeftOut.Count > 0)
        {
            return false;
        }

        PutInPlace(result.Places.Select(entry =>
            (entry.Key == name ? window : block.First(docked => docked.Docked.Key == entry.Key).Window, entry.Value)));
        DockedLast = true;
        return true;
    }

    /// <summary>
    /// A docked window has closed (or is closing): the windows of the block that take up the room it leaves do so,
    /// and any that were docked through it move over to the block (DockedBlock.Close), so the block stays one clean
    /// shape. Nothing happens for a window that was on its own or locked, or the equalizer, which the windows under it
    /// see to (CloseEqualizerGap): they come up to the player and the lowest takes back the height it gave up, so the
    /// equalizer opening again puts every window back.
    /// </summary>
    /// <returns>Whether any window moved or changed size.</returns>
    private bool LeaveBlock(Window window)
    {
        if (!DocksOneByOne || WindowLocks.IsLocked(window) || FillsScreen(window)
            || TileKindOf(window) is not { } kind || kind is TileKind.Player or TileKind.Equalizer or TileKind.Radio or TileKind.Editor)
        {
            return false;
        }

        _justPut.Remove(window);
        var (block, apart) = BlockNow(Array.Empty<Window>(), leaving: window);
        if (block.All(entry => entry.Window != window))
        {
            return false;
        }

        var changes = DockedBlock.Close(block.Select(entry => entry.Docked).ToList(), BlockNameOf(window), apart);
        PutInPlace(changes.Select(entry => (block.First(docked => docked.Docked.Key == entry.Key).Window, entry.Value)));
        return changes.Count > 0;
    }

    /// <summary>
    /// Puts each window where the block has it. The player and the equalizer size themselves, so they only move.
    /// The player goes first: macOS takes the windows that belong to it along, so the ones that aren't moving go
    /// back where they were, and the rest are put in their places after.
    /// </summary>
    private void PutInPlace(IEnumerable<(Window Window, TileRect Place)> places)
    {
        var all = places.ToList();
        var playerMoves = all.Any(entry => entry.Window == this);
        if (playerMoves)
        {
            var place = all.First(entry => entry.Window == this).Place;
            var staying = OwnedWindows.Where(window => all.All(entry => entry.Window != window))
                .Select(window => (Window: window, window.Position)).ToList();
            this.MoveTo(place.Left, place.Top);
            foreach (var (window, position) in staying)
            {
                window.Position = position;
            }

            _justPut[this] = (place, Environment.TickCount64);
        }

        foreach (var (window, place) in all.Where(entry => entry.Window != this))
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            if (playerMoves)
            {
                // Set outright: where Avalonia has it may not have caught up with the player's move yet.
                window.Position = Placement.PositionAt(window, place.Left, place.Top);
            }
            else
            {
                window.MoveTo(place.Left, place.Top);
            }

            if (!SizesItself(window))
            {
                window.Width = Math.Max(place.Width, 1);
                window.Height = Math.Max(place.Height, 1);
            }

            _justPut[window] = (place, Environment.TickCount64);
            if (!window.IsVisible)
            {
                // macOS can move a window as it first appears; put it back where it belongs.
                void OnOpened(object? sender, EventArgs e)
                {
                    window.Opened -= OnOpened;
                    window.MoveTo(place.Left, place.Top);
                }

                window.Opened += OnOpened;
            }
        }
    }

    // ---- For the layout check (Diagnostics/LayoutCheck.SeparateWindows.cs) ----

    /// <summary>For the layout check: whether the window that opened last was docked onto the player's block (DockedBlock found it a place).</summary>
    internal bool DockedLast { get; private set; }

    /// <summary>
    /// For the layout check: whether the closed queue or library is remembered as docked and not put somewhere by hand
    /// (or isn't remembered at all), so it docks as it opens, wherever it waits meanwhile.
    /// </summary>
    internal bool RemembersDocked(TileKind kind) =>
        !_settings.Windows.TryGetValue((kind == TileKind.Queue ? (ToolWindow)_queue : _libraryWindow).PlacementName, out var saved)
        || saved.Docked && !saved.ByHand;

    /// <summary>For the layout check: the queue, library, visuals, equalizer, artwork, or analyzer, if it's open.</summary>
    internal Window? OpenWindow(TileKind kind) => kind switch
    {
        TileKind.Queue => _queue.IsVisible ? _queue : null,
        TileKind.Library => _libraryWindow.IsVisible ? _libraryWindow : null,
        TileKind.Visuals => _visuals.IsVisible ? _visuals : null,
        TileKind.Equalizer => OpenEqualizerWindow,
        TileKind.Artwork => ArtworkWindow.Current,
        TileKind.Analyzer => AnalyzerWindow.Current,
        _ => null,
    };

    /// <summary>For the layout check: opens or closes one of them, as its button on the player does.</summary>
    internal void ToggleWindowOf(TileKind kind)
    {
        switch (kind)
        {
            case TileKind.Queue:
                ToggleWindow(_queue);
                break;
            case TileKind.Library:
                ToggleWindow(_libraryWindow);
                break;
            case TileKind.Visuals:
                ToggleWindow(_visuals);
                break;
            case TileKind.Equalizer:
                ToggleEqualizer();
                break;
            case TileKind.Artwork:
                ToggleArtwork();
                break;
            case TileKind.Analyzer:
                ToggleAnalyzer();
                break;
        }
    }

    /// <summary>For the layout check: every window put back together round the player, as D does.</summary>
    internal void ArrangeAll() => ArrangeWindows();

    /// <summary>For the layout check: puts a window somewhere on its own, wherever the others are.</summary>
    internal void PutAside(Window window, double left, double top, double width, double height)
    {
        _justPut.Remove(window);
        Place(window, left, top, width, height);
    }

    /// <summary>For the layout check: remembers where every window is, <paramref name="byHand"/> as one the user has just dragged there.</summary>
    internal void RememberPlaces(Window? byHand)
    {
        if (byHand is not null)
        {
            _movedByHand.Add(byHand);
        }

        SavePlacements();
        _movedByHand.Clear();
    }

    /// <summary>
    /// For the layout check: which of the visuals, the queue and the library would open next time if Lucent quit now,
    /// with the places saved as quitting saves them.
    /// </summary>
    internal string WouldReopen()
    {
        SavePlacements();
        return NamesOf(_settings.ShowVisuals, _settings.ShowQueue, _settings.ShowLibrary);
    }

    /// <summary>For the layout check: which of the visuals, the queue and the library are open now, named as <see cref="WouldReopen"/> names them.</summary>
    internal string OpenNow() => NamesOf(_visuals.IsVisible, _queue.IsVisible, _libraryWindow.IsVisible);

    private static string NamesOf(bool visuals, bool queue, bool library)
    {
        var names = new[] { (visuals, "visuals"), (queue, "queue"), (library, "library") }.Where(entry => entry.Item1).Select(entry => entry.Item2).ToList();
        return names.Count == 0 ? "none" : string.Join(", ", names);
    }
}
