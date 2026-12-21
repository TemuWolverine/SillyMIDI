using CommunityToolkit.Mvvm.ComponentModel;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class TrackRowViewModel : ObservableObject
{
    public TrackRowViewModel(MediaItemBase item, string? serverUrl, int index = 0)
    {
        Item = item;
        Index = index;
        Title = item.Name;
        ImageUrl = ImageUrlHelper.ResolveMediaImageUrl(item, serverUrl, 160);
        IsFavorite = item.Favorite ?? false;

        switch (item)
        {
            case Track t:
                PrimaryArtist = t.Artists?.FirstOrDefault();
                AlbumItem = t.Album;
                ArtistName = t.Artists is { Count: > 0 }
                    ? string.Join(", ", t.Artists.Select(a => a.Name))
                    : string.Empty;
                AlbumName = t.Album?.Name ?? string.Empty;
                DurationSeconds = t.Duration;
                TrackNumber = t.TrackNumber > 0 ? t.TrackNumber : index;
                DiscNumber = t.DiscNumber > 0 ? t.DiscNumber : 1;
                break;
            case Item g:
                PrimaryArtist = g.Artists?.FirstOrDefault();
                AlbumItem = g.Album;
                ArtistName = g.Artists is { Count: > 0 }
                    ? string.Join(", ", g.Artists.Select(a => a.Name))
                    : string.Empty;
                AlbumName = g.Album?.Name ?? string.Empty;
                DurationSeconds = g.Duration ?? 0;
                TrackNumber = g.TrackNumber is > 0 ? g.TrackNumber.Value : index;
                DiscNumber = g.DiscNumber is > 0 ? g.DiscNumber.Value : 1;
                break;
            default:
                ArtistName = string.Empty;
                AlbumName = string.Empty;
                DurationSeconds = 0;
                TrackNumber = index;
                DiscNumber = 1;
                break;
        }

        DurationText = FormatTime(DurationSeconds);
        TrackNumberText = TrackNumber > 0 ? TrackNumber.ToString() : string.Empty;
        DiscHeaderText = $"Disc {DiscNumber}";
    }

    public MediaItemBase Item { get; }
    public Artist? PrimaryArtist { get; }
    public Album? AlbumItem { get; }
    public bool CanOpenArtist => PrimaryArtist is { ItemId.Length: > 0, Provider.Length: > 0 };
    public bool CanOpenAlbum => AlbumItem is { ItemId.Length: > 0, Provider.Length: > 0 };
    public int Index { get; }
    public int TrackNumber { get; }
    public int DiscNumber { get; }
    public string DiscHeaderText { get; }
    public string TrackNumberText { get; }
    public string Title { get; }
    public string ArtistName { get; }
    public string AlbumName { get; }
    public string? ImageUrl { get; }
    public double DurationSeconds { get; }
    public string DurationText { get; }

    [ObservableProperty]
    public partial bool IsFavorite { get; set; }

    [ObservableProperty]
    public partial bool ShowDiscHeader { get; set; }

    public static string FormatTime(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0)
        {
            return "0:00";
        }

        var ts = TimeSpan.FromSeconds(seconds);
        return ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{ts.Minutes}:{ts.Seconds:D2}";
    }
}
