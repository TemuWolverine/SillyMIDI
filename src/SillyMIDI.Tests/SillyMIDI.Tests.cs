using System.Text.Json;
using SillyMIDI.Configuration;
using SillyMIDI.Platform;
using SillyMIDI.MusicAssistant;
using SillyMIDI.MusicAssistant.Events;
using SillyMIDI.MusicAssistant.Messages;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Auth;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.MusicAssistant.Responses;
using SillyMIDI.Services;
using SillyMIDI.ViewModels;
using SkiaSharp;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class AppConfigStoreTests
{
    [Fact]
    public async Task LoadAsync_ReturnsDefaults_WhenFileDoesNotExist()
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}", "config.json");
        var store = new AppConfigStore(tempPath);

        var config = await store.LoadAsync();

        Assert.Null(config.ServerUrl);
        Assert.Null(config.AuthToken);
        Assert.Equal(AppThemeMode.System, config.ThemeMode);
        Assert.True(config.DynamicColorEnabled);
        Assert.True(config.AutoCheckForUpdates);
    }

    [Fact]
    public async Task LoadAsync_DefaultsAutoCheckForUpdatesToTrue_WhenOmittedInJson()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            Directory.CreateDirectory(tempDir);
            await File.WriteAllTextAsync(tempPath, """{"themeMode":"Dark","dynamicColorEnabled":false}""");
            var store = new AppConfigStore(tempPath);

            var loaded = await store.LoadAsync();

            Assert.Equal(AppThemeMode.Dark, loaded.ThemeMode);
            Assert.False(loaded.DynamicColorEnabled);
            Assert.True(loaded.AutoCheckForUpdates);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task SaveAndLoadAsync_RoundTripsWithoutPasswordField()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            var store = new AppConfigStore(tempPath);
            var original = new AppConfig
            {
                ServerUrl = "10.0.1.99:8095",
                AuthToken = "tok-example-123",
                LastSelectedPlayerId = "player-1",
                ThemeMode = AppThemeMode.Dark,
                DynamicColorEnabled = false,
                AutoCheckForUpdates = false
            };

            await store.SaveAsync(original);
            var rawJson = await File.ReadAllTextAsync(tempPath);
            var loaded = await store.LoadAsync();

            Assert.DoesNotContain("password", rawJson, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("10.0.1.99:8095", loaded.ServerUrl);
            Assert.Equal("tok-example-123", loaded.AuthToken);
            Assert.Equal("player-1", loaded.LastSelectedPlayerId);
            Assert.Equal(AppThemeMode.Dark, loaded.ThemeMode);
            Assert.False(loaded.DynamicColorEnabled);
            Assert.False(loaded.AutoCheckForUpdates);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}

public sealed class ImageUrlHelperTests
{
    [Theory]
    [InlineData("10.0.1.20:8095", "10.0.1.20:8095")]
    [InlineData("http://10.0.1.20:8095/", "10.0.1.20:8095")]
    [InlineData("ws://music.local:8095/ws", "music.local:8095")]
    [InlineData("https://music.example.com", "music.example.com:443")]
    public void NormalizeHost_NormalizesFormats(string input, string expected)
    {
        Assert.Equal(expected, ImageUrlHelper.NormalizeHost(input));
    }

    [Fact]
    public void ResolveImage_UsesRemoteUrl_WhenRemotelyAccessible()
    {
        var image = new Image
        {
            Path = "https://cdn.example.com/art.jpg",
            Provider = "spotify",
            RemotelyAccessible = true
        };

        Assert.Equal("https://cdn.example.com/art.jpg", ImageUrlHelper.ResolveImage(image, "10.0.1.20:8095", 256));
    }

    [Fact]
    public void ResolveImage_PrefersProxyId_WhenPresent()
    {
        var image = new Image
        {
            Path = "/library/metadata/32028/thumb/1761398041",
            Provider = "plex--eShtiaj3",
            ProxyId = "abc123def",
            RemotelyAccessible = false
        };

        var url = ImageUrlHelper.ResolveImage(image, "http://10.0.1.20:8095", 256);
        Assert.Equal("http://10.0.1.20:8095/imageproxy/abc123def?size=256", url);
    }

    [Fact]
    public void ResolveImage_UsesProxyUrl_WhenLocal()
    {
        var image = new Image
        {
            Path = "/music/album/cover.jpg",
            Provider = "filesystem_local",
            RemotelyAccessible = false
        };

        var url = ImageUrlHelper.ResolveImage(image, "http://10.0.1.20:8095", 256);
        Assert.Equal("http://10.0.1.20:8095/imageproxy?path=%2Fmusic%2Falbum%2Fcover.jpg&provider=filesystem_local&size=256", url);
    }

    [Fact]
    public void ResolveCurrentMediaImageUrl_HandlesRelativeAndAbsolute()
    {
        var rel = new CurrentMedia { ImageUrl = "/imageproxy?path=abc&provider=local" };
        Assert.Equal("http://10.0.1.20:8095/imageproxy?path=abc&provider=local", ImageUrlHelper.ResolveCurrentMediaImageUrl(rel, "10.0.1.20:8095"));

        var abs = new CurrentMedia { ImageUrl = "https://example.com/cover.png" };
        Assert.Equal("https://example.com/cover.png", ImageUrlHelper.ResolveCurrentMediaImageUrl(abs, "10.0.1.20:8095"));
    }

