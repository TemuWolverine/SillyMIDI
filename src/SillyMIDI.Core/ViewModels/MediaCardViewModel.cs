using CommunityToolkit.Mvvm.ComponentModel;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class MediaCardViewModel : ObservableObject
{
    public MediaCardViewModel(MediaItemBase item, string? serverUrl, string? subtitleOverride = null, int artworkSize = ImageUrlHelper.DefaultSize)
    {
        Item = item;
        Title = item.Name;
        Subtitle = subtitleOverride ?? BuildSubtitle(item);
        ImageUrl = ImageUrlHelper.ResolveMediaImageUrl(item, serverUrl, artworkSize);
        MediaType = item.MediaType;
        IsCircular = item.MediaType == MediaType.Artist;
        CornerRadius = IsCircular ? new Avalonia.CornerRadius(999) : new Avalonia.CornerRadius(16);
    }

    public MediaItemBase Item { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public string? ImageUrl { get; }
    public MediaType MediaType { get; }
    public bool IsCircular { get; }
    public Avalonia.CornerRadius CornerRadius { get; }

    private static string BuildSubtitle(MediaItemBase item) => item switch
    {
        Album album => string.Join(", ", album.Artists?.Select(a => a.Name) ?? []) is { Length: > 0 } artists
            ? album.Year is > 0 ? $"{artists} · {album.Year}" : artists
            : album.Year is > 0 ? album.Year.Value.ToString() : "Album",
        Artist => "Artist",
        Playlist pl => string.IsNullOrWhiteSpace(pl.Owner) ? "Playlist" : pl.Owner,
        Audiobook ab => string.Join(", ", ab.Authors ?? []) is { Length: > 0 } authors
            ? authors
            : !string.IsNullOrWhiteSpace(ab.Publisher) ? ab.Publisher : "Audiobook",
        Podcast pc => !string.IsNullOrWhiteSpace(pc.Publisher)
            ? pc.Publisher
            : pc.TotalEpisodes is > 0 ? $"{pc.TotalEpisodes} episodes" : "Podcast",
        Radio => "Radio",
        Genre => "Genre",
        Track tr => string.Join(", ", tr.Artists?.Select(a => a.Name) ?? []) is { Length: > 0 } ta ? ta : "Track",
        Item generic => generic.Artists is { Count: > 0 } ga
            ? string.Join(", ", ga.Select(a => a.Name))
            : generic.MediaType.ToString(),
        _ => item.MediaType.ToString()
    };
}
