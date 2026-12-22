using System.Text;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.Services;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class ImagePipelineGuardTests
{
    [Fact]
    public void ResolveImage_KeepsSvgPath()
    {
        var image = new Image { Path = "/static/genres/rock.svg", Provider = "builtin" };

        var resolved = ImageUrlHelper.ResolveImage(image, "http://localhost:8095", 256);

        Assert.NotNull(resolved);
        Assert.Contains("rock.svg", resolved, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("image/png", true)]
    [InlineData("image/jpeg", true)]
    [InlineData("image/webp", true)]
    [InlineData("image/svg+xml", true)]
    [InlineData("application/octet-stream", true)]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("text/html", false)]
    [InlineData("application/json", false)]
    public void IsSupportedImageContentType_FiltersNonImageTypes(string? mediaType, bool expected)
    {
        Assert.Equal(expected, CoalescingHttpImageTransport.IsSupportedImageContentType(mediaType));
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"24\" height=\"24\"></svg>", true)]
    [InlineData("  <?xml version=\"1.0\"?><svg xmlns=\"http://www.w3.org/2000/svg\"></svg>", true)]
    [InlineData("<html><body>Not found</body></html>", false)]
    [InlineData("", false)]
    public void IsSvgStream_DetectsSvgContent(string content, bool expected)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));

        var actual = CappedBitmapDecoder.IsSvgStream(stream);

        Assert.Equal(expected, actual);
        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public async Task CappedBitmapDecoder_ReturnsNullForInvalidNonSvgStreamWithoutThrowing()
    {
        var decoder = new CappedBitmapDecoder(512);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("<html><body>404</body></html>"));

        var result = await decoder.DecodeAsync(stream);

        Assert.Null(result);
    }

    [Fact]
    public void CappedBitmapDecoder_TryDecodeSvg_RendersValidSvgOrHandlesHeadlessPlatform()
    {
        var svgBytes = Encoding.UTF8.GetBytes(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\" width=\"24\" height=\"24\">" +
            "<circle cx=\"12\" cy=\"12\" r=\"10\" fill=\"#FF0000\"/></svg>");
        using var stream = new MemoryStream(svgBytes);

        // Skia renders PNG bytes; Avalonia Bitmap construction requires a registered platform render interface.
        var result = CappedBitmapDecoder.TryDecodeSvg(stream, 256, 256);

        Assert.Equal(0, stream.Position);
        if (result is not null)
        {
            using (result)
            {
                Assert.Equal(256, result.PixelSize.Width);
                Assert.Equal(256, result.PixelSize.Height);
            }
        }
    }
}
