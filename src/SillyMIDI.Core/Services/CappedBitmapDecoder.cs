using AsyncImageLoader.Core.Decoding;
using Avalonia.Media.Imaging;
using SkiaSharp;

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
}
