using CommunityToolkit.Mvvm.ComponentModel;

namespace SillyMIDI.ViewModels;

public sealed partial class RecommendationSectionViewModel : ObservableObject
{
    public RecommendationSectionViewModel(string title, string? subtitle, IReadOnlyList<MediaCardViewModel> items)
    {
        Title = title;
        Subtitle = subtitle;
        Items = items;
        HasSubtitle = !string.IsNullOrWhiteSpace(subtitle);
    }

    public string Title { get; }
    public string? Subtitle { get; }
    public bool HasSubtitle { get; }
    public IReadOnlyList<MediaCardViewModel> Items { get; }
}
