using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Behaviors;

/// <summary>
/// Shared flyout helper for saving the active playback queue as a playlist.
/// </summary>
public static class SaveQueueFlyoutHelper
{
    public static void Open(Control anchor, NowPlayingViewModel nowPlaying)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(nowPlaying);

        var nameBox = new TextBox
        {
            PlaceholderText = "Playlist name...",
            Text = nowPlaying.SaveQueuePlaylistName
        };

        var saveButton = new Button
        {
            Content = "Save",
            HorizontalAlignment = HorizontalAlignment.Right
        };
        saveButton.Classes.Add("Filled");

        var root = new StackPanel
        {
            Width = 250,
            Spacing = 10,
            Margin = new Thickness(4),
            Children =
            {
                new TextBlock { Text = "Save queue as playlist", FontWeight = Avalonia.Media.FontWeight.SemiBold },
                nameBox,
                saveButton
            }
        };

        var flyout = new Flyout
        {
            Content = root,
            Placement = PlacementMode.BottomEdgeAlignedRight
        };

        saveButton.Click += (_, _) =>
        {
            nowPlaying.SaveQueuePlaylistName = nameBox.Text ?? string.Empty;
            flyout.Hide();
            _ = nowPlaying.SaveQueueAsPlaylistCommand.ExecuteAsync(null);
        };

        flyout.ShowAt(anchor);
    }
}
