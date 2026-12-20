using Microsoft.Extensions.Logging.Abstractions;
using Sendspin.SDK.Audio;
using Sendspin.SDK.Synchronization;
using SillyMIDI.Configuration;
using SillyMIDI.Logging;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.Platform;
using SillyMIDI.Playback;
using SillyMIDI.Services;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;
using SendspinAudioFormat = Sendspin.SDK.Models.AudioFormat;

namespace SillyMIDI.Tests;

public sealed class SendspinPlaybackTests
{
    private sealed class StubTimedAudioBuffer(SendspinAudioFormat format, float[] samplesToReturn) : ITimedAudioBuffer
    {
        private int _offset;
        public long? LastRequestedTimeMicroseconds { get; private set; }

        public SendspinAudioFormat Format => format;
        public SyncCorrectionOptions SyncOptions { get; } = new();
        public double BufferedMilliseconds => 0;
        public double TargetBufferMilliseconds { get; set; } = 250;
        public double MinBufferMilliseconds { get; set; } = 50;
        public bool IsReadyForPlayback => true;
        public long OutputLatencyMicroseconds { get; set; }
        public long CalibratedStartupLatencyMicroseconds { get; set; }
        public string? TimingSourceName { get; set; } = "Stub";
        public long SyncErrorMicroseconds => 0;
        public double SmoothedSyncErrorMicroseconds => 0;
        public bool IsHardSyncPending => false;
        public double TargetPlaybackRate => 1.0;

        public event Action<double>? TargetPlaybackRateChanged { add { } remove { } }

        public void Write(ReadOnlySpan<float> samples, long serverTimestampMicroseconds) { }

        public int Read(Span<float> buffer, long currentLocalTimeMicroseconds)
        {
            LastRequestedTimeMicroseconds = currentLocalTimeMicroseconds;
            var remaining = samplesToReturn.Length - _offset;
            if (remaining <= 0)
            {
                return 0;
            }

            var toCopy = Math.Min(buffer.Length, remaining);
            samplesToReturn.AsSpan(_offset, toCopy).CopyTo(buffer);
            _offset += toCopy;
            return toCopy;
        }

        public int ReadRaw(Span<float> buffer, long currentLocalTimeMicroseconds) => Read(buffer, currentLocalTimeMicroseconds);
        public void NotifyExternalCorrection(int samplesDropped, int samplesInserted) { }
        public void ReportExternalPlaybackRate(double rate) { }
        public void NotifyReconnect() { }
        public void Clear() => _offset = 0;
        public AudioBufferStats GetStats() => new();
        public void Dispose() { }
    }

    [Fact]
    public void AudioFormatBuilder_BuildsPrioritizedFormats_ForFlacAndOpus_WithFallbacks()
    {
        var hiRes = new AudioDeviceCapabilities { NativeSampleRate = 96000, NativeBitDepth = 24, Channels = 2 };
        Assert.True(hiRes.IsHighResolution);
        Assert.Equal("96kHz/24-bit Hi-Res", hiRes.ToDisplayString());

        var flacFirst = AudioFormatBuilder.BuildFormats(hiRes, preferredCodec: "flac");
        Assert.Equal("flac", flacFirst[0].Codec);
        Assert.Equal(96000, flacFirst[0].SampleRate);
        Assert.Equal(24, flacFirst[0].BitDepth);
        Assert.Equal("opus", flacFirst[1].Codec);
        Assert.Equal(48000, flacFirst[1].SampleRate);
        Assert.Equal("pcm", flacFirst[2].Codec);
        Assert.Equal("flac", flacFirst[3].Codec);
        Assert.Equal(48000, flacFirst[3].SampleRate);
        Assert.Equal(16, flacFirst[3].BitDepth);
        Assert.Equal("pcm", flacFirst[4].Codec);
        Assert.Equal("FLAC → Opus → PCM".ToUpperInvariant(), AudioFormatBuilder.GetCodecOrderDisplay(flacFirst).ToUpperInvariant());

        var opusFirst = AudioFormatBuilder.BuildFormats(new AudioDeviceCapabilities { NativeSampleRate = 48000, NativeBitDepth = 16 }, "opus");
        Assert.Equal(3, opusFirst.Count);
        Assert.Equal("opus", opusFirst[0].Codec);
        Assert.Equal("flac", opusFirst[1].Codec);
        Assert.Equal("pcm", opusFirst[2].Codec);
    }

