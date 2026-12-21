using Avalonia;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.Configuration;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public enum SearchFilterTab
{
    All,
    Tracks,
    Albums,
    Artists,
    Playlists
}

public sealed partial class SearchViewModel : PageViewModelBase, IDisposable
{
    private const int MaxRecentSearches = 10;

    private readonly IMusicAssistantService _service;
    private readonly INavigationService _nav;
    private readonly IAppConfigService? _configService;
    private DispatcherTimer? _debounceTimer;
    private CancellationTokenSource? _debounceCts;
    private int _searchVersion;
    private bool _disposed;

    public SearchViewModel(IMusicAssistantService service, INavigationService nav, IAppConfigService? configService = null)
    {
        _service = service;
        _nav = nav;
        _configService = configService;
        Title = "Search";
        IsEmpty = true;

        if (_configService?.Current.RecentSearches is { Count: > 0 } saved)
        {
            RecentSearches.ReplaceAll(saved.Where(s => !string.IsNullOrWhiteSpace(s)).Take(MaxRecentSearches).ToList());
        }
    }

    [ObservableProperty]
    private string _query = string.Empty;

    [ObservableProperty]
    private bool _libraryOnly;

    [ObservableProperty]
    private SearchFilterTab _selectedFilter = SearchFilterTab.All;

    public BulkObservableCollection<string> RecentSearches { get; } = [];
    public BulkObservableCollection<MediaCardViewModel> Artists { get; } = [];
    public BulkObservableCollection<MediaCardViewModel> Albums { get; } = [];
    public BulkObservableCollection<MediaCardViewModel> Playlists { get; } = [];
    public BulkObservableCollection<TrackRowViewModel> Tracks { get; } = [];

    public bool HasRecentSearches => RecentSearches.Count > 0 && string.IsNullOrWhiteSpace(Query);
    public bool IsFilterAll => SelectedFilter == SearchFilterTab.All;
    public bool IsFilterTracks => SelectedFilter == SearchFilterTab.Tracks;
    public bool IsFilterAlbums => SelectedFilter == SearchFilterTab.Albums;
    public bool IsFilterArtists => SelectedFilter == SearchFilterTab.Artists;
    public bool IsFilterPlaylists => SelectedFilter == SearchFilterTab.Playlists;

    public bool HasArtists => Artists.Count > 0 && (IsFilterAll || IsFilterArtists);
    public bool HasAlbums => Albums.Count > 0 && (IsFilterAll || IsFilterAlbums);
    public bool HasPlaylists => Playlists.Count > 0 && (IsFilterAll || IsFilterPlaylists);
    public bool HasTracks => Tracks.Count > 0 && (IsFilterAll || IsFilterTracks);
    public bool HasAnyResults => Artists.Count > 0 || Albums.Count > 0 || Playlists.Count > 0 || Tracks.Count > 0;

    partial void OnQueryChanged(string value)
    {
        OnPropertyChanged(nameof(HasRecentSearches));
        ScheduleSearch();
    }

    partial void OnSelectedFilterChanged(SearchFilterTab value)
    {
        OnPropertyChanged(nameof(IsFilterAll));
        OnPropertyChanged(nameof(IsFilterTracks));
        OnPropertyChanged(nameof(IsFilterAlbums));
        OnPropertyChanged(nameof(IsFilterArtists));
        OnPropertyChanged(nameof(IsFilterPlaylists));
        NotifyCounts();
    }

    [RelayCommand]
    private void SelectFilterAll() => SelectedFilter = SearchFilterTab.All;

    [RelayCommand]
    private void SelectFilterTracks() => SelectedFilter = SearchFilterTab.Tracks;

    [RelayCommand]
    private void SelectFilterAlbums() => SelectedFilter = SearchFilterTab.Albums;

    [RelayCommand]
    private void SelectFilterArtists() => SelectedFilter = SearchFilterTab.Artists;

    [RelayCommand]
    private void SelectFilterPlaylists() => SelectedFilter = SearchFilterTab.Playlists;

    [RelayCommand]
    private void RunRecentSearch(string? term)
    {
        if (!string.IsNullOrWhiteSpace(term))
        {
            Query = term;
        }
    }

    [RelayCommand]
    private void RemoveRecentSearch(string? term)
    {
        if (string.IsNullOrWhiteSpace(term))
        {
            return;
        }

        RecentSearches.Remove(term);
        OnPropertyChanged(nameof(HasRecentSearches));
        PersistRecentSearches();
    }

    [RelayCommand]
    private void ClearRecentSearches()
    {
        RecentSearches.Clear();
        OnPropertyChanged(nameof(HasRecentSearches));
        PersistRecentSearches();
    }

    private void RecordRecentSearch(string term)
    {
        var updated = new List<string>(MaxRecentSearches) { term };
        foreach (var existing in RecentSearches)
        {
            if (updated.Count >= MaxRecentSearches)
            {
                break;
            }
            if (!string.Equals(existing, term, StringComparison.OrdinalIgnoreCase))
            {
                updated.Add(existing);
            }
        }

        RecentSearches.ReplaceAll(updated);
        OnPropertyChanged(nameof(HasRecentSearches));
        PersistRecentSearches();
    }