    [Theory]
    [InlineData(-10, 0)]
    [InlineData(0, 0)]
    [InlineData(1, 80)]
    [InlineData(80, 80)]
    [InlineData(128, 160)]
    [InlineData(160, 160)]
    [InlineData(240, 256)]
    [InlineData(256, 256)]
    [InlineData(260, 512)]
    [InlineData(300, 512)]
    [InlineData(400, 512)]
    [InlineData(512, 512)]
    [InlineData(600, 1024)]
    [InlineData(1024, 1024)]
    [InlineData(2048, 1024)]
    public void NormalizeSize_MapsToSupportedApiSizes(int input, int expected)
    {
        Assert.Equal(expected, ImageUrlHelper.NormalizeSize(input));
        Assert.Contains(expected, ImageUrlHelper.SupportedSizes);
    }

    [Fact]
    public void ResolveImage_NormalizesNonStandardAndOriginalSizes()
    {
        var withProxyId = new Image
        {
            Path = "/library/metadata/1/thumb",
            Provider = "plex",
            ProxyId = "abc123def",
            RemotelyAccessible = false
        };
        Assert.Equal("http://10.0.1.20:8095/imageproxy/abc123def?size=512", ImageUrlHelper.ResolveImage(withProxyId, "http://10.0.1.20:8095", 300));
        Assert.Equal("http://10.0.1.20:8095/imageproxy/abc123def?size=0", ImageUrlHelper.ResolveImage(withProxyId, "http://10.0.1.20:8095", 0));

        var local = new Image
        {
            Path = "/music/album/cover.jpg",
            Provider = "filesystem_local",
            RemotelyAccessible = false
        };
        Assert.Equal("http://10.0.1.20:8095/imageproxy?path=%2Fmusic%2Falbum%2Fcover.jpg&provider=filesystem_local&size=512", ImageUrlHelper.ResolveImage(local, "http://10.0.1.20:8095", 300));
        Assert.Equal("http://10.0.1.20:8095/imageproxy?path=%2Fmusic%2Falbum%2Fcover.jpg&provider=filesystem_local&size=0", ImageUrlHelper.ResolveImage(local, "http://10.0.1.20:8095", 0));
    }

    [Fact]
    public void ResolveCurrentMediaImageUrl_NormalizesProxySizeQueryOnlyWhenPresent()
    {
        var relWithBadSize = new CurrentMedia { ImageUrl = "/imageproxy?path=abc&provider=local&size=300" };
        Assert.Equal("http://10.0.1.20:8095/imageproxy?path=abc&provider=local&size=512", ImageUrlHelper.ResolveCurrentMediaImageUrl(relWithBadSize, "10.0.1.20:8095"));

        var absWithBadSize = new CurrentMedia { ImageUrl = "http://10.0.1.20:8095/imageproxy/abc123def?size=128" };
        Assert.Equal("http://10.0.1.20:8095/imageproxy/abc123def?size=160", ImageUrlHelper.ResolveCurrentMediaImageUrl(absWithBadSize, "10.0.1.20:8095"));

        var externalWithSize = new CurrentMedia { ImageUrl = "https://example.com/cover.png?size=300" };
        Assert.Equal("https://example.com/cover.png?size=300", ImageUrlHelper.ResolveCurrentMediaImageUrl(externalWithSize, "10.0.1.20:8095"));
    }
}

public sealed class DynamicColorServiceTests
{
    private static byte[] CreateSolidPng(byte r, byte g, byte b)
    {
        using var bitmap = new SKBitmap(32, 32);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(new SKColor(r, g, b));
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Fact]
    public void ExtractSeedColor_DetectsVibrantColor_AndRejectsGrayscale()
    {
        var vibrant = CreateSolidPng(220, 48, 82);
        var seed = DynamicColorService.ExtractSeedColor(vibrant);
        Assert.NotNull(seed);
        Assert.True(seed.Value.R > seed.Value.G);

        var gray = CreateSolidPng(120, 120, 120);
        Assert.Null(DynamicColorService.ExtractSeedColor(gray));
    }

    [Theory]
    [InlineData(220, 48, 82)]
    [InlineData(30, 144, 255)]
    [InlineData(46, 204, 113)]
    [InlineData(245, 196, 48)]
    public void GeneratePalette_MaintainsWcagContrastForKeyRoles(byte r, byte g, byte b)
    {
        var palette = DynamicColorService.GeneratePalette(Avalonia.Media.Color.FromRgb(r, g, b));

        Assert.True(DynamicColorService.ContrastRatio(palette.DarkColors["OnPrimaryColor"], palette.DarkColors["PrimaryColor"]) >= 4.5);
        Assert.True(DynamicColorService.ContrastRatio(palette.DarkColors["OnPrimaryContainerColor"], palette.DarkColors["PrimaryContainerColor"]) >= 4.5);
        Assert.True(DynamicColorService.ContrastRatio(palette.LightColors["OnPrimaryColor"], palette.LightColors["PrimaryColor"]) >= 4.5);
        Assert.True(DynamicColorService.ContrastRatio(palette.LightColors["OnPrimaryContainerColor"], palette.LightColors["PrimaryContainerColor"]) >= 4.5);
    }
}

