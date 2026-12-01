using System.Diagnostics;
using System.Reflection;
using CouchPad.App.Controls;
using CouchPad.App.Localization;
using CouchPad.App.ViewModels;
using CouchPad.Core.Audio;
using CouchPad.Core.Automation;
using CouchPad.Core.Devices;
using CouchPad.Core.Display;
using CouchPad.Core.Settings;

namespace CouchPad.App.Tests;

/// <summary>
/// Cobre a janela de apply longo (até ~9 s no hardware): o toggle fica
/// desabilitado enquanto o coordenador está em Applying, o cancelamento por
/// saída responde antes do fim e nenhum apply tardio chega ao áudio.
/// </summary>
[Collection("Localization")]
public sealed class MainWindowViewModelApplyingTests
{
    [Fact]
    public async Task Toggle_stays_disabled_while_the_apply_is_held_past_six_seconds()
    {
        var store = EnabledStore();
        LocalizationService.Instance.Initialize(store);
        var gamepad = new SimulatedGamepadWatcher();
        var display = new GatedDisplay();
        var audio = new RecordingAudio();
        var vm = CreateViewModel(store, gamepad, display, audio);

        gamepad.Connect();
        await display.Started.WaitAsync(TimeSpan.FromSeconds(5));
        var watch = Stopwatch.StartNew();

        // SetState(Applies) precede ApplyAsync: com o display segurando, o VM
        // está na janela Applying (MainWindowViewModel.cs, CanToggleAutomation).
        Assert.False(vm.CanToggleAutomation);
        Assert.Equal(1, display.ApplyCalls);
        Assert.Equal(0, audio.ApplyCalls);

        await Task.Delay(TimeSpan.FromMilliseconds(6200));
        Assert.True(watch.Elapsed >= TimeSpan.FromSeconds(6));
        Assert.False(vm.CanToggleAutomation);
        Assert.Equal(1, display.ApplyCalls);
        Assert.Equal(0, audio.ApplyCalls);
        Assert.False(display.Cancelled);

        display.Release();
        await WaitUntilAsync(() => vm.CanToggleAutomation, "toggle refeito depois do apply");
        Assert.Equal(1, audio.ApplyCalls);
        Assert.True(vm.AutomationEnabled);
    }

    [Fact]
    public async Task Syncing_settings_during_applying_keeps_automation_enabled()
    {
        var store = EnabledStore();
        LocalizationService.Instance.Initialize(store);
        var gamepad = new SimulatedGamepadWatcher();
        var display = new GatedDisplay();
        var audio = new RecordingAudio();
        var vm = CreateViewModel(store, gamepad, display, audio);

        gamepad.Connect();
        await display.Started.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(vm.CanToggleAutomation);

        // Mesmo caminho do seletor de atraso na UI: PersistSettings + SyncAutomation
        // com o apply ainda em Applying (MainWindowViewModel.cs:855). Com
        // CanToggleAutomation no BuildAutomationSettings, isso enviaria
        // Enabled = false e desligaria a automação no meio do apply.
        vm.ActivationDelayIndex = 1;

        var coordinator = CoordinatorOf(vm);
        Assert.Equal(AutomationState.Applying, coordinator.State);
        Assert.True(coordinator.Settings.Enabled);
        Assert.True(vm.AutomationEnabled);
        Assert.False(vm.CanToggleAutomation);
        Assert.Equal(0, display.RestoreCalls);
        Assert.Equal(0, audio.ApplyCalls);

        display.Release();
        await WaitUntilAsync(() => vm.CanToggleAutomation, "toggle refeito depois do apply");
        Assert.Equal(1, display.ApplyCalls);
        Assert.Equal(1, audio.ApplyCalls);
        Assert.True(vm.AutomationEnabled);
    }

