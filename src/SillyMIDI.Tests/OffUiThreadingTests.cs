using System.Collections.Specialized;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class OffUiThreadingTests
{
    [Fact]
    public void BulkObservableCollection_ReplaceAllResets_AndAddRangeEmitsIncrementalAdd()
    {
        var collection = new BulkObservableCollection<int>();
        var events = new List<NotifyCollectionChangedEventArgs>();
        collection.CollectionChanged += (_, e) => events.Add(e);

        collection.ReplaceAll([1, 2, 3, 4, 5]);
        Assert.Equal(5, collection.Count);
        Assert.Single(events);
        Assert.Equal(NotifyCollectionChangedAction.Reset, events[0].Action);

        collection.AddRange([6, 7, 8]);
        Assert.Equal(8, collection.Count);
        Assert.Equal(2, events.Count);
        Assert.Equal(NotifyCollectionChangedAction.Add, events[1].Action);
        Assert.Equal(5, events[1].NewStartingIndex);
        Assert.Equal([6, 7, 8], events[1].NewItems!.Cast<int>().ToArray());
    }

    [Fact]
    public async Task TracksViewModel_ReloadAsync_ExecutesDataFetchOffCallingThread_AndBatchesUpdates()
    {
        var fake = new FakeMusicAssistantService();
        var nav = new FakeNavigationService();
        var vm = new TracksViewModel(fake, nav);
        var notifications = 0;
        vm.Tracks.CollectionChanged += (_, _) => notifications++;

        // Execute from a dedicated non-ThreadPool thread so Task.Run can never collide with the caller's thread ID.
        var tcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var callerId = Environment.CurrentManagedThreadId;
                vm.ReloadCommand.ExecuteAsync(null).GetAwaiter().GetResult();
                tcs.TrySetResult(callerId);
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        })
        {
            IsBackground = true,
            Name = "OffUiThreadingTests-Caller"
        };
        thread.Start();

        var callerThreadId = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        thread.Join(TimeSpan.FromSeconds(2));

        Assert.NotNull(fake.LastGetTracksThreadId);
        Assert.NotEqual(callerThreadId, fake.LastGetTracksThreadId);
        Assert.Equal(3, vm.Tracks.Count);
        Assert.Equal(1, notifications);
    }
}
