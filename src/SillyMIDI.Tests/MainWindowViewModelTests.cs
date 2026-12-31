using Avalonia.Media;
using SillyMIDI.Configuration;
using SillyMIDI.Logging;
using SillyMIDI.MusicAssistant.Models;
using SillyMIDI.MusicAssistant.Models.Enums;
using SillyMIDI.Platform;
using SillyMIDI.Services;
using SillyMIDI.Tests.Fakes;
using SillyMIDI.ViewModels;
using Xunit;

namespace SillyMIDI.Tests;

public sealed class MainWindowViewModelTests
{
    private static (MainWindowViewModel ViewModel, AppConfigService ConfigService, ArtworkBytesService Artwork, PlaybackBarViewModel PlaybackBar)
        CreateShell(string configPath, FakeUpdateService updates)
    {
        var (vm, cfg, art, pb, _) = CreateShellWithService(configPath, updates);
        return (vm, cfg, art, pb);
    }

    private static (MainWindowViewModel ViewModel, AppConfigService ConfigService, ArtworkBytesService Artwork, PlaybackBarViewModel PlaybackBar, FakeMusicAssistantService Service)
        CreateShellWithService(string configPath, FakeUpdateService updates, FakeSendspinPlaybackService? sendspin = null)
    {
        var configService = new AppConfigService(new AppConfigStore(configPath));
        var fakeService = new FakeMusicAssistantService();
        var artwork = new ArtworkBytesService();
        var theme = new ThemeService();
        var dynamicColor = new DynamicColorService();
        var navigation = new FakeNavigationService();
        var login = new LoginViewModel(fakeService);
        var playbackBar = new PlaybackBarViewModel(fakeService, artwork, dynamicColor, configService);
        var logSettings = new FileLoggerSettings(Path.Combine(Path.GetDirectoryName(configPath) ?? Path.GetTempPath(), "sillymidi.log"));
        var logLauncher = new FakeLogFileLauncher();
        var settings = new SettingsViewModel(updates, configService, theme, logSettings, logLauncher);
        var libraryFactory = new LibraryPageFactory(
            () => new HomeViewModel(fakeService, navigation),
            () => new SearchViewModel(fakeService, navigation),
            () => new ArtistsViewModel(fakeService, navigation),
            () => new AlbumsViewModel(fakeService, navigation),
            () => new TracksViewModel(fakeService, navigation),
            () => new PlaylistsViewModel(fakeService, navigation),
            () => new AudiobooksViewModel(fakeService, navigation),
            () => new PodcastsViewModel(fakeService, navigation),
            () => new RadioViewModel(fakeService, navigation),
            () => new GenresViewModel(fakeService, navigation));

        var vm = new MainWindowViewModel(
            configService,
            fakeService,
            theme,
            dynamicColor,
            updates,
            navigation,
            login,
            playbackBar,
            settings,
            libraryFactory,
            sendspin: sendspin);

        return (vm, configService, artwork, playbackBar, fakeService);
    }