    [Fact]
    public async Task Prepare_exit_cancels_before_the_hold_and_never_reaches_audio()
    {
        var store = EnabledStore();
        LocalizationService.Instance.Initialize(store);
        var gamepad = new SimulatedGamepadWatcher();
        var display = new GatedDisplay();
        var audio = new RecordingAudio();
        var vm = CreateViewModel(store, gamepad, display, audio);

        gamepad.Connect();
        await display.Started.WaitAsync(TimeSpan.FromSeconds(5));

        var watch = Stopwatch.StartNew();
        var exited = await vm.PrepareExitAsync();
        watch.Stop();

        Assert.True(exited);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2),
            $"PrepareExitAsync levou {watch.Elapsed.TotalSeconds:F2} s durante o apply.");
        Assert.True(display.Cancelled);
        Assert.Equal(1, display.RestoreCalls);
        Assert.Equal(0, audio.ApplyCalls);
        Assert.Null(vm.AutomationErrorText);

        // Liberar a espera depois do cancelamento não pode produzir apply tardio.
        display.Release();
        await Task.Delay(TimeSpan.FromMilliseconds(300));
        Assert.Equal(1, display.ApplyCalls);
        Assert.Equal(0, audio.ApplyCalls);
        Assert.True(vm.CanToggleAutomation);
    }

    [Fact]
    public async Task Topology_failure_is_shown_localized_in_the_card()
    {
        var store = EnabledStore();
        LocalizationService.Instance.Initialize(store);
        var gamepad = new SimulatedGamepadWatcher();
        var display = new FailingDisplay();
        var vm = CreateViewModel(store, gamepad, display, new RecordingAudio());

        gamepad.Connect();
        await WaitUntilAsync(() => vm.AutomationErrorText is not null, "erro do apply no card");

        Assert.Equal("A configuração de tela não pôde ser confirmada.", vm.AutomationErrorText);
        Assert.DoesNotContain("errors.display.", vm.AutomationErrorText);
        Assert.Equal(StatusTone.Danger, vm.CurrentStatusTone);
        Assert.True(vm.CanToggleAutomation);

        vm.LanguageIndex = 1;
        Assert.Equal("The display configuration could not be confirmed.", vm.AutomationErrorText);
    }

    private static FakeSettingsStore EnabledStore() => new()
    {
        Current = new AppSettings
        {
            Language = "pt-BR",
            AutomationEnabled = true,
            ActivationDelayIndex = 0,
            DeactivationDelayIndex = 0,
        },
    };

    private static MainWindowViewModel CreateViewModel(
        FakeSettingsStore store,
        SimulatedGamepadWatcher gamepad,
        IDisplayService display,
        IAudioService audio) =>
        new(LocalizationService.Instance, store, new FakeJournal(),
            gamepadWatcher: gamepad, displayService: display, audioService: audio);

    /// <summary>
    /// O coordenador é montado dentro do ViewModel; ler Settings.Enabled é a única
    /// forma de provar o que o SyncAutomation enviou sem abrir um seam de produção.
    /// </summary>
    private static AutomationCoordinator CoordinatorOf(MainWindowViewModel vm)
    {
        var field = typeof(MainWindowViewModel).GetField("_coordinator", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("MainWindowViewModel._coordinator não encontrado.");
        return (AutomationCoordinator)field.GetValue(vm)!;
    }

    private static async Task WaitUntilAsync(Func<bool> condition, string what, int timeoutMs = 5000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 > deadline)
            {
                throw new Xunit.Sdk.XunitException($"Tempo esgotado esperando: {what}.");
            }

            await Task.Delay(25);
        }
    }

    /// <summary>Display que segura o apply até Release ou até o cancelamento.</summary>
    private sealed class GatedDisplay : IDisplayService
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _applyCalls;
        private int _restoreCalls;

        public Task Started => _started.Task;

        public int ApplyCalls => Volatile.Read(ref _applyCalls);

        public int RestoreCalls => Volatile.Read(ref _restoreCalls);

        public bool Cancelled { get; private set; }

        public void Release() => _release.TrySetResult();

        public DisplayState GetCurrent() => new(DisplayMode.InternalOnly, true, false);

        public IReadOnlyList<DisplayModeOption> GetAvailableModes() => Array.Empty<DisplayModeOption>();

        public Task<DisplayState> ApplyAsync(
            DisplayMode mode,
            DisplayPreference? preference = null,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _applyCalls);
            _started.TrySetResult();
            return HoldAsync(cancellationToken);
        }

        public Task RestoreAsync(DisplayState state, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _restoreCalls);
            return Task.CompletedTask;
        }

        private async Task<DisplayState> HoldAsync(CancellationToken cancellationToken)
        {
            try
            {
                await _release.Task.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Cancelled = true;
                throw;
            }

            return new DisplayState(DisplayMode.TvOnly, true, true);
        }
    }

    /// <summary>Display que falha na verificação de topologia do apply.</summary>
    private sealed class FailingDisplay : IDisplayService
    {
        public DisplayState GetCurrent() => new(DisplayMode.InternalOnly, true, false);

        public IReadOnlyList<DisplayModeOption> GetAvailableModes() => Array.Empty<DisplayModeOption>();

        public Task<DisplayState> ApplyAsync(
            DisplayMode mode,
            DisplayPreference? preference = null,
            CancellationToken cancellationToken = default) =>
            Task.FromException<DisplayState>(new DisplayApplyException(
                DisplayApplyErrorCode.TopologyVerificationFailed,
                "the active topology does not match the requested mode"));

        public Task RestoreAsync(DisplayState state, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class RecordingAudio : IAudioService
    {
        private int _applyCalls;

        public int ApplyCalls => Volatile.Read(ref _applyCalls);

        public AudioOutput GetCurrent() => AudioOutput.Default;

        public Task<AudioOutput> ApplyAsync(AudioMode mode, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _applyCalls);
            return Task.FromResult(AudioOutput.Hdmi);
        }

        public Task RestoreAsync(AudioOutput state, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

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
