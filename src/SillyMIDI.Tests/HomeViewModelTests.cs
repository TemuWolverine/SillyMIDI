using Avalonia.Controls;
using Avalonia.Controls.Templates;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using SillyMIDI.Views;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class HomeViewModelTests
{
    [Fact]
    public async Task ReloadCommand_MarksRecentlyPlayedAsWrap_AndOtherRecommendationsAsHorizontal()
    {
        var fake = new FakeMusicAssistantService
        {
            RecentlyPlayedToReturn =
            [
                new Item { ItemId = "r1", Name = "Recent Album", MediaType = MediaType.Album }
            ],
            RecommendationsToReturn =
            [
                new Recommendation
                {
                    ItemId = "rec1",
                    Name = "In progress",
                    Items = [new Item { ItemId = "i1", Name = "Track A", MediaType = MediaType.Track }]
                },
                new Recommendation
                {
                    ItemId = "rec2",
                    Name = "Random albums",
                    Items = [new Item { ItemId = "a1", Name = "Album B", MediaType = MediaType.Album }]
                }
            ]
        };
        var vm = new HomeViewModel(fake, new FakeNavigationService());

        await vm.ReloadCommand.ExecuteAsync(null);

        Assert.Equal(3, vm.Recommendations.Count);
        Assert.Equal("Recently played", vm.Recommendations[0].Title);
        Assert.True(vm.Recommendations[0].UseWrapLayout);
        Assert.Equal("In progress", vm.Recommendations[1].Title);
        Assert.False(vm.Recommendations[1].UseWrapLayout);
        Assert.Equal("Random albums", vm.Recommendations[2].Title);
        Assert.False(vm.Recommendations[2].UseWrapLayout);
    }

    [Fact]
    public async Task ReloadCommand_MarksRecommendationNamedRecentlyPlayedAsWrap_CaseInsensitive()
    {
        var fake = new FakeMusicAssistantService
        {
            RecommendationsToReturn =
            [
                new Recommendation
                {
                    ItemId = "rec-rp",
                    Name = "  Recently Played  ",
                    Items = [new Item { ItemId = "a1", Name = "Album A", MediaType = MediaType.Album }]
                },
                new Recommendation
                {
                    ItemId = "rec-other",
                    Name = "Suggested artists",
                    Items = [new Item { ItemId = "ar1", Name = "Artist 1", MediaType = MediaType.Artist }]
                }
            ]
        };
        var vm = new HomeViewModel(fake, new FakeNavigationService());

        await vm.ReloadCommand.ExecuteAsync(null);

        Assert.Equal(2, vm.Recommendations.Count);
        Assert.True(vm.Recommendations[0].UseWrapLayout);
        Assert.False(vm.Recommendations[1].UseWrapLayout);
    }

    [Fact]
    public void HomeSectionTemplateSelector_MatchesSection_AndDispatchesByUseWrapLayout()
    {
        var wrapStub = new StubDataTemplate();
        var horizontalStub = new StubDataTemplate();
        var selector = new HomeSectionTemplateSelector
        {
            WrapTemplate = wrapStub,
            HorizontalTemplate = horizontalStub
        };

        var wrapSection = new RecommendationSectionViewModel("Recently played", null, [], useWrapLayout: true);
        var horizontalSection = new RecommendationSectionViewModel("In progress", null, [], useWrapLayout: false);

        Assert.True(selector.Match(wrapSection));
        Assert.True(selector.Match(horizontalSection));
        Assert.False(selector.Match("not-a-section"));
        Assert.False(selector.Match(null));

        Assert.Null(selector.Build(wrapSection));
        Assert.Equal(1, wrapStub.BuildCount);
        Assert.Same(wrapSection, wrapStub.LastArg);
        Assert.Equal(0, horizontalStub.BuildCount);

        Assert.Null(selector.Build(horizontalSection));
        Assert.Equal(1, wrapStub.BuildCount);
        Assert.Equal(1, horizontalStub.BuildCount);
        Assert.Same(horizontalSection, horizontalStub.LastArg);

        Assert.Null(selector.Build("not-a-section"));
        Assert.Equal(1, wrapStub.BuildCount);
        Assert.Equal(1, horizontalStub.BuildCount);
    }

    private sealed class StubDataTemplate : IDataTemplate
    {
        public int BuildCount { get; private set; }
        public object? LastArg { get; private set; }

        public Control? Build(object? param)
        {
            BuildCount++;
            LastArg = param;
            return null;
        }

        public bool Match(object? data) => data is RecommendationSectionViewModel;
    }
}