public sealed class ViewModelTests
{
    internal sealed class FakeMusicAssistantService : IMusicAssistantService
    {
        public bool IsConnected { get; set; }
        public string? CurrentServerUrl { get; set; } = "10.0.1.20:8095";
        public string? CurrentUserName { get; set; } = "tester";
        public bool PlayPauseCalled { get; private set; }
        public RepeatMode? LastRepeatMode { get; private set; }

        public event Action<Player>? PlayerUpdated;
        public event Action<string>? PlayerRemoved;
        public event Action<PlayerQueue>? QueueUpdated;
        public event Action<QueueTimeUpdatedEvent>? QueueTimeUpdated;

        public Task<AuthResult> LoginWithCredentialsAsync(string serverUrl, string username, string password, CancellationToken cancellationToken = default)
            => Task.FromResult(username == "ok"
                ? new AuthResult(true, Token: "token-xyz")
                : new AuthResult(false, ErrorMessage: "Invalid credentials"));

        public Task<AuthResult> ConnectWithTokenAsync(string serverUrl, string token, CancellationToken cancellationToken = default)
            => Task.FromResult(new AuthResult(true, Token: token));

        public Task DisconnectAsync() => Task.CompletedTask;

        public IReadOnlyList<Player> PlayersToReturn { get; set; } =
        [
            new Player { PlayerId = "p1", DisplayName = "Living Room", Available = true, Powered = true, PlaybackState = PlaybackState.Paused, VolumeLevel = 42 }
        ];

        public Task<IReadOnlyList<Player>> GetPlayersAsync()
            => Task.FromResult(PlayersToReturn);

        public PlayerQueue ActiveQueueToReturn { get; set; } = new PlayerQueue { QueueId = "q1", ShuffleEnabled = false, RepeatMode = RepeatMode.Off };
        public Task<PlayerQueue?> GetActiveQueueAsync(string playerId)
            => Task.FromResult<PlayerQueue?>(ActiveQueueToReturn);

        public Task PlayMediaAsync(string queueId, MediaItemBase item, PlayMode mode = PlayMode.Play, bool radioMode = false) => Task.CompletedTask;
        public Task PlayPauseAsync(string playerId) { PlayPauseCalled = true; return Task.CompletedTask; }
        public Task NextAsync(string playerId) => Task.CompletedTask;
        public Task PreviousAsync(string playerId) => Task.CompletedTask;
        public int? LastSeekPositionSeconds { get; private set; }
        public Task SeekAsync(string queueId, int positionSeconds) { LastSeekPositionSeconds = positionSeconds; return Task.CompletedTask; }
        public Task SetVolumeAsync(string playerId, int volumeLevel) => Task.CompletedTask;
        public Task SetMuteAsync(string playerId, bool muted) => Task.CompletedTask;
        public Task SetShuffleAsync(string queueId, bool shuffleEnabled) => Task.CompletedTask;
        public Task SetRepeatAsync(string queueId, RepeatMode repeatMode) { LastRepeatMode = repeatMode; return Task.CompletedTask; }
        public Task SetPowerAsync(string playerId, bool powered) => Task.CompletedTask;
        public Task<IReadOnlyList<Recommendation>> GetRecommendationsAsync() => Task.FromResult<IReadOnlyList<Recommendation>>([]);
        public Task<IReadOnlyList<Item>> GetRecentlyPlayedAsync(int limit = 20) => Task.FromResult<IReadOnlyList<Item>>([]);
        public Task<Search> SearchAsync(string query, int limit = 25, bool libraryOnly = false) => Task.FromResult(new Search());
        public Task<IReadOnlyList<Artist>> GetArtistsAsync(int limit = 50, int offset = 0, bool favoriteOnly = false) => Task.FromResult<IReadOnlyList<Artist>>([]);
        public Task<IReadOnlyList<Album>> GetArtistAlbumsAsync(string artistId, string provider) => Task.FromResult<IReadOnlyList<Album>>([]);
        public Task<IReadOnlyList<Item>> GetArtistTracksAsync(string artistId, string provider) => Task.FromResult<IReadOnlyList<Item>>([]);
        public Task<IReadOnlyList<Album>> GetAlbumsAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name) => Task.FromResult<IReadOnlyList<Album>>([]);
        public Task<IReadOnlyList<Item>> GetAlbumTracksAsync(string albumId, string provider) => Task.FromResult<IReadOnlyList<Item>>([]);
        public int? LastGetTracksThreadId { get; private set; }
        public Task<IReadOnlyList<Item>> GetTracksAsync(int limit = 50, int offset = 0, bool favoriteOnly = false, OrderBy order = OrderBy.name)
        {
            LastGetTracksThreadId = Environment.CurrentManagedThreadId;
            IReadOnlyList<Item> items =
            [
                new Item { ItemId = "t1", Name = "Track 1", MediaType = MediaType.Track },
                new Item { ItemId = "t2", Name = "Track 2", MediaType = MediaType.Track },
                new Item { ItemId = "t3", Name = "Track 3", MediaType = MediaType.Track }
            ];
            return Task.FromResult(items);
        }
        public Task<IReadOnlyList<Playlist>> GetPlaylistsAsync(int limit = 50, int offset = 0, bool favoriteOnly = false) => Task.FromResult<IReadOnlyList<Playlist>>([]);
        public IReadOnlyList<double>? WaveformToReturn { get; set; }
        public List<(string ItemId, string Provider)> WaveformCalls { get; } = [];
        public Task<IReadOnlyList<double>?> GetWaveformAsync(string itemId, string providerInstanceIdOrDomain, CancellationToken cancellationToken = default)
        {
            WaveformCalls.Add((itemId, providerInstanceIdOrDomain));
            return Task.FromResult(WaveformToReturn);
        }
        public Task<IReadOnlyList<Item>> GetPlaylistTracksAsync(string playlistId, string provider) => Task.FromResult<IReadOnlyList<Item>>([]);
        public Task ToggleFavoriteAsync(MediaItemBase item) { item.Favorite = !item.Favorite; return Task.CompletedTask; }

