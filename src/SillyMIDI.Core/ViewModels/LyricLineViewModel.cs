using CommunityToolkit.Mvvm.ComponentModel;

namespace SillyMIDI.ViewModels;

public sealed partial class LyricLineViewModel : ObservableObject
{
    public LyricLineViewModel(TimeSpan? timestamp, string text)
    {
        Timestamp = timestamp;
        Text = text;
    }

    public TimeSpan? Timestamp { get; }
    public string Text { get; }
    public bool IsSynced => Timestamp.HasValue;
    public bool IsEmpty => string.IsNullOrWhiteSpace(Text);

    [ObservableProperty]
    private bool _isActive;

    [ObservableProperty]
    private bool _isPast;
}
