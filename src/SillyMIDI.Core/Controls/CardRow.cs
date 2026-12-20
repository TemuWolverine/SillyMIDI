using SillyMIDI.ViewModels;

namespace SillyMIDI.Controls;

public sealed class CardRow(IReadOnlyList<MediaCardViewModel> items)
{
    public IReadOnlyList<MediaCardViewModel> Items { get; } = items;
}