        // Keep compiler quiet about unused events in test fake
        public void RaisePlayerUpdated(Player player) => PlayerUpdated?.Invoke(player);
        public void RaiseQueueUpdated(PlayerQueue queue) => QueueUpdated?.Invoke(queue);
        public void Suppress() { PlayerUpdated?.ToString(); PlayerRemoved?.ToString(); QueueUpdated?.ToString(); QueueTimeUpdated?.ToString(); }
    }

    [Fact]
    public async Task LoginViewModel_EmitsToken_OnSuccess_AndClearsPassword()
    {
        var fake = new FakeMusicAssistantService();
        string? authedServer = null;
        string? authedToken = null;
        var vm = new LoginViewModel(fake, (s, t) => { authedServer = s; authedToken = t; })
        {
            ServerUrl = "10.0.1.20:8095",
            Username = "ok",
            Password = "secret"
        };

        await vm.SignInCommand.ExecuteAsync(null);

        Assert.Equal("10.0.1.20:8095", authedServer);
        Assert.Equal("token-xyz", authedToken);
        Assert.Empty(vm.Password);
        Assert.False(vm.HasError);
    }

    [Fact]
    public async Task PlaybackBarViewModel_LoadsPlayers_AndSendsCommands()
    {
        var fake = new FakeMusicAssistantService();
        using var artworkBytes = new ArtworkBytesService();
        var dynamicColor = new DynamicColorService();
        using var vm = new PlaybackBarViewModel(fake, artworkBytes, dynamicColor, () => false, _ => { });

        await vm.LoadPlayersAsync();
        await vm.PlayPauseCommand.ExecuteAsync(null);
        await vm.CycleRepeatCommand.ExecuteAsync(null);

        Assert.True(vm.HasSelectedPlayer);
        Assert.Equal("Living Room", vm.SelectedPlayerLabel);
        Assert.True(fake.PlayPauseCalled);
        Assert.Equal(RepeatMode.All, fake.LastRepeatMode);
    }

    [Fact]
    public async Task PlaybackBarViewModel_FiltersOutOfflineAndHiddenPlayers_AndUpdatesLive()
    {
        var fake = new FakeMusicAssistantService
        {
            PlayersToReturn =
            [
                new Player { PlayerId = "p_online", DisplayName = "Kitchen", Available = true, HideInUi = false },
                new Player { PlayerId = "p_offline", DisplayName = "Garage", Available = false, HideInUi = false },
                new Player { PlayerId = "p_hidden", DisplayName = "Hidden", Available = true, HideInUi = true }
            ]
        };
        using var artworkBytes = new ArtworkBytesService();
        var dynamicColor = new DynamicColorService();
        using var vm = new PlaybackBarViewModel(fake, artworkBytes, dynamicColor, () => false, _ => { });

        await vm.LoadPlayersAsync();
        Assert.Single(vm.Players);
        Assert.Equal("p_online", vm.Players[0].PlayerId);

        // Player going offline is removed from popup and cleared if selected.
        fake.RaisePlayerUpdated(new Player { PlayerId = "p_online", DisplayName = "Kitchen", Available = false, HideInUi = false });
        Assert.Empty(vm.Players);
        Assert.False(vm.HasSelectedPlayer);

        // Player coming back online is re-added in alphabetical order.
        fake.RaisePlayerUpdated(new Player { PlayerId = "p_online", DisplayName = "Kitchen", Available = true, HideInUi = false });
        fake.RaisePlayerUpdated(new Player { PlayerId = "p_alpha", DisplayName = "Bedroom", Available = true, HideInUi = false });
        Assert.Equal(["p_alpha", "p_online"], vm.Players.Select(p => p.PlayerId).ToArray());
    }

    [Fact]
    public async Task PlaybackBarViewModel_LoadsWaveformOnce_AndSeeksByPercent()
    {
        var trackItem = new QueuedItem
        {
            QueueItemId = "qi1",
            Name = "Test Track",
            Duration = 200,
            StreamDetails = new Streamdetails { ItemId = "trk-1", Provider = "tidal--abc" },
            MediaItem = new MediaItem { ItemId = "trk-1", Provider = "library", Name = "Test Track" }
        };
        var queue = new PlayerQueue
        {
            QueueId = "q1",
            ElapsedTime = 50,
            CurrentItem = trackItem
        };
        var fake = new FakeMusicAssistantService
        {
            ActiveQueueToReturn = queue,
            WaveformToReturn = [0.1, 0.5, 0.9, 0.3]
        };

        using var artworkBytes = new ArtworkBytesService();
        var dynamicColor = new DynamicColorService();
        using var vm = new PlaybackBarViewModel(fake, artworkBytes, dynamicColor, () => false, _ => { });

        await vm.LoadPlayersAsync();
        await Task.Delay(50);

        Assert.Equal([0.1, 0.5, 0.9, 0.3], vm.WaveformPeaks);
        Assert.Single(fake.WaveformCalls);
        Assert.Equal(("trk-1", "tidal--abc"), fake.WaveformCalls[0]);
        Assert.Equal(25.0, vm.ProgressPercent, precision: 3);

        // Repeated queue update for the same track does not refetch waveform.
        fake.RaiseQueueUpdated(queue);
        await Task.Delay(50);
        Assert.Single(fake.WaveformCalls);

        // Seeking by 50% of 200s sends 100s to SeekAsync.
        await vm.CommitSeekPercentCommand.ExecuteAsync(50.0);
        Assert.Equal(100, fake.LastSeekPositionSeconds);
    }
}

