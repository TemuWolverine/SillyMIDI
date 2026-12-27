using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.Services;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Behaviors;

/// <summary>
/// Cross-platform flyout picker for adding one or more media items to an existing or new playlist.
/// </summary>
public static class PlaylistPickerHelper
{
    public static void OpenAddToPlaylistFlyout(Control anchor, IReadOnlyList<MediaItemBase> items)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(items);

        var uris = items
            .Select(i => i.Uri)
            .Where(u => !string.IsNullOrWhiteSpace(u))
            .Cast<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (uris.Count == 0)
        {
            return;
        }

        if (MediaContextMenuBehavior.ResolveShell(anchor) is not { } mainVm)
        {
            return;
        }

        var service = mainVm.MusicAssistantService;
        var playbackBar = mainVm.PlaybackBar;

        var statusText = new TextBlock
        {
            FontSize = 12,
            Text = "Loading playlists..."
        };

        var searchBox = new TextBox
        {
            PlaceholderText = "Filter playlists..."
        };

        var newNameBox = new TextBox
        {
            PlaceholderText = "New playlist name..."
        };

        var createButton = new Button
        {
            Content = "Create & add"
        };
        createButton.Classes.Add("FilledTonal");

        var listPanel = new StackPanel
        {
            Spacing = 4
        };

        var scrollViewer = new ScrollViewer
        {
            MaxHeight = 260,
            Content = listPanel
        };

        var createRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 8
        };
        Grid.SetColumn(newNameBox, 0);
        Grid.SetColumn(createButton, 1);
        createRow.Children.Add(newNameBox);
        createRow.Children.Add(createButton);

        var root = new StackPanel
        {
            Width = 300,
            Spacing = 8,
            Margin = new Thickness(4)
        };
        root.Children.Add(new TextBlock
        {
            Text = uris.Count == 1 ? "Add to playlist" : $"Add {uris.Count} tracks to playlist",
            FontWeight = Avalonia.Media.FontWeight.SemiBold
        });
        root.Children.Add(createRow);
        root.Children.Add(searchBox);
        root.Children.Add(statusText);
        root.Children.Add(scrollViewer);

        var flyout = new Flyout
        {
            Content = root,
            Placement = PlacementMode.BottomEdgeAlignedRight
        };

        List<Playlist> allPlaylists = [];

        void RenderList()
        {
            listPanel.Children.Clear();
            var filter = searchBox.Text?.Trim();
            var matches = allPlaylists
                .Where(p => string.IsNullOrEmpty(filter) || (p.Name?.Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false))
                .ToList();

            if (matches.Count == 0)
            {
                listPanel.Children.Add(new TextBlock
                {
                    Text = allPlaylists.Count == 0 ? "No editable playlists found." : "No matching playlists.",
                    FontSize = 12,
                    Opacity = 0.7,
                    Margin = new Thickness(4)
                });
                return;
            }

            foreach (var pl in matches)
            {
                var btn = new Button
                {
                    Content = pl.Name,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(10, 6)
                };
                btn.Classes.Add("Text");
                btn.Click += async (_, _) =>
                {
                    var id = pl.ItemId;
                    if (string.IsNullOrWhiteSpace(id))
                    {
                        return;
                    }

                    btn.IsEnabled = false;
                    try
                    {
                        await service.AddTracksToPlaylistAsync(id, uris);
                        statusText.Text = $"Added to \"{pl.Name}\".";
                        await Task.Delay(500);
                        Dispatcher.UIThread.Post(flyout.Hide);
                    }
                    catch (Exception ex)
                    {
                        btn.IsEnabled = true;
                        statusText.Text = ex.Message;
                        playbackBar.StatusError = ex.Message;
                    }
                };
                listPanel.Children.Add(btn);
            }
        }

        searchBox.TextChanged += (_, _) => RenderList();

        createButton.Click += async (_, _) =>
        {
            var name = newNameBox.Text?.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            createButton.IsEnabled = false;
            try
            {
                var created = await service.CreatePlaylistAsync(name);
                if (created?.ItemId is { Length: > 0 } newId)
                {
                    await service.AddTracksToPlaylistAsync(newId, uris);
                    statusText.Text = $"Created \"{name}\" and added tracks.";
                    await Task.Delay(500);
                    Dispatcher.UIThread.Post(flyout.Hide);
                }
                else
                {
                    statusText.Text = "Created playlist, but could not add tracks.";
                    createButton.IsEnabled = true;
                }
            }
            catch (Exception ex)
            {
                createButton.IsEnabled = true;
                statusText.Text = ex.Message;
                playbackBar.StatusError = ex.Message;
            }
        };

        var isClosed = false;
        flyout.Closed += (_, _) => isClosed = true;
        flyout.ShowAt(anchor);

        _ = Task.Run(async () =>
        {
            try
            {
                var playlists = await service.GetPlaylistsAsync(limit: 200).ConfigureAwait(false);
                if (isClosed)
                {
                    return;
                }

                var editable = playlists
                    .Where(p => p.IsEditable != false)
                    .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                Dispatcher.UIThread.Post(() =>
                {
                    if (isClosed)
                    {
                        return;
                    }

                    allPlaylists = editable;
                    statusText.IsVisible = false;
                    RenderList();
                });
            }
            catch (Exception ex)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (!isClosed)
                    {
                        statusText.Text = $"Could not load playlists: {ex.Message}";
                    }
                });
            }
        });
    }
}
