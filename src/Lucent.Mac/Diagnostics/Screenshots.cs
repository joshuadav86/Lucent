using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using System.Collections.ObjectModel;
using Avalonia.Threading;
using Lucent.Mac.Library;
using Lucent.Mac.Windows;
using SkiaSharp;
using Lucent.Library;
using Lucent.Playlist;
using Lucent.Mac.Audio;
using NAudio.Wave;
using Lucent.Audio;
using Lucent.Editor;
using Lucent.Editor.Stems;
using Lucent.Export;
using Lucent.Settings;

namespace Lucent.Mac;

/// <summary>
/// Draws each of the app's windows to a PNG without a screen, so the Mac windows can be checked by eye on
/// any machine, Linux included: <c>Lucent --screenshots out-folder [window names...]</c>. It uses Avalonia's
/// headless renderer, so everything shows except the Metal visuals (drawn by the graphics chip).
/// </summary>
public static partial class Screenshots
{
    /// <summary>
    /// Every window, by name, with what it needs to show something worth looking at. Each window's
    /// port adds itself here.
    /// </summary>
    private static readonly (string Name, Func<Window> Create)[] Catalog =
    {
        ("Player", () => PreviewPlayer("Lucent")),
        ("Player-Lucent", () => PreviewPlayer("Lucent")),
        ("Player-Verdes", () => PreviewPlayer("Verdes")),
        ("Player-Glass", () => PreviewPlayer("Glass")),
        ("Player-Neon", () => PreviewPlayer("Neon")),
        ("Player-Studio", () => PreviewPlayer("Studio")),
        ("Player-Linework", () => PreviewPlayer("Linework")),
        ("Player-ClassicSkin", () => PreviewClassicPlayer(shaded: false)),
        ("Player-ClassicSkin-Shade", () => PreviewClassicPlayer(shaded: true)),
        ("Player-Options", () => PreviewOptions("Graphics")),
        ("Player-Options-Visuals", () => PreviewOptions("Visuals")),
        ("Player-Options-Sound", () => PreviewOptions("Sound")),
        ("Player-Options-Look", () => PreviewOptions("Theme")),
        ("Player-Options-Updates", () => PreviewOptions("Updates")),
        ("Player-Options-Lastfm", () => PreviewOptions("Lastfm")),
        ("Player-Options-Library", () => PreviewOptions("Library")),
        ("Player-Sources", () => PreviewSources()),
        ("Player-Pandora", () => PreviewPandoraPlayer()),
        ("Prompt", () => PreviewPrompt()),
        ("Message", () => PreviewMessage()),
        ("Library", () => PreviewLibrary()),
        ("LibraryColumns", () => PreviewLibrary(columns: true)),
        ("LibraryArtists", () => PreviewLibrary(grouping: LibraryGrouping.Artists)),
        ("LibraryAlbums", () => PreviewLibrary(grouping: LibraryGrouping.Albums)),
        ("Duplicates", () => PreviewDuplicates()),
        ("Queue", () => PreviewQueue()),
        ("Queue-Spotify", () => PreviewSpotifyQueue()),
        ("LibrarySpotifyPlaylist", () => PreviewSpotifyPlaylist()),
        ("Queue-ClassicSkin", () => PreviewClassicQueue()),
        ("TrackInfo", TrackInfoPreviews.TrackInfo),
        ("TrackInfoLyrics", TrackInfoPreviews.TrackInfoLyrics),
        ("TrackInfoFile", TrackInfoPreviews.TrackInfoFile),
        ("TrackInfoSeveral", TrackInfoPreviews.TrackInfoSeveral),
        ("Artwork", TrackInfoPreviews.Artwork),
        ("ArtworkEmpty", TrackInfoPreviews.ArtworkEmpty),
        ("Equalizer", () => PreviewEqualizer()),
        ("Equalizer-ClassicSkin", () => PreviewClassicEqualizer()),
        ("Analyzer", () => PreviewAnalyzer()),
        ("Radio", () => PreviewRadio(genre: false)),
        ("RadioGenre", () => PreviewRadio(genre: true)),
        ("Stores", () => PreviewStores(signedIn: false)),
        ("StoresSyncing", () => PreviewStores(signedIn: true, syncing: true)),
        ("StoresFirstSync", () => PreviewStores(signedIn: true, firstSync: true)),
        ("BandcampSignIn", () => new Lucent.Mac.Stores.BandcampSignInWindow()),
        ("Import", () => PreviewImport(done: false)),
        ("ImportDone", () => PreviewImport(done: true)),
        ("Visuals", () => PreviewVisuals()),
        ("VisualsPicker", () => PreviewVisualsPicker()),
        ("Video", () => PreviewVideo(playing: true)),
        ("VideoEmpty", () => PreviewVideo(playing: false)),
        ("Editor", () => PreviewEditor(EditorView.Waveform)),
        ("EditorSpectrogram", () => PreviewEditor(EditorView.Spectrogram)),
        ("EditorVideo", () => PreviewEditorVideo()),
        ("EditorEffects", () => PreviewEditorEffects()),
        ("EditorBeats", () => PreviewEditorBeats()),
        ("EditorLoopMaker", () => PreviewLoopMaker()),
        ("SaveAs", () => ExportWindow.PrepareSaveDialog(Path.Combine(SampleFolder(), "Night Drive.flac"),
            new ExportOptions { Format = ExportFormat.Flac }, null)),
        ("Convert", () => ExportWindow.PrepareConverter(
            new[] { "Night Drive.flac", "Harbour Lights.wav", "Glass Garden.mp3", "Slow Orbit.m4a" }
                .Select(name => Path.Combine(SampleFolder(), name)).ToList(), new AppSettings())),
        ("RecordVideo", () => PreviewRecordVideo()),
        ("Record", RecordWindow.PreparePreview),
        ("Stems", () => PreviewStems()),
        ("ArtworkCover", () => PreviewArtworkCover()),
        ("VisualsLive", () => PreviewVisualsLive()),
        ("PlayerRadio", () => PreviewPlayerRadio()),
        ("RadioPlaying", () => PreviewRadioPlaying()),
        ("VideoStation", () => PreviewVideo(playing: true, Lucent.Radio.FeaturedStations.TheLot)),
        ("RadioVideo", () => PreviewRadioVideo()),
        ("RadioDesk", () => PreviewRadioDesk()),
        ("FullScreen", () => PreviewFullScreen()),
        ("SingleWindow", () => PreviewSingleWindow(Lucent.Layout.TileStyle.AsTheyAre)),
        ("SingleWindow-Centred", () => PreviewSingleWindow(Lucent.Layout.TileStyle.Centred, artwork: true)),
        ("SingleWindow-Rearranged", () => PreviewSingleWindow(Lucent.Layout.TileStyle.AsTheyAre, rearrange: true)),
        ("Tour", () => PreviewTour(0)),
        ("Tour-Sources", () => PreviewTour(1)),
        ("Tour-Windows", () => PreviewTour(2)),
        ("Tour-Visuals", () => PreviewTour(3)),
        ("Tour-Layout", () => PreviewTour(4)),
        ("Tour-Options", () => PreviewTour(5)),
    };