public sealed class AotSerializationTests
{
    [Fact]
    public void ReflectionSerialization_IsDisabled()
    {
        Assert.False(JsonSerializer.IsReflectionEnabledByDefault);
    }

    [Fact]
    public void MusicAssistantJsonContext_ResolvesAndDeserializesCoreTypes_WithoutReflection()
    {
        Assert.NotNull(MusicAssistantJsonContext.Default.GetTypeInfo(typeof(AuthUser)));
        Assert.NotNull(MusicAssistantJsonContext.Default.GetTypeInfo(typeof(User)));
        Assert.NotNull(MusicAssistantJsonContext.Default.GetTypeInfo(typeof(BaseEventResponse)));
        Assert.NotNull(MusicAssistantJsonContext.Default.GetTypeInfo(typeof(PlayerEventResponse)));
        Assert.NotNull(MusicAssistantJsonContext.Default.GetTypeInfo(typeof(AlbumsResponse)));
        Assert.NotNull(MusicAssistantJsonContext.Default.GetTypeInfo(typeof(AuthResponse)));
        Assert.NotNull(MusicAssistantJsonContext.Default.GetTypeInfo(typeof(List<Player>)));

        var authUser = JsonSerializer.Deserialize(
            """{"success":true,"access_token":"tok","user":{"username":"paul","display_name":"Paul"}}""",
            MusicAssistantJsonContext.Default.AuthUser);
        Assert.NotNull(authUser);
        Assert.True(authUser!.Success);
        Assert.Equal("tok", authUser.AccessToken);
        Assert.Equal("Paul", authUser.User?.DisplayName);

        var user = JsonSerializer.Deserialize(
            """{"username":"paul","display_name":"Paul"}""",
            MusicAssistantJsonContext.Default.User);
        Assert.Equal("paul", user?.Username);

        var baseEvent = JsonSerializer.Deserialize(
            """{"event":"player_updated","object_id":"p1"}""",
            MusicAssistantJsonContext.Default.BaseEventResponse);
        Assert.Equal(EventType.PlayerUpdated, baseEvent?.EventName);
        Assert.Equal("p1", baseEvent?.ObjectId);

        var playerEvent = JsonSerializer.Deserialize(
            """{"event":"player_updated","object_id":"p1","data":{"player_id":"p1","display_name":"Bedroom","available":true,"playback_state":"paused"}}""",
            MusicAssistantJsonContext.Default.PlayerEventResponse);
        Assert.Equal("Bedroom", playerEvent?.Data?.DisplayName);

        var albumsResponse = JsonSerializer.Deserialize(
            """{"message_id":"1","result":[{"item_id":"1","name":"Test Album","media_type":"album","favorite":false}]}""",
            MusicAssistantJsonContext.Default.AlbumsResponse);
        Assert.Single(albumsResponse!.Result!);

        var authResponse = JsonSerializer.Deserialize(
            """{"message_id":"2","result":{"success":true,"access_token":"ws-tok"}}""",
            MusicAssistantJsonContext.Default.AuthResponse);
        Assert.True(authResponse!.Result!.Success);

        var players = JsonSerializer.Deserialize(
            """[{"player_id":"p1","display_name":"Kitchen","available":true}]""",
            MusicAssistantJsonContext.Default.ListPlayer);
        Assert.Single(players!);
    }

