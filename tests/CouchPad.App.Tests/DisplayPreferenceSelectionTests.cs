using CouchPad.App.Localization;
using CouchPad.App.ViewModels;
using CouchPad.Core.Automation;
using CouchPad.Core.Display;
using CouchPad.Core.Settings;

namespace CouchPad.App.Tests;

/// <summary>
/// P4A: seletores de resolução/refresh/escala da TV refletem o perfil ativo,
/// são persistidos em AppSettings e preservados quando a enumeração falha.
/// </summary>
[Collection("Localization")]
public sealed class DisplayPreferenceSelectionTests
{
    private static readonly DisplayModeOption[] DiscoveredModes =
    [
        new(1920, 1080, 60),
        new(1920, 1080, 120),
        new(3840, 2160, 30),
    ];

    [Fact]
    public void Selecting_mode_refresh_and_scale_updates_preference_and_persists()
    {
        var store = new FakeSettingsStore
        {
            Current = new AppSettings
            {
                Language = "pt-BR",
                ActiveProfileId = "sala",
                EnvironmentProfiles = [new EnvironmentProfile { Id = "sala", Name = "Sala" }],
            },
        };
        LocalizationService.Instance.Initialize(store);

        var vm = CreateViewModel(store, DiscoveredModes);

        Assert.Equal(DisplayPreference.Auto, vm.CurrentDisplayPreference);

        vm.SelectedTvMode = Assert.Single(vm.TvModes,
            option => option.Mode is { Width: 1920, Height: 1080 });
        vm.SelectedTvRefresh = Assert.Single(vm.TvRefreshOptions, option => option.Hz == 120);
        vm.SelectedTvScale = Assert.Single(vm.TvScaleOptions, option => option.Percent == 125);

        Assert.Equal(new DisplayPreference(1920, 1080, 120, 125), vm.CurrentDisplayPreference);

        vm.MinimizeToTray = !vm.MinimizeToTray;

        Assert.Equal(1920, store.Current.TvWidth);
        Assert.Equal(1080, store.Current.TvHeight);
        Assert.Equal(120, store.Current.TvRefreshHz);
        Assert.Equal(125, store.Current.TvScalePercent);
        var profile = Assert.Single(store.Current.EnvironmentProfiles!);
        Assert.Equal(1920, profile.TvWidth);
        Assert.Equal(1080, profile.TvHeight);
        Assert.Equal(120, profile.TvRefreshHz);
        Assert.Equal(125, profile.TvScalePercent);
    }

    [Fact]
    public void Switching_profile_reloads_its_display_preference()
    {
        var store = new FakeSettingsStore
        {
            Current = new AppSettings
            {
                Language = "pt-BR",
                ActiveProfileId = "sala",
                EnvironmentProfiles =
                [
                    new EnvironmentProfile
                    {
                        Id = "sala", Name = "Sala",
                        TvWidth = 1920, TvHeight = 1080, TvRefreshHz = 60, TvScalePercent = 100,
                    },
                    new EnvironmentProfile
                    {
                        Id = "quarto", Name = "Quarto",
                        TvWidth = 3840, TvHeight = 2160, TvRefreshHz = 30, TvScalePercent = 150,
                    },
                ],
            },
        };
        LocalizationService.Instance.Initialize(store);

        var vm = CreateViewModel(store, DiscoveredModes);

        Assert.Equal(new DisplayPreference(1920, 1080, 60, 100), vm.CurrentDisplayPreference);

        vm.SelectedEnvironmentProfile = Assert.Single(vm.EnvironmentProfiles,
            profile => profile.Id == "quarto");
        Assert.Equal(new DisplayPreference(3840, 2160, 30, 150), vm.CurrentDisplayPreference);

        vm.SelectedEnvironmentProfile = Assert.Single(vm.EnvironmentProfiles,
            profile => profile.Id == "sala");
        Assert.Equal(new DisplayPreference(1920, 1080, 60, 100), vm.CurrentDisplayPreference);

        Assert.Equal("sala", store.Current.ActiveProfileId);
        Assert.Equal(1920, store.Current.TvWidth);
        Assert.Equal(60, store.Current.TvRefreshHz);
    }

