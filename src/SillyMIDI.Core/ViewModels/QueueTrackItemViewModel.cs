using CommunityToolkit.Mvvm.ComponentModel;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class QueueTrackItemViewModel : ObservableObject
{
    public QueueTrackItemViewModel(QueuedItem model, int fallbackIndex, string? serverUrl)
    {
        ArgumentNullException.ThrowIfNull(model);
        Model = model;
        QueueItemId = model.QueueItemId ?? string.Empty;
        QueueIndex = model.Index ?? fallbackIndex;

        var mi = model.MediaItem;
        Title = !string.IsNullOrWhiteSpace(mi?.Name)
            ? mi.Name
            : (!string.IsNullOrWhiteSpace(model.Name) ? model.Name : "Unknown track");

        ArtistName = mi?.Artists is { Count: > 0 }
            ? string.Join(", ", mi.Artists.Select(a => a.Name).Where(n => !string.IsNullOrWhiteSpace(n)))
            : string.Empty;

        AlbumName = mi?.Album?.Name ?? string.Empty;

        var parts = new[] { ArtistName, AlbumName }.Where(s => !string.IsNullOrWhiteSpace(s));
        Subtitle = string.Join(" · ", parts);

        var duration = model.Duration ?? mi?.Duration ?? 0;
        DurationText = duration > 0 ? TrackRowViewModel.FormatTime(duration) : string.Empty;

        ImageUrl = ImageUrlHelper.ResolveMediaImageUrl(mi, serverUrl, 128)
                   ?? ImageUrlHelper.ResolveImage(model.Image, serverUrl, 128);
    }

    public QueuedItem Model { get; }
    public string QueueItemId { get; }
    public int QueueIndex { get; }
    public string Title { get; }
    public string ArtistName { get; }
    public string AlbumName { get; }
    public string Subtitle { get; }
    public string DurationText { get; }
    public string? ImageUrl { get; }

    [ObservableProperty]
    private bool _isCurrent;

    [ObservableProperty]
    private bool _isPlayed;
}
