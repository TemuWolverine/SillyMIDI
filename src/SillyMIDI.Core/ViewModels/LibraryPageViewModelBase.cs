using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.Extensions;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public abstract partial class LibraryPageViewModelBase : PageViewModelBase
{
    protected const int PageSize = 50;

    private bool _loaded;
    private bool _filterOptionsLoaded;
    private bool _hasAttemptedFilterLoad;
    private bool _suppressReload;
    private int _loadVersion;
    private CancellationTokenSource? _filterDebounceCts;

    internal TimeSpan FilterReloadDebounceDelay { get; set; } = TimeSpan.FromMilliseconds(120);

    protected LibraryPageViewModelBase(IMusicAssistantService service, INavigationService nav, string title)
    {
        Service = service;
        Navigation = nav;
        Title = title;

        AlbumTypeOptions =
        [
            new FilterCheckOptionViewModel("album", "Album", OnAlbumTypeCheckboxChanged, albumType: AlbumType.Album),
            new FilterCheckOptionViewModel("single", "Single", OnAlbumTypeCheckboxChanged, albumType: AlbumType.Single),
            new FilterCheckOptionViewModel("ep", "EP", OnAlbumTypeCheckboxChanged, albumType: AlbumType.Ep),
            new FilterCheckOptionViewModel("compilation", "Compilation", OnAlbumTypeCheckboxChanged, albumType: AlbumType.Compilation),
            new FilterCheckOptionViewModel("live", "Live", OnAlbumTypeCheckboxChanged, albumType: AlbumType.Live),
            new FilterCheckOptionViewModel("soundtrack", "Soundtrack", OnAlbumTypeCheckboxChanged, albumType: AlbumType.Soundtrack)
        ];
    }

    protected IMusicAssistantService Service { get; }
    protected INavigationService Navigation { get; }
    protected abstract MediaType FilterMediaType { get; }

    public virtual bool SupportsAlbumTypeFilter => false;

    public virtual bool ShowFilters => true;

    public string RefreshAutomationName => $"Refresh {Title.ToLowerInvariant()}";

    public IReadOnlyList<LibrarySortOption> SortOptions => LibrarySortOptions.All;

    [ObservableProperty]
    public partial LibrarySortOption SelectedSortOption { get; set; } = LibrarySortOptions.Default;

    [ObservableProperty]
    public partial bool FavoritesOnly { get; set; }

    [ObservableProperty]
    public partial bool CanLoadMore { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingMore { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingFilterOptions { get; set; }

    [ObservableProperty]
    public partial bool IsGenreDropdownOpen { get; set; }

    [ObservableProperty]
    public partial string GenreSearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int? TotalCount { get; set; }

    public bool HasTotalCount => TotalCount.HasValue;

    public string TotalCountText => TotalCount.HasValue ? $"{TotalCount.Value:N0}" : string.Empty;

    partial void OnTotalCountChanged(int? value)
    {
        OnPropertyChanged(nameof(HasTotalCount));
        OnPropertyChanged(nameof(TotalCountText));
    }

    public BulkObservableCollection<FilterCheckOptionViewModel> GenreOptions { get; } = [];
    public BulkObservableCollection<FilterCheckOptionViewModel> FilteredGenreOptions { get; } = [];
    public IReadOnlyList<FilterCheckOptionViewModel> AlbumTypeOptions { get; }
    public BulkObservableCollection<FilterCheckOptionViewModel> SourceOptions { get; } = [];

    public OrderBy CurrentOrderBy => SelectedSortOption?.Value ?? OrderBy.name;

    public int ActiveFilterCount
    {
        get
        {
            var count = FavoritesOnly ? 1 : 0;

            foreach (var option in GenreOptions)
            {
                if (option.IsSelected) count++;
            }

            if (SupportsAlbumTypeFilter)
            {
                foreach (var option in AlbumTypeOptions)
                {
                    if (option.IsSelected) count++;
                }
            }

            foreach (var option in SourceOptions)
            {
                if (option.IsSelected) count++;
            }

            return count;
        }
    }

    public bool HasActiveFilters => ActiveFilterCount > 0;

    public string FilterButtonText => ActiveFilterCount > 0 ? $"Filters ({ActiveFilterCount})" : "Filters";

    public bool HasGenreOptions => GenreOptions.Count > 0;

    public bool HasFilteredGenreOptions => FilteredGenreOptions.Count > 0;

    public bool ShowNoMatchingGenresMessage => HasGenreOptions && !HasFilteredGenreOptions;

    public bool HasSourceOptions => SourceOptions.Count > 0;

    public bool ShowNoGenresMessage => !IsLoadingFilterOptions && !HasGenreOptions;

    public bool ShowNoSourcesMessage => !IsLoadingFilterOptions && !HasSourceOptions;

    public string GenreSummaryText
    {
        get
        {
            if (IsLoadingFilterOptions && !HasGenreOptions)
            {
                return "Loading genres...";
            }

            if (!HasGenreOptions)
            {
                return "No genres available";
            }

            string? first = null;
            string? second = null;
            var selectedCount = 0;

            foreach (var option in GenreOptions)
            {
                if (!option.IsSelected)
                {
                    continue;
                }

                selectedCount++;
                if (selectedCount == 1)
                {
                    first = option.Label;
                }
                else if (selectedCount == 2)
                {
                    second = option.Label;
                }
            }

            return selectedCount switch
            {
                0 => "Any genre",
                1 => first!,
                2 => $"{first}, {second}",
                _ => $"{selectedCount} genres selected"
            };
        }
    }

    partial void OnFavoritesOnlyChanged(bool value)
    {
        NotifyFilterStateChanged();
        if (!_suppressReload)
        {
            ScheduleFilterReload();
        }
    }

    partial void OnSelectedSortOptionChanged(LibrarySortOption value)
    {
        if (value is null || _suppressReload)
        {
            return;
        }

        OnPropertyChanged(nameof(CurrentOrderBy));
        CancelPendingFilterReload();
        _ = ReloadAsync();
    }

    partial void OnIsLoadingFilterOptionsChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowNoGenresMessage));
        OnPropertyChanged(nameof(ShowNoSourcesMessage));
        OnPropertyChanged(nameof(GenreSummaryText));
    }

    partial void OnGenreSearchTextChanged(string value)
    {
        RefreshFilteredGenreOptions();
    }

    public void CloseGenreDropdown()
    {
        IsGenreDropdownOpen = false;
        GenreSearchText = string.Empty;
    }

    private void RefreshFilteredGenreOptions()
    {
        var query = GenreSearchText?.Trim();
        if (string.IsNullOrEmpty(query))
        {
            FilteredGenreOptions.ReplaceAll(GenreOptions);
        }
        else
        {
            var matches = new List<FilterCheckOptionViewModel>();
            foreach (var option in GenreOptions)
            {
                if (option.Label.Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    matches.Add(option);
                }
            }

            FilteredGenreOptions.ReplaceAll(matches);
        }

        OnPropertyChanged(nameof(HasFilteredGenreOptions));
        OnPropertyChanged(nameof(ShowNoMatchingGenresMessage));
    }

    private void OnAlbumTypeCheckboxChanged()
    {
        if (!SupportsAlbumTypeFilter)
        {
            return;
        }

        OnFilterCheckboxChanged();
    }

    private void OnFilterCheckboxChanged()
    {
        NotifyFilterStateChanged();
        if (!_suppressReload)
        {
            ScheduleFilterReload();
        }
    }

    private void ScheduleFilterReload()
    {
        var delay = FilterReloadDebounceDelay;
        if (delay <= TimeSpan.Zero)
        {
            CancelPendingFilterReload();
            _ = ReloadAsync();
            return;
        }

        var oldCts = Interlocked.Exchange(ref _filterDebounceCts, new CancellationTokenSource());
        if (oldCts is not null)
        {
            try { oldCts.Cancel(); } catch (ObjectDisposedException) { }
            oldCts.Dispose();
        }

        var cts = _filterDebounceCts;
        if (cts is null)
        {
            return;
        }

        _ = DebounceReloadAsync(cts, delay);
    }

    private async Task DebounceReloadAsync(CancellationTokenSource cts, TimeSpan delay)
    {
        try
        {
            await Task.Delay(delay, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        if (cts.IsCancellationRequested)
        {
            return;
        }

        await ReloadAsync();
    }

    private void CancelPendingFilterReload()
    {
        var oldCts = Interlocked.Exchange(ref _filterDebounceCts, null);
        if (oldCts is not null)
        {
            try { oldCts.Cancel(); } catch (ObjectDisposedException) { }
            oldCts.Dispose();
        }
    }

    private void NotifyFilterStateChanged()
    {
        OnPropertyChanged(nameof(ActiveFilterCount));
        OnPropertyChanged(nameof(HasActiveFilters));
        OnPropertyChanged(nameof(FilterButtonText));
        OnPropertyChanged(nameof(GenreSummaryText));
    }

    [RelayCommand]
    private void ClearFilters()
    {
        if (!HasActiveFilters)
        {
            return;
        }

        _suppressReload = true;
        try
        {
            FavoritesOnly = false;
            foreach (var option in GenreOptions)
            {
                option.SetSelectedSilently(false);
            }

            foreach (var option in AlbumTypeOptions)
            {
                option.SetSelectedSilently(false);
            }

            foreach (var option in SourceOptions)
            {
                option.SetSelectedSilently(false);
            }
        }
        finally
        {
            _suppressReload = false;
        }

        NotifyFilterStateChanged();
        CancelPendingFilterReload();
        _ = ReloadAsync();
    }

    public override async Task InitializeAsync()
    {
        if (_loaded)
        {
            return;
        }

        if (ShowFilters)
        {
            await Task.WhenAll(ReloadAsync(), LoadFilterOptionsAsync());
        }
        else
        {
            await ReloadAsync();
        }
    }

    public async Task LoadFilterOptionsAsync(bool force = false)
    {
        if ((_filterOptionsLoaded && !force) || IsLoadingFilterOptions)
        {
            return;
        }

        _hasAttemptedFilterLoad = true;
        IsLoadingFilterOptions = true;
        try
        {
            var selectedGenreIds = new HashSet<int>();
            foreach (var option in GenreOptions)
            {
                if (option.IsSelected && option.GenreId.HasValue)
                {
                    selectedGenreIds.Add(option.GenreId.Value);
                }
            }

            var selectedSourceIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var option in SourceOptions)
            {
                if (option.IsSelected)
                {
                    selectedSourceIds.Add(option.Key);
                }
            }

            var mediaType = FilterMediaType;
            var (genres, sources) = await Task.Run(async () =>
            {
                var genresTask = Service.GetGenresAsync(mediaType);
                var sourcesTask = Service.GetLibrarySourcesAsync();
                await Task.WhenAll(genresTask, sourcesTask).ConfigureAwait(false);
                return (genresTask.Result, sourcesTask.Result);
            });

            var genreOptions = BuildGenreOptions(genres, selectedGenreIds);
            var sourceOptions = BuildSourceOptions(sources, selectedSourceIds);

            GenreOptions.ReplaceAll(genreOptions);
            RefreshFilteredGenreOptions();
            SourceOptions.ReplaceAll(sourceOptions);
            _filterOptionsLoaded = true;

            OnPropertyChanged(nameof(HasGenreOptions));
            OnPropertyChanged(nameof(HasSourceOptions));
            OnPropertyChanged(nameof(ShowNoGenresMessage));
            OnPropertyChanged(nameof(ShowNoSourcesMessage));
            NotifyFilterStateChanged();
        }
        catch
        {
            // Keep library browsing usable even if filter metadata fails to load.
        }
        finally
        {
            IsLoadingFilterOptions = false;
        }
    }

    private List<FilterCheckOptionViewModel> BuildGenreOptions(IReadOnlyList<Genre> genres, HashSet<int> selectedIds)
    {
        var seen = new HashSet<int>();
        var list = new List<FilterCheckOptionViewModel>(genres.Count);

        foreach (var genre in genres)
        {
            if (string.IsNullOrWhiteSpace(genre.Name) ||
                !int.TryParse(genre.ItemId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var genreId) ||
                !seen.Add(genreId))
            {
                continue;
            }

            var label = genre.Name.Trim();
            list.Add(new FilterCheckOptionViewModel(
                key: genreId.ToString(CultureInfo.InvariantCulture),
                label: label,
                onChanged: OnFilterCheckboxChanged,
                isSelected: selectedIds.Contains(genreId),
                genreId: genreId));
        }

        list.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Label, b.Label));
        return list;
    }

    private List<FilterCheckOptionViewModel> BuildSourceOptions(IReadOnlyList<LibrarySource> sources, HashSet<string> selectedIds)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<FilterCheckOptionViewModel>(sources.Count);

        foreach (var source in sources)
        {
            if (string.IsNullOrWhiteSpace(source.InstanceId))
            {
                continue;
            }

            var instanceId = source.InstanceId.Trim();
            if (!seen.Add(instanceId))
            {
                continue;
            }

            var label = string.IsNullOrWhiteSpace(source.DisplayName) ? instanceId : source.DisplayName.Trim();
            list.Add(new FilterCheckOptionViewModel(
                key: instanceId,
                label: label,
                onChanged: OnFilterCheckboxChanged,
                isSelected: selectedIds.Contains(instanceId)));
        }

        list.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Label, b.Label));
        return list;
    }

    private async Task RefreshTotalCountAsync(int version)
    {
        if (!ShowFilters)
        {
            return;
        }

        var query = CaptureQuerySnapshot();
        if (query.GenreIds is { Count: > 0 } || query.Providers is { Count: > 0 })
        {
            if (IsCurrentLoadVersion(version))
            {
                TotalCount = null;
            }
            return;
        }

        try
        {
            var count = await Task.Run(() =>
                Service.GetLibraryItemCountAsync(FilterMediaType, query.FavoriteOnly, query.AlbumTypes)).ConfigureAwait(false);
            UiThread.PostOrInvoke(() =>
            {
                if (IsCurrentLoadVersion(version))
                {
                    TotalCount = count;
                }
            });
        }
        catch
        {
            // Keep library browsing usable even if the count endpoint fails.
        }
    }

    [RelayCommand]
    private async Task ReloadAsync()
    {
        SillyMIDI.Behaviors.ScrollPositionBehavior.ResetOffset(this);
        if (_hasAttemptedFilterLoad && !_filterOptionsLoaded && !IsLoadingFilterOptions)
        {
            _ = LoadFilterOptionsAsync();
        }

        var reloadTask = ReloadCoreAsync();
        var countVersion = CurrentLoadVersion();
        var countTask = RefreshTotalCountAsync(countVersion);
        await Task.WhenAll(reloadTask, countTask);
    }

    [RelayCommand]
    private Task LoadMoreAsync() => LoadMoreCoreAsync();

    protected int NextLoadVersion() => Interlocked.Increment(ref _loadVersion);

    protected int CurrentLoadVersion() => Volatile.Read(ref _loadVersion);

    protected bool IsCurrentLoadVersion(int version) => version == Volatile.Read(ref _loadVersion);

    protected void MarkLoaded() => _loaded = true;

    protected LibraryQuerySnapshot CaptureQuerySnapshot()
    {
        List<int>? genreIds = null;
        foreach (var option in GenreOptions)
        {
            if (option.IsSelected && option.GenreId.HasValue)
            {
                genreIds ??= [];
                genreIds.Add(option.GenreId.Value);
            }
        }

        List<AlbumType>? albumTypes = null;
        if (SupportsAlbumTypeFilter)
        {
            foreach (var option in AlbumTypeOptions)
            {
                if (option.IsSelected && option.AlbumType.HasValue)
                {
                    albumTypes ??= [];
                    albumTypes.Add(option.AlbumType.Value);
                }
            }
        }

        List<string>? providers = null;
        foreach (var option in SourceOptions)
        {
            if (option.IsSelected)
            {
                providers ??= [];
                providers.Add(option.Key);
            }
        }

        return new LibraryQuerySnapshot(
            FavoriteOnly: FavoritesOnly,
            OrderBy: CurrentOrderBy,
            GenreIds: genreIds,
            AlbumTypes: albumTypes,
            Providers: providers);
    }

    protected abstract Task ReloadCoreAsync();
    protected abstract Task LoadMoreCoreAsync();
}
