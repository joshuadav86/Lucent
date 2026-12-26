using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lucent.Export;
using Lucent.Layout;
using Lucent.Library;
using Lucent.Radio;
using Lucent.Streaming;
using Lucent.Visualizer;

namespace Lucent.Settings;

/// <summary>Preferences kept between runs, stored as JSON in %AppData%\Lucent\settings.json.</summary>
public sealed class AppSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Folders whose music is listed in the library.</summary>
    public List<string> LibraryFolders { get; set; } = new();

    /// <summary>Folders inside the library folders that were taken out of the library.</summary>
    public List<string> HiddenLibraryFolders { get; set; } = new();

    /// <summary>Library folders whose music is all listed under the folder's own heading, subfolders and all.</summary>
    public List<string> LibraryFoldersTogether { get; set; } = new();

    /// <summary>What to do with the folders inside a newly added library folder: ask, or the remembered answer.</summary>
    public LibrarySubfolders LibrarySubfolders { get; set; } = LibrarySubfolders.Ask;

    /// <summary>Single music files added to the library on their own (dropped on it), outside its folders.</summary>
    public List<string> LibraryFiles { get; set; } = new();

    /// <summary>
    /// Whether the music that comes with Lucent still has to be put in the library and the queue. Only a first
    /// start (no settings file yet) sets it, so people updating from an older Lucent don't get it.
    /// </summary>
    public bool AddStarterMusic { get; set; }

    /// <summary>
    /// Whether the tour of where things are (<see cref="Lucent.Layout.Tour"/>) still has to open by itself. Only a
    /// first start sets it, so people updating from an older Lucent aren't shown it; Options opens it for anyone.
    /// </summary>
    public bool ShowTour { get; set; }

    public LibrarySort LibrarySort { get; set; } = LibrarySort.Newest;

    /// <summary>
    /// The tag the library is sorted by after a click on a column heading (or a pick under "Sort by tag"),
    /// in place of <see cref="LibrarySort"/>; null when one of those orders is chosen.
    /// </summary>
    public LibraryColumn? LibrarySortColumn { get; set; }

    /// <summary>Whether <see cref="LibrarySortColumn"/> runs Z to A, high to low, or newest first.</summary>
    public bool LibrarySortDescending { get; set; }

    /// <summary>
    /// The tag columns beside each song in the library, in the order they're shown. Genre and Year to start with
    /// (<see cref="OfferLibraryColumns"/>); Lucent from before columns starts with none.
    /// </summary>
    public List<LibraryColumn> LibraryColumnsShown { get; set; } = new();

    /// <summary>Whether Genre and Year have been put in the library once, so they're added only the once.</summary>
    public bool LibraryColumnsOffered { get; set; }

    /// <summary>
    /// Set when <see cref="OfferLibraryColumns"/> has just added columns, so the library widens once to fit them
    /// the first time it's shown. Not saved.
    /// </summary>
    [JsonIgnore]
    public bool LibraryNeedsWidening { get; set; }

    /// <summary>
    /// The tag the songs inside each saved playlist under PLAYLISTS are sorted by, after a click on a column heading
    /// (<see cref="SavedPlaylistOrder"/>); null for the playlists' own order. The files are never changed.
    /// </summary>
    public LibraryColumn? SavedPlaylistSortColumn { get; set; }

    /// <summary>Whether <see cref="SavedPlaylistSortColumn"/> runs Z to A, high to low, or newest first.</summary>
    public bool SavedPlaylistSortDescending { get; set; }

    /// <summary>The order Spotify's and Music's playlists are listed in under the library's PLAYLISTS.</summary>
    public RemotePlaylistSort RemotePlaylistSort { get; set; }

    /// <summary>
    /// The columns beside the songs of a streaming playlist opened from PLAYLISTS, in the order they're shown, as
    /// Spotify shows a playlist. A column the app doesn't fill (Spotify has no genres) is left out of its playlists.
    /// </summary>
    public List<PlaylistColumn> PlaylistColumnsShown { get; set; } = new() { PlaylistColumn.Album, PlaylistColumn.Added };

    /// <summary>What an opened streaming playlist's songs are sorted by; it still plays in its own order.</summary>
    public PlaylistColumn PlaylistSortColumn { get; set; }

    /// <summary>Whether <see cref="PlaylistSortColumn"/> runs Z to A, high to low, or newest first.</summary>
    public bool PlaylistSortDescending { get; set; }

    /// <summary>Whether the library has widened once to fit an opened playlist's columns.</summary>
    public bool PlaylistColumnsFitted { get; set; }

    /// <summary>
    /// The widths columns were dragged to, by column name ("Album"), for the library's tag columns and opened playlists'
    /// alike (<see cref="Library.ColumnWidths"/>). A column that isn't here has its standard width.
    /// </summary>
    public Dictionary<string, double> ColumnWidths { get; set; } = new();

    /// <summary>Whether the library has headings (<see cref="LibraryGrouping"/>), or is one long list.</summary>
    public bool GroupLibraryByFolder { get; set; } = true;

    /// <summary>What the library's headings stand for: folders, artists, or albums.</summary>
    public LibraryGrouping LibraryGrouping { get; set; } = LibraryGrouping.Folders;

    /// <summary>Whether the library lists only the favourite songs.</summary>
    public bool LibraryFavoritesOnly { get; set; }

    /// <summary>Whether the library lists the saved playlists instead of the library folders.</summary>
    public bool LibraryShowPlaylists { get; set; }

    /// <summary>Library folder headings the user has closed.</summary>
    public List<string> CollapsedLibraryFolders { get; set; } = new();

    // A first start opens just the player, the equalizer and the visuals; the library and queue are
    // a click away on the player.
    public bool ShowLibrary { get; set; }

    public bool ShowQueue { get; set; }

    public bool ShowVisuals { get; set; } = true;

    /// <summary>Whether the equalizer is open, docked under the player like Winamp's.</summary>
    public bool ShowEqualizer { get; set; } = true;

    /// <summary>Whether the analyzer was open when Lucent closed, so it opens again with it.</summary>
    public bool ShowAnalyzer { get; set; }

    /// <summary>Whether the artwork window was open when Lucent closed, so it opens again with it.</summary>
    public bool ShowArtwork { get; set; }

    // ---- Player ----

    public bool Shuffle { get; set; }

    public RepeatMode Repeat { get; set; } = RepeatMode.Off;

    /// <summary>Show the time left in the track instead of the time played.</summary>
    public bool ShowRemainingTime { get; set; }

    public MeterMode Meter { get; set; } = MeterMode.Bars;

    public double Volume { get; set; } = 0.8;

    /// <summary>Run each track straight into the next, with no gap between them.</summary>
    public bool Gapless { get; set; } = true;

    /// <summary>Fade each track into the next, overlapping them by <see cref="CrossfadeSeconds"/>.</summary>
    public bool Crossfade { get; set; }

    /// <summary>
    /// Whether the equalizer also shapes the streaming app Lucent controls (Spotify, Apple Music, a browser tab).
    /// On a Mac Lucent mutes the app and plays its sound through the equalizer; on Windows it hands the curve to
    /// Equalizer APO, which has to be installed. Off by default: people turn it on.
    /// </summary>
    public bool EqualizeStreamingApps { get; set; }

    /// <summary>How long a crossfade lasts, in seconds.</summary>
    public int CrossfadeSeconds { get; set; } = 5;

    /// <summary>The output to play through (a Windows device id), or null for Windows' default.</summary>
    public string? OutputDevice { get; set; }

    /// <summary>Take the output for Lucent alone and send each track at its own format: bit-perfect playback.</summary>
    public bool ExclusiveOutput { get; set; }

    /// <summary>Volume leveling: play every song (or every album) at about the same loudness. Off in exclusive mode.</summary>
    public Audio.LevelingMode Leveling { get; set; }

    /// <summary>The SoundFont (.sf2) MIDI files play with, or null for Lucent's own (GeneralUser GS, downloaded the first time).</summary>
    public string? MidiSoundFont { get; set; }

    /// <summary>Start files of 20 minutes or more (DJ mixes, live sets, audiobooks) where they were left.</summary>
    public bool ResumeLongFiles { get; set; } = true;

    /// <summary>Where long files were left, oldest first (see <see cref="Playlist.ResumePoints"/>).</summary>
    public List<Playlist.ResumePoint> ResumePoints { get; set; } = new();

    /// <summary>Shortcuts that work while another app is in front: each <see cref="HotkeyAction"/>'s name, with its keys ("Control+Alt+P").</summary>
    public Dictionary<string, string> GlobalHotkeys { get; set; } = new();

    /// <summary>List Lucent's original shaders in the visual picker and play them in Auto (off leaves MilkDrop, AVS and the user's own).</summary>
    public bool LucentVisuals { get; set; } = true;

    /// <summary>List MilkDrop presets in the visual picker and play them in Auto.</summary>
    public bool MilkDropVisuals { get; set; } = true;

    /// <summary>List AVS presets in the visual picker and play them in Auto.</summary>
    public bool AvsVisuals { get; set; } = true;

    /// <summary>Draw AVS presets sharper and smoother, in Lucent's light; off shows them as they were first drawn.</summary>
    public bool ModernAvs { get; set; } = true;

    /// <summary>Show MilkDrop presets in Lucent's light, with its glow and tone-mapping; off shows them as MilkDrop did.</summary>
    public bool ModernMilkDrop { get; set; } = true;

    /// <summary>Visuals tense up through a song's build-ups and burst on its drops (see SongLook).</summary>
    public bool BuildUpsAndDrops { get; set; } = true;

    /// <summary>The mouse pushes, grabs and throws a particle visual's dots (see PointerStir).</summary>
    public bool MouseMovesParticles { get; set; } = true;

    /// <summary>Update to every new build of Lucent, not only stable releases.</summary>
    public bool EveryBuild { get; set; }

    /// <summary>The last release ("1.3", say) whose "see what's new" question was asked (see ReleaseNotes).</summary>
    public string? ReleaseNotesAsked { get; set; }

    /// <summary>
    /// Install a downloaded update when Lucent closes (or on its next start). Off, Lucent still downloads
    /// it and says it's ready, but installs it only when Restart and install is chosen.
    /// </summary>
    public bool InstallUpdatesAutomatically { get; set; } = true;

    /// <summary>Send a report to Lucent's developer when Lucent crashes, with nothing personal in it.</summary>
    public bool SendCrashReports { get; set; } = true;

    /// <summary>
    /// Where each window was last left, by name ("Player", "Visuals", "Queue", "Library", "Equalizer",
    /// "Analyzer", "Artwork"). Lucent opens them there again next time.
    /// </summary>
    public Dictionary<string, WindowBounds> Windows { get; set; } = new();

    /// <summary>
    /// On Windows: the saved window places are in each screen's own units (<see cref="Layout.ScreenScales"/>). Lucent
    /// used to be drawn at the main screen's scaling everywhere and stretched on the others; places it saved on a
    /// screen with another scaling are carried over once, the first time this Lucent starts, and this says it's done.
    /// </summary>
    public bool WindowPlacesPerScreen { get; set; }

    /// <summary>
    /// The windows locked in place, by the same names: they can't be moved or resized, don't move with
    /// the player, and stay where they are when the windows are docked or laid out again.
    /// </summary>
    public List<string> LockedWindows { get; set; } = new();

    /// <summary>Every window moves with the player when it's dragged, docked to it or not (J).</summary>
    public bool LinkWindows { get; set; }

    /// <summary>
    /// Lucent full screen (Shift+F11): every open window tiled across the player's screen. Lucent opens
    /// that way again if it was closed that way.
    /// </summary>
    public bool LucentFullScreen { get; set; }

    /// <summary>Where each window was before Lucent went full screen, by name: where they go back to when it's switched off.</summary>
    public Dictionary<string, WindowBounds> WindowsBeforeFullScreen { get; set; } = new();

    /// <summary>
    /// The windows swapped while Lucent's full screen (a window dragged onto another), by name, in the
    /// order they were swapped: laying the windows out again keeps them swapped. Cleared as it's switched on or off.
    /// </summary>
    public List<List<string>> FullScreenSwaps { get; set; } = new();

    /// <summary>
    /// The layout Tidy layout (Shift+D) last chose, kept for laying the windows out full screen (and with G)
    /// until it's pressed again.
    /// </summary>
    public TileStyle FullScreenStyle { get; set; } = TileStyle.AsTheyAre;

    /// <summary>
    /// Single window (U): every open window shown as a panel inside the player's window, with one title bar.
    /// Lucent opens that way again if it was closed that way.
    /// </summary>
    public bool SingleWindow { get; set; }

    /// <summary>Where the single window was, and its size, so it opens there again.</summary>
    public WindowBounds? SingleWindowPlace { get; set; }

    /// <summary>The single window's tidy layout (Shift+D while it's on), kept apart from full screen's.</summary>
    public TileStyle SingleWindowStyle { get; set; } = TileStyle.AsTheyAre;

    /// <summary>The panels swapped in the single window (one dragged onto another), by name, in order, as <see cref="FullScreenSwaps"/>.</summary>
    public List<List<string>> SingleWindowSwaps { get; set; } = new();

    /// <summary>The dividers between the single window's panels moved by hand, in the order they were moved.</summary>
    public List<PanelDivider> SingleWindowDividers { get; set; } = new();

    /// <summary>
    /// Each panel's size as the single window last laid it out (only the width and height), so it's arranged the
    /// same when it's a single window again, rather than from the windows' own sizes.
    /// </summary>
    public Dictionary<string, WindowBounds> SingleWindowSizes { get; set; } = new();

    /// <summary>The window layouts saved by name (right-click › Layouts), in the order of their keys, 1 to 9.</summary>
    public List<SavedLayout> Layouts { get; set; } = new();

    // ---- Graphics ----

    public RenderResolution Resolution { get; set; } = RenderResolution.Auto;

    /// <summary>
    /// Whether this settings file has been moved onto the Automatic resolution, which came later:
    /// anyone still on the old default (the window's size) is moved over once.
    /// </summary>
    public bool AutoResolutionOffered { get; set; }

    public DetailLevel Detail { get; set; } = DetailLevel.Normal;

    public GlowLevel Glow { get; set; } = GlowLevel.Normal;

    /// <summary>Draw in HDR when the screen has HDR turned on in Windows.</summary>
    public bool Hdr { get; set; }

    public bool ShowFrameRate { get; set; }

    /// <summary>
    /// How hard the visuals work: Auto (Lucent picks from the computer's power and heat), Smoothest (the
    /// screen's refresh rate), Balanced (about 60 fps), or Power saver (about 30 fps at half the pixels).
    /// Smoothest and Balanced keep full frame rate while another app has focus; Power saver lets the
    /// system slow Lucent down then.
    /// </summary>
    public PowerMode Power { get; set; } = PowerMode.Auto;

    // ---- Visual changes ----

    public bool AutoCycle { get; set; } = true;

    public int AutoCycleSeconds { get; set; } = 25;

    /// <summary>How many of the visuals shown most recently Auto leaves alone, so one doesn't come back soon after it played; 0 for none.</summary>
    public int SkipRecentVisuals { get; set; } = 50;

    /// <summary>The visuals shown most recently, oldest first, kept between runs for <see cref="SkipRecentVisuals"/>.</summary>
    public string[] RecentlyShownVisuals { get; set; } = Array.Empty<string>();

    public TransitionSpeed TransitionSpeed { get; set; } = TransitionSpeed.Smooth;

    public bool MorphTransitionsOnly { get; set; }

    /// <summary>Whether Previous visual goes back to the one shown before, or up the picker's list.</summary>
    public PreviousVisualMode PreviousVisual { get; set; } = PreviousVisualMode.LastShown;

    /// <summary>The visual showing when the app last closed.</summary>
    public string? LastVisual { get; set; }

    /// <summary>Visuals starred as favourites, by name.</summary>
    public List<string> FavoriteVisuals { get; set; } = new();

    /// <summary>
    /// Visuals the user hid, by name. They're left out of the picker, Auto, N and B, and every list but
    /// <see cref="HiddenListName"/>, where they can be shown again.
    /// </summary>
    public List<string> HiddenVisuals { get; set; } = new();

    /// <summary>The user's own lists of visuals: list name to visual names.</summary>
    public Dictionary<string, List<string>> VisualLists { get; set; } = new();

    /// <summary>
    /// Which visuals the picker shows and Auto plays from: null for all of them,
    /// <see cref="FavoritesListName"/> for the favourites, or the name of one of <see cref="VisualLists"/>.
    /// </summary>
    public string? ActiveVisualList { get; set; }

    /// <summary>Whether the visual picker lists visuals in folders by family (Fractal, Cosmic and so on).</summary>
    public bool GroupVisualsByFamily { get; set; } = true;

    /// <summary>Family folders in the visual picker the user has closed.</summary>
    public List<string> CollapsedVisualFamilies { get; set; } = new();

    /// <summary>The order the visual picker lists visuals in (inside each family folder, when they're on).</summary>
    public VisualSort VisualSort { get; set; } = VisualSort.Name;

    /// <summary>Visuals picked in the visual picker, by name, most recent first, for its "Recently used" order.</summary>
    public List<string> RecentVisuals { get; set; } = new();

    /// <summary>
    /// Tags ticked in the visual picker. When any are ticked, the picker shows (and Auto, N and B play) only
    /// the visuals with at least one of them. Empty means no filter.
    /// </summary>
    public List<string> VisualTagFilter { get; set; } = new();

    /// <summary>Songs marked as favourites, by file path.</summary>
    public List<string> FavoriteTracks { get; set; } = new();

    /// <summary>Identifies this copy of Lucent to Plex when signing in to import a Plex library.</summary>
    public string? PlexClientId { get; set; }

    /// <summary>The name the favourites go by in lists of visuals; no list of the user's can take it.</summary>
    public const string FavoritesListName = "Favorites";

    /// <summary>The name the hidden visuals go by in lists of visuals; no list of the user's can take it.</summary>
    public const string HiddenListName = "Hidden";

    // ---- Sound ----

    public EqualizerSettings Equalizer { get; set; } = new();

    /// <summary>Left and right balance, -1 (left only) to 1 (right only). Set from the classic player's balance slider.</summary>
    public double Balance { get; set; }

    // ---- Look ----

    public string Theme { get; set; } = "Midnight";

    /// <summary>The skin: shapes, type and finish, laid over the theme's colours.</summary>
    public string Skin { get; set; } = "Lucent";

    /// <summary>
    /// The classic Winamp skin (.wsz) the player is drawn with instead, by name (see ClassicSkinLibrary),
    /// or null for Lucent's own player.
    /// </summary>
    public string? ClassicSkin { get; set; }

    /// <summary>Draws the classic player at twice its size, like Winamp's "double size" (D).</summary>
    public bool ClassicDoubleSize { get; set; } = true;

    /// <summary>
    /// How much bigger than its usual size Lucent's own player is drawn, from 1 up: dragging the player's
    /// edges scales everything in it, keeping its shape.
    /// </summary>
    public double PlayerScale { get; set; } = 1;

    // ---- Track info and artwork ----

    /// <summary>
    /// Put files' modified dates back after editing their info. The library lists newest first by date,
    /// so this keeps edited songs where they were instead of jumping to the top.
    /// </summary>
    public bool KeepFileDatesWhenEditing { get; set; } = true;

    /// <summary>Listen to songs that play without a BPM or key in their file, and write what's heard into it (TempoKeyFiller).</summary>
    public bool FillMissingTempoAndKey { get; set; }

    /// <summary>Go through the whole library for them too, slowly, while <see cref="FillMissingTempoAndKey"/> is on.</summary>
    public bool FillTempoAndKeyInLibrary { get; set; }

    /// <summary>Where the artwork window was last placed (null until it has been opened).</summary>
    public double? ArtworkWindowLeft { get; set; }

    public double? ArtworkWindowTop { get; set; }

    public double ArtworkWindowWidth { get; set; } = 420;

    public double ArtworkWindowHeight { get; set; } = 456;

    public bool ArtworkWindowOnTop { get; set; }

    // ---- Video ----

    /// <summary>The video window's size. It opens docked to the player's group, wherever there's room.</summary>
    public double VideoWindowWidth { get; set; } = 640;

    public double VideoWindowHeight { get; set; } = 396;

    // ---- Analyzer ----

    /// <summary>The analyzer window's size. It opens docked to the player's group, wherever there's room.</summary>
    public double AnalyzerWindowWidth { get; set; } = 760;

    public double AnalyzerWindowHeight { get; set; } = 460;

    public SpectrogramPalette AnalyzerPalette { get; set; } = SpectrogramPalette.Classic;

    public AnalyzerSpeed AnalyzerSpeed { get; set; } = AnalyzerSpeed.Normal;

    /// <summary>How much brighter the analyzer's heatmap and spectrum paint the music, in dB (0 is as it came).</summary>
    public double AnalyzerSensitivity { get; set; }

    /// <summary>Which parts of the analyzer are shown.</summary>
    public AnalyzerModules AnalyzerModules { get; set; } = AnalyzerModules.All;

    /// <summary>
    /// True once the analyzer's loudness readouts have been switched on for settings saved before they existed,
    /// so they show for everyone once and stay hidden after that if they're turned off.
    /// </summary>
    public bool AnalyzerLoudnessOffered { get; set; }

    // ---- Audio tools ----

    /// <summary>The format and quality last picked in the converter, offered again next time.</summary>
    public ExportOptions ConvertOptions { get; set; } = new();

    /// <summary>The processing the converter last did to every song (normalizing, trimming silence…), in order.</summary>
    public List<ProcessingStep> ConvertSteps { get; set; } = new();

    // ---- Bandcamp and Beatport ----

    /// <summary>Import Bandcamp downloads from <see cref="DownloadsWatchFolder"/> into the library by themselves.</summary>
    public bool BandcampImport { get; set; }

    /// <summary>Import Beatport downloads from <see cref="DownloadsWatchFolder"/> into the library by themselves.</summary>
    public bool BeatportImport { get; set; }

    /// <summary>The folder watched for store downloads; null for the Downloads folder.</summary>
    public string? DownloadsWatchFolder { get; set; }

    /// <summary>
    /// Where store music goes: a Bandcamp and a Beatport folder inside it, then a folder per artist and per
    /// release. Null for the Music folder.
    /// </summary>
    public string? StoreMusicFolder { get; set; }

    /// <summary>
    /// Download new purchases from the signed-in Bandcamp account when Lucent starts. Off until the first
    /// sync has been chosen in the Bandcamp window, so signing in never starts a big download by itself.
    /// </summary>
    public bool BandcampSync { get; set; }

    /// <summary>The signed-in Bandcamp fan's username, for showing (the sign-in itself is kept encrypted elsewhere).</summary>
    public string? BandcampUsername { get; set; }

    /// <summary>The format to download purchases in (Bandcamp's own names, like "flac" or "mp3-320").</summary>
    public string BandcampFormat { get; set; } = "flac";

    /// <summary>
    /// Whether the visuals, meter, equalizer's spectrum and analyzer listen to every app's sound (Spotify, a
    /// browser, anything) instead of only Lucent's own music.
    /// </summary>
    public bool ListenToOtherApps { get; set; }

    /// <summary>
    /// With <see cref="ListenToOtherApps"/> on, the input the visuals listen to instead of every app's sound (its id in
    /// each app's Audio/LiveInputs.cs), or null for every app's sound. It's for a DAW that plays through its own
    /// driver (Ableton on ASIO), which the interface's mixer loops back to an input.
    /// </summary>
    public string? ListenInput { get; set; }

    /// <summary>The first of the two channels of <see cref="ListenInput"/> the visuals listen to, from 0.</summary>
    public int ListenInputChannel { get; set; }

    /// <summary>The other app the player shows and controls instead of Lucent's own music, if any.</summary>
    public RemoteApp RemoteApp { get; set; }

    /// <summary>How the queue window lists the other app's playlist: its own order, by date added, title or artist.</summary>
    public RemoteListOrder RemoteListOrder { get; set; }

    // ---- Last.fm ----

    /// <summary>
    /// The Last.fm account songs are scrobbled to, or null when not signed in. Its session key is kept with the
    /// other sign-ins (the keychain on a Mac, encrypted in the settings folder on Windows), not here.
    /// </summary>
    public string? LastfmUser { get; set; }

    /// <summary>Scrobble the songs of the music apps Lucent controls (Spotify, Apple Music and so on) too.</summary>
    public bool LastfmScrobbleApps { get; set; } = true;

    /// <summary>Scrobble the songs online radio stations play too.</summary>
    public bool LastfmScrobbleRadio { get; set; } = true;

    // ---- Online radio ----

    /// <summary>Stations starred in the radio browser, kept whole so they play even when the directory is down.</summary>
    public List<RadioStation> RadioFavorites { get; set; } = new();

    /// <summary>Stations played lately, most recent first.</summary>
    public List<RadioStation> RadioRecent { get; set; } = new();

    /// <summary>The radio browser's section: Featured, Favorites, Recently played, All stations, or a genre.</summary>
    public string RadioSection { get; set; } = RadioGuide.Featured;

    public RadioSort RadioSort { get; set; } = RadioSort.Popular;

    /// <summary>The quality filter: only stations of at least this many kbps (0 for any).</summary>
    public int RadioMinBitrate { get; set; }

    /// <summary>The country filter: a two-letter country code, or null for anywhere.</summary>
    public string? RadioCountry { get; set; }

    /// <summary>The video filter: only stations with a picture (the ones with the camera beside them).</summary>
    public bool RadioVideoOnly { get; set; }

    /// <summary>How wide the details beside each station's name are; the divider between them drags it (0 hides them).</summary>
    public double RadioDetailsWidth { get; set; } = RadioGuide.DetailsWidth;

    private static string FilePath => Path.Combine(AppDataFolder.Path, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new AppSettings();
                settings.CarryOverReplacedVisuals();
                settings.OfferAutoResolution();
                settings.OfferAnalyzerLoudness();
                settings.OfferLibraryColumns();
                return settings;
            }
        }
        catch (Exception)
        {
            // A damaged settings file just means starting from the defaults. A copy is kept beside it first, as the
            // next save writes over it, so what was in it can still be got back.
            try
            {
                File.Copy(FilePath, FilePath + ".damaged", overwrite: true);
            }
            catch (Exception)
            {
            }

            return new AppSettings { AutoResolutionOffered = true, AnalyzerLoudnessOffered = true };
        }

        var fresh = new AppSettings { AddStarterMusic = true, ShowTour = true, AutoResolutionOffered = true, AnalyzerLoudnessOffered = true };
        fresh.OfferLibraryColumns();
        return fresh;
    }

    /// <summary>
    /// Visuals that were taken out and replaced, or renamed: old name to the name of the visual that took its place.
    /// </summary>
    private static readonly Dictionary<string, string> ReplacedVisuals = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Midnight Snowfall"] = "Julia Dust",
        ["Hourglass"] = "Calabi-Yau",
        ["Newton's Cradle"] = "Hyperbolic Tiling",
        ["Sunset Highway"] = "Lidar Street",
        ["Champagne Toast"] = "Polytope Bloom",
        ["Single Drop"] = "Superformula",
        ["Fireworks Night"] = "Filigree",
        ["Horizon Line"] = "Eightfold",
        ["Marble Run"] = "Hoopla",
        ["Mercury Lake"] = "Enneper Bloom",
        ["Spark Forge"] = "Bubble Rings",
        ["Ringed World"] = "Tetra Vortex",
        ["Tide Line"] = "Hyperboloid",
        ["Diamond Fire"] = "Riemann Sphere",
        ["Paper Cut"] = "Dupin Cyclide",
        ["Rothko Fields"] = "Guilloche",
        ["Boy's Surface"] = "Hoopla",
        ["Gyroid Dust"] = "Cold Front",
        ["Stone Flower"] = "Cold Front",
        ["Blue Marble"] = "Lampwork",
        ["Barnsley Fern"] = "Tiddlywinks",
        ["Plumage"] = "Tiddlywinks",
        ["Magnetosphere"] = "Hex Fault",
        ["Twin Plumes"] = "Phosphor Terraces",
        ["Platonic Nest"] = "Jawbreaker",
        ["Windswept"] = "Glass Quills",
        ["Spiral Shell"] = "Filigree",
        ["Ink Flow"] = "Hatchwork",
        ["Clifford Dust"] = "Ribbon Candy",
        ["Hopf Fibration"] = "Kusudama",
        ["Frequency Terrain"] = "Chain Mail",
        ["Dancing Fountains"] = "Sunward",
        ["Dust Devil"] = "Slot Canyon",
        ["Stellar Nursery"] = "Filament",
        ["Iron Filings"] = "Obsidian",
        ["Abyssal Glow"] = "Nautilus",
        ["Firefly Meadow"] = "Chameleon",
        ["Loxodrome"] = "Eightfold",
        ["Enamel"] = "Sunward",
        ["Vermicular"] = "Ribbon Candy",
        ["Spiral Lantern"] = "Eightfold",
        ["Smoke Rings"] = "India Ink",
        ["Silk Currents"] = "Gossamer",
        ["Epicycle Rosette"] = "Bubble Rings",
        ["Grand Spiral"] = "Plexus",
        ["Ember Terraces"] = "Phosphor Terraces",
        ["Sakura Storm"] = "Flourish",
        ["Cardioid Loom"] = "Lidar Street",
        ["Lens Garden"] = "Spinel",
        ["Aether Flow"] = "Gulf Stream",
        ["Meteor Shower"] = "Undertow",
        ["DNA Helix"] = "Collider",
        ["Lyapunov Space"] = "Vortex Street",
        ["Bead Curtain"] = "Chrome Taffy",
        ["Motion Blur"] = "Arcology",
        ["Rainy Window"] = "Polar Night",
        ["Hall of Mirrors"] = "Hopper Crystals",
        ["Cathedral Light"] = "Cairn",
        ["Candy Peaks"] = "Slipstream",
        ["Winamp Classic Spectrum"] = "Classic Spectrum",
        ["Winamp Classic Oscilloscope"] = "Classic Oscilloscope",
    };

    /// <summary>Visuals that were taken out with nothing in their place.</summary>
    private static readonly HashSet<string> RemovedVisuals = new(StringComparer.OrdinalIgnoreCase)
    {
        "Cornell Box",
        "Glass and Chrome",
    };

    /// <summary>
    /// Points favourites, lists, recent picks and the last visual saved under a replaced visual's name at its
    /// replacement, and drops removed visuals, so nothing is left pointing at a visual that isn't there any more.
    /// </summary>
    private void CarryOverReplacedVisuals()
    {
        static string Replace(string name) => ReplacedVisuals.TryGetValue(name, out var replacement) ? replacement : name;
        static List<string> ReplaceAll(List<string>? names) =>
            (names ?? new()).Where(name => !RemovedVisuals.Contains(name))
                .Select(Replace).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        LastVisual = LastVisual is null || RemovedVisuals.Contains(LastVisual) ? null : Replace(LastVisual);
        FavoriteVisuals = ReplaceAll(FavoriteVisuals);
        RecentVisuals = ReplaceAll(RecentVisuals);
        // A replacement is a new visual, so it isn't hidden just because the one it replaced was.
        HiddenVisuals = (HiddenVisuals ?? new()).Where(name => !RemovedVisuals.Contains(name) && !ReplacedVisuals.ContainsKey(name))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        VisualLists ??= new();
        // "Hidden" is the hidden visuals' list now, so a list of the user's by that name keeps its visuals under another.
        if (VisualLists.Keys.FirstOrDefault(key => string.Equals(key, HiddenListName, StringComparison.OrdinalIgnoreCase)) is { } taken)
        {
            VisualLists.TryAdd($"{taken} (my list)", VisualLists[taken]);
            VisualLists.Remove(taken);
        }

        foreach (var list in VisualLists.Keys.ToList())
        {
            VisualLists[list] = ReplaceAll(VisualLists[list]);
        }

        // The AVS folder and tag were called "Winamp AVS" until 2026-10-30.
        static List<string> RenameAvs(List<string>? names) =>
            (names ?? new()).Select(name => string.Equals(name, "Winamp AVS", StringComparison.OrdinalIgnoreCase) ? VisualStyles.AvsFamily : name)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        CollapsedVisualFamilies = RenameAvs(CollapsedVisualFamilies);
        VisualTagFilter = RenameAvs(VisualTagFilter);
    }

    private void OfferAutoResolution()
    {
        if (!AutoResolutionOffered)
        {
            AutoResolutionOffered = true;
            if (Resolution == RenderResolution.Window)
            {
                Resolution = RenderResolution.Auto;
            }
        }
    }

    private void OfferAnalyzerLoudness()
    {
        if (!AnalyzerLoudnessOffered)
        {
            AnalyzerLoudnessOffered = true;
            AnalyzerModules |= AnalyzerModules.Loudness;
        }
    }

    /// <summary>
    /// Puts Genre and Year beside the songs once, so the tag columns are there to be found (Joshua, 2026-10-28),
    /// unless columns have been chosen already. Taking them off again is up to the user.
    /// </summary>
    private void OfferLibraryColumns()
    {
        if (LibraryColumnsOffered)
        {
            return;
        }

        LibraryColumnsOffered = true;
        if ((LibraryColumnsShown ??= new()).Count == 0)
        {
            LibraryColumnsShown.AddRange(new[] { LibraryColumn.Genre, LibraryColumn.Year });
            LibraryNeedsWidening = true;
        }
    }

    // One save at a time, so two never write the file at once.
    private static readonly object SaveGate = new();

    /// <summary>
    /// Writes the settings beside the file and then swaps it in, so a crash or power cut mid-save leaves the last
    /// settings whole rather than a cut-off file (which <see cref="Load"/> would have to throw away, with every
    /// library folder, layout and favorite in it).
    /// </summary>
    public void Save()
    {
        lock (SaveGate)
        {
            try
            {
                SaveWhole(FilePath, JsonSerializer.Serialize(this, JsonOptions));
            }
            catch (Exception)
            {
                // Not being able to save preferences shouldn't interrupt the music.
            }
        }
    }

    /// <summary>Writes <paramref name="text"/> to a file beside <paramref name="path"/>, then moves it into place.</summary>
    internal static void SaveWhole(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".saving";
        File.WriteAllText(temporary, text);
        File.Move(temporary, path, overwrite: true);
    }
}

