using System.ComponentModel;
using Avalonia;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed partial class NowPlayingViewModel : PageViewModelBase, IDisposable
{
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

    [RelayCommand]
    private async Task RefreshQueueAsync()
    {
        var queueId = _playbackBar.ActiveQueueId;
        var version = Interlocked.Increment(ref _queueLoadVersion);

        if (string.IsNullOrWhiteSpace(queueId))
        {
            _lastHighlightedQueueIndex = -1;
            QueueItems.Clear();
            ActiveQueueItems.Clear();
            PlayedQueueItems.Clear();
            HasQueueItems = false;
            HasActiveQueueItems = false;
            HasPlayedItems = false;
            QueueSummaryText = string.Empty;
            PlayedSummaryText = string.Empty;
            _lastQueueId = null;
            IsLoadingQueue = false;
            return;
        }

        _lastQueueId = queueId;
        IsLoadingQueue = true;
        try
        {
            var serverUrl = _service.CurrentServerUrl;
            var vms = await Task.Run(async () =>
            {
                var items = await _service.GetQueueItemsAsync(queueId).ConfigureAwait(false);
                var list = new List<QueueTrackItemViewModel>(items.Count);
                for (var i = 0; i < items.Count; i++)
                {
                    list.Add(new QueueTrackItemViewModel(items[i], i, serverUrl));
                }

                return list;
            });

            if (_isDisposed || version != Volatile.Read(ref _queueLoadVersion))
            {
                return;
            }

            DispatchToUi(() =>
            {
                if (_isDisposed || version != Volatile.Read(ref _queueLoadVersion))
                {
                    return;
                }

                _lastHighlightedQueueIndex = -1;
                QueueItems.ReplaceAll(vms);
                HasQueueItems = QueueItems.Count > 0;
                UpdateQueueHighlight();
                UpdateQueueSummaryText();
            });
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to load queue items for {QueueId}.", queueId);
            DispatchToUi(() =>
            {
                if (_isDisposed || version != Volatile.Read(ref _queueLoadVersion))
                {
                    return;
                }

                _lastHighlightedQueueIndex = -1;
                QueueItems.Clear();
                ActiveQueueItems.Clear();
                PlayedQueueItems.Clear();
                HasQueueItems = false;
                HasActiveQueueItems = false;
                HasPlayedItems = false;
                QueueSummaryText = "Could not load queue";
                PlayedSummaryText = string.Empty;
            });
        }
        finally
        {
            DispatchToUi(() =>
            {
                if (!_isDisposed && version == Volatile.Read(ref _queueLoadVersion))
                {
                    IsLoadingQueue = false;
                }
            });
        }
    }

    [RelayCommand]
    private async Task PlayQueueItemAsync(QueueTrackItemViewModel? item)
    {
        var queueId = _playbackBar.ActiveQueueId;
        if (item is null || string.IsNullOrWhiteSpace(queueId))
        {
            return;
        }

        var target = !string.IsNullOrWhiteSpace(item.QueueItemId)
            ? item.QueueItemId
            : item.QueueIndex.ToString();

        try
        {
            await _service.PlayQueueItemAsync(queueId, target);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to play queue item {Target} on queue {QueueId}.", target, queueId);
            _playbackBar.StatusError = ex.Message;
        }
    }

    public void EnsureQueueLoadedForDrawer()
    {
        if (_queueDirty || QueueItems.Count == 0 || !string.Equals(_lastQueueId, _playbackBar.ActiveQueueId, StringComparison.Ordinal))
        {
            _queueDirty = false;
            _ = RefreshQueueAsync();
        }
    }

    [RelayCommand]
    private async Task RemoveQueueItemAsync(QueueTrackItemViewModel? item)
    {
        var queueId = _playbackBar.ActiveQueueId;
        if (item is null || string.IsNullOrWhiteSpace(queueId))
        {
            return;
        }

        var target = !string.IsNullOrWhiteSpace(item.QueueItemId)
            ? item.QueueItemId
            : item.QueueIndex.ToString();

        try
        {
            await _service.RemoveQueueItemAsync(queueId, target);
            QueueItems.Remove(item);
            HasQueueItems = QueueItems.Count > 0;
            UpdateQueueHighlight();
            UpdateQueueSummaryText();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to remove queue item {Target} on queue {QueueId}.", target, queueId);
            _playbackBar.StatusError = ex.Message;
        }
    }

    [RelayCommand]
    private async Task MoveQueueItemUpAsync(QueueTrackItemViewModel? item)
    {
        var queueId = _playbackBar.ActiveQueueId;
        if (item is null || string.IsNullOrWhiteSpace(queueId) || string.IsNullOrWhiteSpace(item.QueueItemId))
        {
            return;
        }

        var index = QueueItems.IndexOf(item);
        if (index <= 0)
        {
            return;
        }

        try
        {
            await _service.MoveQueueItemAsync(queueId, item.QueueItemId, -1);
            await RefreshQueueAsync();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to move queue item {ItemId} up on queue {QueueId}.", item.QueueItemId, queueId);
            _playbackBar.StatusError = ex.Message;
        }
    }

    [RelayCommand]
    private async Task MoveQueueItemDownAsync(QueueTrackItemViewModel? item)
    {
        var queueId = _playbackBar.ActiveQueueId;
        if (item is null || string.IsNullOrWhiteSpace(queueId) || string.IsNullOrWhiteSpace(item.QueueItemId))
        {
            return;
        }

        var index = QueueItems.IndexOf(item);
        if (index < 0 || index >= QueueItems.Count - 1)
        {
            return;
        }

        try
        {
            await _service.MoveQueueItemAsync(queueId, item.QueueItemId, 1);
            await RefreshQueueAsync();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to move queue item {ItemId} down on queue {QueueId}.", item.QueueItemId, queueId);
            _playbackBar.StatusError = ex.Message;
        }
    }

    [RelayCommand]
    private async Task ClearQueueAsync()
    {
        var queueId = _playbackBar.ActiveQueueId;
        if (string.IsNullOrWhiteSpace(queueId))
        {
            return;
        }

        try
        {
            await _service.ClearQueueAsync(queueId);
            _lastHighlightedQueueIndex = -1;
            QueueItems.Clear();
            ActiveQueueItems.Clear();
            PlayedQueueItems.Clear();
            HasQueueItems = false;
            HasActiveQueueItems = false;
            HasPlayedItems = false;
            UpdateQueueSummaryText();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to clear queue {QueueId}.", queueId);
            _playbackBar.StatusError = ex.Message;
        }
    }

    [RelayCommand]
    private async Task SaveQueueAsPlaylistAsync()
    {
        var queueId = _playbackBar.ActiveQueueId;
        var name = SaveQueuePlaylistName.Trim();
        if (string.IsNullOrWhiteSpace(queueId) || string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        try
        {
            await _service.SaveQueueAsPlaylistAsync(queueId, name);
            SaveQueuePlaylistName = string.Empty;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to save queue {QueueId} as playlist {Name}.", queueId, name);
            _playbackBar.StatusError = ex.Message;
        }
    }

    private void UpdateQueueSummaryText()
    {
        if (QueueItems.Count == 0)
        {
            QueueSummaryText = "Queue is empty";
            PlayedSummaryText = "No played tracks";
            return;
        }

        if (ActiveQueueItems.Count == 0)
        {
            QueueSummaryText = "Queue is empty";
        }
        else
        {
            var remainingSeconds = 0.0;
            foreach (var item in ActiveQueueItems)
            {
                remainingSeconds += item.DurationSeconds;
            }

            var countLabel = ActiveQueueItems.Count == 1 ? "1 track in queue" : $"{ActiveQueueItems.Count} tracks in queue";
            QueueSummaryText = remainingSeconds > 0
                ? $"{countLabel} · {TrackRowViewModel.FormatTime(remainingSeconds)} remaining"
                : countLabel;
        }

        PlayedSummaryText = PlayedQueueItems.Count switch
        {
            0 => "No played tracks",
            1 => "1 played track",
            _ => $"{PlayedQueueItems.Count} played tracks"
        };
    }

    [RelayCommand]
    private async Task SeekToLyricAsync(LyricLineViewModel? line)
    {
        var queueId = _playbackBar.ActiveQueueId;
        if (line?.Timestamp is not { } timestamp || string.IsNullOrWhiteSpace(queueId))
        {
            return;
        }

        try
        {
            var seconds = (int)Math.Max(0, Math.Floor(timestamp.TotalSeconds));
            await _service.SeekAsync(queueId, seconds);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to seek to lyric timestamp {Timestamp}.", timestamp);
        }
    }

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

    private void EnsureLyricsLoaded()
    {
        var trackKey = _lastTrackKey;
        if (string.IsNullOrWhiteSpace(trackKey))
        {
            ClearLyricsState("Select a playing track to view lyrics.");
            return;
        }

        if (string.Equals(_loadedLyricsTrackKey, trackKey, StringComparison.Ordinal) ||
            string.Equals(_inFlightLyricsTrackKey, trackKey, StringComparison.Ordinal))
        {
            return;
        }

        var currentItem = _playbackBar.ActiveQueue?.CurrentItem;
        var metadataResult = ExtractLyricsFromMetadata(_currentFullTrack?.Metadata)
                             ?? ExtractLyricsFromMetadata(currentItem?.MediaItem?.Metadata);

        if (metadataResult is { HasSyncedLyrics: true })
        {
            _loadedLyricsTrackKey = trackKey;
            ApplyLyricsResult(metadataResult);
            return;
        }

        var trackForLookup = _currentFullTrack ?? BuildFallbackTrack(currentItem?.MediaItem);
        if (trackForLookup is null)
        {
            if (metadataResult is { HasPlainLyrics: true })
            {
                _loadedLyricsTrackKey = trackKey;
                ApplyLyricsResult(metadataResult);
            }
            else
            {
                _loadedLyricsTrackKey = trackKey;
                ClearLyricsState("No lyrics available for this track.");
            }
            return;
        }

        _ = FetchLyricsFromApiAsync(trackForLookup, metadataResult, trackKey);
    }

    private async Task FetchLyricsFromApiAsync(Track track, TrackLyricsResult? fallbackMetadataLyrics, string trackKey)
    {
        _lyricsCts?.Cancel();
        _lyricsCts?.Dispose();
        var cts = new CancellationTokenSource();
        var token = cts.Token;
        _lyricsCts = cts;
        _inFlightLyricsTrackKey = trackKey;

        IsLoadingLyrics = true;
        LyricsStatusMessage = "Loading lyrics...";

        TrackLyricsResult? apiResult = null;
        try
        {
            apiResult = await _service.GetTrackLyricsAsync(track, token);
        }
        catch (OperationCanceledException)
        {
            if (ReferenceEquals(_lyricsCts, cts))
            {
                _inFlightLyricsTrackKey = null;
                IsLoadingLyrics = false;
            }
            return;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Lyrics lookup failed for track {ItemId}.", track.ItemId);
        }

        if (token.IsCancellationRequested || _isDisposed || !string.Equals(_lastTrackKey, trackKey, StringComparison.Ordinal))
        {
            if (ReferenceEquals(_lyricsCts, cts))
            {
                _inFlightLyricsTrackKey = null;
                IsLoadingLyrics = false;
            }
            return;
        }

        var resolved = apiResult switch
        {
            { HasSyncedLyrics: true } => apiResult,
            { HasPlainLyrics: true } when fallbackMetadataLyrics is not { HasSyncedLyrics: true } => apiResult,
            _ => fallbackMetadataLyrics ?? apiResult
        };

        DispatchToUi(() =>
        {
            if (token.IsCancellationRequested || _isDisposed || !string.Equals(_lastTrackKey, trackKey, StringComparison.Ordinal))
            {
                return;
            }

            if (ReferenceEquals(_lyricsCts, cts))
            {
                _inFlightLyricsTrackKey = null;
            }
            _loadedLyricsTrackKey = trackKey;
            IsLoadingLyrics = false;

            if (resolved is { HasAnyLyrics: true })
            {
                ApplyLyricsResult(resolved);
            }
            else
            {
                ClearLyricsState("No lyrics available for this track.");
            }
        });
    }

    private void ApplyLyricsResult(TrackLyricsResult result)
    {
        IReadOnlyList<LyricLine> parsed = [];
        var synced = false;

        if (result.HasSyncedLyrics)
        {
            parsed = LrcParser.ParseLrc(result.SyncedLrcLyrics);
            synced = parsed.Count > 0;
        }

        if (parsed.Count == 0 && result.HasPlainLyrics)
        {
            parsed = LrcParser.ParsePlainLyrics(result.PlainLyrics);
            synced = false;
        }

        _parsedLines = parsed;
        if (parsed.Count == 0)
        {
            ClearLyricsState("No lyrics available for this track.");
            return;
        }

        var lineVms = new List<LyricLineViewModel>(parsed.Count);
        foreach (var line in parsed)
        {
            lineVms.Add(new LyricLineViewModel(line.Timestamp, line.Text));
        }

        LyricLines.ReplaceAll(lineVms);
        HasLyrics = true;
        IsSyncedLyrics = synced;
        LyricsBadgeText = synced ? "Synced" : "Unsynced";
        LyricsStatusMessage = string.Empty;
        ActiveLyricIndex = -1;

        if (synced)
        {
            UpdateActiveLyricHighlight(_playbackBar.ElapsedSeconds);
        }
    }

    private void UpdateActiveLyricHighlight(double elapsedSeconds)
    {
        if (!IsSyncedLyrics || _parsedLines.Count == 0 || LyricLines.Count != _parsedLines.Count)
        {
            return;
        }

        var adjusted = Math.Max(0, elapsedSeconds + LyricsOffsetSeconds);
        var nextIndex = LrcParser.FindActiveLineIndex(_parsedLines, TimeSpan.FromSeconds(adjusted));
        var prev = ActiveLyricIndex;
        if (nextIndex == prev)
        {
            return;
        }

        if (prev >= 0 && prev < LyricLines.Count && nextIndex == prev + 1 && nextIndex < LyricLines.Count)
        {
            LyricLines[prev].IsActive = false;
            LyricLines[prev].IsPast = true;
            LyricLines[nextIndex].IsPast = false;
            LyricLines[nextIndex].IsActive = true;
        }
        else
        {
            if (prev >= 0 && prev < LyricLines.Count)
            {
                LyricLines[prev].IsActive = false;
            }

            if (nextIndex >= 0 && nextIndex < LyricLines.Count)
            {
                LyricLines[nextIndex].IsActive = true;
                LyricLines[nextIndex].IsPast = false;
            }

            if (prev < 0)
            {
                var limit = Math.Min(nextIndex, LyricLines.Count);
                for (var i = 0; i < limit; i++)
                {
                    LyricLines[i].IsPast = true;
                }
            }
            else if (nextIndex < 0)
            {
                var limit = Math.Min(prev, LyricLines.Count - 1);
                for (var i = 0; i <= limit; i++)
                {
                    LyricLines[i].IsPast = false;
                }
            }
            else if (nextIndex > prev)
            {
                var limit = Math.Min(nextIndex, LyricLines.Count);
                for (var i = prev; i < limit; i++)
                {
                    LyricLines[i].IsPast = true;
                }
            }
            else
            {
                var limit = Math.Min(prev, LyricLines.Count - 1);
                for (var i = nextIndex; i <= limit; i++)
                {
                    LyricLines[i].IsPast = false;
                }
            }
        }

        ActiveLyricIndex = nextIndex;
        ActiveLyricIndexChanged?.Invoke(nextIndex);
    }

    private void UpdateQueueHighlight()
    {
        if (QueueItems.Count == 0)
        {
            _lastHighlightedQueueIndex = -1;
            ActiveQueueItems.Clear();
            PlayedQueueItems.Clear();
            HasActiveQueueItems = false;
            HasPlayedItems = false;
            UpdateQueueSummaryText();
            return;
        }

        var activeQueue = _playbackBar.ActiveQueue;
        var currentItemId = activeQueue?.CurrentItem?.QueueItemId;
        var nextItemId = activeQueue?.NextItem?.QueueItemId;
        var currentIndex = activeQueue?.CurrentIndex;
        var ended = activeQueue?.Ended ?? false;

        // Pass 1: locate the currently playing item inside QueueItems by QueueItemId first,
        // then fall back to QueueIndex == currentIndex.
        var matchedIndex = -1;
        if (!ended)
        {
            if (!string.IsNullOrEmpty(currentItemId))
            {
                for (var i = 0; i < QueueItems.Count; i++)
                {
                    if (string.Equals(QueueItems[i].QueueItemId, currentItemId, StringComparison.Ordinal))
                    {
                        matchedIndex = i;
                        break;
                    }
                }
            }

            if (matchedIndex < 0 && currentIndex.HasValue)
            {
                for (var i = 0; i < QueueItems.Count; i++)
                {
                    if (QueueItems[i].QueueIndex == currentIndex.Value)
                    {
                        matchedIndex = i;
                        break;
                    }
                }
            }
        }

        // Pass 2: derive IsCurrent / IsPlayed / IsNext from list position relative to matchedIndex.
        // Using list position avoids misclassifying upcoming tracks as played when item.Index is missing or 0.
        var firstPlayedIndex = -1;
        var firstUpNextIndex = -1;

        for (var i = 0; i < QueueItems.Count; i++)
        {
            var row = QueueItems[i];
            var isCurrent = !ended && i == matchedIndex;
            var isPlayed = ended || (matchedIndex >= 0
                ? i < matchedIndex
                : currentIndex.HasValue && row.QueueIndex < currentIndex.Value);

            var isNext = !ended && !isCurrent && !isPlayed && (
                (!string.IsNullOrEmpty(nextItemId) && string.Equals(row.QueueItemId, nextItemId, StringComparison.Ordinal)) ||
                (string.IsNullOrEmpty(nextItemId) && matchedIndex >= 0 && i == matchedIndex + 1));

            row.IsCurrent = isCurrent;
            row.IsPlayed = isPlayed;
            row.IsNext = isNext;
            row.ShowPlayedHeader = false;
            row.ShowNowPlayingHeader = false;
            row.ShowUpNextHeader = false;

            if (isPlayed && firstPlayedIndex < 0)
            {
                firstPlayedIndex = i;
            }
            else if (!isCurrent && !isPlayed && firstUpNextIndex < 0)
            {
                firstUpNextIndex = i;
            }
        }

        if (firstPlayedIndex >= 0)
        {
            QueueItems[firstPlayedIndex].ShowPlayedHeader = true;
        }

        if (matchedIndex >= 0)
        {
            QueueItems[matchedIndex].ShowNowPlayingHeader = true;
        }

        if (firstUpNextIndex >= 0)
        {
            QueueItems[firstUpNextIndex].ShowUpNextHeader = true;
        }

        var active = new List<QueueTrackItemViewModel>(QueueItems.Count);
        var played = new List<QueueTrackItemViewModel>();
        foreach (var row in QueueItems)
        {
            if (row.IsPlayed)
            {
                played.Add(row);
            }
            else
            {
                active.Add(row);
            }
        }

        ActiveQueueItems.ReplaceAll(active);
        PlayedQueueItems.ReplaceAll(played);
        HasActiveQueueItems = active.Count > 0;
        HasPlayedItems = played.Count > 0;

        _lastHighlightedQueueIndex = matchedIndex;
        UpdateQueueSummaryText();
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

    private static void DispatchToUi(Action action)
    {
        if (Application.Current is null || Dispatcher.UIThread.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.UIThread.Post(action);
        }
    }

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
