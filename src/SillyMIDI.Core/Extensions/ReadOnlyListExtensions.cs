namespace SillyMIDI.Extensions;

public static class ReadOnlyListExtensions
{
    /// <summary>
    /// Compares two lists element-by-element for equality, treating <see langword="null"/> and empty lists as equal.
    /// </summary>
    public static bool ElementsEqual<T>(
        this IReadOnlyList<T>? first,
        IReadOnlyList<T>? second,
        IEqualityComparer<T>? comparer = null)
    {
        if (ReferenceEquals(first, second))
        {
            return true;
        }

        var countA = first?.Count ?? 0;
        var countB = second?.Count ?? 0;
        if (countA != countB)
        {
            return false;
        }

        var effectiveComparer = comparer ?? EqualityComparer<T>.Default;
        for (var i = 0; i < countA; i++)
        {
            if (!effectiveComparer.Equals(first![i], second![i]))
            {
                return false;
            }
        }

        return true;
    }
}
