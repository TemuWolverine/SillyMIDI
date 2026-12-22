using Avalonia.Controls;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Behaviors;

/// <summary>
/// Shared navigation helpers for clicking artist/album links on <see cref="TrackRowViewModel"/> rows.
/// </summary>
public static class TrackRowActions
{
    public static void OpenArtist(Control sender)
    {
        if (sender.DataContext is TrackRowViewModel { CanOpenArtist: true, PrimaryArtist: { } artist } &&
            MediaContextMenuBehavior.ResolveShell(sender) is { } shell)
        {
            shell.Navigation.OpenArtist(artist);
        }
    }

    public static void OpenAlbum(Control sender)
    {
        if (sender.DataContext is TrackRowViewModel { CanOpenAlbum: true, AlbumItem: { } album } &&
            MediaContextMenuBehavior.ResolveShell(sender) is { } shell)
        {
            shell.Navigation.OpenAlbum(album);
        }
    }
}
