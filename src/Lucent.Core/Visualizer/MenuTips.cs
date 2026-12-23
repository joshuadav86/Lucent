namespace Lucent.Visualizer;

/// <summary>
/// What the less obvious items in the visuals' right-click menu do, shown when the mouse rests on them. Shared so
/// Windows and Mac say the same thing.
/// </summary>
public static class MenuTips
{
    public const string Fullscreen = "Fill the screen with the visuals.";

    public const string LastShown = "Go back to the visual shown before this one, even one Auto picked.";

    public const string UpInList = "Go to the visual above this one in the picker.";

    public const string LucentOriginals = "Visuals made for Lucent. Off leaves them out of the picker and Auto.";

    public const string MilkDrop = "Classic visuals made by the MilkDrop community, played by Lucent.";

    public const string ShowMilkDrop = "List MilkDrop presets in the picker and play them in Auto.";

    public const string ModernMilkDrop = "Add Lucent's glow, richer color, and HDR highlights. Off shows presets as MilkDrop drew them.";

    public const string ImportMilkDrop = "Add .milk preset files you've downloaded.";

    public const string Avs = "Classic visuals made with AVS (Advanced Visualization Studio), played by Lucent.";

    public const string ShowAvs = "List AVS presets in the picker and play them in Auto.";

    public const string ModernAvs = "Draw AVS presets sharper and smoother, with Lucent's glow. Off shows them as they were first drawn.";

    public const string ImportAvs = "Add .avs preset files you've downloaded.";

    public const string ImportVisuals = "Add visuals you've made or downloaded: Lucent shaders (.hlsl), MilkDrop (.milk), and AVS (.avs) presets.";

    public const string ImportFolder = "Add every preset in a folder, such as a whole pack.";

    public const string PresetFolder = "Open the folder Lucent keeps these presets in.";

    public const string Auto = "Change to a new visual on the beat, every so often.";

    public const string ChangeEvery = "How long Auto stays on each visual. Picking a time turns Auto on.";

    public const string Hide = "Leave this visual out of the picker and Auto. The picker's Hidden list brings it back.";

    public const string SkipRecent = "Auto leaves the visuals shown most recently alone, so one doesn't come back soon after it played.";

    public const string Resolution = "How many pixels visuals are drawn at. Automatic matches the window and draws fewer while a visual can't keep up, so it stays smooth. In the Smoothest power mode it also draws more than the window has when the graphics card has time to spare, for smoother edges. Higher is sharper but more work for the graphics card.";

    public const string Detail = "Finer detail in the 3D and fractal visuals. Higher is more work for the graphics card.";

    public const string Glow = "How much light blooms around the bright parts of the visuals.";

    public const string BuildUpsAndDrops = "Visuals close in and change color through a song's build-up, then burst on the drop.";

    public const string MouseMovesParticles = "Move the mouse over a particle visual to push its dots aside, or hold the button to grab and throw them.";

    public const string Hdr = "Let highlights shine brighter than normal white on an HDR screen.";

    public const string FrameRate = "Show how many frames a second the visuals are drawn at.";

    public const string Power = "Auto picks for your computer: Smoothest on a desktop, Balanced on a laptop, Power saver on battery, in low power mode, or when it runs hot. Smoothest matches your screen's refresh rate, Balanced draws up to 60 frames a second, and Power saver up to 30 at fewer pixels.";

    public const string Advanced = "For shader writers: find, edit, and recompile the visual's shader file.";

    public const string ShowShaderFile = "Open the folder the visual's file is in, with the file selected.";

    public const string EditShader = "Open the visual's file in your text editor. A built-in visual is copied to your own Presets folder first, so updates never overwrite your changes; delete the copy to go back.";

    public const string RecompileShader = "Read the visual's file again and compile it, to see your changes.";

    public const string AvsNotEditable = "AVS presets are binary files made in Winamp's AVS editor, so they can't be edited as text.";

    public const string FullScreenLucent = "Spread every open Lucent window across the screen, side by side.";

    public const string LeaveFullScreenLucent = "Lucent is full screen now. Choose it again to go back to the size it was.";

    public const string SingleWindow = "Show every open Lucent window as a panel inside one window, with one title bar.";

    public const string Tidy = "Line the windows up evenly. Choose it again for another arrangement.";

    public const string Layouts = "Save the way your windows are arranged, and switch back to it later.";

    public const string ResetLayout = "Put the windows back where Lucent first opens them.";

    /// <summary>Normal player size.</summary>
    public const string NormalPlayerSize = "Shrink the player back to its usual size. Dragging any edge of the player, or the line under it in a single window, makes it bigger.";
}
