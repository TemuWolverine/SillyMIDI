using SillyMIDI.Extensions;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class ReadOnlyListExtensionsTests
{
    [Fact]
    public void ElementsEqual_TreatsNullAndEmptyAsEqual()
    {
        IReadOnlyList<string>? nullList = null;
        IReadOnlyList<string> empty = [];

        Assert.True(nullList.ElementsEqual(null));
        Assert.True(nullList.ElementsEqual(empty));
        Assert.True(empty.ElementsEqual(nullList));
        Assert.True(empty.ElementsEqual([]));
    }

    [Fact]
    public void ElementsEqual_RespectsComparer()
    {
        IReadOnlyList<string> a = ["Foo", "Bar"];
        IReadOnlyList<string> b = ["foo", "bar"];

        Assert.False(a.ElementsEqual(b, StringComparer.Ordinal));
        Assert.True(a.ElementsEqual(b, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void ElementsEqual_DetectsLengthAndElementDifferences()
    {
        IReadOnlyList<int> a = [1, 2, 3];
        IReadOnlyList<int> b = [1, 2, 3];
        IReadOnlyList<int> c = [1, 2];
        IReadOnlyList<int> d = [1, 2, 4];

        Assert.True(a.ElementsEqual(b));
        Assert.False(a.ElementsEqual(c));
        Assert.False(a.ElementsEqual(d));
    }
}
