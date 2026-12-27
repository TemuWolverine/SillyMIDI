using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;
using SillyMIDI.ViewModels;
using SillyMIDI.Views;
using System.Runtime.CompilerServices;

namespace SillyMIDI.Behaviors;

/// <summary>
/// Attached behavior providing reusable right-click context menus and overflow button popups
/// for <see cref="TrackRowViewModel"/> and <see cref="MediaCardViewModel"/> items.
/// </summary>
public static class MediaContextMenuBehavior
{
    public static readonly AttachedProperty<bool> CardMenuProperty = AvaloniaProperty.RegisterAttached<Control, bool>("CardMenu", typeof(MediaContextMenuBehavior), defaultValue: false);
    public static readonly AttachedProperty<bool> HeroMenuButtonProperty = AvaloniaProperty.RegisterAttached<Button, bool>("HeroMenuButton", typeof(MediaContextMenuBehavior), defaultValue: false);
    public static readonly AttachedProperty<bool> QueueItemMenuButtonProperty = AvaloniaProperty.RegisterAttached<Button, bool>("QueueItemMenuButton", typeof(MediaContextMenuBehavior), defaultValue: false);
    public static readonly AttachedProperty<bool> QueueItemMenuProperty = AvaloniaProperty.RegisterAttached<Control, bool>("QueueItemMenu", typeof(MediaContextMenuBehavior), defaultValue: false);
    public static readonly AttachedProperty<bool> QueuePlaybackMenuButtonProperty = AvaloniaProperty.RegisterAttached<Button, bool>("QueuePlaybackMenuButton", typeof(MediaContextMenuBehavior), defaultValue: false);
    public static readonly AttachedProperty<bool> SleepTimerMenuButtonProperty = AvaloniaProperty.RegisterAttached<Button, bool>("SleepTimerMenuButton", typeof(MediaContextMenuBehavior), defaultValue: false);
    public static readonly AttachedProperty<bool> TrackMenuButtonProperty = AvaloniaProperty.RegisterAttached<Button, bool>("TrackMenuButton", typeof(MediaContextMenuBehavior), defaultValue: false);
    public static readonly AttachedProperty<bool> TrackMenuProperty = AvaloniaProperty.RegisterAttached<Control, bool>("TrackMenu", typeof(MediaContextMenuBehavior), defaultValue: false);

    private const double LongPressSlop = 18.0;
    private static readonly TimeSpan LongPressDuration = TimeSpan.FromMilliseconds(500);
    private static readonly ConditionalWeakTable<Control, LongPressState> LongPressStates = new();

    static MediaContextMenuBehavior()
    {
        TrackMenuProperty.Changed.AddClassHandler<Control>(OnTrackMenuChanged);
        CardMenuProperty.Changed.AddClassHandler<Control>(OnCardMenuChanged);
        QueueItemMenuProperty.Changed.AddClassHandler<Control>(OnQueueItemMenuChanged);
        TrackMenuButtonProperty.Changed.AddClassHandler<Button>(OnTrackMenuButtonChanged);
        QueueItemMenuButtonProperty.Changed.AddClassHandler<Button>(OnQueueItemMenuButtonChanged);
        HeroMenuButtonProperty.Changed.AddClassHandler<Button>(OnHeroMenuButtonChanged);
        SleepTimerMenuButtonProperty.Changed.AddClassHandler<Button>(OnSleepTimerMenuButtonChanged);
        QueuePlaybackMenuButtonProperty.Changed.AddClassHandler<Button>(OnQueuePlaybackMenuButtonChanged);
    }

    public static ContextMenu BuildCardMenu(MediaCardViewModel card, INavigationService nav, Visual? anchor, MainWindowViewModel? shell = null)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(nav);

        shell ??= anchor is not null ? ResolveShell(anchor) : null;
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

