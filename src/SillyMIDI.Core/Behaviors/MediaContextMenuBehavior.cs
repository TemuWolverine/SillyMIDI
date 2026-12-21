using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Behaviors;

/// <summary>
/// Attached behavior providing reusable right-click context menus and overflow button popups
/// for <see cref="TrackRowViewModel"/> and <see cref="MediaCardViewModel"/> items.
/// </summary>
public static class MediaContextMenuBehavior
{
    public static readonly AttachedProperty<bool> TrackMenuProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("TrackMenu", typeof(MediaContextMenuBehavior), defaultValue: false);

    public static readonly AttachedProperty<bool> CardMenuProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("CardMenu", typeof(MediaContextMenuBehavior), defaultValue: false);

    public static readonly AttachedProperty<bool> QueueItemMenuProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("QueueItemMenu", typeof(MediaContextMenuBehavior), defaultValue: false);

    static MediaContextMenuBehavior()
    {
        TrackMenuProperty.Changed.AddClassHandler<Control>(OnTrackMenuChanged);
        CardMenuProperty.Changed.AddClassHandler<Control>(OnCardMenuChanged);
        QueueItemMenuProperty.Changed.AddClassHandler<Control>(OnQueueItemMenuChanged);
    }

    public static bool GetTrackMenu(Control element) => element.GetValue(TrackMenuProperty);
    public static void SetTrackMenu(Control element, bool value) => element.SetValue(TrackMenuProperty, value);

    public static bool GetCardMenu(Control element) => element.GetValue(CardMenuProperty);
    public static void SetCardMenu(Control element, bool value) => element.SetValue(CardMenuProperty, value);

    public static bool GetQueueItemMenu(Control element) => element.GetValue(QueueItemMenuProperty);
    public static void SetQueueItemMenu(Control element, bool value) => element.SetValue(QueueItemMenuProperty, value);

    public static void ShowTrackMenu(Control anchor, TrackRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(row);

        var nav = ResolveNavigationService(anchor);
        if (nav is null)
        {
            return;
        }

        var menu = BuildTrackMenu(row, nav, anchor);
        anchor.ContextMenu = menu;
        menu.Open(anchor);
    }

    public static void ShowCardMenu(Control anchor, MediaCardViewModel card)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(card);

        var nav = ResolveNavigationService(anchor);
        if (nav is null)
        {
            return;
        }

