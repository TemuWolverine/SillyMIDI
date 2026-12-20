using CommunityToolkit.Mvvm.ComponentModel;

namespace SillyMIDI.ViewModels;

public sealed partial class RecommendationSectionViewModel : ObservableObject
{
    public RecommendationSectionViewModel(string title, string? subtitle, IReadOnlyList<MediaCardViewModel> items, bool useWrapLayout = false)
    {
        Title = title;
        Subtitle = subtitle;
        Items = items;
        HasSubtitle = !string.IsNullOrWhiteSpace(subtitle);
        UseWrapLayout = useWrapLayout;
    }

    public string Title { get; }
    public string? Subtitle { get; }
    public bool HasSubtitle { get; }
    public IReadOnlyList<MediaCardViewModel> Items { get; }
    public bool UseWrapLayout { get; }
}