        if (shell is not null)
        {
            var isInLibrary = string.Equals(item.Provider, "library", StringComparison.OrdinalIgnoreCase);
            items.Add(CreateMenuItem(isInLibrary ? "Remove from library" : "Add to library", () =>
                _ = ToggleLibraryMembershipAsync(item, isInLibrary, shell.MusicAssistantService, shell)));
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

    public static ContextMenu BuildTrackMenu(TrackRowViewModel row, INavigationService nav, Visual? anchor, MainWindowViewModel? shell = null)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(nav);

        shell ??= anchor is not null ? ResolveShell(anchor) : null;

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

        if (shell is not null && anchor is not null)
        {
            var isInLibrary = string.Equals(row.Item.Provider, "library", StringComparison.OrdinalIgnoreCase);
            items.Add(CreateMenuItem(isInLibrary ? "Remove from library" : "Add to library", () =>
                _ = ToggleLibraryMembershipAsync(row.Item, isInLibrary, shell.MusicAssistantService, shell)));
        }

        if (shell?.CurrentPage is PlaylistDetailViewModel { IsEditable: true } playlistVm)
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

    public static bool GetCardMenu(Control element) => element.GetValue(CardMenuProperty);

    public static bool GetHeroMenuButton(Button element) => element.GetValue(HeroMenuButtonProperty);

    public static bool GetQueueItemMenu(Control element) => element.GetValue(QueueItemMenuProperty);

    public static bool GetQueueItemMenuButton(Button element) => element.GetValue(QueueItemMenuButtonProperty);

    public static bool GetQueuePlaybackMenuButton(Button element) => element.GetValue(QueuePlaybackMenuButtonProperty);

    public static bool GetSleepTimerMenuButton(Button element) => element.GetValue(SleepTimerMenuButtonProperty);

    public static bool GetTrackMenu(Control element) => element.GetValue(TrackMenuProperty);

    public static bool GetTrackMenuButton(Button element) => element.GetValue(TrackMenuButtonProperty);

    public static void SetCardMenu(Control element, bool value) => element.SetValue(CardMenuProperty, value);

    public static void SetHeroMenuButton(Button element, bool value) => element.SetValue(HeroMenuButtonProperty, value);

    public static void SetQueueItemMenu(Control element, bool value) => element.SetValue(QueueItemMenuProperty, value);

    public static void SetQueueItemMenuButton(Button element, bool value) => element.SetValue(QueueItemMenuButtonProperty, value);

    public static void SetQueuePlaybackMenuButton(Button element, bool value) => element.SetValue(QueuePlaybackMenuButtonProperty, value);

    public static void SetSleepTimerMenuButton(Button element, bool value) => element.SetValue(SleepTimerMenuButtonProperty, value);

    public static void SetTrackMenu(Control element, bool value) => element.SetValue(TrackMenuProperty, value);

    public static void SetTrackMenuButton(Button element, bool value) => element.SetValue(TrackMenuButtonProperty, value);

    public static void ShowCardMenu(Control anchor, MediaCardViewModel card)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(card);

        var shell = ResolveShell(anchor);
        if (shell is null)
        {
            return;
        }

        var menu = BuildCardMenu(card, shell.Navigation, anchor, shell);
        if (TryShowInBottomSheet(anchor, menu))
        {
            return;
        }

        AttachAutoClearOnClose(anchor, menu);
        anchor.ContextMenu = menu;
        menu.Open(anchor);
    }

    public static void ShowMinimalQueueItemMenu(Control anchor, QueueTrackItemViewModel itemVm)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(itemVm);

        var shell = ResolveShell(anchor);
        if (shell is null)
        {
            return;
        }

        var mediaItem = itemVm.Model.MediaItem;
        var album = mediaItem?.Album is { ItemId.Length: > 0, Provider.Length: > 0 } a ? a : null;
        var artist = mediaItem?.Artists?.FirstOrDefault() is { ItemId.Length: > 0, Provider.Length: > 0 } ar ? ar : null;

