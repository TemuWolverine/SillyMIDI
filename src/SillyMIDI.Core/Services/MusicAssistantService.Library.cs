using System.Text.Json;
using Microsoft.Extensions.Logging;
using SillyMIDI.MusicAssistant;
using SillyMIDI.MusicAssistant.Helpers;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.MusicAssistant.WsExtensions;

namespace SillyMIDI.Services;

public sealed partial class MusicAssistantService
{
    public async Task<IReadOnlyList<Recommendation>> GetRecommendationsAsync()
    {
        var response = await RequireWs().MusicRecommendationsAsync().ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Item>> GetRecommendationItemsAsync(string provider, string itemId, CancellationToken cancellationToken = default)
    {
        var response = await RequireWs().MusicRecommendationsItemsAsync(provider, itemId, cancellationToken: cancellationToken).ConfigureAwait(false);
        return ParseRecommendationItems(response.Result);
    }

    internal static IReadOnlyList<Item> ParseRecommendationItems(IReadOnlyList<JsonElement>? elements)
    {
        if (elements is null || elements.Count == 0)
        {
            return [];
        }

        var items = new List<Item>(elements.Count);
        foreach (var element in elements)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            try
            {
                var item = element.Deserialize(MusicAssistantJsonContext.Default.Item);
                if (item is not null)
                {
                    items.Add(item);
                }
            }
            catch (JsonException)
            {
                // Skip individual malformed or unexpected recommendation item payloads.
            }
        }

        return items;
    }

