using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public enum PodcastEpisodeFilter
{
    All,
    Unplayed,
    InProgress
}

public sealed partial class PodcastEpisodeRowViewModel : ObservableObject
{
    public PodcastEpisodeRowViewModel(PodcastEpisode episode)
    {
        Episode = episode;
        Title = episode.Name ?? "Untitled episode";
        PositionLabel = string.Empty;
        RefreshProgress();
    }

    public PodcastEpisode Episode { get; }
    public string Title { get; }
    public string PositionLabel { get; }

    [ObservableProperty]
    public partial bool IsFullyPlayed { get; set; }

    [ObservableProperty]
    public partial double ProgressRatio { get; set; }

    [ObservableProperty]
    public partial string ProgressText { get; set; } = string.Empty;

    public bool IsInProgress => !IsFullyPlayed && ProgressRatio > 0.01;

    public void RefreshProgress()
    {
        IsFullyPlayed = Episode.FullyPlayed == true;
        var durationSeconds = Episode.Duration > 0 ? Episode.Duration : 0;
        var resumeSeconds = Episode.ResumePositionMs is > 0 ? Episode.ResumePositionMs.Value / 1000.0 : 0;

        if (IsFullyPlayed)
        {
            ProgressRatio = 1.0;
            ProgressText = "Played";
        }
        else if (durationSeconds > 0 && resumeSeconds > 0)
        {
            ProgressRatio = Math.Clamp(resumeSeconds / durationSeconds, 0, 1);
            ProgressText = $"{TrackRowViewModel.FormatTime(Math.Max(0, durationSeconds - resumeSeconds))} left";
        }
        else if (durationSeconds > 0)
        {
            ProgressRatio = 0;
            ProgressText = TrackRowViewModel.FormatTime(durationSeconds);
        }
        else
        {
            ProgressRatio = 0;
            ProgressText = string.Empty;
        }

        OnPropertyChanged(nameof(IsInProgress));
    }
}

public sealed partial class PodcastDetailViewModel : PageViewModelBase
{
    private readonly IMusicAssistantService _service;
    private readonly INavigationService _nav;
    private List<PodcastEpisodeRowViewModel> _allEpisodes = [];
    private int _loadVersion;

    public PodcastDetailViewModel(Podcast podcast, IMusicAssistantService service, INavigationService nav)
    {
        Podcast = podcast;
        _service = service;
        _nav = nav;
        Title = podcast.Name;
        PublisherText = string.IsNullOrWhiteSpace(podcast.Publisher) ? "Podcast" : podcast.Publisher;
        Description = podcast.Metadata?.Description?.Trim() ?? string.Empty;
        HasDescription = !string.IsNullOrWhiteSpace(Description);
        ImageUrl = ImageUrlHelper.ResolveMediaImageUrl(podcast, service.CurrentServerUrl, 512);
        IsFavorite = podcast.Favorite ?? false;
    }

    public Podcast Podcast { get; private set; }
    public string? ImageUrl { get; }
    public BulkObservableCollection<PodcastEpisodeRowViewModel> Episodes { get; } = [];

    [ObservableProperty]
    public partial string PublisherText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasDescription { get; set; }

    [ObservableProperty]
    public partial bool IsFavorite { get; set; }

    [ObservableProperty]
    public partial PodcastEpisodeFilter SelectedFilter { get; set; } = PodcastEpisodeFilter.All;

    partial void OnSelectedFilterChanged(PodcastEpisodeFilter value) => ApplyFilter();

    public override async Task InitializeAsync()
    {
        var version = Interlocked.Increment(ref _loadVersion);
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var provider = Podcast.Provider ?? "library";
            var id = Podcast.ItemId ?? string.Empty;
            if (string.IsNullOrWhiteSpace(id))
            {
                return;
            }

            var refreshed = await _service.GetPodcastAsync(id, provider);
            var episodes = await _service.GetPodcastEpisodesAsync(id, provider, limit: 200);
            if (version != Volatile.Read(ref _loadVersion))
            {
                return;
            }

            if (refreshed is not null)
            {
                Podcast = refreshed;
                Title = refreshed.Name;
                PublisherText = string.IsNullOrWhiteSpace(refreshed.Publisher) ? "Podcast" : refreshed.Publisher;
                Description = refreshed.Metadata?.Description?.Trim() ?? string.Empty;
                HasDescription = !string.IsNullOrWhiteSpace(Description);
                IsFavorite = refreshed.Favorite ?? false;
            }

            _allEpisodes = episodes.Select(ep => new PodcastEpisodeRowViewModel(ep)).ToList();
            ApplyFilter();
        }
        catch (Exception ex)
        {
            if (version == Volatile.Read(ref _loadVersion))
            {
                ErrorMessage = $"Failed to load podcast episodes: {ex.Message}";
            }
        }
        finally
        {
            if (version == Volatile.Read(ref _loadVersion))
            {
                IsLoading = false;
            }
        }
    }

    private void ApplyFilter()
    {
        var filtered = SelectedFilter switch
        {
            PodcastEpisodeFilter.Unplayed => _allEpisodes.Where(e => !e.IsFullyPlayed).ToList(),
            PodcastEpisodeFilter.InProgress => _allEpisodes.Where(e => e.IsInProgress).ToList(),
            _ => _allEpisodes
        };

        Episodes.ReplaceAll(filtered);
        IsEmpty = Episodes.Count == 0;
    }

    [RelayCommand]
    private void SelectAllFilter() => SelectedFilter = PodcastEpisodeFilter.All;

    [RelayCommand]
    private void SelectUnplayedFilter() => SelectedFilter = PodcastEpisodeFilter.Unplayed;

    [RelayCommand]
    private void SelectInProgressFilter() => SelectedFilter = PodcastEpisodeFilter.InProgress;

    [RelayCommand]
    private Task PlayPodcastAsync() => _nav.PlayItemAsync(Podcast, PlayMode.Replace);

    [RelayCommand]
    private async Task ToggleFavoriteAsync()
    {
        await _nav.ToggleFavoriteAsync(Podcast);
        IsFavorite = Podcast.Favorite ?? false;
    }

    [RelayCommand]
    private Task PlayEpisodeAsync(PodcastEpisodeRowViewModel? row)
        => row is not null ? _nav.PlayItemAsync(row.Episode, PlayMode.Play) : Task.CompletedTask;

    [RelayCommand]
    private Task QueueEpisodeAsync(PodcastEpisodeRowViewModel? row)
        => row is not null ? _nav.PlayItemAsync(row.Episode, PlayMode.Add) : Task.CompletedTask;

    [RelayCommand]
    private async Task ToggleEpisodePlayedAsync(PodcastEpisodeRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        ErrorMessage = null;
        try
        {
            if (row.IsFullyPlayed)
            {
                await _service.MarkUnplayedAsync(row.Episode);
                row.Episode.FullyPlayed = false;
                row.Episode.ResumePositionMs = 0;
            }
            else
            {
                var seconds = row.Episode.Duration > 0 ? (int?)row.Episode.Duration : null;
                await _service.MarkPlayedAsync(row.Episode, fullyPlayed: true, secondsPlayed: seconds);
                row.Episode.FullyPlayed = true;
            }

            row.RefreshProgress();
            ApplyFilter();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to update episode status: {ex.Message}";
        }
    }
}
