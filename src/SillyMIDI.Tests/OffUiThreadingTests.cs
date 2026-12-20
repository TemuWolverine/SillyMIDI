using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class OffUiThreadingTests
{
    [Fact]
    public void BulkObservableCollection_ReplaceAllAndAddRange_FireSingleResetNotification()
    {
        var collection = new BulkObservableCollection<int>();
        var notifications = 0;
        collection.CollectionChanged += (_, _) => notifications++;

        collection.ReplaceAll([1, 2, 3, 4, 5]);
        Assert.Equal(5, collection.Count);
        Assert.Equal(1, notifications);

        collection.AddRange([6, 7, 8]);
        Assert.Equal(8, collection.Count);
        Assert.Equal(2, notifications);
    }

    [Fact]
    public async Task TracksViewModel_ReloadAsync_ExecutesDataFetchOffCallingThread_AndBatchesUpdates()
    {
        var fake = new FakeMusicAssistantService();
        var nav = new LibraryNavigationCallbacks
        {
            OpenArtist = _ => { },
            OpenAlbum = _ => { },
            OpenPlaylist = _ => { },
            PlayItem = (_, _) => Task.CompletedTask,
            ToggleFavorite = _ => Task.CompletedTask
        };
        var vm = new TracksViewModel(fake, nav);
        var notifications = 0;
        vm.Tracks.CollectionChanged += (_, _) => notifications++;

        var callerThreadId = Environment.CurrentManagedThreadId;
        await vm.ReloadCommand.ExecuteAsync(null);

        Assert.NotNull(fake.LastGetTracksThreadId);
        Assert.NotEqual(callerThreadId, fake.LastGetTracksThreadId);
        Assert.Equal(3, vm.Tracks.Count);
        Assert.Equal(1, notifications);
    }
}
