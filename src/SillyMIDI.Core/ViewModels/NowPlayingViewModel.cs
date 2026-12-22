using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SillyMIDI.Extensions;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class NowPlayingViewModel : PageViewModelBase, IQueueItemHost, IDisposable
{
    ICommand IQueueItemHost.PlayQueueItemCommand => PlayQueueItemCommand;
    ICommand IQueueItemHost.RemoveQueueItemCommand => RemoveQueueItemCommand;
    ICommand IQueueItemHost.MoveQueueItemUpCommand => MoveQueueItemUpCommand;
    ICommand IQueueItemHost.MoveQueueItemDownCommand => MoveQueueItemDownCommand;
    private readonly IMusicAssistantService _service;
    private readonly PlaybackBarViewModel _playbackBar;
    private readonly INavigationService _nav;
    private readonly ILogger<NowPlayingViewModel> _logger;

    private IReadOnlyList<LyricLine> _parsedLines = [];
    private Artist? _currentArtist;
    private Album? _currentAlbum;
    private Track? _currentFullTrack;
    private string? _lastTrackKey;
    private string? _lastQueueId;
    private string? _loadedLyricsTrackKey;
    private string? _inFlightLyricsTrackKey;
    private string? _lastBarArtworkUrl;
    private bool _isActive;
    private bool _trackDirty = true;
    private bool _queueDirty = true;
    private int _lastHighlightedQueueIndex = -1;
    private bool _isDisposed;
    private int _queueLoadVersion;
    private CancellationTokenSource? _trackFetchCts;
    private CancellationTokenSource? _lyricsCts;

    public NowPlayingViewModel(
        IMusicAssistantService service,
        PlaybackBarViewModel playbackBar,
        INavigationService nav,
        ILogger<NowPlayingViewModel>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(playbackBar);
        ArgumentNullException.ThrowIfNull(nav);

        _service = service;
        _playbackBar = playbackBar;
        _nav = nav;
        _logger = logger ?? NullLogger<NowPlayingViewModel>.Instance;
        Title = "Now Playing";

        _playbackBar.PropertyChanged += OnPlaybackBarPropertyChanged;
        _service.QueueItemsUpdated += OnQueueItemsUpdated;
        _nav.StateChanged += OnNavigationStateChanged;
    }

    public BulkObservableCollection<string> Genres { get; } = [];
    public BulkObservableCollection<string> QualityTags { get; } = [];
    public BulkObservableCollection<QueueTrackItemViewModel> QueueItems { get; } = [];
    public BulkObservableCollection<QueueTrackItemViewModel> ActiveQueueItems { get; } = [];
    public BulkObservableCollection<QueueTrackItemViewModel> PlayedQueueItems { get; } = [];
    public BulkObservableCollection<LyricLineViewModel> LyricLines { get; } = [];

    public event Action<int>? ActiveLyricIndexChanged;

    [ObservableProperty]
    public partial string TrackTitle { get; set; } = "Nothing playing";

    [ObservableProperty]
    public partial string ArtistName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AlbumName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string YearText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AlbumAndYearText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? LargeArtworkUrl { get; set; }

    [ObservableProperty]
    public partial bool HasCurrentTrack { get; set; }

    [ObservableProperty]
    public partial bool HasArtist { get; set; }

    [ObservableProperty]
    public partial bool HasAlbumOrYear { get; set; }

    [ObservableProperty]
    public partial bool HasGenres { get; set; }

    [ObservableProperty]
    public partial bool HasQualityTags { get; set; }

    [ObservableProperty]
    public partial bool CanOpenArtist { get; set; }

    [ObservableProperty]
    public partial bool CanOpenAlbum { get; set; }

    public enum NowPlayingTab
    {
        Queue,
        Played,
        Lyrics
    }

    [ObservableProperty]
    public partial NowPlayingTab SelectedTab { get; set; } = NowPlayingTab.Queue;

    public bool ShowQueue => SelectedTab == NowPlayingTab.Queue;
    public bool ShowPlayed => SelectedTab == NowPlayingTab.Played;

    public bool ShowLyrics
    {
        get => SelectedTab == NowPlayingTab.Lyrics;
        set => SelectedTab = value ? NowPlayingTab.Lyrics : NowPlayingTab.Queue;
    }

    [ObservableProperty]
    public partial bool IsLoadingQueue { get; set; }

    [ObservableProperty]
    public partial bool HasQueueItems { get; set; }

    [ObservableProperty]
    public partial bool HasActiveQueueItems { get; set; }

    [ObservableProperty]
    public partial bool HasPlayedItems { get; set; }

    [ObservableProperty]
    public partial string QueueSummaryText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PlayedSummaryText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SaveQueuePlaylistName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsLoadingLyrics { get; set; }

    [ObservableProperty]
    public partial bool HasLyrics { get; set; }

    [ObservableProperty]
    public partial bool IsSyncedLyrics { get; set; }

    [ObservableProperty]
    public partial string LyricsBadgeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string LyricsStatusMessage { get; set; } = "Select a playing track to view lyrics.";

    [ObservableProperty]
    public partial int ActiveLyricIndex { get; set; } = -1;

    [ObservableProperty]
    public partial double LyricsOffsetSeconds { get; set; }

    public string LyricsOffsetText => LyricsOffsetSeconds == 0 ? "0.0s" : $"{LyricsOffsetSeconds:+0.0;-0.0}s";

    partial void OnLyricsOffsetSecondsChanged(double value)
    {
        OnPropertyChanged(nameof(LyricsOffsetText));
        if (IsSyncedLyrics && _parsedLines.Count > 0)
        {
            UpdateActiveLyricHighlight(_playbackBar.ElapsedSeconds);
        }
    }

    [RelayCommand]
    private void AdjustLyricsOffsetEarlier() => LyricsOffsetSeconds = Math.Round(LyricsOffsetSeconds - 0.5, 1);

    [RelayCommand]
    private void AdjustLyricsOffsetLater() => LyricsOffsetSeconds = Math.Round(LyricsOffsetSeconds + 0.5, 1);

    [RelayCommand]
    private void ResetLyricsOffset() => LyricsOffsetSeconds = 0;

    public string GetLyricsPlainText()
        => string.Join(Environment.NewLine, LyricLines.Select(l => l.Text));

    partial void OnSelectedTabChanged(NowPlayingTab value)
    {
        OnPropertyChanged(nameof(ShowQueue));
        OnPropertyChanged(nameof(ShowPlayed));
        OnPropertyChanged(nameof(ShowLyrics));

        if (value == NowPlayingTab.Lyrics)
        {
            EnsureLyricsLoaded();
            UpdateActiveLyricHighlight(_playbackBar.ElapsedSeconds);
        }
    }

    public override async Task InitializeAsync()
    {
        _isActive = true;
        _trackDirty = false;
        _queueDirty = false;

        SyncFromPlaybackBar(forceReloadTrack: false);
        if (!IsLoadingQueue || !string.Equals(_lastQueueId, _playbackBar.ActiveQueueId, StringComparison.Ordinal))
        {
            await RefreshQueueAsync();
        }

        if (ShowLyrics)
        {
            EnsureLyricsLoaded();
        }
    }

    private void OnNavigationStateChanged()
    {
        var nowActive = ReferenceEquals(_nav.CurrentPage, this);
        if (nowActive && !_isActive)
        {
            _isActive = true;
            if (_trackDirty)
            {
                _trackDirty = false;
                SyncFromPlaybackBar(forceReloadTrack: false);
            }

            if (_queueDirty)
            {
                _queueDirty = false;
                _ = RefreshQueueAsync();
            }

            if (ShowLyrics)
            {
                EnsureLyricsLoaded();
                UpdateActiveLyricHighlight(_playbackBar.ElapsedSeconds);
            }
        }
        else if (!nowActive && _isActive)
        {
            _isActive = false;
            _trackFetchCts?.Cancel();
            _lyricsCts?.Cancel();
        }
    }

    [RelayCommand]
    private void SelectQueueTab() => SelectedTab = NowPlayingTab.Queue;

    [RelayCommand]
    private void SelectPlayedTab() => SelectedTab = NowPlayingTab.Played;

    [RelayCommand]
    private void SelectLyricsTab() => SelectedTab = NowPlayingTab.Lyrics;

    [RelayCommand]
    private void OpenArtist()
    {
        if (_currentArtist is { ItemId.Length: > 0, Provider.Length: > 0 } artist)
        {
            _nav.OpenArtist(artist);
        }
    }

    [RelayCommand]
    private void OpenAlbum()
    {
        if (_currentAlbum is { ItemId.Length: > 0, Provider.Length: > 0 } album)
        {
            _nav.OpenAlbum(album);
        }
    }

    public bool IsFavorite => _playbackBar.IsCurrentTrackFavorite;
    public bool CanToggleFavorite => _playbackBar.CanToggleCurrentFavorite;
    public bool CanControlPlayback => _playbackBar.CanControlPlayback;
    public PlaybackBarViewModel PlaybackBar => _playbackBar;

    [RelayCommand]
    private Task ToggleFavoriteAsync() => _playbackBar.ToggleCurrentFavoriteCommand.ExecuteAsync(null);

    [RelayCommand]
    private Task StartRadioAsync() => _playbackBar.StartCurrentTrackRadioAsync();

    [RelayCommand]
    private Task StopPlaybackAsync() => _playbackBar.StopAsync();

    [RelayCommand]
    private Task SkipBack10Async() => _playbackBar.SkipBack10Async();

    [RelayCommand]
    private Task SkipForward10Async() => _playbackBar.SkipForward10Async();

    private void OnPlaybackBarPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_isActive)
        {
            switch (e.PropertyName)
            {
                case nameof(PlaybackBarViewModel.ActiveQueue):
                    _trackDirty = true;
                    _queueDirty = true;
                    break;

                case nameof(PlaybackBarViewModel.SelectedPlayer):
                case nameof(PlaybackBarViewModel.TrackTitle):
                case nameof(PlaybackBarViewModel.TrackSubtitle):
                case nameof(PlaybackBarViewModel.ArtworkUrl):
                    _trackDirty = true;
                    break;
            }
            return;
        }

        switch (e.PropertyName)
        {
            case nameof(PlaybackBarViewModel.IsCurrentTrackFavorite):
                OnPropertyChanged(nameof(IsFavorite));
                break;

            case nameof(PlaybackBarViewModel.CanToggleCurrentFavorite):
                OnPropertyChanged(nameof(CanToggleFavorite));
                break;

            case nameof(PlaybackBarViewModel.CanControlPlayback):
                OnPropertyChanged(nameof(CanControlPlayback));
                break;

            case nameof(PlaybackBarViewModel.ElapsedSeconds):
                if (IsSyncedLyrics && _parsedLines.Count > 0)
                {
                    UpdateActiveLyricHighlight(_playbackBar.ElapsedSeconds);
                }
                break;

            case nameof(PlaybackBarViewModel.ActiveQueue):
                SyncFromPlaybackBar(forceReloadTrack: false);
                UpdateQueueHighlight();
                if (!string.Equals(_lastQueueId, _playbackBar.ActiveQueueId, StringComparison.Ordinal))
                {
                    _ = RefreshQueueAsync();
                }
                break;

            case nameof(PlaybackBarViewModel.SelectedPlayer):
            case nameof(PlaybackBarViewModel.TrackTitle):
            case nameof(PlaybackBarViewModel.TrackSubtitle):
            case nameof(PlaybackBarViewModel.ArtworkUrl):
                SyncFromPlaybackBar(forceReloadTrack: false);
                break;
        }
    }

    private void OnQueueItemsUpdated(string queueId)
    {
        if (!string.Equals(queueId, _playbackBar.ActiveQueueId, StringComparison.Ordinal))
        {
            return;
        }

        if (!_isActive)
        {
            _queueDirty = true;
            return;
        }

        _ = RefreshQueueAsync();
    }

    private void SyncFromPlaybackBar(bool forceReloadTrack)
    {
        var currentItem = _playbackBar.ActiveQueue?.CurrentItem;
        var currentMedia = _playbackBar.SelectedPlayer?.Model.CurrentMedia;

        if (currentItem is null && currentMedia is null)
        {
            ClearCurrentTrackState();
            return;
        }

        var trackKey = BuildTrackKey(currentItem, currentMedia);
        var isNewTrack = forceReloadTrack || !string.Equals(_lastTrackKey, trackKey, StringComparison.Ordinal);

        if (!isNewTrack)
        {
            // Keep large artwork fresh if URL arrived later.
            if (LargeArtworkUrl is null || !string.Equals(_lastBarArtworkUrl, _playbackBar.ArtworkUrl, StringComparison.Ordinal))
            {
                _lastBarArtworkUrl = _playbackBar.ArtworkUrl;
                var refreshedArt = ResolveLargeArtworkUrl(currentItem, currentMedia);
                if (!string.IsNullOrWhiteSpace(refreshedArt))
                {
                    LargeArtworkUrl = refreshedArt;
                }
            }
            return;
        }

        _lastTrackKey = trackKey;
        _currentFullTrack = null;
        _loadedLyricsTrackKey = null;
        ClearLyricsState("Loading lyrics...");

        ApplyImmediateTrackInfo(currentItem, currentMedia);
        _ = LoadTrackDetailsAsync(currentItem, trackKey);
    }

    private void ApplyImmediateTrackInfo(QueuedItem? currentItem, CurrentMedia? currentMedia)
    {
        var mi = currentItem?.MediaItem;

        TrackTitle = !string.IsNullOrWhiteSpace(mi?.Name)
            ? mi.Name
            : (!string.IsNullOrWhiteSpace(currentItem?.Name)
                ? currentItem.Name
                : (!string.IsNullOrWhiteSpace(currentMedia?.Title) ? currentMedia.Title : "Unknown track"));

        _currentArtist = mi?.Artists?.FirstOrDefault();
        _currentAlbum = mi?.Album;

        ArtistName = mi?.Artists is { Count: > 0 }
            ? string.Join(", ", mi.Artists.Select(a => a.Name).Where(n => !string.IsNullOrWhiteSpace(n)))
            : (currentMedia?.Artist ?? string.Empty);

        AlbumName = mi?.Album?.Name ?? currentMedia?.Album ?? string.Empty;
        YearText = TrackMetadataFormatter.ExtractYearText(null, mi) ?? string.Empty;
        UpdateCompositeTrackFlags();

        Genres.ReplaceAll(TrackMetadataFormatter.ExtractGenres(null, mi));
        HasGenres = Genres.Count > 0;

        QualityTags.ReplaceAll(TrackMetadataFormatter.BuildQualityTags(currentItem, null));
        HasQualityTags = QualityTags.Count > 0;

        _lastBarArtworkUrl = _playbackBar.ArtworkUrl;
        LargeArtworkUrl = ResolveLargeArtworkUrl(currentItem, currentMedia);
        HasCurrentTrack = true;

        var inlineLyrics = ExtractLyricsFromMetadata(mi?.Metadata);
        if (inlineLyrics is { HasSyncedLyrics: true })
        {
            _loadedLyricsTrackKey = _lastTrackKey;
            ApplyLyricsResult(inlineLyrics);
        }
        else if (inlineLyrics is { HasPlainLyrics: true } && ShowLyrics)
        {
            ApplyLyricsResult(inlineLyrics);
        }
    }

    private async Task LoadTrackDetailsAsync(QueuedItem? currentItem, string trackKey)
    {
        _trackFetchCts?.Cancel();
        _trackFetchCts?.Dispose();
        var cts = new CancellationTokenSource();
        var token = cts.Token;
        _trackFetchCts = cts;

        var candidates = BuildTrackCandidates(currentItem);
        Track? fetched = null;

        foreach (var (itemId, provider) in candidates)
        {
            if (token.IsCancellationRequested || _isDisposed)
            {
                return;
            }

            try
            {
                fetched = await _service.GetTrackAsync(itemId, provider);
                if (fetched is not null)
                {
                    break;
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Track details fetch failed for {Provider}::{ItemId}.", provider, itemId);
            }
        }

        if (token.IsCancellationRequested || _isDisposed || !string.Equals(_lastTrackKey, trackKey, StringComparison.Ordinal))
        {
            return;
        }

        DispatchToUi(() =>
        {
            if (token.IsCancellationRequested || _isDisposed || !string.Equals(_lastTrackKey, trackKey, StringComparison.Ordinal))
            {
                return;
            }

            if (fetched is not null)
            {
                _currentFullTrack = fetched;
                ApplyFullTrackDetails(currentItem, fetched);
            }

            if (ShowLyrics)
            {
                EnsureLyricsLoaded();
            }
        });
    }

    private void ApplyFullTrackDetails(QueuedItem? currentItem, Track fullTrack)
    {
        var mi = currentItem?.MediaItem;

        if (!string.IsNullOrWhiteSpace(fullTrack.Name))
        {
            TrackTitle = fullTrack.Name;
        }

        if (fullTrack.Artists is { Count: > 0 })
        {
            _currentArtist = fullTrack.Artists[0];
            ArtistName = string.Join(", ", fullTrack.Artists.Select(a => a.Name).Where(n => !string.IsNullOrWhiteSpace(n)));
        }

        if (fullTrack.Album is not null)
        {
            _currentAlbum = fullTrack.Album;
            if (!string.IsNullOrWhiteSpace(fullTrack.Album.Name))
            {
                AlbumName = fullTrack.Album.Name;
            }
        }

        var year = TrackMetadataFormatter.ExtractYearText(fullTrack, mi);
        if (!string.IsNullOrWhiteSpace(year))
        {
            YearText = year;
        }

        UpdateCompositeTrackFlags();

        var genres = TrackMetadataFormatter.ExtractGenres(fullTrack, mi);
        if (genres.Count > 0)
        {
            Genres.ReplaceAll(genres);
            HasGenres = true;
        }

        var qualityTags = TrackMetadataFormatter.BuildQualityTags(currentItem, fullTrack);
        if (qualityTags.Count > 0)
        {
            QualityTags.ReplaceAll(qualityTags);
            HasQualityTags = true;
        }

        var art = ImageUrlHelper.ResolveMediaImageUrl(fullTrack, _service.CurrentServerUrl, 512);
        if (!string.IsNullOrWhiteSpace(art))
        {
            LargeArtworkUrl = art;
        }
    }

    private void UpdateCompositeTrackFlags()
    {
        HasArtist = !string.IsNullOrWhiteSpace(ArtistName);
        var parts = new[] { AlbumName, YearText }.Where(s => !string.IsNullOrWhiteSpace(s));
        AlbumAndYearText = string.Join(" · ", parts);
        HasAlbumOrYear = !string.IsNullOrWhiteSpace(AlbumAndYearText);
        CanOpenArtist = _currentArtist is { ItemId.Length: > 0, Provider.Length: > 0 };
        CanOpenAlbum = _currentAlbum is { ItemId.Length: > 0, Provider.Length: > 0 };
    }

    private void ClearCurrentTrackState()
    {
        _trackFetchCts?.Cancel();
        _lyricsCts?.Cancel();
        _lastTrackKey = null;
        _loadedLyricsTrackKey = null;
        _currentArtist = null;
        _currentAlbum = null;
        _currentFullTrack = null;

        TrackTitle = "Nothing playing";
        ArtistName = string.Empty;
        AlbumName = string.Empty;
        YearText = string.Empty;
        AlbumAndYearText = string.Empty;
        LargeArtworkUrl = null;
        HasCurrentTrack = false;
        HasArtist = false;
        HasAlbumOrYear = false;
        CanOpenArtist = false;
        CanOpenAlbum = false;
        Genres.Clear();
        HasGenres = false;
        QualityTags.Clear();
        HasQualityTags = false;
        ClearLyricsState("Select a playing track to view lyrics.");
    }

    private void ClearLyricsState(string statusMessage)
    {
        _parsedLines = [];
        LyricLines.Clear();
        HasLyrics = false;
        IsSyncedLyrics = false;
        IsLoadingLyrics = false;
        LyricsBadgeText = string.Empty;
        LyricsStatusMessage = statusMessage;
        ActiveLyricIndex = -1;
    }

    private string? ResolveLargeArtworkUrl(QueuedItem? currentItem, CurrentMedia? currentMedia)
    {
        var url = ImageUrlHelper.ResolveMediaImageUrl(currentItem?.MediaItem, _service.CurrentServerUrl, 512)
                  ?? ImageUrlHelper.ResolveImage(currentItem?.Image, _service.CurrentServerUrl, 512)
                  ?? ImageUrlHelper.ResolveCurrentMediaImageUrl(currentMedia, _service.CurrentServerUrl, 512);
        return url ?? _playbackBar.ArtworkUrl;
    }

    private static string BuildTrackKey(QueuedItem? currentItem, CurrentMedia? currentMedia)
    {
        if (!string.IsNullOrWhiteSpace(currentItem?.QueueItemId))
        {
            return $"qi::{currentItem.QueueItemId}";
        }

        if (currentItem?.MediaItem is { ItemId.Length: > 0 } mi)
        {
            return $"mi::{mi.Provider}::{mi.ItemId}";
        }

        return $"cm::{currentMedia?.Uri ?? currentMedia?.Title ?? string.Empty}::{currentMedia?.Artist ?? string.Empty}";
    }

    private static List<(string ItemId, string Provider)> BuildTrackCandidates(QueuedItem? currentItem)
    {
        var candidates = new List<(string ItemId, string Provider)>();
        if (currentItem is null)
        {
            return candidates;
        }

        void Add(string? itemId, string? provider)
        {
            if (string.IsNullOrWhiteSpace(itemId) || string.IsNullOrWhiteSpace(provider))
            {
                return;
            }

            var pair = (itemId.Trim(), provider.Trim());
            if (!candidates.Contains(pair))
            {
                candidates.Add(pair);
            }
        }

        Add(currentItem.MediaItem?.ItemId, currentItem.MediaItem?.Provider);

        var firstMapping = currentItem.MediaItem?.ProviderMappings?.FirstOrDefault();
        if (firstMapping is not null)
        {
            Add(firstMapping.ItemId, firstMapping.ProviderInstance);
            Add(firstMapping.ItemId, firstMapping.ProviderDomain);
        }

        Add(currentItem.StreamDetails?.ItemId, currentItem.StreamDetails?.Provider);
        return candidates;
    }

    private static TrackLyricsResult? ExtractLyricsFromMetadata(Metadata? metadata)
    {
        if (metadata is null)
        {
            return null;
        }

        var result = new TrackLyricsResult(metadata.Lyrics, metadata.LrcLyrics);
        return result.HasAnyLyrics ? result : null;
    }

    private static Track? BuildFallbackTrack(MediaItem? mediaItem)
    {
        if (mediaItem is null)
        {
            return null;
        }

        return new Track
        {
            ItemId = mediaItem.ItemId,
            Provider = mediaItem.Provider,
            Name = mediaItem.Name,
            Version = mediaItem.Version,
            Uri = mediaItem.Uri,
            ExternalIds = mediaItem.ExternalIds,
            IsPlayable = mediaItem.IsPlayable,
            MediaType = mediaItem.MediaType,
            ProviderMappings = mediaItem.ProviderMappings,
            Metadata = mediaItem.Metadata,
            Favorite = mediaItem.Favorite,
            Year = mediaItem.Year,
            Image = mediaItem.Image,
            Artists = mediaItem.Artists,
            Album = mediaItem.Album,
            Duration = mediaItem.Duration is > 0 ? (int)Math.Round(mediaItem.Duration.Value) : 0,
            DiscNumber = mediaItem.DiscNumber ?? 0,
            TrackNumber = mediaItem.TrackNumber ?? 0
        };
    }

    private static void DispatchToUi(Action action) => UiThread.PostOrInvoke(action);

    public void ResetForSignOut()
    {
        Interlocked.Increment(ref _queueLoadVersion);
        _isActive = false;
        _trackDirty = true;
        _queueDirty = true;
        _lastTrackKey = null;
        _lastQueueId = null;
        _loadedLyricsTrackKey = null;
        _inFlightLyricsTrackKey = null;
        _lastBarArtworkUrl = null;
        _currentArtist = null;
        _currentAlbum = null;
        _currentFullTrack = null;
        _lastHighlightedQueueIndex = -1;

        _trackFetchCts?.Cancel();
        _trackFetchCts?.Dispose();
        _trackFetchCts = null;
        _lyricsCts?.Cancel();
        _lyricsCts?.Dispose();
        _lyricsCts = null;

        TrackTitle = "Nothing playing";
        ArtistName = string.Empty;
        AlbumName = string.Empty;
        YearText = string.Empty;
        AlbumAndYearText = string.Empty;
        LargeArtworkUrl = null;
        HasCurrentTrack = false;
        HasArtist = false;
        HasAlbumOrYear = false;
        IsLoadingQueue = false;
        IsLoadingLyrics = false;
        Genres.Clear();
        HasGenres = false;
        QualityTags.Clear();
        HasQualityTags = false;
        QueueItems.Clear();
        ActiveQueueItems.Clear();
        PlayedQueueItems.Clear();
        HasQueueItems = false;
        HasActiveQueueItems = false;
        HasPlayedItems = false;
        QueueSummaryText = string.Empty;
        PlayedSummaryText = string.Empty;
        ClearLyricsState("Select a playing track to view lyrics.");
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _isActive = false;
        _playbackBar.PropertyChanged -= OnPlaybackBarPropertyChanged;
        _service.QueueItemsUpdated -= OnQueueItemsUpdated;
        _nav.StateChanged -= OnNavigationStateChanged;
        _trackFetchCts?.Cancel();
        _trackFetchCts?.Dispose();
        _trackFetchCts = null;
        _lyricsCts?.Cancel();
        _lyricsCts?.Dispose();
        _lyricsCts = null;
    }
}
