using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Lucent.Visualizer;

namespace Lucent.Windows;

/// <summary>
/// "Full screen Lucent" in the right-click menus of Lucent's windows, which switches Lucent full screen
/// (every open window tiled across the screen, see MainWindow.FullScreen.cs) from whichever window you're
/// in, and on a right-click on any of their title bars. "Close" (<see cref="CloseItem"/>) goes in after it.
/// It's apart from the visuals' own fullscreen. Set up once by the player as Lucent starts, like
/// <see cref="WindowLocks"/>.
/// </summary>
public static class LucentFullScreen
{
    /// <summary>The key that switches it, as menus show it.</summary>
    public const string Gesture = "Shift+F11";

    /// <summary>The key for Tidy layout, as menus show it.</summary>
    public const string TidyGesture = "Shift+D";

    private static readonly object Marker = new();

    private static readonly object LayoutsMarker = new();

    private static readonly object NormalSizeMarker = new();

    /// <summary>Menus that tick the item as they open (a menu built again each time it opens gets the item again, but this only once).</summary>
    private static readonly ConditionalWeakTable<ContextMenu, object> Ticking = new();

    /// <summary>Whether Lucent's full screen now.</summary>
    public static Func<bool>? IsOn { get; set; }

    /// <summary>Switches it on or off.</summary>
    public static Action? Toggle { get; set; }

    /// <summary>Tidy layout: lays the windows out again, balanced, the next way each time.</summary>
    public static Action? Tidy { get; set; }

    /// <summary>Reset to default layout: the windows as Lucent first opens them.</summary>
    public static Action? Reset { get; set; }

    /// <summary>Whether the player's been made bigger than its usual size (by dragging one of its edges).</summary>
    public static Func<bool>? PlayerEnlarged { get; set; }

    /// <summary>Puts the player back to its usual size.</summary>
    public static Action? NormalPlayerSize { get; set; }

    /// <summary>Whether a window is one that Lucent full screen lays out, whose title bar gets the menu.</summary>
    public static Func<Window, bool>? Covers { get; set; }

    /// <summary>Adds "Full screen Lucent", ticked while it's on, "Single window" (<see cref="SingleWindow"/>), "Tidy layout", "Layouts" (<see cref="SavedLayoutsMenu"/>), "Reset to default layout", and "Close" for the window to the end of a right-click menu. A menu kept and opened again gets them once.</summary>
    public static void AddTo(ContextMenu menu, Window window)
    {
        if (menu.Items.OfType<MenuItem>().Any(item => item.Tag == Marker))
        {
            return;
        }

        if (menu.Items.Count > 0)
        {
            menu.Items.Add(new Separator());
        }

        var item = new MenuItem { Header = "Full screen Lucent", InputGestureText = Gesture, IsCheckable = true, Tag = Marker };
        Show(item);
        item.Click += (_, _) => Toggle?.Invoke();
        menu.Items.Add(item);
        menu.Items.Add(SingleWindow.Item());
        var tidy = new MenuItem { Header = "Tidy layout", InputGestureText = TidyGesture, ToolTip = MenuTips.Tidy };
        tidy.Click += (_, _) => Tidy?.Invoke();
        menu.Items.Add(tidy);
        var layouts = SavedLayoutsMenu.Item(window);
        layouts.Tag = LayoutsMarker;
        menu.Items.Add(layouts);
        // Only while the player's bigger than usual, so the way back is there when it's needed.
        var normalSize = new MenuItem
        {
            Header = "Normal player size", InputGestureText = "Ctrl+0", Tag = NormalSizeMarker, ToolTip = MenuTips.NormalPlayerSize,
            Visibility = PlayerEnlarged?.Invoke() == true ? Visibility.Visible : Visibility.Collapsed,
        };
        normalSize.Click += (_, _) => NormalPlayerSize?.Invoke();
        menu.Items.Add(normalSize);
        var reset = new MenuItem { Header = "Reset to default layout", ToolTip = MenuTips.ResetLayout };
        reset.Click += (_, _) => Reset?.Invoke();
        menu.Items.Add(reset);
        menu.Items.Add(CloseItem.For(window));
        if (!Ticking.TryGetValue(menu, out _))
        {
            Ticking.Add(menu, Marker);
            menu.Opened += (_, _) =>
            {
                foreach (var shown in menu.Items.OfType<MenuItem>().Where(entry => entry.Tag == Marker))
                {
                    Show(shown);
                }

                SingleWindow.Tick(menu.Items);

                foreach (var shown in menu.Items.OfType<MenuItem>().Where(entry => entry.Tag == NormalSizeMarker))
                {
                    shown.Visibility = PlayerEnlarged?.Invoke() == true ? Visibility.Visible : Visibility.Collapsed;
                }

                // Layouts saved, renamed or deleted since it last opened.
                foreach (var shown in menu.Items.OfType<MenuItem>().Where(entry => entry.Tag == LayoutsMarker))
                {
                    SavedLayoutsMenu.Fill(shown, window);
                }
            };
        }
    }

    /// <summary>Ticks "Full screen Lucent" while it's on, and says choosing it again goes back.</summary>
    private static void Show(MenuItem item)
    {
        var on = IsOn?.Invoke() == true;
        item.IsChecked = on;
        item.ToolTip = on ? MenuTips.LeaveFullScreenLucent : MenuTips.FullScreenLucent;
    }

    /// <summary>Opens a menu with "Full screen Lucent", "Tidy layout", "Layouts", "Reset to default layout" and "Close" at the mouse, for a right-click on a window's title bar. A window it doesn't lay out (a dialog, say) gets just "Close".</summary>
    public static bool ShowWindowMenu(Window window)
    {
        if (window.Content is not UIElement content)
        {
            return false;
        }

        var menu = new ContextMenu { PlacementTarget = content, Placement = PlacementMode.MousePoint };
        if (Covers?.Invoke(window) == true)
        {
            AddTo(menu, window);
        }
        else
        {
            menu.Items.Add(CloseItem.For(window));
        }

        menu.IsOpen = true;
        return true;
    }
}