    [Fact]
    public void Missing_mode_enumeration_preserves_the_saved_preference()
    {
        var store = new FakeSettingsStore
        {
            Current = new AppSettings
            {
                Language = "pt-BR",
                ActiveProfileId = "sala",
                EnvironmentProfiles =
                [
                    new EnvironmentProfile
                    {
                        Id = "sala", Name = "Sala",
                        TvWidth = 1920, TvHeight = 1080, TvRefreshHz = 60, TvScalePercent = 125,
                    },
                ],
            },
        };
        LocalizationService.Instance.Initialize(store);

        var vm = CreateViewModel(store, []);

        Assert.NotNull(vm.TvModesStatus);
        Assert.Equal(new DisplayPreference(1920, 1080, 60, 125), vm.CurrentDisplayPreference);

        vm.MinimizeToTray = !vm.MinimizeToTray;

        Assert.Equal(1920, store.Current.TvWidth);
        Assert.Equal(1080, store.Current.TvHeight);
        Assert.Equal(60, store.Current.TvRefreshHz);
        Assert.Equal(125, store.Current.TvScalePercent);
        var profile = Assert.Single(store.Current.EnvironmentProfiles!);
        Assert.Equal(1920, profile.TvWidth);
        Assert.Equal(1080, profile.TvHeight);
        Assert.Equal(60, profile.TvRefreshHz);
        Assert.Equal(125, profile.TvScalePercent);
    }

    [Fact]
    public void Automatic_resolution_shows_an_automatic_refresh_option()
    {
        var store = new FakeSettingsStore { Current = new AppSettings { Language = "pt-BR" } };
        LocalizationService.Instance.Initialize(store);
        var vm = CreateViewModel(store,
        [
            new DisplayModeOption(1920, 1080, 60),
            new DisplayModeOption(1920, 1080, 120),
        ]);

        var automatic = Assert.Single(vm.TvRefreshOptions);
        Assert.Null(automatic.Hz);
        Assert.Equal("Automático", automatic.Label);
        Assert.Equal(automatic, vm.SelectedTvRefresh);
        Assert.False(vm.IsTvRefreshEnabled);
        Assert.Equal(DisplayPreference.Auto, vm.CurrentDisplayPreference);

        vm.SelectedTvMode = Assert.Single(vm.TvModes, option => option.Mode is { Width: 1920 });
        Assert.Equal(new int?[] { 120, 60 }, vm.TvRefreshOptions.Select(option => option.Hz).ToArray());
        Assert.True(vm.IsTvRefreshEnabled);

        vm.SelectedTvMode = Assert.Single(vm.TvModes, option => option.Mode is null);
        Assert.Equal("Automático", Assert.Single(vm.TvRefreshOptions).Label);
        Assert.False(vm.IsTvRefreshEnabled);
    }

    [Fact]
    public void Automatic_refresh_option_is_localized()
    {
        var store = new FakeSettingsStore { Current = new AppSettings { Language = "en" } };
        LocalizationService.Instance.Initialize(store);
        var vm = CreateViewModel(store, []);

        Assert.Equal("Automatic", Assert.Single(vm.TvRefreshOptions).Label);
        Assert.Equal("Automatic", vm.SelectedTvRefresh?.Label);
    }

    [Fact]
    public void Resolution_dropdown_keeps_only_full_hd_4k_and_auto()
    {
        var store = new FakeSettingsStore();
        var vm = CreateViewModel(store,
        [
            new DisplayModeOption(1280, 720, 60),
            new DisplayModeOption(1920, 1080, 60),
            new DisplayModeOption(1920, 1080, 120),
            new DisplayModeOption(2560, 1440, 60),
            new DisplayModeOption(2560, 1080, 60),
            new DisplayModeOption(1920, 1200, 60),
            new DisplayModeOption(3840, 2160, 60),
        ]);

        Assert.Equal(["auto", "3840x2160", "1920x1080"],
            vm.TvModes.Select(option => option.Mode is { } mode
                ? $"{mode.Width}x{mode.Height}"
                : "auto").ToArray());
    }

    [Fact]
    public void Refresh_options_remain_for_full_hd_and_4k()
    {
        var store = new FakeSettingsStore();
        var vm = CreateViewModel(store,
        [
            new DisplayModeOption(1920, 1080, 60),
            new DisplayModeOption(1920, 1080, 120),
            new DisplayModeOption(3840, 2160, 30),
            new DisplayModeOption(3840, 2160, 60),
        ]);

        vm.SelectedTvMode = Assert.Single(vm.TvModes, option => option.Mode is { Width: 1920 });
        Assert.Equal([120, 60], vm.TvRefreshOptions.Select(option => option.Hz).ToArray());
        vm.SelectedTvRefresh = Assert.Single(vm.TvRefreshOptions, option => option.Hz == 120);
        Assert.Equal(new DisplayPreference(1920, 1080, 120, null), vm.CurrentDisplayPreference);

        vm.SelectedTvMode = Assert.Single(vm.TvModes, option => option.Mode is { Width: 3840 });
        Assert.Equal([60, 30], vm.TvRefreshOptions.Select(option => option.Hz).ToArray());
    }