/// <summary>How the folders inside a newly added library folder are listed.</summary>
public enum LibrarySubfolders
{
    /// <summary>Ask each time a folder with folders inside it is added.</summary>
    Ask,

    /// <summary>Each folder inside gets a heading of its own.</summary>
    Separate,

    /// <summary>All the music inside goes under the added folder's heading.</summary>
    Together,
}

public enum RepeatMode
{
    Off,
    All,
    One,
}

/// <summary>What the little meter in the player window shows.</summary>
public enum MeterMode
{
    Bars,
    Scope,
    Off,
}

/// <summary>The colours the analyzer's heatmap is painted in.</summary>
public enum SpectrogramPalette
{
    /// <summary>Blue through green and yellow to red, like the Vision plugin.</summary>
    Classic,
    /// <summary>Black through red and orange to white.</summary>
    Fire,
    /// <summary>The theme's own background and accent colours.</summary>
    Theme,
}

/// <summary>The parts of the analyzer, any of which can be shown or hidden.</summary>
[Flags]
public enum AnalyzerModules
{
    None = 0,
    /// <summary>The frequencies over time, scrolling.</summary>
    Heatmap = 1,
    /// <summary>The frequencies right now, as bars beside the heatmap.</summary>
    Spectrum = 2,
    /// <summary>The waveform, scrolling under the heatmap.</summary>
    Waveform = 4,
    /// <summary>The stereo spread scope and correlation bar.</summary>
    Stereo = 8,
    /// <summary>The loudness readouts (LUFS, range and true peak), along the bottom.</summary>
    Loudness = 16,
    All = Heatmap | Spectrum | Waveform | Stereo | Loudness,
}

/// <summary>How fast the analyzer scrolls.</summary>
public enum AnalyzerSpeed
{
    Slow,
    Normal,
    Fast,
}

/// <summary>A window's position and size, in device-independent pixels.</summary>
public sealed class WindowBounds
{
    public double Left { get; set; }

    public double Top { get; set; }

    public double Width { get; set; }

    public double Height { get; set; }

    /// <summary>Whether it was docked to the player (or to a window docked to it) when it was left.</summary>
    public bool Docked { get; set; }

    /// <summary>
    /// Whether it was put where it is by hand, apart from the player's block: dragged or resized there, or placed
    /// there by a saved layout. Opened again later, it goes back there; any other window docks onto the player's
    /// block, wherever that is by then.
    /// </summary>
    public bool ByHand { get; set; }

    /// <summary>
    /// The scaling of the screen it was on (1.75 at 175%), on Windows, where each screen has its own units when
    /// their scalings differ: the same Left and Top can then be a spot on two screens, and this says which
    /// (<see cref="Layout.ScreenScales"/>). Zero when it isn't known. The Mac has one set of units for every screen.
    /// </summary>
    public double Scale { get; set; }
}