    [Fact]
    public async Task InitializeAsync_AutoChecksUpdatesOnlyWhenEnabled()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            var updatesOn = new FakeUpdateService
            {
                CheckResult = new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, "3.0.0")
            };

            var (vmOn, cfgOn, artOn, pbOn) = CreateShell(tempPath, updatesOn);
            using (vmOn)
            using (cfgOn)
            using (artOn)
            using (pbOn)
            {
                await vmOn.InitializeAsync();
                await TestHelpers.WaitUntilAsync(() => updatesOn.CheckCallCount == 1 && vmOn.HasAvailableUpdate && vmOn.ShowUpdateBanner);

                Assert.Equal(1, updatesOn.CheckCallCount);
                Assert.True(vmOn.HasAvailableUpdate);
                Assert.True(vmOn.ShowUpdateBanner);
            }

            await new AppConfigStore(tempPath).SaveAsync(new AppConfig { AutoCheckForUpdates = false });
            var updatesOff = new FakeUpdateService();
            var (vmOff, cfgOff, artOff, pbOff) = CreateShell(tempPath, updatesOff);
            using (vmOff)
            using (cfgOff)
            using (artOff)
            using (pbOff)
            {
                await vmOff.InitializeAsync();
                await Task.Delay(50);

                Assert.Equal(0, updatesOff.CheckCallCount);
                Assert.False(vmOff.HasAvailableUpdate);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task OpenSettings_AndReturnToLibrary_UpdatesSelectionState()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            await new AppConfigStore(tempPath).SaveAsync(new AppConfig
            {
                ServerUrl = "10.0.1.20:8095",
                AuthToken = "tok-123",
                AutoCheckForUpdates = false
            });

            var updates = new FakeUpdateService();
            var (vm, cfg, art, pb) = CreateShell(tempPath, updates);
            using (vm)
            using (cfg)
            using (art)
            using (pb)
            {
                await vm.InitializeAsync();

                Assert.True(vm.IsAuthenticated);
                Assert.Equal(SidebarNavDestination.Home, vm.ActiveDestination);
                Assert.False(vm.IsSettingsSelected);

                vm.OpenSettingsCommand.Execute(null);
                Assert.True(vm.IsSettingsSelected);
                Assert.Null(vm.ActiveDestination);
                Assert.Same(vm.Settings, vm.CurrentPage);
                Assert.False(vm.ShowUpdateBanner);

                vm.NavigateToDestinationCommand.Execute(SidebarNavDestination.Artists);
                Assert.False(vm.IsSettingsSelected);
                Assert.Equal(SidebarNavDestination.Artists, vm.ActiveDestination);
                Assert.IsType<ArtistsViewModel>(vm.CurrentPage);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task ShowArtworkGradient_TracksArtworkColorsAndDynamicColorSetting()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            var updates = new FakeUpdateService();
            var (vm, cfg, art, pb) = CreateShell(tempPath, updates);
            using (vm)
            using (cfg)
            using (art)
            using (pb)
            {
                Assert.False(vm.ShowArtworkGradient);

                var setA = new ArtworkColorSet(
                    Color.FromRgb(200, 40, 60),
                    Color.FromRgb(120, 30, 80),
                    Color.FromRgb(40, 20, 60),
                    Color.FromRgb(120, 30, 66),
                    [Color.FromRgb(200, 40, 60), Color.FromRgb(120, 30, 80), Color.FromRgb(40, 20, 60)]);

                var setB = new ArtworkColorSet(
                    Color.FromRgb(20, 140, 200),
                    Color.FromRgb(15, 90, 150),
                    Color.FromRgb(10, 45, 90),
                    Color.FromRgb(15, 92, 147),
                    [Color.FromRgb(20, 140, 200), Color.FromRgb(15, 90, 150), Color.FromRgb(10, 45, 90)]);

                vm.ArtworkColors.ApplyColorSet(setA);
                Assert.True(vm.ShowArtworkGradient);
                Assert.True(vm.ArtworkColors.IsSlotAActive);
                Assert.False(vm.ArtworkColors.IsSlotBActive);

                vm.ArtworkColors.ApplyColorSet(setB);
                Assert.True(vm.ShowArtworkGradient);
                Assert.True(vm.ArtworkColors.IsSlotBActive);
                Assert.False(vm.ArtworkColors.IsSlotAActive);

                await cfg.UpdateAsync(c => c.DynamicColorEnabled = false);
                Assert.False(vm.ShowArtworkGradient);

                await cfg.UpdateAsync(c => c.DynamicColorEnabled = true);
                Assert.True(vm.ShowArtworkGradient);

                vm.ArtworkColors.Clear();
                Assert.False(vm.ShowArtworkGradient);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task WindowTitle_ReflectsPlayingTrackAndArtist_AndRevertsWhenPausedOrSignedOut()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            await new AppConfigStore(tempPath).SaveAsync(new AppConfig
            {
                ServerUrl = "10.0.1.20:8095",
                AuthToken = "tok-123",
                AutoCheckForUpdates = false,
                DynamicColorEnabled = false,
                LastSelectedPlayerId = "p1"
            });

            var (vm, cfg, art, pb, fake) = CreateShellWithService(tempPath, new FakeUpdateService());
            fake.PlayersToReturn =
            [
                new Player
                {
                    PlayerId = "p1",
                    DisplayName = "Desk",
                    Available = true,
                    PlaybackState = PlaybackState.Paused,
                    CurrentMedia = new CurrentMedia { Title = "Time", Artist = "Pink Floyd" }
                },
                new Player
                {
                    PlayerId = "p2",
                    DisplayName = "Bedroom",
                    Available = true,
                    PlaybackState = PlaybackState.Idle
                }
            ];

            using (vm)
            using (cfg)
            using (art)
            using (pb)
            {
                // Before authentication
                Assert.Equal(MainWindowViewModel.DefaultWindowTitle, vm.WindowTitle);

                await vm.InitializeAsync();
                // Selected player p1 is paused
                Assert.Equal(MainWindowViewModel.DefaultWindowTitle, vm.WindowTitle);

                // Start playing on selected player
                fake.RaisePlayerUpdated(new Player
                {
                    PlayerId = "p1",
                    DisplayName = "Desk",
                    Available = true,
                    PlaybackState = PlaybackState.Playing,
                    CurrentMedia = new CurrentMedia { Title = "Time", Artist = "Pink Floyd" }
                });
                Assert.Equal("Time - Pink Floyd", vm.WindowTitle);

                // Update on non-selected player should not affect title
                fake.RaisePlayerUpdated(new Player
                {
                    PlayerId = "p2",
                    DisplayName = "Bedroom",
                    Available = true,
                    PlaybackState = PlaybackState.Playing,
                    CurrentMedia = new CurrentMedia { Title = "Other Song", Artist = "Other Artist" }
                });
                Assert.Equal("Time - Pink Floyd", vm.WindowTitle);

                // Pause selected player -> reverts to SillyMIDI
                fake.RaisePlayerUpdated(new Player
                {
                    PlayerId = "p1",
                    DisplayName = "Desk",
                    Available = true,
                    PlaybackState = PlaybackState.Paused,
                    CurrentMedia = new CurrentMedia { Title = "Time", Artist = "Pink Floyd" }
                });
                Assert.Equal(MainWindowViewModel.DefaultWindowTitle, vm.WindowTitle);

                // Resume selected player
                fake.RaisePlayerUpdated(new Player
                {
                    PlayerId = "p1",
                    DisplayName = "Desk",
                    Available = true,
                    PlaybackState = PlaybackState.Playing,
                    CurrentMedia = new CurrentMedia { Title = "Time", Artist = "Pink Floyd" }
                });
                Assert.Equal("Time - Pink Floyd", vm.WindowTitle);

                // Stop selected player -> reverts to SillyMIDI
                fake.RaisePlayerUpdated(new Player
                {
                    PlayerId = "p1",
                    DisplayName = "Desk",
                    Available = true,
                    PlaybackState = PlaybackState.Stopped
                });
                Assert.Equal(MainWindowViewModel.DefaultWindowTitle, vm.WindowTitle);

                // Resume again, then sign out -> reverts to SillyMIDI
                fake.RaisePlayerUpdated(new Player
                {
                    PlayerId = "p1",
                    DisplayName = "Desk",
                    Available = true,
                    PlaybackState = PlaybackState.Playing,
                    CurrentMedia = new CurrentMedia { Title = "Money", Artist = "Pink Floyd" }
                });
                Assert.Equal("Money - Pink Floyd", vm.WindowTitle);

                await vm.SignOutCommand.ExecuteAsync(null);
                Assert.Equal(MainWindowViewModel.DefaultWindowTitle, vm.WindowTitle);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task WindowTitle_UpdatesFromQueue_AndOmitsDashWithoutArtist()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            await new AppConfigStore(tempPath).SaveAsync(new AppConfig
            {
                ServerUrl = "10.0.1.20:8095",
                AuthToken = "tok-123",
                AutoCheckForUpdates = false,
                DynamicColorEnabled = false,
                LastSelectedPlayerId = "p1"
            });

            var (vm, cfg, art, pb, fake) = CreateShellWithService(tempPath, new FakeUpdateService());
            fake.PlayersToReturn =
            [
                new Player
                {
                    PlayerId = "p1",
                    DisplayName = "Desk",
                    Available = true,
                    PlaybackState = PlaybackState.Playing
                }
            ];

            using (vm)
            using (cfg)
            using (art)
            using (pb)
            {
                await vm.InitializeAsync();
                Assert.Equal(MainWindowViewModel.DefaultWindowTitle, vm.WindowTitle);

                // Queue update with track and artists
                fake.RaiseQueueUpdated(new PlayerQueue
                {
                    QueueId = "q1",
                    CurrentItem = new QueuedItem
                    {
                        Name = "Fallback",
                        MediaItem = new MediaItem
                        {
                            Name = "Breathe",
                            Artists = [new Artist { Name = "Pink Floyd" }]
                        }
                    }
                });
                Assert.Equal("Breathe - Pink Floyd", vm.WindowTitle);

                // Queue update with track only (no artist)
                fake.RaiseQueueUpdated(new PlayerQueue
                {
                    QueueId = "q1",
                    CurrentItem = new QueuedItem
                    {
                        Name = "Instrumental",
                        MediaItem = new MediaItem
                        {
                            Name = "Instrumental",
                            Artists = []
                        }
                    }
                });
                Assert.Equal("Instrumental", vm.WindowTitle);

                // Empty queue update with no current media -> reverts to SillyMIDI
                fake.RaiseQueueUpdated(new PlayerQueue
                {
                    QueueId = "q1",
                    CurrentItem = null
                });
                Assert.Equal(MainWindowViewModel.DefaultWindowTitle, vm.WindowTitle);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task WindowTitle_TracksGroupLeader_SwitchPlayer_AndPlayerRemoval()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            await new AppConfigStore(tempPath).SaveAsync(new AppConfig
            {
                ServerUrl = "10.0.1.20:8095",
                AuthToken = "tok-123",
                AutoCheckForUpdates = false,
                DynamicColorEnabled = false,
                LastSelectedPlayerId = "p_member"
            });

            var (vm, cfg, art, pb, fake) = CreateShellWithService(tempPath, new FakeUpdateService());
            fake.PlayersToReturn =
            [
                new Player
                {
                    PlayerId = "g_main",
                    DisplayName = "Whole House",
                    Type = PlayerType.Group,
                    Available = true,
                    PlaybackState = PlaybackState.Playing,
                    GroupMembers = ["p_member"],
                    CurrentMedia = new CurrentMedia { Title = "Echoes", Artist = "Pink Floyd" }
                },
                new Player
                {
                    PlayerId = "p_member",
                    DisplayName = "Kitchen",
                    Available = true,
                    ActiveGroup = "g_main",
                    PlaybackState = PlaybackState.Idle
                },
                new Player
                {
                    PlayerId = "p_idle",
                    DisplayName = "Patio",
                    Available = true,
                    PlaybackState = PlaybackState.Idle
                }
            ];
            fake.ActiveQueueToReturn = new PlayerQueue { QueueId = "g_main" };

            using (vm)
            using (cfg)
            using (art)
            using (pb)
            {
                await vm.InitializeAsync();
                Assert.Equal("Echoes - Pink Floyd", vm.WindowTitle);

                // Group leader pauses -> reverts to SillyMIDI
                fake.RaisePlayerUpdated(new Player
                {
                    PlayerId = "g_main",
                    DisplayName = "Whole House",
                    Type = PlayerType.Group,
                    Available = true,
                    PlaybackState = PlaybackState.Paused,
                    GroupMembers = ["p_member"],
                    CurrentMedia = new CurrentMedia { Title = "Echoes", Artist = "Pink Floyd" }
                });
                Assert.Equal(MainWindowViewModel.DefaultWindowTitle, vm.WindowTitle);

                // Group leader resumes with new track
                fake.RaisePlayerUpdated(new Player
                {
                    PlayerId = "g_main",
                    DisplayName = "Whole House",
                    Type = PlayerType.Group,
                    Available = true,
                    PlaybackState = PlaybackState.Playing,
                    GroupMembers = ["p_member"],
                    CurrentMedia = new CurrentMedia { Title = "Shine On", Artist = "Pink Floyd" }
                });
                Assert.Equal("Shine On - Pink Floyd", vm.WindowTitle);

                // Switch to idle player -> reverts to SillyMIDI (no stale group metadata)
                var idle = pb.Players.Single(p => p.PlayerId == "p_idle");
                await pb.SelectPlayerCommand.ExecuteAsync(idle);
                Assert.Equal(MainWindowViewModel.DefaultWindowTitle, vm.WindowTitle);

                // Start playing on idle player, then remove it -> reverts to SillyMIDI
                fake.RaisePlayerUpdated(new Player
                {
                    PlayerId = "p_idle",
                    DisplayName = "Patio",
                    Available = true,
                    PlaybackState = PlaybackState.Playing,
                    CurrentMedia = new CurrentMedia { Title = "Us and Them", Artist = "Pink Floyd" }
                });
                Assert.Equal("Us and Them - Pink Floyd", vm.WindowTitle);

                fake.RaisePlayerRemoved("p_idle");
                Assert.Equal(MainWindowViewModel.DefaultWindowTitle, vm.WindowTitle);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task ToggleSidebar_PersistsStateAcrossInitialization()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            var (vm1, cfg1, art1, pb1) = CreateShell(tempPath, new FakeUpdateService());
            using (vm1)
            using (cfg1)
            using (art1)
            using (pb1)
            {
                await vm1.InitializeAsync();
                Assert.False(vm1.IsSidebarExpanded);

                vm1.ToggleSidebarCommand.Execute(null);
                Assert.True(vm1.IsSidebarExpanded);
                await TestHelpers.WaitUntilAsync(() => cfg1.Current.IsSidebarExpanded);
            }

            // Reload fresh VM from same config file
            var (vm2, cfg2, art2, pb2) = CreateShell(tempPath, new FakeUpdateService());
            using (vm2)
            using (cfg2)
            using (art2)
            using (pb2)
            {
                await vm2.InitializeAsync();
                Assert.True(vm2.IsSidebarExpanded);

                vm2.ToggleSidebarCommand.Execute(null);
                Assert.False(vm2.IsSidebarExpanded);
                await TestHelpers.WaitUntilAsync(() => !cfg2.Current.IsSidebarExpanded);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task SidebarVisibility_AndNavigateToDestination_WorkWithoutIndexCoupling()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            await new AppConfigStore(tempPath).SaveAsync(new AppConfig
            {
                ServerUrl = "10.0.1.20:8095",
                AuthToken = "tok-123",
                AutoCheckForUpdates = false,
                SidebarVisibility = new SidebarVisibilitySettings
                {
                    ShowArtists = false,
                    ShowAudiobooks = false,
                    ShowGenres = true
                }
            });

            var (vm, cfg, art, pb) = CreateShell(tempPath, new FakeUpdateService());
            using (vm)
            using (cfg)
            using (art)
            using (pb)
            {
                await vm.InitializeAsync();

                Assert.False(vm.ShowSidebarArtists);
                Assert.False(vm.ShowSidebarAudiobooks);
                Assert.True(vm.ShowSidebarGenres);
                Assert.True(vm.IsHomeSelected);

                vm.NavigateToDestinationCommand.Execute(SidebarNavDestination.Genres);
                Assert.True(vm.IsGenresSelected);
                Assert.False(vm.IsHomeSelected);
                Assert.IsType<GenresViewModel>(vm.CurrentPage);

                vm.Settings.ShowSidebarGenres = false;
                await TestHelpers.WaitUntilAsync(() => !vm.ShowSidebarGenres);
                Assert.False(vm.ShowSidebarGenres);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task MobileTabs_AndAdaptiveShellModes_SwitchWithoutResettingPlayback()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            await new AppConfigStore(tempPath).SaveAsync(new AppConfig
            {
                ServerUrl = "10.0.1.20:8095",
                AuthToken = "tok-123",
                AutoCheckForUpdates = false
            });

            var (vm, cfg, art, pb) = CreateShell(tempPath, new FakeUpdateService());
            using (vm)
            using (cfg)
            using (art)
            using (pb)
            {
                await vm.InitializeAsync();
                pb.TrackTitle = "Still Playing";

                // Adaptive breakpoint switching
                vm.UpdateViewportWidth(1024);
                Assert.True(vm.ShowDesktopShellInMainView);
                Assert.False(vm.ShowMobileShellInMainView);

                vm.UpdateViewportWidth(420);
                Assert.False(vm.ShowDesktopShellInMainView);
                Assert.True(vm.ShowMobileShellInMainView);

                // Desktop mini-player unmounts both shells from MainView
                vm.UpdateViewportWidth(1024);
                vm.IsDesktopMiniPlayerActive = true;
                Assert.False(vm.ShowDesktopShellInMainView);
                Assert.False(vm.ShowMobileShellInMainView);
                Assert.True(vm.ShowExpandFromCompactButton);
                vm.IsDesktopMiniPlayerActive = false;

                // 5-tab mobile navigation preserves PlaybackBar state
                vm.SelectMobileTabCommand.Execute(MobileTab.Library);
                Assert.True(vm.IsMobileLibraryTab);
                Assert.IsType<LibraryHubViewModel>(vm.CurrentPage);

                vm.SelectMobileTabCommand.Execute(MobileTab.Players);
                Assert.True(vm.IsMobilePlayersTab);
                Assert.IsType<PlayersPageViewModel>(vm.CurrentPage);

                vm.SelectMobileTabCommand.Execute(MobileTab.Search);
                Assert.True(vm.IsMobileSearchTab);
                Assert.IsType<SearchViewModel>(vm.CurrentPage);

                vm.SelectMobileTabCommand.Execute(MobileTab.Settings);
                Assert.True(vm.IsMobileSettingsTab);
                Assert.Same(vm.Settings, vm.CurrentPage);

                vm.SelectMobileTabCommand.Execute(MobileTab.Home);
                Assert.True(vm.IsMobileHomeTab);
                Assert.IsType<HomeViewModel>(vm.CurrentPage);

                Assert.Equal("Still Playing", pb.TrackTitle);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task RemotePlayerPrompt_ShowsForRemotePlayer_SupportsJoinTransferAndDismiss()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sillymidi-test-{Guid.NewGuid()}");
        var tempPath = Path.Combine(tempDir, "config.json");
        try
        {
            await new AppConfigStore(tempPath).SaveAsync(new AppConfig
            {
                ServerUrl = "10.0.1.20:8095",
                AuthToken = "tok-123",
                AutoCheckForUpdates = false,
                DynamicColorEnabled = false,
                LastSelectedPlayerId = "p_living"
            });

            using var sendspin = new FakeSendspinPlaybackService
            {
                ClientId = "p_local",
                ClientName = "This Device",
                IsSupported = true
            };
            var (vm, cfg, art, pb, fake) = CreateShellWithService(tempPath, new FakeUpdateService(), sendspin);
            fake.PlayersToReturn =
            [
                new Player
                {
                    PlayerId = "p_living",
                    DisplayName = "Living Room",
                    Available = true,
                    PlaybackState = PlaybackState.Playing,
                    CanGroupWith = ["p_local"],
                    SupportedFeatures = [PlayerFeature.SetMembers]
                },
                new Player
                {
                    PlayerId = "p_kitchen",
                    DisplayName = "Kitchen",
                    Available = true,
                    PlaybackState = PlaybackState.Playing,
                    CanGroupWith = []
                },
                new Player
                {
                    PlayerId = "p_local",
                    DisplayName = "This Device",
                    Available = true
                }
            ];
            fake.ActiveQueueToReturn = new PlayerQueue
            {
                QueueId = "q1",
                Items = 3
            };

            using (vm)
            using (cfg)
            using (art)
            using (pb)
            {
                await vm.InitializeAsync();

                // Controlling Living Room (remote, playing, queue non-empty, groupable with local)
                Assert.True(vm.ShowRemotePlayerPrompt);
                Assert.True(vm.CanJoinRemotePlayerGroup);
                Assert.Contains("Living Room", vm.RemotePlayerPromptText);
                Assert.Contains("Join this group or transfer the queue", vm.RemotePlayerPromptText);

                // Hidden when paused even with queue items
                pb.IsPlaying = false;
                Assert.False(vm.ShowRemotePlayerPrompt);
                pb.IsPlaying = true;
                Assert.True(vm.ShowRemotePlayerPrompt);

                // Hidden when queue is empty even if playing
                var savedQueue = pb.ActiveQueue;
                pb.ActiveQueue = new PlayerQueue { QueueId = "q1", Items = 0 };
                Assert.False(vm.ShowRemotePlayerPrompt);
                pb.ActiveQueue = savedQueue;
                Assert.True(vm.ShowRemotePlayerPrompt);

                // Join group calls AddPlayerToGroupAsync
                await vm.JoinRemotePlayerGroupCommand.ExecuteAsync(null);
                Assert.Contains(("p_living", "p_local"), fake.AddedToGroupCalls);

                // Once local joins the group, prompt hides
                fake.RaisePlayerUpdated(new Player
                {
                    PlayerId = "p_local",
                    DisplayName = "This Device",
                    Available = true,
                    SyncedTo = "p_living"
                });
                Assert.False(vm.ShowRemotePlayerPrompt);

                // Switch to Kitchen (remote, not groupable with local)
                var kitchen = pb.Players.Single(p => p.PlayerId == "p_kitchen");
                await pb.SelectPlayerCommand.ExecuteAsync(kitchen);
                Assert.True(vm.ShowRemotePlayerPrompt);
                Assert.False(vm.CanJoinRemotePlayerGroup);
                Assert.Contains("Transfer the queue to this device", vm.RemotePlayerPromptText);

                // Dismiss hides prompt for Kitchen
                vm.DismissRemotePlayerPromptCommand.Execute(null);
                Assert.False(vm.ShowRemotePlayerPrompt);

                // Switching back to Living Room stays hidden while local is still synced to it
                var living = pb.Players.Single(p => p.PlayerId == "p_living");
                await pb.SelectPlayerCommand.ExecuteAsync(living);
                Assert.False(vm.ShowRemotePlayerPrompt);

                // Once local leaves the group, prompt shows again for Living Room
                fake.RaisePlayerUpdated(new Player
                {
                    PlayerId = "p_local",
                    DisplayName = "This Device",
                    Available = true
                });
                Assert.True(vm.ShowRemotePlayerPrompt);

                // Transfer queue to this device and switch selection to local player
                var expectedSourceQueueId = pb.ActiveQueueId!;
                await vm.TransferQueueToThisDeviceCommand.ExecuteAsync(null);
                Assert.Contains((expectedSourceQueueId, "p_local", null), fake.TransferQueueCalls);
                Assert.Equal("p_local", pb.SelectedPlayer?.PlayerId);
                Assert.False(vm.ShowRemotePlayerPrompt);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