        var menu = BuildCardMenu(card, nav, anchor);
        anchor.ContextMenu = menu;
        menu.Open(anchor);
    }

    public static ContextMenu BuildTrackMenu(TrackRowViewModel row, INavigationService nav, Visual? anchor)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(nav);

        var items = new List<object>
        {
            CreateMenuItem("Play now", () => _ = nav.PlayItemAsync(row.Item, PlayMode.Play)),
            CreateMenuItem("Play next", () => _ = nav.PlayItemAsync(row.Item, PlayMode.Next)),
            CreateMenuItem("Add to queue", () => _ = nav.PlayItemAsync(row.Item, PlayMode.Add)),
            CreateMenuItem("Start radio", () => _ = nav.PlayItemAsync(row.Item, PlayMode.Replace, radioMode: true)),
            new Separator(),
            CreateMenuItem(row.IsFavorite ? "Remove from favorites" : "Add to favorites", () =>
            {
                _ = ToggleTrackFavoriteAsync(row, nav);
            })
        };

        if (anchor is Control trackAnchor && !string.IsNullOrWhiteSpace(row.Item.Uri))
        {
            items.Add(CreateMenuItem("Add to playlist...", () =>
                PlaylistPickerHelper.OpenAddToPlaylistFlyout(trackAnchor, [row.Item])));
        }

        if (anchor is not null && ResolveMusicAssistantService(anchor) is { } service)
        {
            var isInLibrary = string.Equals(row.Item.Provider, "library", StringComparison.OrdinalIgnoreCase);
            items.Add(CreateMenuItem(isInLibrary ? "Remove from library" : "Add to library", () =>
                _ = ToggleLibraryMembershipAsync(row.Item, isInLibrary, service, anchor)));
        }

        if (anchor is not null && ResolveCurrentPlaylistViewModel(anchor) is { IsEditable: true } playlistVm)
        {
            items.Add(new Separator());
            items.Add(CreateMenuItem("Move up in playlist", () => _ = playlistVm.MoveTrackUpCommand.ExecuteAsync(row)));
            items.Add(CreateMenuItem("Move down in playlist", () => _ = playlistVm.MoveTrackDownCommand.ExecuteAsync(row)));
            items.Add(CreateMenuItem("Remove from playlist", () => _ = playlistVm.RemoveTrackCommand.ExecuteAsync(row)));
        }

        if (row.CanOpenArtist && row.PrimaryArtist is { } artist)
        {
            items.Add(CreateMenuItem("Go to artist", () => nav.OpenArtist(artist)));
        }

        if (row.CanOpenAlbum && row.AlbumItem is { } album)
        {
            items.Add(CreateMenuItem("Go to album", () => nav.OpenAlbum(album)));
        }

        items.Add(new Separator());
        items.Add(CreateMenuItem("Copy info", () =>
            _ = ClipboardHelper.TryCopyTextAsync(anchor, ClipboardHelper.FormatItemInfo(row.Item))));

        return new ContextMenu { ItemsSource = items };
    }

    public static ContextMenu BuildCardMenu(MediaCardViewModel card, INavigationService nav, Visual? anchor)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(nav);

        var item = card.Item;
        var isFav = item.Favorite ?? false;

        var items = new List<object>
        {
            CreateMenuItem("Play", () => _ = nav.PlayItemAsync(item, PlayMode.Replace)),
            CreateMenuItem("Shuffle play", () => _ = nav.ShufflePlayItemAsync(item)),
            CreateMenuItem("Play next", () => _ = nav.PlayItemAsync(item, PlayMode.Next)),
            CreateMenuItem("Add to queue", () => _ = nav.PlayItemAsync(item, PlayMode.Add)),
            CreateMenuItem("Start radio", () => _ = nav.PlayItemAsync(item, PlayMode.Replace, radioMode: true)),
            new Separator(),
            CreateMenuItem(isFav ? "Remove from favorites" : "Add to favorites", () =>
            {
                _ = nav.ToggleFavoriteAsync(item);
            })
        };

        if (anchor is not null && ResolveMusicAssistantService(anchor) is { } cardService)
        {
            var isInLibrary = string.Equals(item.Provider, "library", StringComparison.OrdinalIgnoreCase);
            items.Add(CreateMenuItem(isInLibrary ? "Remove from library" : "Add to library", () =>
                _ = ToggleLibraryMembershipAsync(item, isInLibrary, cardService, anchor)));
        }

        items.Add(new Separator());
        items.Add(CreateMenuItem("Copy info", () =>
            _ = ClipboardHelper.TryCopyTextAsync(anchor, ClipboardHelper.FormatItemInfo(item))));

        return new ContextMenu { ItemsSource = items };
    }

    public static ContextMenu BuildQueueItemMenu(QueueTrackItemViewModel itemVm, INavigationService nav, NowPlayingViewModel? nowPlaying, Visual? anchor)
    {
        ArgumentNullException.ThrowIfNull(itemVm);
        ArgumentNullException.ThrowIfNull(nav);

        var mediaItem = itemVm.Model.MediaItem;
        var items = new List<object>
        {
            CreateMenuItem("Play now", () =>
            {
                if (nowPlaying is not null)
                {
                    _ = nowPlaying.PlayQueueItemCommand.ExecuteAsync(itemVm);
                }
                else if (mediaItem is not null)
                {
                    _ = nav.PlayItemAsync(mediaItem, PlayMode.Play);
                }
            })
        };

        if (mediaItem is not null)
        {
            items.Add(CreateMenuItem("Play next", () => _ = nav.PlayItemAsync(mediaItem, PlayMode.Next)));
            items.Add(CreateMenuItem("Add to queue", () => _ = nav.PlayItemAsync(mediaItem, PlayMode.Add)));
            items.Add(CreateMenuItem("Start radio", () => _ = nav.PlayItemAsync(mediaItem, PlayMode.Replace, radioMode: true)));
            items.Add(new Separator());
            var isFav = mediaItem.Favorite ?? false;
            items.Add(CreateMenuItem(isFav ? "Remove from favorites" : "Add to favorites", () =>
                _ = nav.ToggleFavoriteAsync(mediaItem)));

            if (anchor is Control queueAnchor && !string.IsNullOrWhiteSpace(mediaItem.Uri))
            {
                items.Add(CreateMenuItem("Add to playlist...", () =>
                    PlaylistPickerHelper.OpenAddToPlaylistFlyout(queueAnchor, [mediaItem])));
            }

            if (mediaItem.Artists?.FirstOrDefault() is { ItemId.Length: > 0, Provider.Length: > 0 } artist)
            {
                items.Add(CreateMenuItem("Go to artist", () => nav.OpenArtist(artist)));
            }

            if (mediaItem.Album is { ItemId.Length: > 0, Provider.Length: > 0 } album)
            {
                items.Add(CreateMenuItem("Go to album", () => nav.OpenAlbum(album)));
            }
        }

        if (nowPlaying is not null)
        {
            items.Add(new Separator());
            items.Add(CreateMenuItem("Move up", () => _ = nowPlaying.MoveQueueItemUpCommand.ExecuteAsync(itemVm)));
            items.Add(CreateMenuItem("Move down", () => _ = nowPlaying.MoveQueueItemDownCommand.ExecuteAsync(itemVm)));
            items.Add(CreateMenuItem("Remove from queue", () => _ = nowPlaying.RemoveQueueItemCommand.ExecuteAsync(itemVm)));
            items.Add(CreateMenuItem("Clear queue", () => _ = nowPlaying.ClearQueueCommand.ExecuteAsync(null)));
        }

        items.Add(new Separator());
        var copyText = mediaItem is not null
            ? ClipboardHelper.FormatItemInfo(mediaItem)
            : (string.IsNullOrWhiteSpace(itemVm.ArtistName) ? itemVm.Title : $"{itemVm.Title} - {itemVm.ArtistName}");
        items.Add(CreateMenuItem("Copy info", () => _ = ClipboardHelper.TryCopyTextAsync(anchor, copyText)));

        return new ContextMenu { ItemsSource = items };
    }

    private static async Task ToggleTrackFavoriteAsync(TrackRowViewModel row, INavigationService nav)
    {
        await nav.ToggleFavoriteAsync(row.Item);
        row.IsFavorite = row.Item.Favorite ?? false;
    }

    private static MenuItem CreateMenuItem(string header, Action action)
    {
        var mi = new MenuItem { Header = header };
        mi.Click += (_, _) => action();
        return mi;
    }

    private static INavigationService? ResolveNavigationService(Visual visual)
    {
        if (TopLevel.GetTopLevel(visual)?.DataContext is MainWindowViewModel mainVm)
        {
            return mainVm.Navigation;
        }

        return null;
    }

    private static NowPlayingViewModel? ResolveNowPlayingViewModel(Visual visual)
    {
        if (TopLevel.GetTopLevel(visual)?.DataContext is MainWindowViewModel mainVm)
        {
            return mainVm.NowPlaying;
        }

        return null;
    }

    private static IMusicAssistantService? ResolveMusicAssistantService(Visual visual)
    {
        if (TopLevel.GetTopLevel(visual)?.DataContext is MainWindowViewModel mainVm)
        {
            return mainVm.MusicAssistantService;
        }

        return null;
    }

    private static PlaylistDetailViewModel? ResolveCurrentPlaylistViewModel(Visual visual)
    {
        if (TopLevel.GetTopLevel(visual)?.DataContext is MainWindowViewModel mainVm)
        {
            return mainVm.CurrentPage as PlaylistDetailViewModel;
        }

        return null;
    }

    private static async Task ToggleLibraryMembershipAsync(MediaItemBase item, bool isInLibrary, IMusicAssistantService service, Visual visual)
    {
        try
        {
            if (isInLibrary)
            {
                await service.RemoveFromLibraryAsync(item);
            }
            else
            {
                await service.AddToLibraryAsync(item);
            }
        }
        catch (Exception ex)
        {
            if (TopLevel.GetTopLevel(visual)?.DataContext is MainWindowViewModel mainVm)
            {
                mainVm.PlaybackBar.StatusError = ex.Message;
            }
        }
    }

    private static void OnTrackMenuChanged(Control control, AvaloniaPropertyChangedEventArgs e)
    {
        control.ContextRequested -= OnTrackContextRequested;
        if (e.NewValue is true)
        {
            control.ContextRequested += OnTrackContextRequested;
        }
    }

    private static void OnCardMenuChanged(Control control, AvaloniaPropertyChangedEventArgs e)
    {
        control.ContextRequested -= OnCardContextRequested;
        if (e.NewValue is true)
        {
            control.ContextRequested += OnCardContextRequested;
        }
    }

    private static void OnQueueItemMenuChanged(Control control, AvaloniaPropertyChangedEventArgs e)
    {
        control.ContextRequested -= OnQueueItemContextRequested;
        if (e.NewValue is true)
        {
            control.ContextRequested += OnQueueItemContextRequested;
        }
    }

    private static void OpenMenuAtPointer(Control control, ContextMenu menu, ContextRequestedEventArgs e)
    {
        menu.Placement = PlacementMode.Pointer;
        control.ContextMenu = menu;
        menu.Open(control);
        e.Handled = true;
    }

    private static void OnTrackContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not Control control || control.DataContext is not TrackRowViewModel row)
        {
            return;
        }

        var nav = ResolveNavigationService(control);
        if (nav is null)
        {
            return;
        }

        OpenMenuAtPointer(control, BuildTrackMenu(row, nav, control), e);
    }

    private static void OnCardContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not Control control || control.DataContext is not MediaCardViewModel card)
        {
            return;
        }

        var nav = ResolveNavigationService(control);
        if (nav is null)
        {
            return;
        }

        OpenMenuAtPointer(control, BuildCardMenu(card, nav, control), e);
    }

    private static void OnQueueItemContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not Control control || control.DataContext is not QueueTrackItemViewModel itemVm)
        {
            return;
        }

        var nav = ResolveNavigationService(control);
        if (nav is null)
        {
            return;
        }

        var nowPlaying = ResolveNowPlayingViewModel(control);
        OpenMenuAtPointer(control, BuildQueueItemMenu(itemVm, nav, nowPlaying, control), e);
    }
}
