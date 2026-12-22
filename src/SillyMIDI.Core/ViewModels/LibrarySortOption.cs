using SillyMIDI.MusicAssistant.Models.Enums;

namespace SillyMIDI.ViewModels;

public sealed record LibrarySortOption(OrderBy Value, string Label)
{
    public override string ToString() => Label;
}
