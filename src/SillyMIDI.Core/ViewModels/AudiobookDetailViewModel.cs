using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;

namespace SillyMIDI.ViewModels;

public sealed record AudiobookChapterItem(int Position, string Title, string TimeLabel);

public sealed partial class AudiobookDetailViewModel : PageViewModelBase
{
    private readonly IMusicAssistantService _service;
    private readonly INavigationService _nav;
    private int _loadVersion;

    public AudiobookDetailViewModel(Audiobook audiobook, IMusicAssistantService service, INavigationService nav)
    {
        Audiobook = audiobook;
        _service = service;
        _nav = nav;
        Title = audiobook.Name;
        ImageUrl = ImageUrlHelper.ResolveMediaImageUrl(audiobook, service.CurrentServerUrl, 512);
        IsFavorite = audiobook.Favorite ?? false;
        ApplyMetadata(audiobook);
    }

    public Audiobook Audiobook { get; private set; }
    public string? ImageUrl { get; }
    public BulkObservableCollection<AudiobookChapterItem> Chapters { get; } = [];

    [ObservableProperty]
    public partial string SubtitleText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasDescription { get; set; }

    [ObservableProperty]
    public partial bool HasChapters { get; set; }

    [ObservableProperty]
    public partial double ProgressRatio { get; set; }

    [ObservableProperty]
    public partial string ProgressText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsFullyPlayed { get; set; }

    [ObservableProperty]
    public partial bool IsFavorite { get; set; }

    public string PlayButtonText => !IsFullyPlayed && ProgressRatio > 0.01 ? "Resume" : "Play";

    public override async Task InitializeAsync()
    {
        var version = Interlocked.Increment(ref _loadVersion);
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var provider = Audiobook.Provider ?? "library";
            var id = Audiobook.ItemId ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(id))
            {
                var refreshed = await _service.GetAudiobookAsync(id, provider);
                if (version != Volatile.Read(ref _loadVersion))
                {
                    return;
                }

                if (refreshed is not null)
                {
                    Audiobook = refreshed;
                    Title = refreshed.Name;
                    IsFavorite = refreshed.Favorite ?? false;
                    ApplyMetadata(refreshed);
                }
            }
        }
        catch (Exception ex)
        {
            if (version == Volatile.Read(ref _loadVersion))
            {
                ErrorMessage = $"Failed to load audiobook details: {ex.Message}";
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

    private void ApplyMetadata(Audiobook book)
    {
        var parts = new List<string>();
        if (book.Authors is { Count: > 0 })
        {
            parts.Add(string.Join(", ", book.Authors.Where(a => !string.IsNullOrWhiteSpace(a))));
        }
        if (book.Narrators is { Count: > 0 })
        {
            parts.Add($"Narrated by {string.Join(", ", book.Narrators.Where(n => !string.IsNullOrWhiteSpace(n)))}");
        }
        SubtitleText = parts.Count > 0 ? string.Join(" · ", parts) : "Audiobook";

        Description = book.Metadata?.Description?.Trim() ?? string.Empty;
        HasDescription = !string.IsNullOrWhiteSpace(Description);

        IsFullyPlayed = book.FullyPlayed == true;
        var durationSeconds = book.Duration > 0 ? book.Duration : 0;
        var resumeSeconds = book.ResumePositionMs is > 0 ? book.ResumePositionMs.Value / 1000.0 : 0;

        if (IsFullyPlayed)
        {
            ProgressRatio = 1.0;
            ProgressText = "Finished";
        }
        else if (durationSeconds > 0 && resumeSeconds > 0)
        {
            ProgressRatio = Math.Clamp(resumeSeconds / durationSeconds, 0, 1);
            var remaining = Math.Max(0, durationSeconds - resumeSeconds);
            ProgressText = $"{TrackRowViewModel.FormatTime(remaining)} remaining ({(int)Math.Round(ProgressRatio * 100)}%)";
        }
        else if (durationSeconds > 0)
        {
            ProgressRatio = 0;
            ProgressText = TrackRowViewModel.FormatTime(durationSeconds);
        }
        else
        {
            ProgressRatio = 0;
            ProgressText = "Not started";
        }

        OnPropertyChanged(nameof(PlayButtonText));

        var parsedChapters = ParseChapters(book.Metadata?.Chapters);
        Chapters.ReplaceAll(parsedChapters);
        HasChapters = parsedChapters.Count > 0;
    }

    private static List<AudiobookChapterItem> ParseChapters(JsonElement? chaptersElement)
    {
        var list = new List<AudiobookChapterItem>();
        if (chaptersElement is not { ValueKind: JsonValueKind.Array } array)
        {
            return list;
        }

        var index = 1;
        foreach (var el in array.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var name = el.TryGetProperty("name", out var nameProp) && nameProp.ValueKind == JsonValueKind.String
                ? nameProp.GetString()
                : $"Chapter {index}";
            var start = el.TryGetProperty("start", out var startProp) && startProp.ValueKind == JsonValueKind.Number
                ? startProp.GetDouble()
                : 0;

            list.Add(new AudiobookChapterItem(index, string.IsNullOrWhiteSpace(name) ? $"Chapter {index}" : name!, TrackRowViewModel.FormatTime(start)));
            index++;
        }

        return list;
    }

    [RelayCommand]
    private Task PlayAsync() => _nav.PlayItemAsync(Audiobook, PlayMode.Replace);

    [RelayCommand]
    private Task AddToQueueAsync() => _nav.PlayItemAsync(Audiobook, PlayMode.Add);

    [RelayCommand]
    private async Task ToggleFavoriteAsync()
    {
        await _nav.ToggleFavoriteAsync(Audiobook);
        IsFavorite = Audiobook.Favorite ?? false;
    }

    [RelayCommand]
    private async Task MarkPlayedAsync()
    {
        ErrorMessage = null;
        try
        {
            var seconds = Audiobook.Duration > 0 ? (int?)Audiobook.Duration : null;
            await _service.MarkPlayedAsync(Audiobook, fullyPlayed: true, secondsPlayed: seconds);
            Audiobook.FullyPlayed = true;
            ApplyMetadata(Audiobook);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to mark audiobook as played: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ResetProgressAsync()
    {
        ErrorMessage = null;
        try
        {
            await _service.MarkUnplayedAsync(Audiobook);
            Audiobook.FullyPlayed = false;
            Audiobook.ResumePositionMs = 0;
            ApplyMetadata(Audiobook);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to reset progress: {ex.Message}";
        }
    }
}
