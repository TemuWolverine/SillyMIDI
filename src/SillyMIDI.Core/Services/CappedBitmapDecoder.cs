using AsyncImageLoader.Core.Decoding;
using Avalonia.Media.Imaging;
using SkiaSharp;

namespace SillyMIDI.Services;

/// <summary>
/// Bitmap decoder that bounds decoded artwork width to prevent oversized remote images
/// from consuming tens of megabytes of RGBA memory per cached bitmap.
/// </summary>
public sealed class CappedBitmapDecoder : IBitmapDecoder
{
    private readonly int _maxDecodeWidth;

    public CappedBitmapDecoder(int maxDecodeWidth = 512)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDecodeWidth);
        _maxDecodeWidth = maxDecodeWidth;
    }

    public Task<Bitmap> DecodeAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return Task.Run(() => DecodeCore(stream, cancellationToken), cancellationToken);
    }

    private Bitmap DecodeCore(Stream stream, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        MemoryStream? buffered = null;
        try
        {
            var seekable = stream;
            if (!stream.CanSeek)
            {
                buffered = new MemoryStream();
                stream.CopyTo(buffered);
                buffered.Position = 0;
                seekable = buffered;
            }

            var bounds = PeekBounds(seekable);

            cancellationToken.ThrowIfCancellationRequested();

            if (bounds.Width > _maxDecodeWidth)
            {
                return Bitmap.DecodeToWidth(seekable, _maxDecodeWidth, BitmapInterpolationMode.MediumQuality);
            }

            return new Bitmap(seekable);
        }
        finally
        {
            buffered?.Dispose();
        }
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
