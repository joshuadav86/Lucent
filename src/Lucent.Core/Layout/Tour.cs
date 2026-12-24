namespace Lucent.Layout;

/// <summary>What a tip of the tour points at. Each app finds where it is on the screen, if it's showing.</summary>
public enum TourSpot
{
    /// <summary>The Sources button in the player's title bar.</summary>
    Sources,

    /// <summary>The row of names on the player that show and hide the other windows.</summary>
    WindowButtons,

    /// <summary>The Visuals name in that row, pointed at while the visuals are closed.</summary>
    VisualsButton,

    /// <summary>Under the visuals: back, the visual's name (the list), and next.</summary>
    VisualChooser,

    /// <summary>Under the visuals: favorite, Auto, and full screen.</summary>
    VisualAuto,

    /// <summary>The title bar of a panel (or window) that can be dragged onto another: the queue's, or the next one open that swaps.</summary>
    PanelTitle,

    /// <summary>A line between two panels of the single window, which drags.</summary>
    PanelLine,

    /// <summary>The Options button in the player's title bar.</summary>
    Options,
}

/// <summary>A key a tip mentions, and what it does.</summary>
public sealed record TourKey(string Key, string Does);

/// <summary>One card of the tour: the welcome, or a tip pointing at something.</summary>
public sealed record TourStep(string Title, string Body, IReadOnlyList<TourKey> Keys, IReadOnlyList<TourSpot> Spots);

/// <summary>
/// The tour a new install opens with: a welcome and five tips, each pointing at one control, with Skip on every
/// card. It shows once (<c>AppSettings.ShowTour</c>, set only on a first start) and again whenever it's asked for
/// in Options. What it says and where its card goes are here, shared by both apps; each app draws it
/// (<c>Windows/TourWindow.cs</c>) and finds the controls it points at (<c>Player/MainWindow.Tour.cs</c>).
/// </summary>
public static class Tour
{
    /// <summary>The room left between the card and what it points at, and between the card and the edge.</summary>
    public const double Gap = 14;

    /// <summary>Said once the tour's skipped or finished, so it can be found again.</summary>
    public const string FindItAgain = "The tour is in Options if you want it again";

    /// <summary>
    /// The cards, in order: the welcome first. <paramref name="mac"/> picks the Mac's keys,
    /// <paramref name="singleWindow"/> whether Lucent's windows are panels of one window just now, and
    /// <paramref name="visualsOpen"/> whether there's a visuals window to point into.
    /// </summary>
    public static IReadOnlyList<TourStep> Steps(bool mac, bool singleWindow, bool visualsOpen)
    {
        var fullScreen = mac ? "⌃⌘F" : "F11";
        var visualKeys = new List<TourKey> { new("N", "Next"), new("B", "Back"), new("V", "The list"), new("A", "Auto"), new(fullScreen, "Full screen") };
        if (!visualsOpen)
        {
            visualKeys.Insert(0, new TourKey("W", "Visuals"));
        }

        return new[]
        {
            new TourStep("Welcome to Lucent",
                "Here are five quick tips on where things are. It takes under a minute, and a starter song is included so you can try everything right away.",
                Array.Empty<TourKey>(), Array.Empty<TourSpot>()),
            new TourStep("Start with your music",
                "Sources adds songs or folders, tunes in to online radio, and connects Spotify, Apple Music, TIDAL, and other music apps. You can also drop files onto any part of Lucent.",
                new[] { new TourKey("M", "Sources") }, new[] { TourSpot.Sources }),
            new TourStep("Open what you want, close the rest",
                singleWindow
                    ? "Each name shows or hides a panel: visuals, queue, library, artwork, equalizer, analyzer, and video. The ones that are lit are open."
                    : "Each name shows or hides a window: visuals, queue, library, artwork, equalizer, analyzer, and video. The ones that are lit are open.",
                new[] { new TourKey("W", "Visuals"), new TourKey("Q", "Queue"), new TourKey("L", "Library"), new TourKey("E", "Equalizer"), new TourKey("Y", "Analyzer") },
                new[] { TourSpot.WindowButtons }),
            new TourStep("Pick a visual",
                visualsOpen
                    ? "There are hundreds to choose from. Step through them with the arrows, or open the list to browse and search. Auto changes the visual with the music. Double-click the picture for full screen."
                    : "Open the visuals to see the music move. There are hundreds to choose from, with a list to browse and search. Auto changes the visual with the music. Double-click the picture for full screen.",
                visualKeys,
                visualsOpen ? new[] { TourSpot.VisualChooser, TourSpot.VisualAuto } : new[] { TourSpot.VisualsButton }),
            new TourStep("Make the layout yours",
                singleWindow
                    ? "Drag a panel's title bar onto another panel to swap them, and drag the line between two panels to resize them. If you would rather have separate windows, press U."
                    : "Drag a window's title bar onto another window to swap them, and drag an edge to resize the windows beside it too. If you would rather have everything in a single window, press U.",
                new[] { new TourKey("U", singleWindow ? "Separate windows" : "Single window") },
                singleWindow ? new[] { TourSpot.PanelTitle, TourSpot.PanelLine } : new[] { TourSpot.PanelTitle }),
            new TourStep("Everything else",
                singleWindow
                    ? "Options holds skins, themes, graphics, and sound. Right-click any panel for its own menu, and rest the mouse on any button to see what it does and its shortcut."
                    : "Options holds skins, themes, graphics, and sound. Right-click any window for its own menu, and rest the mouse on any button to see what it does and its shortcut.",
                new[] { new TourKey("O", "Options") }, new[] { TourSpot.Options }),
        };
    }

