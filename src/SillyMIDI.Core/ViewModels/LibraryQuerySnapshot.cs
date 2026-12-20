using SillyMIDI.MusicAssistant.Models.Enums;

namespace SillyMIDI.ViewModels;

public sealed record LibraryQuerySnapshot(
    bool FavoriteOnly,
    OrderBy OrderBy,
    IReadOnlyList<int>? GenreIds,
    IReadOnlyList<AlbumType>? AlbumTypes,
    IReadOnlyList<string>? Providers);