        var items = new List<object>
        {
            new MenuItem
            {
                Header = "Go to album",
                IsEnabled = album is not null,
                Command = album is not null
                    ? new CommunityToolkit.Mvvm.Input.RelayCommand(() => shell.Navigation.OpenAlbum(album))
                    : null
            },
            new MenuItem
            {
                Header = "Go to artist",
                IsEnabled = artist is not null,
                Command = artist is not null
                    ? new CommunityToolkit.Mvvm.Input.RelayCommand(() => shell.Navigation.OpenArtist(artist))
                    : null
            }
        };

        var menu = new ContextMenu { ItemsSource = items };
        if (TryShowInBottomSheet(anchor, menu))
        {
            return;
        }

        AttachAutoClearOnClose(anchor, menu);
        anchor.ContextMenu = menu;
        menu.Open(anchor);
    }

    public static void ShowTrackMenu(Control anchor, TrackRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(row);

        var shell = ResolveShell(anchor);
        if (shell is null)
        {
            return;
        }

        var menu = BuildTrackMenu(row, shell.Navigation, anchor, shell);
        if (TryShowInBottomSheet(anchor, menu))
        {
            return;
        }

        AttachAutoClearOnClose(anchor, menu);
        anchor.ContextMenu = menu;
        menu.Open(anchor);
    }

    internal static MainWindowViewModel? ResolveShell(Visual? visual)
    {
        if (visual is not null)
        {
            if (TopLevel.GetTopLevel(visual)?.DataContext is MainWindowViewModel topVm)
            {
                return topVm;
            }

            if (visual.FindAncestorOfType<MainView>(includeSelf: true)?.DataContext is MainWindowViewModel mainViewVm)
            {
                return mainViewVm;
            }
        }

        if (Application.Current?.ApplicationLifetime is ISingleViewApplicationLifetime { MainView.DataContext: MainWindowViewModel singleViewVm })
        {
            return singleViewVm;
        }

        return null;
    }

    private static void AttachAutoClearOnClose(Control control, ContextMenu menu)
    {
        void OnClosed(object? sender, RoutedEventArgs e)
        {
            menu.Closed -= OnClosed;
            if (ReferenceEquals(control.ContextMenu, menu))
            {
                control.ContextMenu = null;
            }
        }

        menu.Closed += OnClosed;
    }

    private static void AttachLongPress(Control control, Action<Control> openMenu)
    {
        var state = new LongPressState(control, openMenu);
        LongPressStates.AddOrUpdate(control, state);
        control.SetValue(InputElement.IsHoldingEnabledProperty, true);
        control.AddHandler(InputElement.HoldingEvent, OnLongPressHolding, RoutingStrategies.Bubble, handledEventsToo: true);
        control.AddHandler(InputElement.PointerPressedEvent, OnLongPressPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        control.AddHandler(InputElement.PointerMovedEvent, OnLongPressPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        control.AddHandler(InputElement.PointerReleasedEvent, OnLongPressPointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        control.AddHandler(InputElement.PointerCaptureLostEvent, OnLongPressPointerCaptureLost, RoutingStrategies.Direct, handledEventsToo: true);
        control.DetachedFromVisualTree += OnControlDetachedFromVisualTree;
    }

    private static MenuItem CreateMenuItem(string header, Action action)
        => new()
        {
            Header = header,
            Command = new CommunityToolkit.Mvvm.Input.RelayCommand(action)
        };

    private static void DetachLongPress(Control control)
    {
        if (LongPressStates.TryGetValue(control, out var state))
        {
            state.Cancel();
            LongPressStates.Remove(control);
        }

        control.ClearValue(InputElement.IsHoldingEnabledProperty);
        control.RemoveHandler(InputElement.HoldingEvent, OnLongPressHolding);
        control.RemoveHandler(InputElement.PointerPressedEvent, OnLongPressPointerPressed);
        control.RemoveHandler(InputElement.PointerMovedEvent, OnLongPressPointerMoved);
        control.RemoveHandler(InputElement.PointerReleasedEvent, OnLongPressPointerReleased);
        control.RemoveHandler(InputElement.PointerCaptureLostEvent, OnLongPressPointerCaptureLost);
        control.DetachedFromVisualTree -= OnControlDetachedFromVisualTree;
    }

    private static void OnCardContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not Control control || control.DataContext is not MediaCardViewModel card)
        {
            return;
        }

        var shell = ResolveShell(control);
        if (shell is null)
        {
            return;
        }

        OpenMenuAtPointer(control, BuildCardMenu(card, shell.Navigation, control, shell), e);
    }

    private static void OnCardMenuChanged(Control control, AvaloniaPropertyChangedEventArgs e)
    {
        control.ContextRequested -= OnCardContextRequested;
        DetachLongPress(control);
        if (e.NewValue is true)
        {
            control.ContextRequested += OnCardContextRequested;
            AttachLongPress(control, OpenCardMenuForControl);
        }
    }

    private static void OnControlDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is Control control && LongPressStates.TryGetValue(control, out var state))
        {
            state.Cancel();
        }
    }

    private static void OnHeroMenuButtonChanged(Button button, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            button.Click += OnHeroMenuButtonClick;
        }
        else if (e.OldValue is true)
        {
            button.Click -= OnHeroMenuButtonClick;
        }
    }

    private static void OnHeroMenuButtonClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button)
        {
            return;
        }

        List<object>? items = button.DataContext switch
        {
            ArtistHeroSection hero =>
            [
                CreateMenuItem("Play next", () => hero.ViewModel.QueueArtistNextCommand.Execute(null)),
                CreateMenuItem("Add to queue", () => hero.ViewModel.AddArtistToQueueCommand.Execute(null)),
                CreateMenuItem("Start radio", () => hero.ViewModel.StartArtistRadioCommand.Execute(null))
            ],
            GenreHeroSection genre =>
            [
                CreateMenuItem("Play next", () => genre.ViewModel.QueueGenreNextCommand.Execute(null)),
                CreateMenuItem("Add to queue", () => genre.ViewModel.AddGenreToQueueCommand.Execute(null)),
                CreateMenuItem("Start radio", () => genre.ViewModel.StartGenreRadioCommand.Execute(null))
            ],
            AlbumDetailViewModel album =>
            [
                CreateMenuItem("Play next", () => album.QueueAlbumNextCommand.Execute(null)),
                CreateMenuItem("Add to queue", () => album.AddAlbumToQueueCommand.Execute(null)),
                CreateMenuItem("Start radio", () => album.StartAlbumRadioCommand.Execute(null)),
                new Separator(),
                CreateMenuItem(album.IsFavorite ? "Remove from favorites" : "Add to favorites", () => album.ToggleAlbumFavoriteCommand.Execute(null))
            ],
            PlaylistDetailViewModel playlist =>
            [
                CreateMenuItem("Play next", () => playlist.QueuePlaylistNextCommand.Execute(null)),
                CreateMenuItem("Add to queue", () => playlist.AddPlaylistToQueueCommand.Execute(null)),
                CreateMenuItem("Start radio", () => playlist.StartPlaylistRadioCommand.Execute(null)),
                new Separator(),
                CreateMenuItem(playlist.IsFavorite ? "Remove from favorites" : "Add to favorites", () => playlist.TogglePlaylistFavoriteCommand.Execute(null))
            ],
            _ => null
        };

        if (items is null)
        {
            return;
        }

        var menu = new ContextMenu { ItemsSource = items };
        OpenMenuForControl(button, menu);
    }

    private static void OnLongPressHolding(object? sender, HoldingRoutedEventArgs e)
    {
        if (sender is not Control control || !LongPressStates.TryGetValue(control, out var state))
        {
            return;
        }

        if (e.PointerType is not (PointerType.Touch or PointerType.Pen))
        {
            return;
        }

        switch (e.HoldingState)
        {
            case HoldingState.Started:
            case HoldingState.Completed:
                if (state.TriggerFromHolding())
                {
                    e.Handled = true;
                }
                break;

            case HoldingState.Canceled:
                state.Cancel();
                break;
        }
    }

    private static void OnLongPressPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (sender is not Control control || !LongPressStates.TryGetValue(control, out var state))
        {
            return;
        }

        if (e.Pointer.Id == state.ActivePointerId && !state.IsTriggered)
        {
            state.Cancel();
        }
    }

    private static void OnLongPressPointerMoved(object? sender, PointerEventArgs e)
    {
        if (sender is not Control control || !LongPressStates.TryGetValue(control, out var state))
        {
            return;
        }

        state.CheckMove(e.Pointer.Id, e.GetPosition(control));
    }

    private static void OnLongPressPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control control || !LongPressStates.TryGetValue(control, out var state))
        {
            return;
        }

        if (e.Pointer.Type is not (PointerType.Touch or PointerType.Pen))
        {
            return;
        }

        state.Start(e.Pointer, e.GetPosition(control));
    }

    private static void OnLongPressPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (sender is not Control control || !LongPressStates.TryGetValue(control, out var state))
        {
            return;
        }

        if (state.CompleteRelease(e.Pointer.Id))
        {
            e.Handled = true;
        }
    }

    private static void OnQueueItemContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not Control control || control.DataContext is not QueueTrackItemViewModel itemVm)
        {
            return;
        }

        var shell = ResolveShell(control);
        if (shell is null)
        {
            return;
        }

        OpenMenuAtPointer(control, BuildQueueItemMenu(itemVm, shell.Navigation, shell.NowPlaying, control), e);
    }

    private static void OnQueueItemMenuButtonChanged(Button button, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            button.Click += OnQueueItemMenuButtonClick;
        }
        else if (e.OldValue is true)
        {
            button.Click -= OnQueueItemMenuButtonClick;
        }
    }

    private static void OnQueueItemMenuButtonClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: QueueTrackItemViewModel itemVm } button)
        {
            ShowMinimalQueueItemMenu(button, itemVm);
        }
    }

    private static void OnQueueItemMenuChanged(Control control, AvaloniaPropertyChangedEventArgs e)
    {
        control.ContextRequested -= OnQueueItemContextRequested;
        DetachLongPress(control);
        if (e.NewValue is true)
        {
            control.ContextRequested += OnQueueItemContextRequested;
            AttachLongPress(control, OpenQueueItemMenuForControl);
        }
    }

    private static void OnQueuePlaybackMenuButtonChanged(Button button, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            button.Click += OnQueuePlaybackMenuButtonClick;
        }
        else if (e.OldValue is true)
        {
            button.Click -= OnQueuePlaybackMenuButtonClick;
        }
    }

    private static void OnQueuePlaybackMenuButtonClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: NowPlayingViewModel np } button)
        {
            return;
        }

        var pb = np.PlaybackBar;
        var items = new List<object>();

        if (pb.CanAdjustPlaybackSpeed)
        {
            foreach (var speed in new[] { 0.75, 1.0, 1.25, 1.5, 2.0 })
            {
                var isActive = Math.Abs(pb.PlaybackSpeed - speed) < 0.01;
                var label = isActive ? $"✓ Speed: {speed:0.##}×" : $"Speed: {speed:0.##}×";
                var captured = speed;
                items.Add(CreateMenuItem(label, () => pb.SetPlaybackSpeedCommand.Execute(captured)));
            }

            items.Add(new Separator());
        }

        if (pb.CrossfadeAvailable)
        {
            items.Add(CreateMenuItem(
                pb.CrossfadeEnabled ? "Crossfade: On" : "Crossfade: Off",
                () => pb.ToggleCrossfadeCommand.Execute(null)));
        }

        items.Add(CreateMenuItem(
            pb.AutoplayEnabled ? "Autoplay: On" : "Autoplay: Off",
            () => pb.ToggleAutoplayCommand.Execute(null)));

        OpenMenuForControl(button, new ContextMenu { ItemsSource = items });
    }

    private static void OnSleepTimerMenuButtonChanged(Button button, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            button.Click += OnSleepTimerMenuButtonClick;
        }
        else if (e.OldValue is true)
        {
            button.Click -= OnSleepTimerMenuButtonClick;
        }
    }

    private static void OnSleepTimerMenuButtonClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: NowPlayingViewModel np } button)
        {
            return;
        }

        var pb = np.PlaybackBar;
        var items = new List<object>
        {
            CreateMenuItem("15 minutes", () => pb.SetSleepTimerMinutesCommand.Execute(15)),
            CreateMenuItem("30 minutes", () => pb.SetSleepTimerMinutesCommand.Execute(30)),
            CreateMenuItem("45 minutes", () => pb.SetSleepTimerMinutesCommand.Execute(45)),
            CreateMenuItem("60 minutes", () => pb.SetSleepTimerMinutesCommand.Execute(60)),
            CreateMenuItem("End of track", () => pb.SetSleepTimerEndOfTrackCommand.Execute(null))
        };

        if (pb.IsSleepTimerActive)
        {
            items.Add(new Separator());
            items.Add(CreateMenuItem("Cancel timer", () => pb.CancelSleepTimerCommand.Execute(null)));
        }

        OpenMenuForControl(button, new ContextMenu { ItemsSource = items });
    }

    private static void OnTrackContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not Control control || control.DataContext is not TrackRowViewModel row)
        {
            return;
        }

        var shell = ResolveShell(control);
        if (shell is null)
        {
            return;
        }

        OpenMenuAtPointer(control, BuildTrackMenu(row, shell.Navigation, control, shell), e);
    }

    private static void OnTrackMenuButtonChanged(Button button, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            button.Click += OnTrackMenuButtonClick;
        }
        else if (e.OldValue is true)
        {
            button.Click -= OnTrackMenuButtonClick;
        }
    }

    private static void OnTrackMenuButtonClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: TrackRowViewModel row } button)
        {
            ShowTrackMenu(button, row);
        }
    }

    private static void OnTrackMenuChanged(Control control, AvaloniaPropertyChangedEventArgs e)
    {
        control.ContextRequested -= OnTrackContextRequested;
        DetachLongPress(control);
        if (e.NewValue is true)
        {
            control.ContextRequested += OnTrackContextRequested;
            AttachLongPress(control, OpenTrackMenuForControl);
        }
    }

    private static void OpenCardMenuForControl(Control control)
    {
        if (control.DataContext is MediaCardViewModel card && ResolveShell(control) is { } shell)
        {
            OpenMenuForControl(control, BuildCardMenu(card, shell.Navigation, control, shell));
        }
    }

    private static void OpenMenuAtPointer(Control control, ContextMenu menu, ContextRequestedEventArgs e)
    {
        if (TryShowInBottomSheet(control, menu))
        {
            e.Handled = true;
            return;
        }

        menu.Placement = PlacementMode.Pointer;
        AttachAutoClearOnClose(control, menu);
        control.ContextMenu = menu;
        menu.Open(control);
        e.Handled = true;
    }

    private static void OpenMenuForControl(Control control, ContextMenu menu)
    {
        if (TryShowInBottomSheet(control, menu))
        {
            return;
        }

        menu.Placement = PlacementMode.BottomEdgeAlignedLeft;
        AttachAutoClearOnClose(control, menu);
        control.ContextMenu = menu;
        menu.Open(control);
    }

    private static void OpenQueueItemMenuForControl(Control control)
    {
        if (control.DataContext is QueueTrackItemViewModel itemVm && ResolveShell(control) is { } shell)
        {
            OpenMenuForControl(control, BuildQueueItemMenu(itemVm, shell.Navigation, shell.NowPlaying, control));
        }
    }

    private static void OpenTrackMenuForControl(Control control)
    {
        if (control.DataContext is TrackRowViewModel row && ResolveShell(control) is { } shell)
        {
            OpenMenuForControl(control, BuildTrackMenu(row, shell.Navigation, control, shell));
        }
    }

    private static async Task ToggleLibraryMembershipAsync(MediaItemBase item, bool isInLibrary, IMusicAssistantService service, MainWindowViewModel shell)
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
            shell.PlaybackBar.StatusError = ex.Message;
        }
    }

    private static async Task ToggleTrackFavoriteAsync(TrackRowViewModel row, INavigationService nav)
    {
        await nav.ToggleFavoriteAsync(row.Item);
        row.IsFavorite = row.Item.Favorite ?? false;
    }

    private static bool TryShowInBottomSheet(Control control, ContextMenu menu)
    {
        IBottomSheetMenuHost? host = null;
        Visual? current = control;
        while (current is not null)
        {
            if (current is IBottomSheetMenuHost match)
            {
                host = match;
                break;
            }

            current = current.GetVisualParent();
        }

        if (host is null)
        {
            return false;
        }

        var source = menu.ItemsSource ?? menu.Items;
        var sheetItems = new List<BottomSheetMenuItem>();
        foreach (var entry in source)
        {
            switch (entry)
            {
                case Separator:
                    if (sheetItems.Count > 0 && !sheetItems[^1].IsSeparator)
                    {
                        sheetItems.Add(BottomSheetMenuItem.Separator());
                    }
                    break;

                case MenuItem mi:
                    var label = mi.Header?.ToString();
                    if (!string.IsNullOrWhiteSpace(label))
                    {
                        sheetItems.Add(new BottomSheetMenuItem(label, mi.Command, mi.IsEnabled));
                    }
                    break;
            }
        }

        while (sheetItems.Count > 0 && sheetItems[^1].IsSeparator)
        {
            sheetItems.RemoveAt(sheetItems.Count - 1);
        }

        if (sheetItems.Count == 0)
        {
            return false;
        }

        host.ShowBottomSheet(sheetItems);
        return true;
    }

    private sealed class LongPressState
    {
        private readonly WeakReference<Control> _controlRef;
        private readonly Action<Control> _openMenu;
        private IPointer? _activePointer;
        private Point _pressPoint;
        private DispatcherTimer? _timer;
        private bool _triggered;

        public int ActivePointerId { get; private set; } = -1;

        public bool IsTriggered => _triggered;

        public LongPressState(Control control, Action<Control> openMenu)
        {
            _controlRef = new WeakReference<Control>(control);
            _openMenu = openMenu;
        }

        public void Cancel()
        {
            StopTimer();
            _activePointer = null;
            ActivePointerId = -1;
            _triggered = false;
        }

        public void CheckMove(int pointerId, Point point)
        {
            if (pointerId != ActivePointerId || _timer is null)
            {
                return;
            }

            var dx = point.X - _pressPoint.X;
            var dy = point.Y - _pressPoint.Y;
            if ((dx * dx) + (dy * dy) > LongPressSlop * LongPressSlop)
            {
                Cancel();
            }
        }

        public bool CompleteRelease(int pointerId)
        {
            if (pointerId != ActivePointerId)
            {
                return false;
            }

            var wasTriggered = _triggered;
            Cancel();
            return wasTriggered;
        }

        public void Start(IPointer pointer, Point point)
        {
            Cancel();
            _activePointer = pointer;
            ActivePointerId = pointer.Id;
            _pressPoint = point;
            _triggered = false;

            _timer = new DispatcherTimer { Interval = LongPressDuration };
            _timer.Tick += OnTimerTick;
            _timer.Start();
        }

        public bool TriggerFromHolding()
        {
            StopTimer();
            if (_triggered)
            {
                return false;
            }

            FireMenu();
            return true;
        }

        private void FireMenu()
        {
            _triggered = true;
            _activePointer?.Capture(null);

            if (_controlRef.TryGetTarget(out var control) && control.IsVisible)
            {
                _openMenu(control);
            }
        }

        private void OnTimerTick(object? sender, EventArgs e)
        {
            StopTimer();
            if (!_triggered)
            {
                FireMenu();
            }
        }

        private void StopTimer()
        {
            if (_timer is not null)
            {
                _timer.Stop();
                _timer.Tick -= OnTimerTick;
                _timer = null;
            }
        }
    }
}