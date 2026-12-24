namespace Lucent.Visualizer;

/// <summary>
/// The sizes of the pictures the glow is made from: the bright parts of the picture at half its size, then
/// half that, and so on down to a copy at most 16 pixels tall (Engine.hlsl explains what each is for). Shared by
/// the Windows and Mac renderers so both make the same glow.
/// </summary>
public static class GlowSizes
{
    /// <summary>
    /// The smallest copy is no taller than this. One pixel of it is then a sixteenth of the picture's height
    /// or more, which is as wide as the glow reaches (GlowWidest in Engine.hlsl): a smaller copy would add nothing.
    /// </summary>
    private const int SmallestHeight = 16;

    /// <summary>
    /// The sizes for a picture this big, largest first. There are always at least two, since the glow is put
    /// together by adding each copy to the one above it.
    /// </summary>
    public static IReadOnlyList<(int Width, int Height)> For(int width, int height)
    {
        var sizes = new List<(int Width, int Height)> { (Half(width), Half(height)) };
        while (sizes[^1].Height > SmallestHeight || sizes.Count < 2)
        {
            sizes.Add((Half(sizes[^1].Width), Half(sizes[^1].Height)));
        }

        return sizes;
    }

    /// <summary>
    /// The sizes for the picture the last pass shows: the window's size when the visual is drawn above it and
    /// shrunk (the glow is made after the shrink), otherwise the size it's drawn at.
    /// </summary>
    public static IReadOnlyList<(int Width, int Height)> ForShown(int drawnWidth, int drawnHeight, int windowWidth, int windowHeight) =>
        drawnWidth > windowWidth ? For(windowWidth, windowHeight) : For(drawnWidth, drawnHeight);

    /// <summary>
    /// False when none of the glow would show, so it needn't be made: Glow is Off, or a classic preset is
    /// shown as it was made. The two are the engine's BloomStrength and PlainOutput inputs.
    /// </summary>
    public static bool Wanted(float bloomStrength, float plainOutput) => bloomStrength > 0f && plainOutput < 1f;

    /// <summary>Half, rounded up, so an odd size loses nothing off its edge.</summary>
    private static int Half(int size) => Math.Max(1, (size + 1) / 2);
}
