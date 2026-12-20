using SillyMIDI.MusicAssistant.Models.Enums;

namespace SillyMIDI.ViewModels;

public sealed record LibrarySortOption(OrderBy Value, string Label)
{
    public override string ToString() => Label;
}

public static class LibrarySortOptions
{
    public static LibrarySortOption Default { get; } = new(OrderBy.name, "Alphabetical (A-Z)");

    public static IReadOnlyList<LibrarySortOption> All { get; } =
    [
        Default,
        new(OrderBy.name_desc, "Alphabetical (Z-A)"),
        new(OrderBy.timestamp_added, "Timestamp Added"),
        new(OrderBy.timestamp_added_desc, "Timestamp Added (Desc)"),
        new(OrderBy.last_played, "Last Played"),
        new(OrderBy.last_played_desc, "Last Played (Desc)"),
        new(OrderBy.duration, "Duration"),
        new(OrderBy.duration_desc, "Duration (Desc)")
    ];
}
