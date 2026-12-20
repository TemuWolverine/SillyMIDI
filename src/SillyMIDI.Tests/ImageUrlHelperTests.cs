using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.Services;
using Xunit;

namespace SillyMIDI.Tests;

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
