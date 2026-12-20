using SillyMIDI.Platform;
using SillyMIDI.Tests.Fakes;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class PlatformServicesTests
{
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
