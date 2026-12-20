using Avalonia.Media;

namespace SillyMIDI.Services;

public sealed record ArtworkColorSet(
    Color Primary,
    Color Secondary,
    Color Tertiary,
    Color Average,
    IReadOnlyList<Color> DominantColors,
    Color Accent = default)
{
    public static ArtworkColorSet Empty { get; } = new(
        Colors.Transparent,
        Colors.Transparent,
        Colors.Transparent,
        Colors.Transparent,
        [],
        Colors.Transparent);

    public static ArtworkColorSet Default { get; } = new(
        DominantColorExtractor.FromHex("092127"),
        DominantColorExtractor.FromHex("144753"),
        DominantColorExtractor.FromHex("092127"),
        DominantColorExtractor.FromHex("0F343D"),
        [
            DominantColorExtractor.FromHex("092127"),
            DominantColorExtractor.FromHex("144753"),
            DominantColorExtractor.FromHex("092127")
        ],
        Colors.White);

    public bool IsEmpty => DominantColors.Count == 0;

    public bool HasSameColors(ArtworkColorSet? other)
    {
        if (other is null)
        {
            return false;
        }

        if (Primary != other.Primary ||
            Secondary != other.Secondary ||
            Tertiary != other.Tertiary ||
            Average != other.Average ||
            Accent != other.Accent ||
            DominantColors.Count != other.DominantColors.Count)
        {
            return false;
        }

        for (var i = 0; i < DominantColors.Count; i++)
        {
            if (DominantColors[i] != other.DominantColors[i])
            {
                return false;
            }
        }

        return true;
    }
}