    /// <summary>True while the screenshots are being taken.</summary>
    public static bool IsTaking { get; private set; }

    public static int Run(string[] args)
    {
        IsTaking = true;
        if (args.Length == 0)
        {
            Console.WriteLine("Usage: Lucent --screenshots <folder> [window names...]");
            return 2;
        }

        var folder = args[0];
        var only = args.Skip(1).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Directory.CreateDirectory(folder);

        // Settings and the library go to a throwaway folder, so screenshots never touch real ones.
        Environment.SetEnvironmentVariable("LUCENT_DATA_FOLDER", Path.Combine(Path.GetTempPath(), "lucent-screenshots"));

        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        var failures = 0;
        foreach (var (name, create) in Catalog.Where(entry => only.Count == 0 || only.Contains(entry.Name)))
        {
            try
            {
                var window = create();
                window.Show();
                Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                var frame = Capture(window);
                var path = Path.Combine(folder, $"{name}.png");
                frame?.Save(path);
                Console.WriteLine($"{name}: {(frame is null ? "nothing drawn" : path)}");
                window.Close();
            }
            catch (Exception ex)
            {
                failures++;
                Console.WriteLine($"::error::{name} couldn't be drawn: {ex}");
            }
        }

        return failures == 0 ? 0 : 1;
    }

    /// <summary>The player in a skin, part way through a song in a queue of three.</summary>
    private static Window PreviewPlayer(string skin)
    {
        var player = new MainWindow();
        player.PreviewSkin(skin);
        if (PreviewClip is { } clip)
        {
            var song = ClipSong;
            player.ShowPreview(new[]
            {
                SampleTrack(song.Artist, song.Title, TimeSpan.FromSeconds(song.Seconds), 320, clip.SampleRate, 2),
                SampleTrack("Bicep", "Atlas", TimeSpan.FromSeconds(352), 1411, 44100, 2),
                SampleTrack("Massive Attack", "Teardrop", TimeSpan.FromSeconds(329), 1411, 44100, 2),
            }, TimeSpan.FromSeconds(clip.Start));
            FeedClip(player.PreviewCapture, (seconds, time) => player.PreviewStep(TimeSpan.FromSeconds(time), (float)seconds));
            return player;
        }

        player.ShowPreview(new[]
        {
            SampleTrack("Bicep", "Atlas", TimeSpan.FromSeconds(352), 1411, 44100, 2),
            SampleTrack("Massive Attack", "Teardrop", TimeSpan.FromSeconds(329), 1411, 44100, 2),
            SampleTrack("Boards of Canada", "Introit", TimeSpan.FromSeconds(102), 320, 44100, 2),
        }, TimeSpan.FromSeconds(83));
        return player;
    }

    /// <summary>The player while Lucent controls Pandora: a station's song, with its thumbs up lit.</summary>
    private static Window PreviewPandoraPlayer()
    {
        var player = new MainWindow();
        player.PreviewSkin("Lucent");
        player.ShowPreview(new[] { SampleTrack("Bicep", "Glue", TimeSpan.FromSeconds(269), 1411, 44100, 2) }, TimeSpan.FromSeconds(97));
        player.PreviewThumbs(Lucent.Streaming.SongRating.Up, "Pandora · Bicep Radio");
        return player;
    }

    /// <summary>The player drawn by Lucent Classic, the classic Winamp skin, part way through a song.</summary>
    private static Window PreviewClassicPlayer(bool shaded)
    {
        var player = (MainWindow)PreviewPlayer("Lucent");
        player.PreviewClassicSkin(TimeSpan.FromSeconds(83), shaded);
        return player;
    }

    /// <summary>The player's options panel (normally a pop-up under its button), on one of its tabs.</summary>
    private static Window PreviewSources()
    {
        var player = new MainWindow();
        player.PreviewSkin("Lucent");
        return new Window
        {
            Width = 352,
            SizeToContent = SizeToContent.Height,
            Background = Avalonia.Media.Brushes.Transparent,
            Content = player.TakeSourcesPanel(),
        };
    }