    public async Task<IReadOnlyList<Item>> GetRecentlyPlayedAsync(int limit = 20)
    {
        var response = await RequireWs().MusicRecentlyPlayedItemsAsync(limit: limit).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<TopItemResult>> GetTopItemsAsync(MediaType mediaType, string period = "month", int limit = 12, CancellationToken cancellationToken = default)
    {
        var response = await RequireWs().StatisticsTopItemsAsync(mediaType, period: period, limit: limit, cancellationToken: cancellationToken).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<Search> SearchAsync(string query, int limit = 25, bool libraryOnly = false)
    {
        var response = await RequireWs().MusicSearchAsync(query, limit: limit, libraryOnly: libraryOnly).ConfigureAwait(false);
        return response.Result ?? new Search();
    }

    public async Task<IReadOnlyList<Artist>> GetArtistsAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<string>? providers = null,
        CancellationToken cancellationToken = default)
    {
        var response = await RequireWs().MusicArtistsLibraryItemsAsync(
            favorite: favoriteOnly ? true : null,
            limit: limit,
            offset: offset,
            orderBy: order == OrderBy.Unknown ? null : order.ToString(),
            provider: providers is { Count: > 0 } ? [.. providers] : null,
            genre: genreIds is { Count: > 0 } ? [.. genreIds] : null,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Album>> GetArtistAlbumsAsync(string artistId, string provider)
    {
        var response = await RequireWs().MusicArtistsArtistAlbumsAsync(artistId, provider).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Item>> GetArtistTracksAsync(string artistId, string provider)
    {
        var response = await RequireWs().MusicArtistsArtistTracksAsync(artistId, provider).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Artist>> GetSimilarArtistsAsync(string artistId, string provider)
    {
        var response = await RequireWs().MusicArtistsSimilarArtistsAsync(artistId, provider).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Album>> GetAlbumsAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<AlbumType>? albumTypes = null,
        IReadOnlyList<string>? providers = null,
        CancellationToken cancellationToken = default)
    {
        var response = await RequireWs().MusicAlbumsLibraryItemsAsync(
            favorite: favoriteOnly ? true : null,
            limit: limit,
            offset: offset,
            orderBy: order == OrderBy.Unknown ? null : order.ToString(),
            provider: providers is { Count: > 0 } ? [.. providers] : null,
            genre: genreIds is { Count: > 0 } ? [.. genreIds] : null,
            albumTypes: albumTypes is { Count: > 0 } ? [.. albumTypes] : null,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Item>> GetAlbumTracksAsync(string albumId, string provider)
    {
        var response = await RequireWs().MusicAlbumsAlbumTracksAsync(albumId, provider).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Item>> GetTracksAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<string>? providers = null,
        CancellationToken cancellationToken = default)
    {
        var response = await RequireWs().MusicTracksLibraryItemsAsync(
            favorite: favoriteOnly ? true : null,
            limit: limit,
            offset: offset,
            orderBy: order == OrderBy.Unknown ? null : order.ToString(),
            provider: providers is { Count: > 0 } ? [.. providers] : null,
            genre: genreIds is { Count: > 0 } ? [.. genreIds] : null,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Playlist>> GetPlaylistsAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<string>? providers = null)
    {
        var response = await RequireWs().MusicPlaylistsLibraryItemsAsync(
            favorite: favoriteOnly ? true : null,
            limit: limit,
            offset: offset,
            orderBy: order == OrderBy.Unknown ? null : order.ToString(),
            provider: providers is { Count: > 0 } ? [.. providers] : null,
            genre: genreIds is { Count: > 0 } ? [.. genreIds] : null).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Audiobook>> GetAudiobooksAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<string>? providers = null)
    {
        var response = await RequireWs().MusicAudiobooksLibraryItemsAsync(
            favorite: favoriteOnly ? true : null,
            limit: limit,
            offset: offset,
            orderBy: order == OrderBy.Unknown ? null : order.ToString(),
            provider: providers is { Count: > 0 } ? [.. providers] : null,
            genre: genreIds is { Count: > 0 } ? [.. genreIds] : null).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Podcast>> GetPodcastsAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<string>? providers = null)
    {
        var response = await RequireWs().MusicPodcastsLibraryItemsAsync(
            favorite: favoriteOnly ? true : null,
            limit: limit,
            offset: offset,
            orderBy: order == OrderBy.Unknown ? null : order.ToString(),
            provider: providers is { Count: > 0 } ? [.. providers] : null,
            genre: genreIds is { Count: > 0 } ? [.. genreIds] : null).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Radio>> GetRadiosAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<int>? genreIds = null,
        IReadOnlyList<string>? providers = null)
    {
        var response = await RequireWs().MusicRadiosLibraryItemsAsync(
            favorite: favoriteOnly ? true : null,
            limit: limit,
            offset: offset,
            orderBy: order == OrderBy.Unknown ? null : order.ToString(),
            provider: providers is { Count: > 0 } ? [.. providers] : null,
            genre: genreIds is { Count: > 0 } ? [.. genreIds] : null).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Genre>> GetGenresPageAsync(
        int limit = 50,
        int offset = 0,
        bool favoriteOnly = false,
        OrderBy order = OrderBy.name,
        IReadOnlyList<string>? providers = null)
    {
        var response = await RequireWs().MusicGenresLibraryItemsAsync(
            favorite: favoriteOnly ? true : null,
            limit: limit,
            offset: offset,
            orderBy: order == OrderBy.Unknown ? null : order.ToString(),
            provider: providers is { Count: > 0 } ? [.. providers] : null,
            hideEmpty: true).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Artist>> GetGenreArtistsAsync(
        string genreId,
        int limit = 50,
        int offset = 0,
        CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(genreId, out var numericGenreId))
        {
            return [];
        }

        return await GetArtistsAsync(limit: limit, offset: offset, genreIds: [numericGenreId], cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Album>> GetGenreAlbumsAsync(
        string genreId,
        int limit = 50,
        int offset = 0,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(genreId))
        {
            try
            {
                var response = await RequireWs().MusicGenresAlbumsAsync(
                    genreId,
                    limit: limit,
                    offset: offset,
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                if (response.Result is { Count: > 0 } albums)
                {
                    return albums;
                }
            }
            catch (MusicAssistantException ex)
            {
                _logger.LogDebug(ex, "Genre albums query failed for {GenreId}; falling back to library filter.", genreId);
            }
        }

        if (int.TryParse(genreId, out var numericGenreId))
        {
            return await GetAlbumsAsync(limit: limit, offset: offset, genreIds: [numericGenreId], cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        return [];
    }

    public async Task<IReadOnlyList<MediaItemBase>> GetGenreTracksAsync(
        string genreId,
        int limit = 50,
        int offset = 0,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(genreId))
        {
            try
            {
                var response = await RequireWs().MusicGenresTracksAsync(
                    genreId,
                    limit: limit,
                    offset: offset,
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                if (response.Result is { Count: > 0 } tracks)
                {
                    return [.. tracks];
                }
            }
            catch (MusicAssistantException ex)
            {
                _logger.LogDebug(ex, "Genre tracks query failed for {GenreId}; falling back to library filter.", genreId);
            }
        }

        if (int.TryParse(genreId, out var numericGenreId))
        {
            var items = await GetTracksAsync(limit: limit, offset: offset, genreIds: [numericGenreId], cancellationToken: cancellationToken).ConfigureAwait(false);
            return [.. items];
        }

        return [];
    }

    public async Task<int?> GetLibraryItemCountAsync(
        MediaType mediaType,
        bool favoriteOnly = false,
        IReadOnlyList<AlbumType>? albumTypes = null,
        CancellationToken cancellationToken = default)
    {
        var ws = RequireWs();
        bool? fav = favoriteOnly ? true : null;

        var response = mediaType switch
        {
            MediaType.Artist => await ws.MusicArtistsCountAsync(favoriteOnly: fav, cancellationToken: cancellationToken).ConfigureAwait(false),
            MediaType.Album => await ws.MusicAlbumsCountAsync(
                favoriteOnly: fav,
                albumTypes: albumTypes is { Count: > 0 } ? [.. albumTypes] : null,
                cancellationToken: cancellationToken).ConfigureAwait(false),
            MediaType.Playlist => await ws.MusicPlaylistsCountAsync(favoriteOnly: fav, cancellationToken: cancellationToken).ConfigureAwait(false),
            MediaType.Track => await ws.MusicTracksCountAsync(favoriteOnly: fav, cancellationToken: cancellationToken).ConfigureAwait(false),
            MediaType.Audiobook => await ws.MusicAudiobooksCountAsync(favoriteOnly: fav, cancellationToken: cancellationToken).ConfigureAwait(false),
            MediaType.Podcast => await ws.MusicPodcastsCountAsync(favoriteOnly: fav, cancellationToken: cancellationToken).ConfigureAwait(false),
            MediaType.Radio => await ws.MusicRadiosCountAsync(favoriteOnly: fav, cancellationToken: cancellationToken).ConfigureAwait(false),
            MediaType.Genre => await ws.MusicGenresCountAsync(favoriteOnly: fav, cancellationToken: cancellationToken).ConfigureAwait(false),
            _ => null
        };

        return response?.Result;
    }

    public async Task<IReadOnlyList<Item>> GetPlaylistTracksAsync(string playlistId, string provider)
    {
        var response = await RequireWs().MusicPlaylistsPlaylistTracksAsync(playlistId, provider).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task<IReadOnlyList<Genre>> GetGenresAsync(MediaType? mediaType = null, CancellationToken cancellationToken = default)
    {
        var cacheKey = mediaType.HasValue ? (int)mediaType.Value : -1;
        var now = DateTimeOffset.UtcNow;
        if (_genresCache.TryGetValue(cacheKey, out var cached) && now < cached.ExpiresUtc)
        {
            return cached.Items;
        }

        var ws = RequireWs();
        try
        {
            var response = await ws.MusicGenresLibraryItemsAsync(
                limit: 500,
                orderBy: "name",
                hideEmpty: true,
                mediaType: mediaType,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            var items = response.Result ?? [];
            _genresCache[cacheKey] = (DateTimeOffset.UtcNow + MetadataCacheTtl, items);
            return items;
        }
        catch (MusicAssistantException ex) when (mediaType is not null)
        {
            _logger.LogDebug(ex, "Genre query with mediaType {MediaType} failed; retrying with minimal arguments.", mediaType);
        }
        catch (MusicAssistantException ex)
        {
            _logger.LogDebug(ex, "Failed to load genres from Music Assistant.");
            return [];
        }

        try
        {
            var fallback = await ws.MusicGenresLibraryItemsAsync(
                limit: 500,
                orderBy: "name",
                cancellationToken: cancellationToken).ConfigureAwait(false);
            var items = fallback.Result ?? [];
            _genresCache[cacheKey] = (DateTimeOffset.UtcNow + MetadataCacheTtl, items);
            return items;
        }
        catch (MusicAssistantException ex)
        {
            _logger.LogDebug(ex, "Fallback genre query failed.");
            return [];
        }
    }

    public async Task<IReadOnlyList<LibrarySource>> GetLibrarySourcesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        lock (_metadataCacheLock)
        {
            if (_librarySourcesCache is { } cached && now < cached.ExpiresUtc)
            {
                return cached.Items;
            }
        }

        var ws = RequireWs();
        try
        {
            var response = await ws.ProvidersAsync(ProviderType.Music, cancellationToken).ConfigureAwait(false);
            var sources = ParseMusicProvidersJsonElement(response.Result);
            lock (_metadataCacheLock)
            {
                _librarySourcesCache = (DateTimeOffset.UtcNow + MetadataCacheTtl, sources);
            }
            return sources;
        }
        catch (MusicAssistantException ex)
        {
            _logger.LogDebug(ex, "Providers query failed; falling back to config/providers.");
        }

        try
        {
            var fallback = await ws.ConfigProvidersAsync(
                ProviderType.Music,
                includeValues: false,
                includeUnavailable: false,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            var configs = fallback.Result;
            if (configs is null || configs.Count == 0)
            {
                return [];
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sources = new List<LibrarySource>(configs.Count);
            foreach (var config in configs)
            {
                if (config.Enabled == false || string.IsNullOrWhiteSpace(config.InstanceId))
                {
                    continue;
                }

                var instanceId = config.InstanceId.Trim();
                if (!seen.Add(instanceId))
                {
                    continue;
                }

                var domain = string.IsNullOrWhiteSpace(config.Domain) ? null : config.Domain.Trim();
                var displayName = FirstNonEmpty(config.Name, config.DefaultName)
                    ?? FormatProviderDomain(domain)
                    ?? instanceId;
                sources.Add(new LibrarySource(instanceId, displayName, domain));
            }

            sources.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName));
            lock (_metadataCacheLock)
            {
                _librarySourcesCache = (DateTimeOffset.UtcNow + MetadataCacheTtl, sources);
            }
            return sources;
        }
        catch (MusicAssistantException ex)
        {
            _logger.LogDebug(ex, "Fallback config/providers query failed.");
            return [];
        }
    }

    internal static IReadOnlyList<LibrarySource> ParseMusicProvidersJsonElement(JsonElement element)
    {
        if (element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return [];
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sources = new List<LibrarySource>();

        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                TryAddMusicProvider(item, seen, sources);
            }
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                TryAddMusicProvider(property.Value, seen, sources);
            }
        }

        sources.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName));
        return sources;
    }

    private static void TryAddMusicProvider(JsonElement item, HashSet<string> seen, List<LibrarySource> sources)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (item.TryGetProperty("available", out var availableProp) && availableProp.ValueKind == JsonValueKind.False)
        {
            return;
        }

        if (item.TryGetProperty("type", out var typeProp) &&
            typeProp.ValueKind == JsonValueKind.String &&
            !string.Equals(typeProp.GetString(), "music", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var instanceId = ReadStringProperty(item, "instance_id");
        if (string.IsNullOrWhiteSpace(instanceId) || !seen.Add(instanceId))
        {
            return;
        }

        var domain = ReadStringProperty(item, "domain");
        var displayName = FirstNonEmpty(
                ReadStringProperty(item, "name"),
                ReadStringProperty(item, "default_name"))
            ?? FormatProviderDomain(domain)
            ?? instanceId;

        sources.Add(new LibrarySource(instanceId, displayName, domain));
    }

    private static string? ReadStringProperty(JsonElement obj, string propertyName)
    {
        if (obj.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            var value = prop.GetString()?.Trim();
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        return null;
    }

    private static string? FirstNonEmpty(params string?[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                return candidate.Trim();
            }
        }

        return null;
    }

    private static string? FormatProviderDomain(string? domain)
    {
        if (string.IsNullOrWhiteSpace(domain))
        {
            return null;
        }

        var parts = domain.Trim().Split('_', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return null;
        }

        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part.Length > 0)
            {
                parts[i] = char.ToUpperInvariant(part[0]) + part[1..];
            }
        }

        return string.Join(' ', parts);
    }

    public async Task<Track?> GetTrackAsync(string itemId, string providerInstanceIdOrDomain)
    {
        try
        {
            var response = await RequireWs().MusicTracksGetAsync(
                itemId,
                providerInstanceIdOrDomain,
                allowUpdateMetadata: true).ConfigureAwait(false);
            return response.Result;
        }
        catch (MusicAssistantException ex)
        {
            _logger.LogDebug(ex, "Could not fetch full track details for {Provider}::{ItemId}.", providerInstanceIdOrDomain, itemId);
            return null;
        }
    }

    public Task<TrackLyricsResult?> GetTrackLyricsAsync(Track track, CancellationToken cancellationToken = default)
        => RunOffUiAsync<TrackLyricsResult?>(async () =>
        {
            ArgumentNullException.ThrowIfNull(track);
            try
            {
                var response = await RequireWs().MetadataGetTrackLyricsAsync(track, cancellationToken: cancellationToken).ConfigureAwait(false);
                return ParseLyricsJsonElement(response.Result);
            }
            catch (MusicAssistantException ex)
            {
                _logger.LogDebug(ex, "Could not fetch lyrics for track {ItemId}.", track.ItemId);
                return null;
            }
        }, cancellationToken);

    internal static TrackLyricsResult? ParseLyricsJsonElement(JsonElement element)
    {
        if (element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        string? plain = null;
        string? lrc = null;

        if (element.ValueKind == JsonValueKind.Array)
        {
            if (element.GetArrayLength() > 0 && element[0].ValueKind == JsonValueKind.String)
            {
                plain = element[0].GetString();
            }

            if (element.GetArrayLength() > 1 && element[1].ValueKind == JsonValueKind.String)
            {
                lrc = element[1].GetString();
            }
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("lyrics", out var plainProp) && plainProp.ValueKind == JsonValueKind.String)
            {
                plain = plainProp.GetString();
            }

            if (element.TryGetProperty("lrc_lyrics", out var lrcProp) && lrcProp.ValueKind == JsonValueKind.String)
            {
                lrc = lrcProp.GetString();
            }
        }
        else if (element.ValueKind == JsonValueKind.String)
        {
            var value = element.GetString();
            if (LrcParser.HasTimestamps(value))
            {
                lrc = value;
            }
            else
            {
                plain = value;
            }
        }

        var result = new TrackLyricsResult(plain, lrc);
        return result.HasAnyLyrics ? result : null;
    }

    public async Task<IReadOnlyList<double>?> GetWaveformAsync(
        string itemId,
        string providerInstanceIdOrDomain,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await RequireWs().AudioAnalysisWaveFormAsync(itemId, providerInstanceIdOrDomain, cancellationToken).ConfigureAwait(false);
            return response.Result;
        }
        catch (MusicAssistantException)
        {
            return null;
        }
    }

    public async Task<bool> PairSendspinPlayerAsync(string pairingToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(pairingToken))
        {
            return false;
        }

        try
        {
            await RequireWs().SendspinPairWebPlayerAsync(pairingToken, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("Paired Sendspin local player with Music Assistant.");
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Automatic Sendspin pairing via Music Assistant failed.");
            return false;
        }
    }

    public async Task ToggleFavoriteAsync(MediaItemBase item)
    {
        var ws = RequireWs();
        if (item.Favorite ?? false)
        {
            await ws.RemoveFavoriteAsync(item).ConfigureAwait(false);
            item.Favorite = false;
        }
        else
        {
            await ws.AddFavoriteAsync(item).ConfigureAwait(false);
            item.Favorite = true;
        }
    }

    public async Task<Playlist?> CreatePlaylistAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var response = await RequireWs().MusicPlaylistsCreatePlaylistAsync(name.Trim(), cancellationToken: cancellationToken).ConfigureAwait(false);
        return response.Result;
    }

    public async Task<Playlist?> UpdatePlaylistAsync(Playlist playlist, string newName, string? description = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        ArgumentException.ThrowIfNullOrWhiteSpace(newName);

        var id = playlist.ItemId;
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new InvalidOperationException("Playlist does not have an item ID.");
        }

        playlist.Name = newName.Trim();
        if (description is not null)
        {
            playlist.Metadata ??= new Metadata();
            playlist.Metadata.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        }

        var response = await RequireWs().MusicPlaylistsUpdateAsync(id, playlist, cancellationToken: cancellationToken).ConfigureAwait(false);
        return response.Result ?? playlist;
    }

    public async Task DeletePlaylistAsync(string itemId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemId);
        await RequireWs().MusicPlaylistsRemoveAsync(itemId, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task AddTracksToPlaylistAsync(string playlistId, IReadOnlyList<string> uris, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playlistId);
        if (uris.Count == 0)
        {
            return;
        }

        await RequireWs().MusicPlaylistsAddPlaylistTracksAsync(playlistId, uris.ToList(), cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task RemoveTracksFromPlaylistAsync(string playlistId, IReadOnlyList<int> positions, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playlistId);
        if (positions.Count == 0)
        {
            return;
        }

        await RequireWs().MusicPlaylistsRemovePlaylistTracksAsync(playlistId, positions.ToList(), cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task MovePlaylistTrackAsync(string playlistId, int fromPosition, int toPosition, string? uri = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playlistId);
        await RequireWs().MusicPlaylistsMovePlaylistTrackAsync(playlistId, fromPosition, toPosition, uri, cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveQueueAsPlaylistAsync(string queueId, string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queueId);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        await RequireWs().PlayerQueuesSaveAsPlaylistAsync(queueId, name.Trim(), cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task AddToLibraryAsync(MediaItemBase item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (string.IsNullOrWhiteSpace(item.Uri))
        {
            throw new InvalidOperationException("Media item does not have a URI to add to the library.");
        }

        var escaped = System.Text.Json.JsonEncodedText.Encode(item.Uri).ToString();
        using var doc = System.Text.Json.JsonDocument.Parse($"\"{escaped}\"");
        await RequireWs().MusicLibraryAddItemAsync(doc.RootElement.Clone(), cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task RemoveFromLibraryAsync(MediaItemBase item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (string.IsNullOrWhiteSpace(item.ItemId))
        {
            throw new InvalidOperationException("Media item does not have an item ID to remove from the library.");
        }

        await RequireWs().MusicLibraryRemoveItemAsync(item.MediaType, item.ItemId, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<Audiobook?> GetAudiobookAsync(string itemId, string providerInstanceIdOrDomain, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemId);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerInstanceIdOrDomain);
        var response = await RequireWs().MusicAudiobooksGetAsync(itemId, providerInstanceIdOrDomain, cancellationToken: cancellationToken).ConfigureAwait(false);
        return response.Result;
    }

    public async Task<Podcast?> GetPodcastAsync(string itemId, string providerInstanceIdOrDomain, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemId);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerInstanceIdOrDomain);
        var response = await RequireWs().MusicPodcastsGetAsync(itemId, providerInstanceIdOrDomain, cancellationToken: cancellationToken).ConfigureAwait(false);
        return response.Result;
    }

    public async Task<IReadOnlyList<PodcastEpisode>> GetPodcastEpisodesAsync(
        string itemId,
        string providerInstanceIdOrDomain,
        bool? fullyPlayed = null,
        int limit = 100,
        int offset = 0,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemId);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerInstanceIdOrDomain);
        var response = await RequireWs().MusicPodcastsPodcastEpisodesAsync(
            itemId,
            providerInstanceIdOrDomain,
            fullyPlayed: fullyPlayed,
            limit: limit,
            offset: offset,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return response.Result ?? [];
    }

    public async Task MarkPlayedAsync(MediaItemBase item, bool fullyPlayed = true, int? secondsPlayed = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (string.IsNullOrWhiteSpace(item.Uri))
        {
            throw new InvalidOperationException("Media item does not have a URI to mark as played.");
        }

        var escaped = System.Text.Json.JsonEncodedText.Encode(item.Uri).ToString();
        using var doc = System.Text.Json.JsonDocument.Parse($"\"{escaped}\"");
        await RequireWs().MusicMarkPlayedAsync(
            doc.RootElement.Clone(),
            fullyPlayed: fullyPlayed,
            secondsPlayed: secondsPlayed,
            userInitiated: true,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task MarkUnplayedAsync(MediaItemBase item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (string.IsNullOrWhiteSpace(item.Uri))
        {
            throw new InvalidOperationException("Media item does not have a URI to mark as unplayed.");
        }

        var escaped = System.Text.Json.JsonEncodedText.Encode(item.Uri).ToString();
        using var doc = System.Text.Json.JsonDocument.Parse($"\"{escaped}\"");
        await RequireWs().MusicMarkUnplayedAsync(doc.RootElement.Clone(), cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}
