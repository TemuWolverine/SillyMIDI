using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Services;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class Stage2HelpersTests
{
    [Fact]
    public void ClipboardHelper_FormatItemInfo_FormatsTrackAlbumAndArtist()
    {
        var track = new Track
        {
            ItemId = "t1",
            Name = "Everlong",
            Artists = [new Artist { ItemId = "a1", Name = "Foo Fighters" }]
        };
        Assert.Equal("Everlong - Foo Fighters", ClipboardHelper.FormatItemInfo(track));

        var album = new Album
        {
            ItemId = "al1",
            Name = "The Colour and the Shape",
            Artists = [new Artist { ItemId = "a1", Name = "Foo Fighters" }]
        };
        Assert.Equal("The Colour and the Shape - Foo Fighters", ClipboardHelper.FormatItemInfo(album));

        var artist = new Artist { ItemId = "a1", Name = "Foo Fighters" };
        Assert.Equal("Foo Fighters", ClipboardHelper.FormatItemInfo(artist));

        var item = new Item { ItemId = "i1", Name = "Track X", MediaType = MediaType.Track };
        Assert.Equal("Track X", ClipboardHelper.FormatItemInfo(item));
    }

    [Fact]
    public void ClipboardHelper_FormatItemUri_PrefersUriThenProviderFallback()
    {
        var withUri = new Track
        {
            ItemId = "t1",
            Provider = "library",
            Uri = "library://track/t1",
            Name = "Song"
        };
        Assert.Equal("library://track/t1", ClipboardHelper.FormatItemUri(withUri));

        var withoutUri = new Track
        {
            ItemId = "t2",
            Provider = "spotify",
            Name = "Song 2"
        };
        Assert.Equal("spotify://t2", ClipboardHelper.FormatItemUri(withoutUri));
    }
}