    private static Window PreviewOptions(string tab)
    {
        var player = new MainWindow();
        player.PreviewSkin("Lucent");
        var panel = player.TakeOptionsPanel(tab);
        return new Window
        {
            Width = 512,
            SizeToContent = SizeToContent.Height,
            Background = Avalonia.Media.Brushes.Transparent,
            Content = panel,
        };
    }

    /// <summary>A track as if read from a tagged file (none is needed: the screenshots play nothing).</summary>
    private static Lucent.Playlist.Track SampleTrack(string artist, string title, TimeSpan duration, int bitrate, int sampleRate, int channels)
    {
        var constructor = typeof(Lucent.Playlist.Track).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance)[0];
        return (Lucent.Playlist.Track)constructor.Invoke(new object[]
        {
            $"/Users/you/Music/{artist}/{title}.flac", title, artist, duration, bitrate, sampleRate, channels, string.Empty,
        });
    }

    private static Window PreviewPrompt()
    {
        var prompt = new PromptWindow();
        prompt.Heading.Text = "New playlist";
        prompt.Hint.Text = "Give the playlist a name.";
        prompt.OkButton.Content = "Create";
        prompt.Answer.Text = "Late night";
        return prompt;
    }

    private static VisualizerWindow PreviewVisuals(string lastVisual = "Sonic Dandelion")
    {
        var settings = new AppSettings
        {
            LastVisual = lastVisual,
            FavoriteVisuals = { "Sonic Dandelion", "Aurora", "Neural Bloom" },
            VisualLists = { ["Late night"] = new List<string> { "Sonic Dandelion", "Neural Bloom" } },
            ShowFrameRate = true,
        };
        var host = new Lucent.Mac.Visualizer.VisualizerHost(new Lucent.Audio.AudioCapture())
        {
            StartPresetName = settings.LastVisual,
        };
        var window = new VisualizerWindow();
        window.Attach(host, settings);
        window.ShowFrameRate(settings.ShowFrameRate);
        Dispatcher.UIThread.RunJobs();
        window.FrameRateText.Text = "60 fps · 1638 × 1012";
        return window;
    }

    /// <summary>
    /// The video window, empty or with a video playing: the file in LUCENT_PREVIEW_VIDEO (or the self-test's clip in
    /// tools/test-media), a second in. The video needs libVLC, so it's drawn only where libVLC is installed or shipped.
    /// </summary>
    private static Window PreviewVideo(bool playing, string? title = null)
    {
        var window = VideoWindow.Create(new AppSettings());
        if (!playing)
        {
            VideoWindow.ShowVideo(null, null);
            return window;
        }

        var path = Environment.GetEnvironmentVariable("LUCENT_PREVIEW_VIDEO")
            ?? Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "tools", "test-media", "sync-test.mp4");
        var video = new Lucent.Video.VideoStream(path);
        video.CurrentTime = TimeSpan.FromSeconds(1.5);
        video.Playing();
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (video.Frames.Count < 3 && waited.Elapsed < TimeSpan.FromSeconds(10))
        {
            Thread.Sleep(20);
        }

        video.Paused();
        VideoWindow.ShowVideo(video, title);
        window.Closed += (_, _) =>
        {
            VideoWindow.ShowVideo(null, null);
            video.Dispose();
        };
        return window;
    }

    /// <summary>The visual picker, which opens above the visuals' bar, in a window of its own so it can be drawn.</summary>
    private static Window PreviewVisualsPicker()
    {
        // The visuals load once their window is shown; then the picker moves to a window of its own.
        var visuals = PreviewVisuals("Crystal Cavern");
        visuals.Show();
        Dispatcher.UIThread.RunJobs();
        var picker = visuals.PresetPopup.Child!;
        visuals.PresetPopup.Child = null;
        visuals.Close();
        return new Window
        {
            Width = 532,
            SizeToContent = SizeToContent.Height,
            Background = Avalonia.Media.Brushes.Transparent,
            Content = picker,
        };
    }

    private static Window PreviewMessage()
    {
        var box = new MessageWindow();
        box.Heading.Text = "Lucent";
        box.Body.Text = "Lucent couldn't play this file. It may be damaged, or in a format Lucent can't read.";
        box.Buttons.Children.Add(new Button { Content = "OK", Theme = (Avalonia.Styling.ControlTheme?)box.FindResource("PickerButton") });
        return box;
    }

    /// <summary>A track with made-up tags, without a file to read them from.</summary>
    private static Track SampleTrack(string path, string title, string artist, string album, int seconds)
    {
        var constructor = typeof(Track).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single();
        return (Track)constructor.Invoke(new object?[]
        {
            path, title, artist, TimeSpan.FromSeconds(seconds), 320, 44100, 2, album,
        });
    }

    private static readonly (string Folder, string Title, string Artist, string Album, int Seconds, int DaysAgo)[] SampleSongs =
    {
        ("Music / Bicep / Isles", "Atlas", "Bicep", "Isles", 352, 2),
        ("Music / Bicep / Isles", "Apricots", "Bicep", "Isles", 246, 2),
        ("Music / Bicep / Isles", "Saku", "Bicep", "Isles", 297, 2),
        ("Music / Boards of Canada / Inferno", "Introit", "Boards of Canada", "Inferno", 102, 4),
        ("Music / Boards of Canada / Inferno", "Prophecy at 1420 MHz", "Boards of Canada", "Inferno", 296, 4),
        ("Music / Massive Attack / Mezzanine", "Angel", "Massive Attack", "Mezzanine", 378, 5),
        ("Music / Massive Attack / Mezzanine", "Teardrop", "Massive Attack", "Mezzanine", 329, 5),
        ("Music / Zero 7 / When It Falls", "Home", "Zero 7", "When It Falls", 277, 6),
        ("Music / Zero 7 / When It Falls", "Somersault", "Zero 7", "When It Falls", 417, 6),
        ("Music / Mixes", "Late night set (live)", "", "", 3725, 9),
        ("Music / Mixes", "Sunday morning", "Four Tet", "", 2411, 12),
        ("Downloads", "Warm Sound", "Zero 7", "When It Falls", 330, 20),
        ("Downloads", "Risingson", "Massive Attack", "Mezzanine", 327, 21),
    };

    /// <summary>Made-up genre, year, BPM and key for the sample songs, by album (or title, for those with none).</summary>
    private static TrackTagValues SampleTags(string album, string title) => (album.Length > 0 ? album : title) switch
    {
        "Isles" => new TrackTagValues { Genre = "Electronic", Year = 2021, Bpm = 124, Key = "8A" },
        "Inferno" => new TrackTagValues { Genre = "IDM", Year = 2026, Bpm = 92, Key = "11B" },
        "Mezzanine" => new TrackTagValues { Genre = "Trip hop", Year = 1998, Bpm = 77, Key = "4A" },
        "When It Falls" => new TrackTagValues { Genre = "Downtempo", Year = 2004, Bpm = 96, Key = "7B" },
        "Sunday morning" => new TrackTagValues { Genre = "Electronic", Year = 2024 },
        _ => TrackTagValues.None,
    };

    /// <summary>Made-up track numbers for the sample songs, so albums list in their own order.</summary>
    private static uint SampleTrackNumber(string title) => title switch
    {
        "Atlas" => 1,
        "Apricots" => 3,
        "Saku" => 4,
        "Introit" => 1,
        "Prophecy at 1420 MHz" => 2,
        "Angel" => 1,
        "Risingson" => 2,
        "Teardrop" => 3,
        "Warm Sound" => 1,
        "Home" => 2,
        "Somersault" => 3,
        _ => 1,
    };

    private static Window PreviewLibrary(bool columns = false, LibraryGrouping? grouping = null)
    {
        var root = Path.Combine(Path.GetTempPath(), "lucent-screenshots", "Music");
        var items = SampleSongs.Select(song =>
        {
            var directory = Path.Combine(root, song.Folder.Replace(" / ", "/"));
            var path = Path.Combine(directory, song.Title + ".flac");
            var item = new LibraryItem(path, song.Folder, directory, DateTime.Today.AddDays(-song.DaysAgo).AddHours(song.Seconds % 13));
            var tags = SampleTags(song.Album, song.Title) with { TrackNumber = SampleTrackNumber(song.Title) };
            item.ApplyTags(SampleTrack(path, song.Title, song.Artist, song.Album, song.Seconds).WithTags(tags));
            return item;
        }).ToList();

        var settings = new AppSettings
        {
            LibraryFolders = { root },
            CollapsedLibraryFolders = { "Downloads" },
            LibraryGrouping = grouping ?? LibraryGrouping.Folders,
        };
        if (columns)
        {
            // Wide enough for the title beside the genre, year, BPM and key, sorted by BPM.
            settings.LibraryColumnsShown = new List<LibraryColumn> { LibraryColumn.Genre, LibraryColumn.Year, LibraryColumn.Bpm, LibraryColumn.Key };
            settings.LibrarySortColumn = LibraryColumn.Bpm;
            settings.GroupLibraryByFolder = false;
        }
        var library = new MusicLibrary();
        var window = new LibraryWindow();
        window.Attach(library, settings);
        PreviewCovers(SampleSongs.Zip(items, (song, item) => (item.Path, song)));
        library.ShowPreview(settings.LibraryFolders, items);
        window.LibraryView.SelectedItem = items[1];
        if (columns)
        {
            window.Width = 380 + LibraryColumns.ShownWidth;
        }

        return window;
    }

    /// <summary>The duplicates window, with a few songs in the library twice in different formats.</summary>
    private static Window PreviewDuplicates()
    {
        var root = Path.Combine(Path.GetTempPath(), "lucent-screenshots", "Music");
        var copies = new (string Folder, string Song, string Extension, int Seconds, int Bitrate, int DaysAgo)[]
        {
            ("Bicep/Isles", "Atlas", ".flac", 352, 1011, 30),
            ("Downloads", "Atlas", ".mp3", 353, 320, 2),
            ("Massive Attack/Mezzanine", "Teardrop", ".mp3", 329, 256, 90),
            ("Old iTunes/Massive Attack", "Teardrop", ".m4a", 328, 256, 400),
            ("Old iTunes/Massive Attack", "Teardrop (1)", ".m4a", 328, 128, 400),
            ("Zero 7/When It Falls", "Home", ".flac", 277, 948, 10),
            ("Downloads", "Home", ".wav", 277, 1411, 1),
        };
        var items = copies.Select(copy =>
        {
            var song = SampleSongs.First(sample => copy.Song.StartsWith(sample.Title, StringComparison.Ordinal));
            var directory = Path.Combine(root, copy.Folder);
            var path = Path.Combine(directory, copy.Song + copy.Extension);
            var item = new LibraryItem(path, copy.Folder, directory, DateTime.Today.AddDays(-copy.DaysAgo));
            var constructor = typeof(Track).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single();
            var track = (Track)constructor.Invoke(new object?[]
            {
                path, song.Title, song.Artist, TimeSpan.FromSeconds(copy.Seconds), copy.Bitrate, 44100, 2, song.Album,
            });
            item.ApplyTags(track.WithTags(SampleTags(song.Album, song.Title)));
            return item;
        }).ToList();

        var settings = new AppSettings { LibraryFolders = { root } };
        var library = new MusicLibrary();
        library.ShowPreview(settings.LibraryFolders, items);
        var window = new DuplicatesWindow();
        window.Prepare(library, settings, null);
        return window;
    }

    /// <summary>
    /// Covers for the sample songs' rows, one per album (LUCENT_PREVIEW_COVERS' "Album.png" when there is one), as if
    /// read from the files. Songs with no album have none, so the rows show both.
    /// </summary>
    private static void PreviewCovers(IEnumerable<(string Path, (string Folder, string Title, string Artist, string Album, int Seconds, int DaysAgo) Song)> rows)
    {
        var colors = new[]
        {
            (new SKColor(0x1E, 0x2A, 0x5E), new SKColor(0xF2, 0x5C, 0x4B)),
            (new SKColor(0x0F, 0x3D, 0x3E), new SKColor(0xE8, 0xC5, 0x47)),
            (new SKColor(0x3B, 0x1F, 0x4F), new SKColor(0x4F, 0xC3, 0xF7)),
            (new SKColor(0x2B, 0x2B, 0x2B), new SKColor(0xD9, 0x4F, 0x8C)),
            (new SKColor(0x12, 0x30, 0x22), new SKColor(0x9C, 0xE0, 0x6B)),
        };
        var albums = rows.Select(row => row.Song.Album).Where(album => album.Length > 0).Distinct().ToList();
        foreach (var (path, song) in rows.Where(row => row.Song.Album.Length > 0))
        {
            var (from, to) = colors[albums.IndexOf(song.Album) % colors.Length];
            var data = PreviewCover(song.Album) ?? TrackInfoPreviews.Cover(240, from, to, song.Artist.ToUpperInvariant());
            if (CoverArt.Decode(data, 96)?.Image is { } cover)
            {
                Thumbnails.Preview(path, cover);
            }
        }
    }

    private static byte[]? PreviewCover(string name)
    {
        if (Environment.GetEnvironmentVariable("LUCENT_PREVIEW_COVERS") is not { Length: > 0 } folder)
        {
            return null;
        }

        return new[] { ".png", ".jpg", ".jpeg" }.Select(extension => Path.Combine(folder, name + extension))
            .Where(File.Exists).Select(File.ReadAllBytes).FirstOrDefault();
    }

    private static Window PreviewQueue()
    {
        // One from each album before the second from any, so the queue shows every cover.
        var songs = new[] { "Atlas", "Teardrop", "Introit", "Home", "Apricots", "Angel" }
            .Select(title => SampleSongs.First(song => song.Title == title)).ToList();
        if (PreviewClip is not null)
        {
            var song = ClipSong;
            songs.Insert(0, ("Music / Kepler North / Pseudo Profound", song.Title, song.Artist, song.Album, song.Seconds, 1));
            songs.RemoveAt(songs.Count - 1);
        }

        var tracks = songs.Select(song => SampleTrack(song.Title + ".flac", song.Title, song.Artist, song.Album, song.Seconds)).ToList();
        PreviewCovers(songs.Zip(tracks, (song, track) => (track.Path, song)));
        var entries = new ObservableCollection<PlaylistEntry>(tracks.Select(track => new PlaylistEntry(track)));
        entries[0].IsCurrent = true;
        var queue = new QueueWindow();
        queue.PlaylistView.ItemsSource = entries;
        queue.EmptyPlaylistHint.IsVisible = false;
        queue.QueueCount.Text = $"{entries.Count} tracks";
        return queue;
    }

    /// <summary>Spotify's playlist in place of the queue, each song with its cover, as Spotify's own list shows them.</summary>
    private static Window PreviewSpotifyQueue()
    {
        var songs = SampleSongs.Where(song => song.Album.Length > 0).ToList();
        var tracks = songs.Select((song, i) => new Lucent.Streaming.RemoteTrack($"preview{i}", song.Title, song.Artist,
            song.Album, TimeSpan.FromSeconds(song.Seconds), ThumbnailUrl: $"https://i.scdn.co/image/preview-{song.Album}")).ToList();
        PreviewCovers(songs.Zip(tracks, (song, track) => (track.ThumbnailUrl!, song)));
        var queue = new QueueWindow();
        queue.ShowRemoteList("Spotify", new Lucent.Streaming.RemoteList("spotify:playlist:preview", "Late night", tracks),
            tracks[1]);
        return queue;
    }

    /// <summary>A Spotify playlist opened in the library, with its #, album, year and date added columns, newest first.</summary>
    private static Window PreviewSpotifyPlaylist()
    {
        var songs = SampleSongs.Where(song => song.Album.Length > 0).ToList();
        var tracks = songs.Select((song, i) => new Lucent.Streaming.RemoteTrack($"preview{i}", song.Title, song.Artist,
            song.Album, TimeSpan.FromSeconds(song.Seconds), ThumbnailUrl: $"https://i.scdn.co/image/preview-{song.Album}",
            AddedAt: DateTime.Today.AddDays(-song.DaysAgo * 9 - i).ToUniversalTime())
        {
            Year = SampleTags(song.Album, song.Title).Year,
        }).ToList();
        PreviewCovers(songs.Zip(tracks, (song, track) => (track.ThumbnailUrl!, song)));
        var settings = new AppSettings
        {
            PlaylistColumnsShown = new List<PlaylistColumn> { PlaylistColumn.Order, PlaylistColumn.Album, PlaylistColumn.Year, PlaylistColumn.Added },
            PlaylistSortColumn = PlaylistColumn.Added,
            PlaylistSortDescending = true,
        };
        var window = new LibraryWindow();
        window.Attach(new MusicLibrary(), settings);
        window.ShowPlaylistPreview(Lucent.Streaming.RemoteApp.Spotify,
            new Lucent.Streaming.RemotePlaylist("spotify:playlist:preview", "Currently Jamming", tracks.Count),
            new Lucent.Streaming.RemoteList("spotify:playlist:preview", "Currently Jamming", tracks));
        window.Width = 760;
        return window;
    }

    /// <summary>The queue in Lucent Classic's playlist frame, two songs selected, part way through the second.</summary>
    private static Window PreviewClassicQueue()
    {
        var queue = (QueueWindow)PreviewQueue();
        queue.Width = 550;
        queue.Height = 348;
        queue.SetClassicSkin(Lucent.ClassicSkins.ClassicSkinLibrary.Default, 2);
        queue.Opened += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            var entries = queue.PlaylistView.Items.OfType<PlaylistEntry>().ToList();
            queue.PlaylistView.SelectedItems?.Add(entries[3]);
            queue.PlaylistView.SelectedItems?.Add(entries[4]);
            queue.ShowClassicState(Lucent.ClassicSkins.ClassicPlayState.Playing, TimeSpan.FromSeconds(83),
                entries[1].Track.Duration, showRemaining: false);
        });
        return queue;
    }

    /// <summary>The equalizer in Lucent Classic, set to the Rock preset with the preamp down a little.</summary>
    private static Window PreviewClassicEqualizer()
    {
        var player = new Lucent.Mac.Audio.AudioPlayer();
        var settings = new AppSettings();
        settings.Equalizer.BandCount = Lucent.Audio.EqualizerBands.Classic.Count;
        settings.Equalizer.PresetName = "Rock";
        settings.Equalizer.Gains = Lucent.Audio.EqualizerPresets.Find("Rock")!.Curve
            .Sample(Lucent.Audio.EqualizerBands.Classic).ToList();
        settings.Equalizer.PreampDb = -2;
        EqualizerWindow.ClassicSkin = (Lucent.ClassicSkins.ClassicSkinLibrary.Default, 2);
        try
        {
            return EqualizerWindow.Create(player, settings);
        }
        finally
        {
            EqualizerWindow.ClassicSkin = null;
        }
    }

    /// <param name="fitWidth">The player's width, to fit under it as it docks.</param>
    private static Window PreviewEqualizer(double? fitWidth = null)
    {
        var player = new Lucent.Mac.Audio.AudioPlayer();
        var settings = new AppSettings();
        settings.Equalizer.BandCount = 16;
        settings.Equalizer.PresetName = "Rock";
        settings.Equalizer.Gains = Lucent.Audio.EqualizerPresets.Find("Rock")!.Curve
            .Sample(Lucent.Audio.EqualizerBands.ForCount(16)).ToList();
        settings.Equalizer.PreampDb = -2;
        player.Equalizer.Apply(settings.Equalizer);
        var window = EqualizerWindow.Create(player, settings, fitWidth);
        if (PreviewClip is not null)
        {
            window.Spectrum.AdvancedByHand = true;
            FeedClip(player.Capture, (seconds, _) => window.Spectrum.Advance((float)seconds));
            return window;
        }

        window.Opened += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            window.UpdateLayout();
            AnalyzerSampleMusic.Play(player.Capture, 1.5, seconds => window.Spectrum.Advance((float)seconds));
        });
        return window;
    }

    private static Window PreviewAnalyzer()
    {
        var player = new Lucent.Mac.Audio.AudioPlayer();
        var window = AnalyzerWindow.Create(player, new AppSettings());
        if (PreviewClip is not null)
        {
            window.Picture.AdvancedByHand = true;
            FeedClip(player.Capture, (seconds, _) => window.Picture.Advance(seconds));
            return window;
        }

        window.Opened += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            window.UpdateLayout();
            AnalyzerSampleMusic.Play(player.Capture, 11, seconds => window.Picture.Advance(seconds));
        });
        return window;
    }

    /// <summary>The stems window, with four made-up stems of different loudness and shape.</summary>
    private static Window PreviewStems()
    {
        const int rate = 44100;
        var frames = rate * 20;
        AudioBuffer Stem(Func<double, double> wave) => new(Enumerable.Range(0, 2).Select(_ =>
            Enumerable.Range(0, frames).Select(i => (float)wave(i / (double)rate)).ToArray()).ToArray(), rate);
        var stems = new StemSet(new[] { "drums", "bass", "other", "vocals" }, new[]
        {
            Stem(t => 0.9 * Math.Exp(-12 * (t % 0.5)) * Math.Sin(2 * Math.PI * 60 * t)),
            Stem(t => 0.4 * Math.Sin(2 * Math.PI * 55 * t) * (0.6 + 0.4 * Math.Sin(2 * Math.PI * 0.25 * t))),
            Stem(t => 0.3 * Math.Sin(2 * Math.PI * 330 * t) * (0.5 + 0.5 * Math.Sin(2 * Math.PI * 0.1 * t))),
            Stem(t => t % 4 < 3 ? 0.6 * Math.Sin(2 * Math.PI * 440 * t) * Math.Sin(Math.PI * (t % 4) / 3) : 0),
        });
        var window = new StemsWindow(stems, "Night Drive", "Split on the graphics card.", _ => Task.CompletedTask, () => Task.CompletedTask);
        window.PreviewMuted(0);
        window.ShowSaved("Night Drive stems/Night Drive (Vocals).flac");
        return window;
    }

    private static Window PreviewRadio(bool genre)
    {
        var settings = new AppSettings { RadioSection = Lucent.Radio.RadioGuide.Featured };
        var featured = Lucent.Radio.FeaturedStations.Stations;
        Lucent.Radio.RadioGuide.SetFavorite(settings, featured[0], true);
        Lucent.Radio.RadioGuide.SetFavorite(settings, featured[2], true);
        Lucent.Radio.RadioGuide.Remember(settings, featured[0]);
        var window = new RadioWindow(new MainWindow(), settings);
        if (genre)
        {
            var stations = new (string Name, string Tags, string Country, int Kbps)[]
            {
                ("Deep House Lounge", "deep house,house,lounge", "Netherlands", 192),
                ("Ibiza Global Radio", "house,electronic,balearic", "Spain", 128),
                ("Frisky Radio", "progressive house,trance,electronic", "United States", 128),
                ("Chicago House Radio", "house,chicago house", "United States", 320),
                ("Soulful House FM", "house,soulful,soul", "United Kingdom", 256),
                ("Tech House Radio", "tech house,house,techno", "Germany", 128),
            }.Select((station, i) => new Lucent.Radio.RadioStation
            {
                Id = $"preview-{i}",
                Name = station.Name,
                StreamUrl = "https://example.com/stream",
                Tags = station.Tags.Split(',').ToList(),
                Country = station.Country,
                Bitrate = station.Kbps,
                Codec = "MP3",
                Votes = 900 - i * 120,
            }).ToList();
            window.PreviewDirectory("House", stations);
        }

        return window;
    }

    private static Window PreviewStores(bool signedIn, bool syncing = false, bool firstSync = false)
    {
        var settings = new AppSettings
        {
            BandcampImport = true,
            BeatportImport = !signedIn,
            DownloadsWatchFolder = "/Users/sam/Downloads",
            StoreMusicFolder = "/Users/sam/Music",
            BandcampUsername = signedIn ? "nightdrive" : null,
            BandcampSync = syncing,
            BandcampFormat = "flac",
        };
        Lucent.Mac.Stores.BandcampSignIn.UseForPreview(signedIn ? "identity=preview" : null);

        var service = new Lucent.Mac.Stores.StoreService(settings, _ => { });
        var window = new StoreWindow(service, settings);
        if (syncing)
        {
            service.PreviewSync(new Lucent.Stores.BandcampSyncProgress(3, 12, "Kiasmos - Blurred EP", 0.4));
        }
        else if (firstSync)
        {
            service.PreviewStatus("12 purchases aren't in your library yet.");
            window.PreviewFirstSync(Enumerable.Range(1, 12)
                .Select(i => new Lucent.Stores.BandcampPurchase($"{i}", "Artist", $"Release {i}", "https://bandcamp.com/download", false))
                .ToList());
        }
        else
        {
            service.PreviewStatus("Added Burial - Antidawn to your library.");
        }

        return window;
    }

    private static Window PreviewImport(bool done)
    {
        var window = new ImportWindow(new MainWindow(), new AppSettings { PlexClientId = "preview" });
        if (done)
        {
            window.PreviewResult(new Lucent.Import.LibraryImportResult
            {
                Source = Lucent.Import.ImportSource.AppleMusic,
                Songs = 2140,
                Found = 2093,
                StatsUpdated = 1876,
                Playlists = new[] { "Road trip", "Late nights", "Gym" },
                Missing = Enumerable.Range(1, 47).Select(i => $"Artist – Song {i}").ToList(),
                FolderToLink = "/Users/sam/Music/iTunes/iTunes Media/Music",
                FolderToLinkSongs = 312,
            }, newFavorites: 58);
        }

        return window;
    }

    /// <summary>The Record video window for a song partway through, starting on Crystal Cavern.</summary>
    private static Window PreviewRecordVideo()
    {
        var presets = new Lucent.Mac.Visuals.MetalShaderFiles().LoadPresets();
        var start = presets.ToList().FindIndex(preset => preset.Name == "Crystal Cavern");
        var template = new VideoRecordingOptions
        {
            TrackPath = Path.Combine(SampleFolder(), "Night Drive.flac"),
            OutputPath = string.Empty,
            Presets = presets,
            PresetIndex = Math.Max(0, start),
        };
        return VideoExportWindow.Prepare(template, "Aurora Fields · Night Drive", TimeSpan.FromSeconds(245), TimeSpan.FromSeconds(72));
    }

    /// <summary>A folder for the sample files the editor and converter show.</summary>
    private static string SampleFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "lucent-screenshots", "Music");
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>
    /// The audio editor with a generated song loaded, a few markers, a split and a selection.
    /// </summary>
    private static Window PreviewEditor(EditorView view)
    {
        var editor = OpenPreviewEditor();
        editor.ShowPreviewEdits(view);
        Dispatcher.UIThread.RunJobs();
        return editor;
    }

    /// <summary>The audio editor with Beats on: the bars drawn over the waveform, and a four-bar loop selected.</summary>
    private static Window PreviewEditorBeats()
    {
        var editor = OpenPreviewEditor();
        editor.ShowPreviewLoop();
        Dispatcher.UIThread.RunJobs();
        return editor;
    }

    /// <summary>The loop maker (normally a pop-up under its button), with the best four-bar loops found.</summary>
    private static Window PreviewLoopMaker()
    {
        var editor = OpenPreviewEditor();
        editor.ShowPreviewLoop();
        var card = editor.TakeLoopMakerCard();
        editor.Close();
        return new Window
        {
            Width = 440,
            SizeToContent = SizeToContent.Height,
            Background = Avalonia.Media.Brushes.Transparent,
            Content = card,
        };
    }

    /// <summary>
    /// The editor with a video open: the file in LUCENT_PREVIEW_VIDEO (or the self-test's clip in tools/test-media),
    /// with a few markers and a selection, and its picture shown above the waveform where libVLC is installed or shipped.
    /// </summary>
    private static Window PreviewEditorVideo()
    {
        var path = Environment.GetEnvironmentVariable("LUCENT_PREVIEW_VIDEO")
            ?? Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "tools", "test-media", "sync-test.mp4");
        var editor = OpenPreviewEditor(path);
        editor.ShowPreviewVideoEdits();
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (!editor.HasVideoPicture && waited.Elapsed < TimeSpan.FromSeconds(10))
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(30);
        }

        Dispatcher.UIThread.RunJobs();
        return editor;
    }

    private static EditorWindow OpenPreviewEditor(string? path = null)
    {
        path ??= Path.Combine(SampleFolder(), "Night Drive.wav");
        if (!File.Exists(path))
        {
            WriteSampleSong(path);
        }

        // Core Audio isn't there off the Mac; NAudio reads the WAV just as well.
        var decoder = AudioReaderFactory.OpenWithSystemDecoder;
        AudioReaderFactory.OpenWithSystemDecoder = file =>
            file.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? new WaveFileReader(file) : decoder!(file);

        var editor = new EditorWindow(path, new AudioPlayer());
        editor.Show();
        var waited = System.Diagnostics.Stopwatch.StartNew();
        do
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
        while ((!editor.Loading.IsCompleted || editor.IsBusy) && waited.Elapsed < TimeSpan.FromSeconds(30));

        AudioReaderFactory.OpenWithSystemDecoder = decoder;
        return editor;
    }

    /// <summary>The editor's effects menu, which opens above its Effects button, in a window of its own so it can be drawn.</summary>
    private static Window PreviewEditorEffects()
    {
        var editor = (EditorWindow)PreviewEditor(EditorView.Waveform);
        var card = editor.PreviewEffects(string.Empty);
        editor.Close();
        return new Window
        {
            Width = 632,
            SizeToContent = SizeToContent.Height,
            Background = Avalonia.Media.Brushes.Transparent,
            Content = card,
        };
    }

    /// <summary>
    /// Writes 40 seconds of something song-like: a chord progression with a melody, a kick and hi-hats,
    /// a quiet intro and a louder chorus, so the waveform and spectrogram have shape.
    /// </summary>
    private static void WriteSampleSong(string path)
    {
        const int rate = 44100;
        const double seconds = 40;
        var frames = (int)(rate * seconds);
        var random = new Random(7);
        var chords = new[] { new[] { 220.0, 261.6, 329.6 }, new[] { 174.6, 220.0, 261.6 }, new[] { 196.0, 246.9, 293.7 }, new[] { 164.8, 207.7, 246.9 } };
        var melody = new[] { 659.3, 587.3, 523.3, 587.3, 659.3, 784.0, 659.3, 523.3 };
        const double beat = 0.5;
        var samples = new float[frames * 2];
        for (var i = 0; i < frames; i++)
        {
            var t = i / (double)rate;
            var section = t < 3 ? t / 3 * 0.4 : t < 18 ? 0.55 : t < 25 ? 0.7 : 1.0;
            var fadeOut = t > seconds - 3 ? (seconds - t) / 3 : 1;
            var chord = chords[(int)(t / 2) % chords.Length];
            double pad = 0;
            foreach (var f in chord)
            {
                pad += Math.Sin(2 * Math.PI * f * t) + 0.3 * Math.Sin(4 * Math.PI * f * t);
            }

            var noteTime = t % beat;
            var note = melody[(int)(t / beat) % melody.Length];
            var lead = t > 8 ? Math.Sin(2 * Math.PI * note * t) * Math.Exp(-noteTime * 5) : 0;
            var kickTime = t % (beat * 2);
            var kick = t > 3 ? Math.Sin(2 * Math.PI * (50 + 90 * Math.Exp(-kickTime * 30)) * kickTime) * Math.Exp(-kickTime * 9) : 0;
            var hatTime = (t + beat / 2) % beat;
            var hat = t > 12 ? (random.NextDouble() * 2 - 1) * Math.Exp(-hatTime * 60) * 0.5 : 0;
            var mix = (pad * 0.07 + lead * 0.22 + kick * 0.55 + hat * 0.25) * section * fadeOut;
            samples[i * 2] = (float)(mix + lead * 0.05 * section);
            samples[i * 2 + 1] = (float)(mix - lead * 0.05 * section + hat * 0.04);
        }

        using var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(rate, 2));
        writer.WriteSamples(samples, 0, samples.Length);
    }
}
