using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Lucent.Mac.Windows;

/// <summary>
/// One of the windows around the player (visuals, queue, library...). It belongs to the player
/// window: it stays out of the Dock's window list and minimizes with it, and closing it just hides it.
/// Keys go to the player, so they work whichever window has focus. Music dropped on it plays straight
/// away, like a drop on the player, unless the window does something else with it (the queue adds it).
/// </summary>
public class ToolWindow : Window
{
    public ToolWindow()
    {
        ShowInTaskbar = false;
        ShowActivated = false;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragEnterEvent, OnDragOverFiles, handledEventsToo: true);
        AddHandler(DragDrop.DragOverEvent, OnDragOverFiles, handledEventsToo: true);
        AddHandler(DragDrop.DropEvent, OnDropFiles, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnShortcutKey, RoutingStrategies.Tunnel);
    }

    /// <summary>The player window this window belongs to.</summary>
    public MainWindow? Player { get; set; }

    /// <summary>The name its position is saved under, e.g. "Queue".</summary>
    public string PlacementName { get; set; } = string.Empty;

    /// <summary>
    /// Hides the window, as closing it does, and tells the player, so the windows docked round it take up the room it
    /// leaves. (On Windows the system hides it by itself too, as the player's minimized, without going through here;
    /// nothing's re-arranged for that.)
    /// </summary>
    public override void Hide()
    {
        var wasShown = IsVisible;
        base.Hide();
        if (wasShown)
        {
            Player?.OnToolWindowClosed(this);
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // Closing only hides it; it goes away for good when the player closes. Avalonia asks a
        // window's owned windows before the window itself, so when the player (or the app) is
        // closing this runs before the player knows, and the reason is what tells them apart:
        // hiding then would stop the player closing, and leave the window off for next time.
        if (e.CloseReason == WindowCloseReason.WindowClosing && Player is { IsShuttingDown: false })
        {
            e.Cancel = true;
            Hide();
        }

        base.OnClosing(e);
    }

    private void OnShortcutKey(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && Player is not null)
        {
            Player.HandleShortcut(e);
        }
    }

    private static void OnDragOverFiles(object? sender, DragEventArgs e) => DroppedMusic.Accept(e);

    private void OnDropFiles(object? sender, DragEventArgs e)
    {
        if (Player is not null && DroppedMusic.Paths(e) is { Count: > 0 } paths)
        {
            OnMusicDropped(paths, e.Source);
        }
    }

    /// <summary>Music dropped on this window's panel in the single window, handed on by the player as if it were dropped here.</summary>
    internal void TakeDrop(DragEventArgs e) => OnDropFiles(this, e);

    /// <summary>
    /// Files or folders dropped on this window. They play now, replacing the queue. <paramref name="over"/> is what
    /// they were dropped on, for a window where that matters (a playlist in the library).
    /// </summary>
    protected virtual void OnMusicDropped(IReadOnlyList<string> paths, object? over) => Player?.PlayDroppedPaths(paths, this);

    /// <summary>For the close button in the window's title bar.</summary>
    protected void OnHideWindow(object? sender, RoutedEventArgs e) => Hide();
}
