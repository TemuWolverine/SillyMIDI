using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using SillyMIDI.MusicAssistant.Models;

namespace SillyMIDI.Services;

public static class ClipboardHelper
{
    public static string FormatItemInfo(MediaItemBase item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var name = item.Name?.Trim() ?? string.Empty;
        var artists = item switch
        {
            Track t when t.Artists is { Count: > 0 } => string.Join(", ", t.Artists.Select(a => a.Name).Where(n => !string.IsNullOrWhiteSpace(n))),
            Item g when g.Artists is { Count: > 0 } => string.Join(", ", g.Artists.Select(a => a.Name).Where(n => !string.IsNullOrWhiteSpace(n))),
            Album a when a.Artists is { Count: > 0 } => string.Join(", ", a.Artists.Select(x => x.Name).Where(n => !string.IsNullOrWhiteSpace(n))),
            _ => string.Empty
        };

        if (string.IsNullOrEmpty(artists))
        {
            return name;
        }

        return string.IsNullOrEmpty(name) ? artists : $"{name} - {artists}";
    }

    public static string FormatItemUri(MediaItemBase item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return !string.IsNullOrWhiteSpace(item.Uri)
            ? item.Uri!
            : $"{item.Provider}://{item.ItemId}";
    }

    public static async Task<bool> TryCopyTextAsync(Visual? source, string? text)
    {
        if (source is null || string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        try
        {
            var clipboard = TopLevel.GetTopLevel(source)?.Clipboard;
            if (clipboard is null)
            {
                return false;
            }

            await clipboard.SetTextAsync(text);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