    private void PersistRecentSearches()
    {
        if (_configService is null)
        {
            return;
        }

        var snapshot = RecentSearches.ToList();
        _ = _configService.UpdateAsync(c => c.RecentSearches = snapshot);
    }

    partial void OnLibraryOnlyChanged(bool value)
    {
        if (!string.IsNullOrWhiteSpace(Query))
        {
            ScheduleSearch();
        }
    }

    private void ScheduleSearch()
    {
        if (_disposed)
        {
            return;
        }

        if (Application.Current is not null)
        {
            if (_debounceTimer is null)
            {
                _debounceTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(300)
                };
                _debounceTimer.Tick += OnDebounceTick;
            }

            _debounceTimer.Stop();
            _debounceTimer.Start();
            return;
        }

        _debounceCts?.Cancel();
        _debounceCts?.Dispose();
        _debounceCts = new CancellationTokenSource();
        var token = _debounceCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(300, token).ConfigureAwait(false);
                if (!_disposed)
                {
                    await ExecuteSearchAsync().ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }, token);
    }

    private void OnDebounceTick(object? sender, EventArgs e)
    {
        _debounceTimer?.Stop();
        if (!_disposed)
        {
            _ = ExecuteSearchAsync();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_debounceTimer is not null)
        {
            _debounceTimer.Stop();
            _debounceTimer.Tick -= OnDebounceTick;
            _debounceTimer = null;
        }

        _debounceCts?.Cancel();
        _debounceCts?.Dispose();
        _debounceCts = null;
    }

    [RelayCommand]
    private async Task ExecuteSearchAsync()
    {
        var term = Query.Trim();
        var version = Interlocked.Increment(ref _searchVersion);
        if (string.IsNullOrEmpty(term))
        {
            ClearResults();
            ErrorMessage = null;
            IsEmpty = true;
            IsLoading = false;
            return;
        }

        SillyMIDI.Behaviors.ScrollPositionBehavior.ResetOffset(this);
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var libraryOnly = LibraryOnly;
            var serverUrl = _service.CurrentServerUrl;
            var (artists, albums, playlists, tracks) = await Task.Run(async () =>
            {
                var results = await _service.SearchAsync(term, limit: 20, libraryOnly: libraryOnly).ConfigureAwait(false);
                var artistCards = results.Artists?.Select(a => new MediaCardViewModel(a, serverUrl, artworkSize: 256)).ToList() ?? [];
                var albumCards = results.Albums?.Select(a => new MediaCardViewModel(a, serverUrl, artworkSize: 256)).ToList() ?? [];
                var playlistCards = results.Playlists?.Select(p => new MediaCardViewModel(p, serverUrl, artworkSize: 256)).ToList() ?? [];
                var trackRows = results.Tracks?.Select((t, i) => new TrackRowViewModel(t, serverUrl, i + 1)).ToList() ?? [];
                return (artistCards, albumCards, playlistCards, trackRows);
            });

            if (version != Volatile.Read(ref _searchVersion))
            {
                return;
            }

            Artists.ReplaceAll(artists);
            Albums.ReplaceAll(albums);
            Playlists.ReplaceAll(playlists);
            Tracks.ReplaceAll(tracks);

            NotifyCounts();
            IsEmpty = !HasAnyResults;
            RecordRecentSearch(term);
        }
        catch (Exception ex)
        {
            if (version == Volatile.Read(ref _searchVersion))
            {
                ErrorMessage = $"Search failed: {ex.Message}";
            }
        }
        finally
        {
            if (version == Volatile.Read(ref _searchVersion))
            {
                IsLoading = false;
            }
        }
    }

    private void ClearResults()
    {
        Artists.Clear();
        Albums.Clear();
        Playlists.Clear();
        Tracks.Clear();
        NotifyCounts();
    }

    private void NotifyCounts()
    {
        OnPropertyChanged(nameof(HasArtists));
        OnPropertyChanged(nameof(HasAlbums));
        OnPropertyChanged(nameof(HasPlaylists));
        OnPropertyChanged(nameof(HasTracks));
        OnPropertyChanged(nameof(HasAnyResults));
    }

    [RelayCommand]
    private void OpenCard(MediaCardViewModel? card)
    {
        if (card is null) return;
        switch (card.Item)
        {
            case Artist artist: _nav.OpenArtist(artist); break;
            case Album album: _nav.OpenAlbum(album); break;
            case Playlist playlist: _nav.OpenPlaylist(playlist); break;
        }
    }

    [RelayCommand]
    private async Task PlayTrackAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Play);
    }

    [RelayCommand]
    private async Task QueueNextAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Next);
    }

    [RelayCommand]
    private async Task AddToQueueAsync(TrackRowViewModel? row)
    {
        if (row is not null) await _nav.PlayItemAsync(row.Item, PlayMode.Add);
    }

    [RelayCommand]
    private void OpenTrackArtist(TrackRowViewModel? row)
    {
        if (row?.PrimaryArtist is { } artist && row.CanOpenArtist)
        {
            _nav.OpenArtist(artist);
        }
    }
}
