using Avalonia;
using SillyMIDI.Behaviors;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class ScrollBehaviorTests
{
    [Fact]
    public void ListScrollBehavior_ShouldTriggerByIndex_HandlesBoundsAndThreshold()
    {
        Assert.False(ListScrollBehavior.ShouldTriggerByIndex(preparedIndex: 0, totalItems: 0, threshold: 10));
        Assert.False(ListScrollBehavior.ShouldTriggerByIndex(preparedIndex: -1, totalItems: 50, threshold: 10));

        // 50 items: index 38 -> 11 items from end (> 10) -> false.
        Assert.False(ListScrollBehavior.ShouldTriggerByIndex(preparedIndex: 38, totalItems: 50, threshold: 10));

        // 50 items: index 39 -> 10 items from end (<= 10) -> true.
        Assert.True(ListScrollBehavior.ShouldTriggerByIndex(preparedIndex: 39, totalItems: 50, threshold: 10));

        // 50 items: index 40 -> 9 items from end (<= 10) -> true.
        Assert.True(ListScrollBehavior.ShouldTriggerByIndex(preparedIndex: 40, totalItems: 50, threshold: 10));
    }

    [Fact]
    public async Task PlaylistsViewModel_ReloadAndLoadMore_PaginatesCorrectly()
    {
        var allPlaylists = Enumerable.Range(1, 65)
            .Select(i => new Playlist
            {
                ItemId = $"pl-{i}",
                Name = $"Playlist {i}",
                MediaType = MediaType.Playlist
            })
            .ToList();

        var service = new FakeMusicAssistantService
        {
            PlaylistsProvider = (limit, offset, _) => allPlaylists.Skip(offset).Take(limit).ToList()
        };
        var nav = new FakeNavigationService();
        var vm = new PlaylistsViewModel(service, nav);

        await vm.ReloadCommand.ExecuteAsync(null);
        Assert.Equal(50, vm.Playlists.Count);
        Assert.True(vm.CanLoadMore);
        Assert.False(vm.IsLoadingMore);
        Assert.False(vm.IsEmpty);

        await vm.LoadMoreCommand.ExecuteAsync(null);
        Assert.Equal(65, vm.Playlists.Count);
        Assert.False(vm.CanLoadMore);
        Assert.False(vm.IsLoadingMore);
    }

    [Fact]
    public void ScrollPositionBehavior_SavesGetsAndResetsOffsetsPerOwnerAndKey()
    {
        var ownerA = new object();
        var ownerB = new object();

        Assert.Null(ScrollPositionBehavior.GetSavedOffset(ownerA));

        ScrollPositionBehavior.SaveOffset(ownerA, null, new Vector(0, 240));
        ScrollPositionBehavior.SaveOffset(ownerA, "queue", new Vector(0, 120));
        ScrollPositionBehavior.SaveOffset(ownerB, null, new Vector(0, 500));

        Assert.Equal(new Vector(0, 240), ScrollPositionBehavior.GetSavedOffset(ownerA));
        Assert.Equal(new Vector(0, 120), ScrollPositionBehavior.GetSavedOffset(ownerA, "queue"));
        Assert.Equal(new Vector(0, 500), ScrollPositionBehavior.GetSavedOffset(ownerB));

        ScrollPositionBehavior.ResetOffset(ownerA, "queue");
        Assert.Null(ScrollPositionBehavior.GetSavedOffset(ownerA, "queue"));
        Assert.Equal(new Vector(0, 240), ScrollPositionBehavior.GetSavedOffset(ownerA));

        ScrollPositionBehavior.ResetOffset(ownerA);
        Assert.Null(ScrollPositionBehavior.GetSavedOffset(ownerA));
        Assert.Equal(new Vector(0, 500), ScrollPositionBehavior.GetSavedOffset(ownerB));
    }

    [Fact]
    public async Task LibraryPageViewModelBase_Reload_ResetsSavedScrollOffset()
    {
        var service = new FakeMusicAssistantService();
        var nav = new FakeNavigationService();
        var vm = new PlaylistsViewModel(service, nav);

        ScrollPositionBehavior.SaveOffset(vm, null, new Vector(0, 320));
        Assert.Equal(new Vector(0, 320), ScrollPositionBehavior.GetSavedOffset(vm));

        await vm.ReloadCommand.ExecuteAsync(null);
        Assert.Null(ScrollPositionBehavior.GetSavedOffset(vm));
    }
}
