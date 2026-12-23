using Lucent.Layout;

// Window places on a desktop whose screens have different scaling (ScreenScales, which Lucent for Windows places
// its windows with; the Mac has one set of units for every screen). Checked here:
//   - with one scaling on every screen, nothing counts as different and no saved place moves;
//   - a place saved by the Lucent that Windows stretched (drawn at the main screen's scaling everywhere) lands on
//     the same pixels in its screen's own units, for a second screen left of, right of, above and below the main
//     one, at every pair of scalings from 100% to 200%, and windows that were flush stay flush;
//   - the places from the PC this was written for (2026-12-23: a 4K screen at 175% up and left of a main screen at
//     100%, the player's block and the single window on the 4K one) all end on the 4K screen, at 175%;
//   - a place that fits two screens' units (a 4K screen at 150% right of a 1080p one) is told apart by the scaling
//     it was saved with, and one that's on no screen has no scaling.
internal static class ScreenScalesCheck
{
    public static int Run(List<string> problems)
    {
        var checkedCount = 0;
        double[] scales = { 1.0, 1.25, 1.5, 1.75, 2.0 };

        // One scaling everywhere.
        foreach (var scale in scales)
        {
            var same = new[] { new ScaledScreen(new TileRect(0, 0, 2560, 1440), scale), new ScaledScreen(new TileRect(2560, 0, 1920, 1080), scale) };
            checkedCount++;
            if (ScreenScales.Differ(same))
            {
                problems.Add($"Screen scales: two screens at {scale:P0} count as different.");
            }

            var place = new TileRect(2700 / scale, 100 / scale, 600, 400);
            if (ScreenScales.FromSharedScale(same, scale, place) is not var (left, top, _) || Math.Abs(left - place.Left) > 0.01 || Math.Abs(top - place.Top) > 0.01)
            {
                problems.Add($"Screen scales: with both screens at {scale:P0}, a saved place moved.");
            }
        }

        // A second screen on each side of the main one, at every pair of scalings.
        var main = new TileRect(0, 0, 1920, 1080);
        var sides = new (string Name, TileRect Pixels)[]
        {
            ("left of", new TileRect(-3840, 0, 3840, 2160)), ("right of", new TileRect(1920, 0, 3840, 2160)),
            ("above", new TileRect(-960, -2160, 3840, 2160)), ("below", new TileRect(0, 1080, 3840, 2160)),
        };
        foreach (var shared in scales)
        {
            foreach (var other in scales)
            {
                foreach (var (sideName, pixels) in sides)
                {
                    // That Lucent saw a screen at a smaller scaling than the main one as bigger than its room, over
                    // the main screen when it was left of or above it: which screen a place there was on can't be told.
                    if (other < shared && sideName is "left of" or "above")
                    {
                        continue;
                    }

                    var screens = new[] { new ScaledScreen(main, shared), new ScaledScreen(pixels, other) };
                    var name = $"a 4K screen at {other:P0} {sideName} a main screen at {shared:P0}";
                    foreach (var screen in screens)
                    {
                        // Two windows docked side by side on the screen, in pixels, and as the stretched Lucent kept them.
                        var first = new TileRect(screen.Pixels.Left + 140, screen.Pixels.Top + 70, 520 * screen.Scale, 259 * screen.Scale);
                        var second = new TileRect(first.Right, first.Top, 700 * screen.Scale, 400 * screen.Scale);
                        var moved = new List<(TileRect Pixels, double Left, double Top)>();
                        foreach (var window in new[] { first, second })
                        {
                            checkedCount++;
                            var kept = new TileRect(screen.Pixels.Left / shared + (window.Left - screen.Pixels.Left) / screen.Scale,
                                screen.Pixels.Top / shared + (window.Top - screen.Pixels.Top) / screen.Scale, window.Width / screen.Scale, window.Height / screen.Scale);
                            if (ScreenScales.FromSharedScale(screens, shared, kept) is not var (left, top, scale))
                            {
                                problems.Add($"Screen scales, {name}: a window on the screen at {screen.Scale:P0} wasn't found on any screen.");
                                continue;
                            }

                            if (!ScreenScales.Same(scale, screen.Scale) || Math.Abs(left * scale - window.Left) > 0.01 || Math.Abs(top * scale - window.Top) > 0.01)
                            {
                                problems.Add($"Screen scales, {name}: a window at pixel {window.Left:0}, {window.Top:0} on the screen at {screen.Scale:P0} "
                                    + $"came out at pixel {left * scale:0}, {top * scale:0}, at {scale:P0}.");
                            }

                            var now = new TileRect(left, top, kept.Width, kept.Height);
                            if (!ScreenScales.Same(ScreenScales.ScaleOf(screens, now, scale), screen.Scale))
                            {
                                problems.Add($"Screen scales, {name}: a place on the screen at {screen.Scale:P0}, saved with that scaling, reads as another.");
                            }

                            moved.Add((window, left, top));
                        }

                        if (moved.Count == 2 && Math.Abs(moved[0].Left + first.Width / screen.Scale - moved[1].Left) > 0.01)
                        {
                            problems.Add($"Screen scales, {name}: two windows flush on the screen at {screen.Scale:P0} came apart.");
                        }
                    }
                }
            }
        }

        // The PC this was written for.
        var desk = new[] { new ScaledScreen(new TileRect(0, 0, 1920, 1080), 1.0), new ScaledScreen(new TileRect(-1920, -2160, 3840, 2160), 1.75) };
        var big = desk[1].Units;
        var saved = new (string Name, TileRect Place)[]
        {
            ("Player", new TileRect(-1910, -2054, 520, 258.9)), ("Visuals", new TileRect(-1390, -2054, 910, 697)),
            ("Equalizer", new TileRect(-1910, -1834, 520, 392)), ("Library", new TileRect(-480, -2054, 520, 514)),
            ("Video", new TileRect(-1559, -2160, 386, 390)), ("Analyzer", new TileRect(-1390, -1357, 910, 331)),
            ("Queue", new TileRect(-1910, -1442, 520, 416)), ("Artwork", new TileRect(-480, -1540, 520, 514)),
            ("the single window", new TileRect(-1763, -2080, 1787, 923)),
        };
        foreach (var (name, place) in saved)
        {
            checkedCount++;
            if (ScreenScales.FromSharedScale(desk, 1.0, place) is not var (left, top, scale) || !ScreenScales.Same(scale, 1.75))
            {
                problems.Add($"Screen scales, a 4K screen at 175% up and left of the main one: {name} wasn't found on the 4K screen.");
                continue;
            }

            var now = new TileRect(left, top, place.Width, place.Height);
            if (now.Left < big.Left - 0.01 || now.Top < big.Top - 0.01 || now.Right > big.Right + 0.01 || now.Bottom > big.Bottom + 0.01)
            {
                problems.Add($"Screen scales, a 4K screen at 175% up and left of the main one: {name} ends at {now.Left:0}, {now.Top:0}, "
                    + $"{now.Width:0} x {now.Height:0}, off the 4K screen ({big.Left:0}, {big.Top:0}, {big.Width:0} x {big.Height:0}).");
            }

            // As far from the screen's corner as it was.
            if (Math.Abs(now.Left - big.Left - (place.Left + 1920)) > 0.01 || Math.Abs(now.Top - big.Top - (place.Top + 2160)) > 0.01)
            {
                problems.Add($"Screen scales, a 4K screen at 175% up and left of the main one: {name} moved on its screen.");
            }
        }

        // The same numbers on two screens: the scaling it was saved with says which.
        var pair = new[] { new ScaledScreen(new TileRect(0, 0, 1920, 1080), 1.0), new ScaledScreen(new TileRect(1920, 0, 3840, 2160), 1.5) };
        var both = new TileRect(1300, 200, 500, 400);
        checkedCount += 4;
        if (!ScreenScales.Differ(pair))
        {
            problems.Add("Screen scales: screens at 100% and 150% don't count as different.");
        }

        if (!ScreenScales.Same(ScreenScales.ScaleOf(pair, both, 1.0), 1.0) || !ScreenScales.Same(ScreenScales.ScaleOf(pair, both, 1.5), 1.5)
            || !ScreenScales.Same(ScreenScales.ScaleOf(pair, both, 0, 1.5), 1.5))
        {
            problems.Add("Screen scales: a place that fits both screens' units isn't told apart by the scaling it was saved with.");
        }

        // A scaling no screen has any more (the screen's was changed): the screen the place is on decides.
        if (!ScreenScales.Same(ScreenScales.ScaleOf(pair, new TileRect(100, 100, 500, 400), 2.0), 1.0))
        {
            problems.Add("Screen scales: a place saved at a scaling no screen has now doesn't take its screen's.");
        }

        if (ScreenScales.ScaleOf(pair, new TileRect(-5000, -5000, 500, 400), 1.5) != 0)
        {
            problems.Add("Screen scales: a place on no screen has a scaling.");
        }

        return checkedCount;
    }
}
