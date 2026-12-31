using System.Text;
using AsyncImageLoader.Core.Decoding;
using Avalonia.Media.Imaging;
using SkiaSharp;
using Svg.Skia;

namespace SillyMIDI.Services;

/// <summary>
/// Bitmap decoder that bounds decoded artwork dimensions to prevent oversized remote images
/// from consuming tens of megabytes of RGBA memory per cached bitmap.
/// </summary>
public sealed class CappedBitmapDecoder : IBitmapDecoder
{
    private readonly int _maxDecodeWidth;
    private readonly int _maxDecodeHeight;

    public CappedBitmapDecoder(int maxDecodeWidth = 512, int? maxDecodeHeight = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDecodeWidth);
        var resolvedHeight = maxDecodeHeight ?? maxDecodeWidth;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(resolvedHeight);
        _maxDecodeWidth = maxDecodeWidth;
        _maxDecodeHeight = resolvedHeight;
    }

    public async Task<Bitmap> DecodeAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (!stream.CanSeek)
        {
            using var buffered = new MemoryStream();
            await stream.CopyToAsync(buffered, cancellationToken).ConfigureAwait(false);
            buffered.Position = 0;
            return await Task.Run(() => DecodeCore(buffered, cancellationToken), cancellationToken).ConfigureAwait(false);
        }

        return await Task.Run(() => DecodeCore(stream, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private Bitmap DecodeCore(Stream seekable, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var bounds = PeekBounds(seekable);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            // IBitmapDecoder declares non-nullable Task<Bitmap>, but AsyncImageLoader expects null for undecodable streams.
            return IsSvgStream(seekable) ? TryDecodeSvg(seekable, _maxDecodeWidth, _maxDecodeHeight)! : null!;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var (targetWidth, targetHeight) = ComputeTargetDecodeSize(
            bounds.Width,
            bounds.Height,
            _maxDecodeWidth,
            _maxDecodeHeight);

        if (targetWidth.HasValue)
        {
            return Bitmap.DecodeToWidth(seekable, targetWidth.Value, BitmapInterpolationMode.MediumQuality);
        }

        if (targetHeight.HasValue)
        {
            return Bitmap.DecodeToHeight(seekable, targetHeight.Value, BitmapInterpolationMode.MediumQuality);
        }

        return new Bitmap(seekable);
    }

    internal static (int? Width, int? Height) ComputeTargetDecodeSize(
        int sourceWidth,
        int sourceHeight,
        int maxWidth,
        int maxHeight)
    {
        if (sourceWidth <= 0 || sourceHeight <= 0)
        {
            return (null, null);
        }

        if (sourceWidth <= maxWidth && sourceHeight <= maxHeight)
        {
            return (null, null);
        }

        var scaleW = (double)maxWidth / sourceWidth;
        var scaleH = (double)maxHeight / sourceHeight;
        return scaleW <= scaleH ? (maxWidth, null) : (null, maxHeight);
    }

    internal static SKImageInfo PeekBounds(Stream seekable)
    {
        var startPosition = seekable.Position;
        SKImageInfo bounds;
        using (var skStream = new SKManagedStream(seekable, disposeManagedStream: false))
        {
            bounds = SKBitmap.DecodeBounds(skStream);
        }

        seekable.Position = startPosition;
        return bounds;
    }

    internal static bool IsSvgStream(Stream seekable)
    {
        var startPosition = seekable.Position;
        try
        {
            var headerLength = (int)Math.Min(512, Math.Max(0, seekable.Length - startPosition));
            if (headerLength == 0)
            {
                return false;
            }

            Span<byte> buffer = stackalloc byte[headerLength];
            var read = seekable.Read(buffer);
            if (read == 0)
            {
                return false;
            }

            var header = buffer[..read];
            if (header.Length >= 3 && header[0] == 0xEF && header[1] == 0xBB && header[2] == 0xBF)
            {
                header = header[3..];
            }

            var text = Encoding.UTF8.GetString(header).AsSpan().TrimStart();
            if (text.StartsWith("<svg", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return text.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) &&
                   text.Contains("<svg", StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            seekable.Position = startPosition;
        }
    }

    internal static Bitmap? TryDecodeSvg(Stream seekable, int maxWidth, int maxHeight)
    {
        var startPosition = seekable.Position;
        try
        {
            using var svg = new SKSvg();
            var picture = svg.Load(seekable);
            if (picture is null)
            {
                return null;
            }

            var cullRect = picture.CullRect;
            if (!float.IsFinite(cullRect.Width) || !float.IsFinite(cullRect.Height) ||
                cullRect.Width <= 0 || cullRect.Height <= 0)
            {
                return null;
            }

            var scale = Math.Min(maxWidth / cullRect.Width, maxHeight / cullRect.Height);
            var targetWidth = Math.Max(1, (int)Math.Round(cullRect.Width * scale));
            var targetHeight = Math.Max(1, (int)Math.Round(cullRect.Height * scale));

            var info = new SKImageInfo(targetWidth, targetHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var surface = SKSurface.Create(info);
            if (surface is null)
            {
                return null;
            }

            var canvas = surface.Canvas;
            canvas.Clear(SKColors.Transparent);
            canvas.Scale(scale);
            canvas.Translate(-cullRect.Left, -cullRect.Top);
            canvas.DrawPicture(picture);
            canvas.Flush();

            using var image = surface.Snapshot();
            using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
            if (encoded is null)
            {
                return null;
            }

            using var pngStream = new MemoryStream();
            encoded.SaveTo(pngStream);
            pngStream.Position = 0;
            return new Bitmap(pngStream);
        }
        catch
        {
            return null;
        }
        finally
        {
            seekable.Position = startPosition;
        }
    }
}