    [Fact]
    public void FileOutputDelayStore_SavesLoadsAndHandlesMissingOrInvalidFiles()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-delay-{Guid.NewGuid()}");
        var path = Path.Combine(tempDir, "nested", "output_delay.txt");
        try
        {
            var store = new FileOutputDelayStore(path);
            Assert.Null(store.Load());

            store.Save(123.45);
            Assert.Equal(123.45, store.Load());

            File.WriteAllText(path, "not-a-number");
            Assert.Null(store.Load());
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
    public void BufferedAudioSampleSource_ReadsTimedBuffer_AndSilenceFillsUnderruns()
    {
        var format = new SendspinAudioFormat { Codec = "pcm", SampleRate = 48000, Channels = 2, BitDepth = 16 };
        var stub = new StubTimedAudioBuffer(format, [0.25f, -0.5f, 0.75f]);
        var source = new BufferedAudioSampleSource(stub, () => 42_000L);

        var output = new float[6] { 9f, 9f, 9f, 9f, 9f, 9f };
        var read = source.Read(output, 0, output.Length);

        Assert.Equal(6, read);
        Assert.Equal(42_000L, stub.LastRequestedTimeMicroseconds);
        Assert.Equal([0.25f, -0.5f, 0.75f, 0f, 0f, 0f], output);
    }

    [Theory]
    [InlineData("10.0.1.20:8095", "ws://10.0.1.20:8927/sendspin")]
    [InlineData("http://10.0.1.20:8095", "ws://10.0.1.20:8927/sendspin")]
    [InlineData("https://ma.local/api", "ws://ma.local:8927/sendspin")]
    [InlineData("[::1]:8095", "ws://[::1]:8927/sendspin")]
    [InlineData("ma.local", "ws://ma.local:8927/sendspin")]
    public void SendspinPlaybackService_BuildSendspinEndpointUri_ParsesAllHostFormats(string input, string expected)
    {
        var uri = SendspinPlaybackService.BuildSendspinEndpointUri(input);
        Assert.NotNull(uri);
        Assert.Equal(expected, uri!.ToString());
    }

    [Fact]
    public void SendspinPlaybackService_BuildSendspinEndpointUri_ReturnsNullForBlank()
    {
        Assert.Null(SendspinPlaybackService.BuildSendspinEndpointUri(null));
        Assert.Null(SendspinPlaybackService.BuildSendspinEndpointUri("   "));
    }

    [Fact]
    public async Task SendspinPlaybackService_WithUnsupportedBackend_RemainsInertAndSafe()
    {
        await using var service = new SendspinPlaybackService(
            new NullAudioPlaybackService(),
            new FakePlatformPaths("/tmp/cfg", "/tmp/cache"),
            NullLoggerFactory.Instance);

        Assert.False(service.IsSupported);
        Assert.False(service.IsConnected);
        Assert.Null(service.GetPairingToken());
        Assert.Null(service.RotatePairingToken());

        await service.ConnectAsync("10.0.1.20:8095");
        await service.DisconnectAsync();

        Assert.False(service.IsConnected);
        Assert.Null(service.LastError);
        Assert.True(service.IsThisDevice(new Player { DisplayName = service.ClientName }));
        Assert.False(service.IsThisDevice(new Player { DisplayName = "Living Room" }));
    }

    [Fact]
    public async Task MainWindowViewModel_ConnectsSendspinOnAuth_AndDisconnectsOnSignOut()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-ss-{Guid.NewGuid()}");
        var configPath = Path.Combine(tempDir, "config.json");
        try
        {
            await new AppConfigStore(configPath).SaveAsync(new AppConfig
            {
                ServerUrl = "10.0.1.20:8095",
                AuthToken = "tok-123",
                AutoCheckForUpdates = false
            });

            using var configService = new AppConfigService(new AppConfigStore(configPath));
            configService.LoadSync();
            var fakeMa = new FakeMusicAssistantService { CurrentServerUrl = "10.0.1.20:8095" };
            var fakeSendspin = new FakeSendspinPlaybackService { InvokePairingCallbackOnConnect = true };
            using var artwork = new ArtworkBytesService();
            var theme = new ThemeService();
            var dynamicColor = new DynamicColorService();
            var nav = new FakeNavigationService();
            var login = new LoginViewModel(fakeMa);
            using var playbackBar = new PlaybackBarViewModel(fakeMa, artwork, dynamicColor, configService);
            var logSettings = new FileLoggerSettings(Path.Combine(tempDir, "sillymidi.log"));
            using var settings = new SettingsViewModel(new FakeUpdateService(), configService, theme, logSettings, new FakeLogFileLauncher());
            var libraryFactory = new LibraryPageFactory(
                () => new HomeViewModel(fakeMa, nav),
                () => new SearchViewModel(fakeMa, nav),
                () => new ArtistsViewModel(fakeMa, nav),
                () => new AlbumsViewModel(fakeMa, nav),
                () => new TracksViewModel(fakeMa, nav),
                () => new PlaylistsViewModel(fakeMa, nav));

            using var vm = new MainWindowViewModel(
                configService,
                fakeMa,
                theme,
                dynamicColor,
                new FakeUpdateService(),
                nav,
                login,
                playbackBar,
                settings,
                libraryFactory,
                sendspin: fakeSendspin);

            await vm.InitializeAsync();
            await Task.Delay(50);

            Assert.Equal(["10.0.1.20:8095"], fakeSendspin.ConnectCalls);
            Assert.Equal(["initial-psk"], fakeMa.PairingTokensSubmitted);
            Assert.True(fakeSendspin.IsConnected);

            await vm.SignOutCommand.ExecuteAsync(null);
            Assert.Equal(1, fakeSendspin.DisconnectCallCount);
            Assert.False(fakeSendspin.IsConnected);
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
    public async Task SettingsViewModel_SendspinPairAndRotateToken_UpdatesStateAndCallsMusicAssistant()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-settings-ss-{Guid.NewGuid()}");
        try
        {
            using var configService = new AppConfigService(new AppConfigStore(Path.Combine(tempDir, "config.json")));
            var logSettings = new FileLoggerSettings(Path.Combine(tempDir, "sillymidi.log"));
            var fakeMa = new FakeMusicAssistantService { CurrentServerUrl = "10.0.1.20:8095" };
            var fakeSendspin = new FakeSendspinPlaybackService { InvokePairingCallbackOnConnect = true };

            using var vm = new SettingsViewModel(
                new FakeUpdateService(),
                configService,
                new ThemeService(),
                logSettings,
                new FakeLogFileLauncher(),
                sendspin: fakeSendspin,
                musicAssistantService: fakeMa);

            Assert.True(vm.IsSendspinSupported);
            Assert.Equal("initial-psk", vm.SendspinPairingToken);
            Assert.Equal("client-123", vm.SendspinClientId);

            vm.RotateSendspinTokenCommand.Execute(null);
            Assert.Equal("rotated-psk-1", vm.SendspinPairingToken);
            Assert.Equal("Pairing token rotated.", vm.SendspinActionMessage);

            await vm.PairSendspinCommand.ExecuteAsync(null);
            Assert.Equal(["10.0.1.20:8095"], fakeSendspin.ConnectCalls);
            Assert.Equal(["rotated-psk-1"], fakeMa.PairingTokensSubmitted);
            Assert.True(fakeSendspin.IsConnected);
            Assert.Contains("Connected", vm.SendspinStatusText);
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
