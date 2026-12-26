namespace SillyMIDI.Configuration;

public sealed class SidebarVisibilitySettings
{
    public bool ShowArtists { get; set; } = true;
    public bool ShowAlbums { get; set; } = true;
    public bool ShowTracks { get; set; } = true;
    public bool ShowPlaylists { get; set; } = true;
    public bool ShowAudiobooks { get; set; } = true;
    public bool ShowPodcasts { get; set; } = true;
    public bool ShowRadio { get; set; } = true;
    public bool ShowGenres { get; set; } = true;

    public SidebarVisibilitySettings Clone() => new()
    {
        ShowArtists = ShowArtists,
        ShowAlbums = ShowAlbums,
        ShowTracks = ShowTracks,
        ShowPlaylists = ShowPlaylists,
        ShowAudiobooks = ShowAudiobooks,
        ShowPodcasts = ShowPodcasts,
        ShowRadio = ShowRadio,
        ShowGenres = ShowGenres
    };
}