    [Theory]
    [InlineData("301.133", 301.133)]
    [InlineData("301", 301)]
    public void StreamDetails_Duration_AcceptsNumberValues(string durationJson, double expected)
    {
        var streamDetails = JsonSerializer.Deserialize(
            $$"""{"provider":"tidal","item_id":"77610757","duration":{{durationJson}}}""",
            MusicAssistantJsonContext.Default.Streamdetails);

        Assert.Equal(expected, streamDetails?.Duration);
    }

    [Fact]
    public void StreamDetails_Duration_AcceptsNull()
    {
        var streamDetails = JsonSerializer.Deserialize(
            """{"provider":"tidal","item_id":"77610757","duration":null}""",
            MusicAssistantJsonContext.Default.Streamdetails);

        Assert.Null(streamDetails?.Duration);
    }

    [Fact]
    public void Message_ToJson_SerializesTypedArgs_WithoutReflection()
    {
        var msg = new Message(Commands.PlayerQueuesPlayMedia)
            .AddRequired("queue_id", "q1")
            .Add("media", new[] { "library://track/1" }, MusicAssistantJsonContext.Default.StringArray)
            .Add("radio_mode", true)
            .Add("limit", 25)
            .Add("repeat_mode", RepeatMode.All, MusicAssistantJsonContext.Default.RepeatMode)
            .Add("order_by", OrderBy.name, MusicAssistantJsonContext.Default.OrderBy);

        var json = msg.ToJson();
        Assert.Contains("\"queue_id\":\"q1\"", json);
        Assert.Contains("\"library://track/1\"", json);
        Assert.Contains("\"radio_mode\":true", json);
        Assert.Contains("\"limit\":25", json);
    }
}

public sealed class OffUiThreadingTests
{
    [Fact]
    public void BulkObservableCollection_ReplaceAllAndAddRange_FireSingleResetNotification()
    {
        var collection = new BulkObservableCollection<int>();
        var notifications = 0;
        collection.CollectionChanged += (_, _) => notifications++;

        collection.ReplaceAll([1, 2, 3, 4, 5]);
        Assert.Equal(5, collection.Count);
        Assert.Equal(1, notifications);

        collection.AddRange([6, 7, 8]);
        Assert.Equal(8, collection.Count);
        Assert.Equal(2, notifications);
    }

    [Fact]
    public async Task TracksViewModel_ReloadAsync_ExecutesDataFetchOffCallingThread_AndBatchesUpdates()
    {
        var fake = new ViewModelTests.FakeMusicAssistantService();
        var nav = new LibraryNavigationCallbacks
        {
            OpenArtist = _ => { },
            OpenAlbum = _ => { },
            OpenPlaylist = _ => { },
            PlayItem = (_, _) => Task.CompletedTask,
            ToggleFavorite = _ => Task.CompletedTask
        };
        var vm = new TracksViewModel(fake, nav);
        var notifications = 0;
        vm.Tracks.CollectionChanged += (_, _) => notifications++;

        var callerThreadId = Environment.CurrentManagedThreadId;
        await vm.ReloadCommand.ExecuteAsync(null);

        Assert.NotNull(fake.LastGetTracksThreadId);
        Assert.NotEqual(callerThreadId, fake.LastGetTracksThreadId);
        Assert.Equal(3, vm.Tracks.Count);
        Assert.Equal(1, notifications);
    }
}

public sealed class PlatformServicesTests
{
    private sealed class FakePlatformPaths(string configDir, string cacheDir) : IPlatformPaths
    {
        public string GetConfigDirectory() => configDir;
        public string GetImageCacheDirectory() => cacheDir;
    }

    private sealed class FakeAudioPlaybackService(string backendName) : IAudioPlaybackService
    {
        public string BackendName => backendName;
        public bool IsSupported => true;
        public ValueTask InitializeAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task CreateDefault_ProvidesValidPathsAndNullAudioBackend()
    {
        var services = PlatformServices.CreateDefault();

        Assert.Equal("Default", services.PlatformName);
        Assert.False(string.IsNullOrWhiteSpace(services.Paths.GetConfigDirectory()));
        Assert.False(string.IsNullOrWhiteSpace(services.Paths.GetImageCacheDirectory()));
        Assert.Equal("None", services.AudioPlayback.BackendName);
        Assert.False(services.AudioPlayback.IsSupported);
        Assert.Same(NullUpdateService.Instance, services.Updates);
        Assert.False(services.Updates.IsSupported);
        Assert.Equal("https://github.com/TemuWolverine/WateryTart", services.Updates.RepositoryUrl);

        await services.AudioPlayback.InitializeAsync();
        await services.AudioPlayback.DisposeAsync();
    }

