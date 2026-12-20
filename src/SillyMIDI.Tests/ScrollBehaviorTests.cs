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
    public void GridScrollBehavior_ShouldTriggerByScroll_HandlesBoundsAndThreshold()
    {
        Assert.False(GridScrollBehavior.ShouldTriggerByScroll(extentHeight: 0, viewportHeight: 600, offsetY: 0, estimatedItemHeight: 220, thresholdRows: 3));
        Assert.False(GridScrollBehavior.ShouldTriggerByScroll(extentHeight: 1000, viewportHeight: 0, offsetY: 0, estimatedItemHeight: 220, thresholdRows: 3));
        Assert.False(GridScrollBehavior.ShouldTriggerByScroll(extentHeight: 1000, viewportHeight: 600, offsetY: 0, estimatedItemHeight: 0, thresholdRows: 3));

        // 10 rows remaining (2200px remaining / 220px) > threshold 3 -> do not trigger.
        Assert.False(GridScrollBehavior.ShouldTriggerByScroll(extentHeight: 3000, viewportHeight: 600, offsetY: 200, estimatedItemHeight: 220, thresholdRows: 3));

        // Exactly 3 rows remaining (660px / 220px) -> trigger.
        Assert.True(GridScrollBehavior.ShouldTriggerByScroll(extentHeight: 1460, viewportHeight: 600, offsetY: 200, estimatedItemHeight: 220, thresholdRows: 3));

        // Content fits inside viewport -> trigger.
        Assert.True(GridScrollBehavior.ShouldTriggerByScroll(extentHeight: 400, viewportHeight: 600, offsetY: 0, estimatedItemHeight: 220, thresholdRows: 3));
    }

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
}