    [Fact]
    public void Profile_in_a_removed_resolution_loads_as_auto_and_is_not_saved_back()
    {
        var store = new FakeSettingsStore
        {
            Current = new AppSettings
            {
                Language = "pt-BR",
                ActiveProfileId = "antigo",
                TvWidth = 1920,
                TvHeight = 1200,
                TvRefreshHz = 60,
                TvScalePercent = 100,
                EnvironmentProfiles =
                [
                    new EnvironmentProfile
                    {
                        Id = "antigo", Name = "Antigo",
                        TvWidth = 1920, TvHeight = 1200, TvRefreshHz = 60, TvScalePercent = 100,
                    },
                ],
            },
        };
        LocalizationService.Instance.Initialize(store);

        var vm = CreateViewModel(store, DiscoveredModes);

        Assert.Null(vm.SelectedTvMode!.Mode);
        Assert.Equal(new DisplayPreference(null, null, null, 100), vm.CurrentDisplayPreference);

        vm.MinimizeToTray = !vm.MinimizeToTray;

        Assert.Null(store.Current.TvWidth);
        Assert.Null(store.Current.TvHeight);
        Assert.Null(store.Current.TvRefreshHz);
        Assert.Equal(100, store.Current.TvScalePercent);
        var profile = Assert.Single(store.Current.EnvironmentProfiles!);
        Assert.Null(profile.TvWidth);
        Assert.Null(profile.TvHeight);
        Assert.Null(profile.TvRefreshHz);
        Assert.Equal(100, profile.TvScalePercent);
    }

    [Fact]
    public void Scale_dropdown_for_1080p_stays_between_100_and_200()
    {
        var store = new FakeSettingsStore();
        var vm = CreateViewModel(store, [new DisplayModeOption(1920, 1080, 60), new DisplayModeOption(3840, 2160, 60)]);

        vm.SelectedTvMode = Assert.Single(vm.TvModes, option => option.Mode is { Width: 1920 });

        Assert.Equal([null, 100, 125, 150, 175, 200],
            vm.TvScaleOptions.Select(option => option.Percent).ToArray());
    }

    [Fact]
    public void Scale_dropdown_for_4k_adds_225_250_and_300()
    {
        var store = new FakeSettingsStore();
        var vm = CreateViewModel(store, [new DisplayModeOption(1920, 1080, 60), new DisplayModeOption(3840, 2160, 60)]);

        vm.SelectedTvMode = Assert.Single(vm.TvModes, option => option.Mode is { Width: 3840 });

        Assert.Equal([null, 100, 125, 150, 175, 200, 225, 250, 300],
            vm.TvScaleOptions.Select(option => option.Percent).ToArray());

        vm.SelectedTvScale = Assert.Single(vm.TvScaleOptions, option => option.Percent == 225);

        Assert.Equal(225, store.Current.TvScalePercent);
        Assert.Equal(225, vm.CurrentDisplayPreference.ScalePercent);
    }

    [Fact]
    public void Switching_to_1080p_preserves_a_saved_4k_scale()
    {
        var store = new FakeSettingsStore();
        var vm = CreateViewModel(store, [new DisplayModeOption(1920, 1080, 60), new DisplayModeOption(3840, 2160, 60)]);

        vm.SelectedTvMode = Assert.Single(vm.TvModes, option => option.Mode is { Width: 3840 });
        vm.SelectedTvScale = Assert.Single(vm.TvScaleOptions, option => option.Percent == 225);

        vm.SelectedTvMode = Assert.Single(vm.TvModes, option => option.Mode is { Width: 1920 });

        Assert.Equal(225, vm.SelectedTvScale!.Percent);
        Assert.Equal(225, store.Current.TvScalePercent);
        Assert.Equal(1920, store.Current.TvWidth);
    }

    [Fact]
    public void Environment_profile_option_roundtrip_preserves_the_display_preference()
    {
        var model = new EnvironmentProfile
        {
            Id = "sala",
            Name = "Sala",
            TvWidth = 2560,
            TvHeight = 1440,
            TvRefreshHz = 144,
            TvScalePercent = 150,
        };

        var roundtrip = EnvironmentProfileOption.FromModel(model).ToModel();

        Assert.Equal(model, roundtrip);
        Assert.Equal(new DisplayPreference(2560, 1440, 144, 150),
            new DisplayPreference(roundtrip.TvWidth, roundtrip.TvHeight,
                roundtrip.TvRefreshHz, roundtrip.TvScalePercent));
    }

    private static MainWindowViewModel CreateViewModel(
        FakeSettingsStore store,
        IReadOnlyList<DisplayModeOption> modes) =>
        new(LocalizationService.Instance, store, new FakeJournal(),
            discoverDisplayModes: () => modes);

    private sealed class FakeSettingsStore : IAppSettingsStore
    {
        public AppSettings Current { get; set; } = new();

        public AppSettings Load() => Current;

        public void Save(AppSettings settings) => Current = settings;
    }

    private sealed class FakeJournal : ISessionJournalStore
    {
        public SessionJournalEntry? Load() => null;

        public SessionJournalInspection Inspect() => new(SessionJournalStatus.Missing, null);

        public void Save(SessionJournalEntry entry)
        {
        }

        public void Clear()
        {
        }
    }
}