    [Fact]
    public void App_ConfigurePlatformServices_StoresProvidedServices()
    {
        var paths = new FakePlatformPaths("/tmp/sillymidi-config", "/tmp/sillymidi-cache");
        var audio = new FakeAudioPlaybackService("FakeBackend");
        var services = new PlatformServices("TestPlatform", paths, audio, NullUpdateService.Instance);

        App.ConfigurePlatformServices(services);

        Assert.NotNull(App.ConfiguredPlatformServices);
        Assert.Equal("TestPlatform", App.ConfiguredPlatformServices!.PlatformName);
        Assert.Same(paths, App.ConfiguredPlatformServices.Paths);
        Assert.Same(audio, App.ConfiguredPlatformServices.AudioPlayback);
        Assert.Same(NullUpdateService.Instance, App.ConfiguredPlatformServices.Updates);
    }
}

internal sealed class FakeUpdateService : IUpdateService
{
    public bool IsSupported { get; set; } = true;
    public bool IsInstalled { get; set; } = true;
    public string CurrentVersion { get; set; } = "1.0.0";
    public string RepositoryUrl { get; set; } = UpdateConstants.GitHubRepositoryUrl;

    public UpdateCheckResult CheckResult { get; set; } = new(UpdateCheckStatus.UpToDate);
    public UpdateCheckResult DownloadResult { get; set; } = new(UpdateCheckStatus.ReadyToRestart, "1.1.0");
    public int[] ProgressSteps { get; set; } = [25, 65, 100];

    public int CheckCallCount { get; private set; }
    public int DownloadCallCount { get; private set; }
    public int ApplyCallCount { get; private set; }

    public Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        CheckCallCount++;
        return Task.FromResult(CheckResult);
    }

    public Task<UpdateCheckResult> DownloadUpdateAsync(Action<int>? progress = null, CancellationToken cancellationToken = default)
    {
        DownloadCallCount++;
        foreach (var step in ProgressSteps)
        {
            progress?.Invoke(step);
        }
        return Task.FromResult(DownloadResult);
    }

    public void ApplyUpdatesAndRestart()
    {
        ApplyCallCount++;
    }
}

public sealed class SettingsViewModelTests
{
    [Fact]
    public void ThemeSelection_InvokesCallback_AndUpdatesFlags()
    {
        var updates = new FakeUpdateService();
        var themeChanges = new List<AppThemeMode>();
        var vm = new SettingsViewModel(
            updates,
            mode => themeChanges.Add(mode),
            _ => Task.CompletedTask,
            _ => { },
            () => Task.CompletedTask);

        vm.SelectLightThemeCommand.Execute(null);
        Assert.True(vm.IsLightTheme);
        Assert.False(vm.IsDarkTheme);
        Assert.False(vm.IsSystemTheme);

        vm.SelectDarkThemeCommand.Execute(null);
        Assert.True(vm.IsDarkTheme);

        vm.SelectSystemThemeCommand.Execute(null);
        Assert.True(vm.IsSystemTheme);

        Assert.Equal([AppThemeMode.Light, AppThemeMode.Dark, AppThemeMode.System], themeChanges);
    }

    [Fact]
    public void SyncFromConfig_DoesNotTriggerPersistenceCallbacks()
    {
        var updates = new FakeUpdateService();
        var themeCalls = 0;
        var dynamicCalls = 0;
        var autoCheckCalls = 0;

        var vm = new SettingsViewModel(
            updates,
            _ => themeCalls++,
            _ => { dynamicCalls++; return Task.CompletedTask; },
            _ => autoCheckCalls++,
            () => Task.CompletedTask);

        vm.SyncFromConfig(new AppConfig
        {
            ThemeMode = AppThemeMode.Dark,
            DynamicColorEnabled = false,
            AutoCheckForUpdates = false
        });

        Assert.Equal(AppThemeMode.Dark, vm.ThemeMode);
        Assert.False(vm.DynamicColorEnabled);
        Assert.False(vm.AutoCheckForUpdates);
        Assert.Equal(0, themeCalls);
        Assert.Equal(0, dynamicCalls);
        Assert.Equal(0, autoCheckCalls);

        vm.DynamicColorEnabled = true;
        vm.AutoCheckForUpdates = true;

        Assert.Equal(1, dynamicCalls);
        Assert.Equal(1, autoCheckCalls);
    }

    [Fact]
    public async Task UpdateWorkflow_CheckDownloadAndRestart_TransitionsCleanly()
    {
        var updates = new FakeUpdateService
        {
            CheckResult = new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, "2.0.0", "New features!"),
            DownloadResult = new UpdateCheckResult(UpdateCheckStatus.ReadyToRestart, "2.0.0", "New features!")
        };
        var stateChanges = 0;
        var vm = new SettingsViewModel(
            updates,
            _ => { },
            _ => Task.CompletedTask,
            _ => { },
            () => Task.CompletedTask,
            onUpdateStateChanged: () => stateChanges++);

        await vm.CheckForUpdatesCommand.ExecuteAsync(null);
        Assert.True(vm.IsUpdateAvailable);
        Assert.True(vm.HasAvailableUpdate);
        Assert.True(vm.HasReleaseNotes);
        Assert.Equal("2.0.0", vm.AvailableVersion);
        Assert.False(vm.HasUpdateError);

