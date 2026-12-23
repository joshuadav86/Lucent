namespace Lucent.Visualizer;

/// <summary>
/// The sizes of the pictures the glow is made from: the bright parts of the picture at half its size, then
/// half that, and so on down to a copy about 8 pixels tall (Engine.hlsl explains what each is for). Shared by
/// the Windows and Mac renderers so both make the same glow.
/// </summary>
public static class GlowSizes
{
    /// <summary>
    /// The smallest copy is no taller than this. One pixel of it is then an eighth of the picture's height,
    /// which is as wide as the glow reaches (GlowWidest in Engine.hlsl).
    /// </summary>
    private const int SmallestHeight = 8;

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

    /// <summary>Half, rounded up, so an odd size loses nothing off its edge.</summary>
    private static int Half(int size) => Math.Max(1, (size + 1) / 2);
}