    /// <summary>The small line over a card's title: which tip it is, or that this is the welcome.</summary>
    public static string Heading(int index, int count) => index == 0 ? "A QUICK TOUR" : $"TIP {index} OF {count - 1}";

    /// <summary>What the button that moves on says on this card.</summary>
    public static string NextText(int index, int count) => index == 0 ? "Show me around" : index == count - 1 ? "Done" : "Next";

    /// <summary>What the button that ends the tour early says: nothing on the last card, where Done does the same.</summary>
    public static string? SkipText(int index, int count) => index == count - 1 ? null : index == 0 ? "Skip" : "Skip tour";

    /// <summary>
    /// Where the card's top left corner goes, in an area that starts at 0, 0 (everything in the same units).
    /// With nothing to point at it sits in the middle. Otherwise it goes under what the tip points at, or over
    /// it, or to its right or left, whichever comes first with room for the whole card, clear of everything
    /// the tip points at; with no such place it sits wherever it covers least of them. It's always inside the
    /// area, <see cref="Gap"/> from the edge, when the area is big enough to hold it.
    /// </summary>
    public static (double Left, double Top) PlaceCard(double areaWidth, double areaHeight, IReadOnlyList<TileRect> spots, double cardWidth, double cardHeight)
    {
        double ClampLeft(double left) => Math.Max(Math.Min(Gap, areaWidth - cardWidth), Math.Min(areaWidth - cardWidth - Gap, left));
        double ClampTop(double top) => Math.Max(Math.Min(Gap, areaHeight - cardHeight), Math.Min(areaHeight - cardHeight - Gap, top));

        var middle = (Left: ClampLeft((areaWidth - cardWidth) / 2), Top: ClampTop((areaHeight - cardHeight) / 2));
        if (spots.Count == 0)
        {
            return middle;
        }

        var spot = spots[0];
        var across = spot.Left + (spot.Width - cardWidth) / 2;
        var down = spot.Top + (spot.Height - cardHeight) / 2;
        var places = new[]
        {
            (Left: ClampLeft(across), Top: spot.Bottom + Gap),
            (Left: ClampLeft(across), Top: spot.Top - Gap - cardHeight),
            (Left: spot.Right + Gap, Top: ClampTop(down)),
            (Left: spot.Left - Gap - cardWidth, Top: ClampTop(down)),
        };

        var best = middle;
        var bestCovered = Covered(middle);
        foreach (var place in places)
        {
            var inside = place.Left >= 0 && place.Top >= 0 && place.Left + cardWidth <= areaWidth && place.Top + cardHeight <= areaHeight;
            if (!inside)
            {
                continue;
            }

            var covered = Covered(place);
            if (covered <= 0)
            {
                return place;
            }

            if (covered < bestCovered)
            {
                best = place;
                bestCovered = covered;
            }
        }

        return best;

        double Covered((double Left, double Top) place) => spots.Sum(each =>
            Math.Max(0, Math.Min(place.Left + cardWidth, each.Right) - Math.Max(place.Left, each.Left))
            * Math.Max(0, Math.Min(place.Top + cardHeight, each.Bottom) - Math.Max(place.Top, each.Top)));
    }
}
