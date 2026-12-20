using CommunityToolkit.Mvvm.ComponentModel;

namespace SillyMIDI.ViewModels;

public sealed partial class RecommendationSectionVm : ObservableObject
{
    public RecommendationSectionVm(string title, string? subtitle, IReadOnlyList<MediaCardVm> items)
    {
        Title = title;
        Subtitle = subtitle;
        Items = items;
        HasSubtitle = !string.IsNullOrWhiteSpace(subtitle);
    }

    public string Title { get; }
    public string? Subtitle { get; }
    public bool HasSubtitle { get; }
    public IReadOnlyList<MediaCardVm> Items { get; }
}