        await vm.DownloadUpdateCommand.ExecuteAsync(null);
        Assert.True(vm.IsReadyToRestart);
        Assert.Equal(100, vm.DownloadProgress);
        Assert.Equal(1, updates.DownloadCallCount);

        vm.RestartToApplyUpdateCommand.Execute(null);
        Assert.Equal(1, updates.ApplyCallCount);
        Assert.True(stateChanges >= 2);
    }

    [Theory]
    [InlineData(UpdateCheckStatus.UpToDate, false, false)]
    [InlineData(UpdateCheckStatus.NotInstalled, false, false)]
    [InlineData(UpdateCheckStatus.Unsupported, false, false)]
    [InlineData(UpdateCheckStatus.Error, true, false)]
    public async Task ManualCheck_HandlesTerminalStatuses(UpdateCheckStatus status, bool expectError, bool expectAvailable)
    {
        var updates = new FakeUpdateService
        {
            IsSupported = status != UpdateCheckStatus.Unsupported,
            CheckResult = new UpdateCheckResult(status, ErrorMessage: status == UpdateCheckStatus.Error ? "Network failure" : null)
        };
        var vm = new SettingsViewModel(
            updates,
            _ => { },
            _ => Task.CompletedTask,
            _ => { },
            () => Task.CompletedTask);

        await vm.CheckForUpdatesCommand.ExecuteAsync(null);

        Assert.Equal(expectError, vm.HasUpdateError);
        Assert.Equal(expectAvailable, vm.HasAvailableUpdate);
        Assert.Equal(status, vm.UpdateStatus);
    }

    [Fact]
    public async Task SilentCheck_SuppressesErrorBanner_AndDetectsAvailableUpdate()
    {
        var updates = new FakeUpdateService
        {
            CheckResult = new UpdateCheckResult(UpdateCheckStatus.Error, ErrorMessage: "Offline")
        };
        var vm = new SettingsViewModel(
            updates,
            _ => { },
            _ => Task.CompletedTask,
            _ => { },
            () => Task.CompletedTask);

        await vm.CheckForUpdatesSilentlyAsync();
        Assert.False(vm.HasUpdateError);
        Assert.False(vm.HasAvailableUpdate);

        updates.CheckResult = new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, "1.5.0");
        await vm.CheckForUpdatesSilentlyAsync();
        Assert.True(vm.HasAvailableUpdate);
        Assert.Equal("1.5.0", vm.AvailableVersion);
    }
}

public sealed class MainWindowViewModelTests
{
    [Fact]
    public async Task InitializeAsync_AutoChecksUpdatesOnlyWhenEnabled()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            var store = new AppConfigStore(tempPath);
            var fakeService = new ViewModelTests.FakeMusicAssistantService();
            using var artwork = new ArtworkBytesService();
            var theme = new ThemeService();
            var dynamicColor = new DynamicColorService();
            var updatesOn = new FakeUpdateService
            {
                CheckResult = new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, "3.0.0")
            };

            using (var vmOn = new MainWindowViewModel(store, fakeService, artwork, theme, dynamicColor, updatesOn))
            {
                await vmOn.InitializeAsync();
                await Task.Delay(50);

                Assert.Equal(1, updatesOn.CheckCallCount);
                Assert.True(vmOn.HasAvailableUpdate);
                Assert.True(vmOn.ShowUpdateBanner);
            }

            await store.SaveAsync(new AppConfig { AutoCheckForUpdates = false });
            var updatesOff = new FakeUpdateService();
            using (var vmOff = new MainWindowViewModel(store, fakeService, artwork, theme, dynamicColor, updatesOff))
            {
                await vmOff.InitializeAsync();
                await Task.Delay(50);

                Assert.Equal(0, updatesOff.CheckCallCount);
                Assert.False(vmOff.HasAvailableUpdate);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task OpenSettings_AndReturnToLibrary_UpdatesSelectionState()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            var store = new AppConfigStore(tempPath);
            await store.SaveAsync(new AppConfig
            {
                ServerUrl = "10.0.1.20:8095",
                AuthToken = "tok-123",
                AutoCheckForUpdates = false
            });

            var fakeService = new ViewModelTests.FakeMusicAssistantService();
            using var artwork = new ArtworkBytesService();
            var theme = new ThemeService();
            var dynamicColor = new DynamicColorService();
            var updates = new FakeUpdateService();

            using var vm = new MainWindowViewModel(store, fakeService, artwork, theme, dynamicColor, updates);
            await vm.InitializeAsync();

            Assert.True(vm.IsAuthenticated);
            Assert.Equal(0, vm.SelectedNavIndex);
            Assert.False(vm.IsSettingsSelected);

            vm.OpenSettingsCommand.Execute(null);
            Assert.True(vm.IsSettingsSelected);
            Assert.Equal(-1, vm.SelectedNavIndex);
            Assert.Same(vm.Settings, vm.CurrentPage);
            Assert.False(vm.ShowUpdateBanner);

            vm.SelectedNavIndex = 2;
            Assert.False(vm.IsSettingsSelected);
            Assert.IsType<ArtistsViewModel>(vm.CurrentPage);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
