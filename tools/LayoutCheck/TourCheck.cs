using Lucent.Layout;

/// <summary>
/// The tour of where things are (Tour in Lucent.Core): what its cards say holds together whichever way Lucent is
/// set up, and its card always lands inside what the tour lies over, clear of what the tip points at whenever
/// there's room beside it.
/// </summary>
public static class TourCheck
{
    public static int Run(List<string> problems)
    {
        var count = 0;
        foreach (var mac in new[] { false, true })
        {
            foreach (var singleWindow in new[] { false, true })
            {
                foreach (var visualsOpen in new[] { false, true })
                {
                    count++;
                    var name = $"tour ({(mac ? "Mac" : "Windows")}, {(singleWindow ? "single window" : "separate windows")}, visuals {(visualsOpen ? "open" : "closed")})";
                    var steps = Tour.Steps(mac, singleWindow, visualsOpen);
                    if (steps.Count != 6 || steps[0].Spots.Count != 0)
                    {
                        problems.Add($"{name}: it should be a welcome that points at nothing and five tips, not {steps.Count} cards.");
                        continue;
                    }

                    for (var i = 0; i < steps.Count; i++)
                    {
                        var step = steps[i];
                        if (string.IsNullOrWhiteSpace(step.Title) || string.IsNullOrWhiteSpace(step.Body)
                            || step.Keys.Any(key => string.IsNullOrWhiteSpace(key.Key) || string.IsNullOrWhiteSpace(key.Does)))
                        {
                            problems.Add($"{name}: card {i} has a title, a tip or a key with nothing in it.");
                        }

                        if (i > 0 && step.Spots.Count == 0)
                        {
                            problems.Add($"{name}: tip {i} ({step.Title}) points at nothing.");
                        }

                        if (step.Spots.Distinct().Count() != step.Spots.Count)
                        {
                            problems.Add($"{name}: tip {i} ({step.Title}) points at the same thing twice.");
                        }

                        if (Tour.SkipText(i, steps.Count) is null != (i == steps.Count - 1))
                        {
                            problems.Add($"{name}: every card but the last should have a way to skip (card {i}).");
                        }
                    }

                    // The words fit how Lucent is set up: panels in a single window, windows otherwise.
                    var words = string.Join(" ", steps.Select(step => step.Body));
                    if (singleWindow == words.Contains("a window's title bar") || !singleWindow == words.Contains("a panel's title bar"))
                    {
                        problems.Add($"{name}: the layout tip talks about {(singleWindow ? "windows" : "panels")}.");
                    }

                    if (!visualsOpen && (steps[3].Spots.Contains(TourSpot.VisualChooser) || !steps[3].Keys.Any(key => key.Key == "W")))
                    {
                        problems.Add($"{name}: with the visuals closed, their tip should point at the Visuals button and give its key.");
                    }
                }
            }
        }

        // The card's place, over sheets from the smallest the apps lay the tour on to a 4K screen's worth.
        var areas = new (double Width, double Height)[] { (640.0, 440.0), (1024.0, 700.0), (1108.0, 621.0), (1600.0, 900.0), (1920.0, 1040.0), (3840.0, 2100.0) };
        var cards = new (double Width, double Height)[] { (400.0, 170.0), (400.0, 240.0), (400.0, 300.0) };
        foreach (var area in areas)
        {
            foreach (var card in cards)
            {
                var spotSets = new List<(string Name, TileRect[] Spots)> { ("nothing", Array.Empty<TileRect>()) };
                // A button in every corner, along every edge and in the middle, as the title bar's and the visuals' are.
                foreach (var across in new[] { 0.0, 0.25, 0.5, 0.75, 1.0 })
                {
                    foreach (var down in new[] { 0.0, 0.25, 0.5, 0.75, 1.0 })
                    {
                        var button = new TileRect((area.Width - 46) * across, (area.Height - 44) * down, 46, 44);
                        spotSets.Add(($"a button {across:P0} across, {down:P0} down", new[] { button }));
                        // And a second thing lit further along the same row, like Auto beside the visuals' list.
                        var second = new TileRect(Math.Min(area.Width - 180, button.Right + 200), button.Top, 180, 44);
                        if (second.Left > button.Right)
                        {
                            spotSets.Add(($"a button {across:P0} across, {down:P0} down, and another along from it", new[] { button, second }));
                        }
                    }
                }

                // A panel's title bar with the line down its side, and a row of names.
                spotSets.Add(("a title bar and a line", new[] { new TileRect(180, area.Height - 300, 330, 44), new TileRect(505, area.Height - 256, 16, 250) }));
                spotSets.Add(("a row of names", new[] { new TileRect(330, 100, 170, 38) }));

                foreach (var (spotName, spots) in spotSets)
                {
                    count++;
                    var name = $"tour card {card.Width:0}x{card.Height:0} on {area.Width:0}x{area.Height:0}, pointing at {spotName}";
                    var (left, top) = Tour.PlaceCard(area.Width, area.Height, spots, card.Width, card.Height);
                    var place = new TileRect(left, top, card.Width, card.Height);
                    if (left < 0 || top < 0 || place.Right > area.Width + 0.01 || place.Bottom > area.Height + 0.01)
                    {
                        problems.Add($"{name}: the card is at {left:0},{top:0}, off the sheet.");
                    }

                    if (spots.Length == 0)
                    {
                        if (Math.Abs(left - (area.Width - card.Width) / 2) > 0.5 || Math.Abs(top - (area.Height - card.Height) / 2) > 0.5)
                        {
                            problems.Add($"{name}: the card should be in the middle, not at {left:0},{top:0}.");
                        }

                        continue;
                    }

                    // Clear of everything lit wherever a side of the first has room for the whole card clear of the rest.
                    var first = spots[0];
                    var roomy = new[]
                    {
                        new TileRect(Math.Clamp(first.Left + (first.Width - card.Width) / 2, 0, area.Width - card.Width), first.Bottom + Tour.Gap, card.Width, card.Height),
                        new TileRect(Math.Clamp(first.Left + (first.Width - card.Width) / 2, 0, area.Width - card.Width), first.Top - Tour.Gap - card.Height, card.Width, card.Height),
                    }.Any(side => side.Top >= Tour.Gap && side.Bottom <= area.Height - Tour.Gap && spots.All(spot => !Covers(side, spot, 0)));
                    if (roomy && spots.Any(spot => Covers(place, spot, 0)))
                    {
                        problems.Add($"{name}: the card at {left:0},{top:0} is over what it points at, with room for it above or below.");
                    }

                    if (roomy && !Covers(place, first, Tour.Gap + 1))
                    {
                        problems.Add($"{name}: the card at {left:0},{top:0} is away from what it points at, with room for it right above or below.");
                    }
                }
            }
        }

        return count;

        // Whether a card lies over a lit spot, or within a margin of it.
        static bool Covers(TileRect card, TileRect spot, double margin) =>
            card.Left < spot.Right + margin && spot.Left - margin < card.Right && card.Top < spot.Bottom + margin && spot.Top - margin < card.Bottom;
    }
}
