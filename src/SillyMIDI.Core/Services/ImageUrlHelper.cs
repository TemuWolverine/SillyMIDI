using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;

namespace SillyMIDI.Services;

public static class ImageUrlHelper
{
    public const int OriginalSize = 0;
    public const int DefaultSize = 256;
    public static readonly int[] SupportedSizes = [0, 80, 160, 256, 512, 1024];

    public static int NormalizeSize(int size)
    {
        if (size <= 0)
        {
            return OriginalSize;
        }

        return size switch
        {
            <= 80 => 80,
            <= 160 => 160,
            <= 256 => 256,
            <= 512 => 512,
            _ => 1024
        };
    }

    public static string NormalizeHost(string? serverUrl)
    {
        if (string.IsNullOrWhiteSpace(serverUrl))
        {
            return string.Empty;
        }

        if (!char.IsWhiteSpace(serverUrl[0]) &&
            !char.IsWhiteSpace(serverUrl[^1]) &&
            serverUrl[^1] != '/' &&
            !serverUrl.Contains("://", StringComparison.Ordinal))
        {
            return serverUrl;
        }

        var trimmed = serverUrl.Trim().TrimEnd('/');
        if (!trimmed.Contains("://", StringComparison.Ordinal))
        {
            return trimmed;
        }

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
            (uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ||
             uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ||
             uri.Scheme.Equals("ws", StringComparison.OrdinalIgnoreCase) ||
             uri.Scheme.Equals("wss", StringComparison.OrdinalIgnoreCase)))
        {
            var port = uri.IsDefaultPort
                ? (uri.Scheme is "https" or "wss" ? 443 : 80)
                : uri.Port;
            return $"{uri.Host}:{port}";
        }

        return trimmed;
    }

    public static string NormalizeBaseUrl(string? serverUrl)
    {
        if (string.IsNullOrWhiteSpace(serverUrl))
        {
            return string.Empty;
        }

        try
        {
            var uri = SillyMIDI.MusicAssistant.MusicAssistantClient.NormalizeBaseUri(serverUrl);
            var basePath = uri.AbsolutePath.TrimEnd('/');
            return $"{uri.Scheme}://{uri.Authority}{basePath}";
        }
        catch
        {
            return string.Empty;
        }
    }

    public static string? ResolveMediaImageUrl(MediaItemBase? item, string? serverUrl, int size = DefaultSize)
    {
        if (item is null)
        {
            return null;
        }

        var image = item.Image;
        if (image is null && item.Metadata?.Images is { Count: > 0 } images)
        {
            image = images.FirstOrDefault(i => i.Type == ImageType.Thumb)
                    ?? images.FirstOrDefault();
        }

        return ResolveImage(image, serverUrl, size);
    }

    public static string? ResolveImage(Image? image, string? serverUrl, int size = DefaultSize)
    {
        if (image is null || string.IsNullOrWhiteSpace(image.Path))
        {
            return null;
        }

        var path = image.Path.Trim();
        if (image.RemotelyAccessible &&
            Uri.TryCreate(path, UriKind.Absolute, out var absoluteUri) &&
            (absoluteUri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ||
             absoluteUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)))
        {
            return absoluteUri.ToString();
        }

        var baseUrl = NormalizeBaseUrl(serverUrl);
        if (string.IsNullOrEmpty(baseUrl))
        {
            return Uri.TryCreate(path, UriKind.Absolute, out var fallbackUri) ? fallbackUri.ToString() : null;
        }

        var normalizedSize = NormalizeSize(size);
        if (!string.IsNullOrWhiteSpace(image.ProxyId))
        {
            return $"{baseUrl}/imageproxy/{Uri.EscapeDataString(image.ProxyId.Trim())}?size={normalizedSize}";
        }

        var provider = string.IsNullOrWhiteSpace(image.Provider) ? "builtin" : image.Provider.Trim();
        var escapedPath = Uri.EscapeDataString(path);
        var escapedProvider = Uri.EscapeDataString(provider);
        return $"{baseUrl}/imageproxy?path={escapedPath}&provider={escapedProvider}&size={normalizedSize}";
    }

    public static string? ResolveCurrentMediaImageUrl(CurrentMedia? media, string? serverUrl, int size = DefaultSize)
    {
        if (media is null || string.IsNullOrWhiteSpace(media.ImageUrl))
        {
            return null;
        }

        var url = media.ImageUrl.Trim();
        if (Uri.TryCreate(url, UriKind.Absolute, out var abs) &&
            (abs.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ||
             abs.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)))
        {
            return NormalizeProxySizeQuery(abs.ToString());
        }

        var baseUrl = NormalizeBaseUrl(serverUrl);
        if (string.IsNullOrEmpty(baseUrl))
        {
            return null;
        }

        if (!url.StartsWith('/'))
        {
            url = "/" + url;
        }

        return NormalizeProxySizeQuery($"{baseUrl}{url}");
    }

    private static string NormalizeProxySizeQuery(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !uri.AbsolutePath.StartsWith("/imageproxy", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrEmpty(uri.Query))
        {
            return url;
        }

        var segments = uri.Query.TrimStart('?').Split('&');
        var changed = false;
        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            if (segment.StartsWith("size=", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(segment.AsSpan(5), out var parsed))
            {
                var normalized = NormalizeSize(parsed);
                if (normalized != parsed)
                {
                    segments[i] = $"size={normalized}";
                    changed = true;
                }
            }
        }

        if (!changed)
        {
            return url;
        }

        return $"{uri.GetLeftPart(UriPartial.Path)}?{string.Join("&", segments)}{uri.Fragment}";
    }
}
