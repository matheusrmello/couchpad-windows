using System.Diagnostics;
using System.Text.Json;
using CouchPad.Core.Automation;
using CouchPad.Core.Display;
using CouchPad.Platform.Windows;

namespace CouchPad.Core.Tests;

/// <summary>
/// Regression coverage for the read-back races around restores and mode changes.
/// The CCD driver can keep answering the previous topology (and the previous GDI
/// timing) for a moment after accepting a write, so a single read must not decide
/// that a correct restore failed. HDMI can also rename DISPLAYn between the mode
/// change and the read-back.
/// </summary>
public sealed class DisplayRestoreConvergenceTests
{
    private const uint SdcApply = 0x80;
    private const int PathSize = 72;
    private const int ModeSize = 64;
    private const int DispChangeBadMode = -2;
    private const string OldGdiName = @"\\.\DISPLAY1";
    private const string NewGdiName = @"\\.\DISPLAY2";

    private static WindowsDisplayService.Target Tv => new(1, 0, 10, "tv", "TV", 1, 2, 0);

    private static WindowsDisplayService.Target Internal => new(1, 0, 20, "internal", "Monitor", 3, 4, 0);

    private static byte[] Path(uint source, uint target, uint sourceMode, uint targetMode)
    {
        var bytes = new byte[PathSize];
        BitConverter.GetBytes(1u).CopyTo(bytes, 0);
        BitConverter.GetBytes(source).CopyTo(bytes, 8);
        BitConverter.GetBytes(sourceMode).CopyTo(bytes, 12);
        BitConverter.GetBytes(1u).CopyTo(bytes, 20);
        BitConverter.GetBytes(target).CopyTo(bytes, 28);
        BitConverter.GetBytes(targetMode).CopyTo(bytes, 32);
        BitConverter.GetBytes(1u).CopyTo(bytes, 60);
        BitConverter.GetBytes(1u).CopyTo(bytes, 68);
        return bytes;
    }

    private static byte[] SourceMode(uint id)
    {
        var bytes = new byte[ModeSize];
        BitConverter.GetBytes(1u).CopyTo(bytes, 0);
        BitConverter.GetBytes(id).CopyTo(bytes, 4);
        BitConverter.GetBytes(1u).CopyTo(bytes, 8);
        BitConverter.GetBytes(1920u).CopyTo(bytes, 16);
        BitConverter.GetBytes(1080u).CopyTo(bytes, 20);
        BitConverter.GetBytes(1u).CopyTo(bytes, 24);
        return bytes;
    }

    private static byte[] TargetMode(uint id)
    {
        var bytes = new byte[ModeSize];
        BitConverter.GetBytes(2u).CopyTo(bytes, 0);
        BitConverter.GetBytes(id).CopyTo(bytes, 4);
        BitConverter.GetBytes(1u).CopyTo(bytes, 8);
        return bytes;
    }

    private static WindowsDisplayService.Snapshot Snapshot(uint flags, byte[][] modes, params byte[][] paths) =>
        new(1, flags, PathSize, ModeSize, Convert.ToBase64String(paths.SelectMany(p => p).ToArray()),
            Convert.ToBase64String(modes.SelectMany(m => m).ToArray()), [Tv, Internal]);

    private static WindowsDisplayService.Snapshot InternalOnly() =>
        Snapshot(2, [SourceMode(0), TargetMode(20)], Path(0, 20, 0, 1));

    private static WindowsDisplayService.Snapshot TvOnly() =>
        Snapshot(2, [SourceMode(1), TargetMode(10)], Path(1, 10, 0, 1));

    private static WindowsDisplayService.Snapshot All() =>
        Snapshot(1,
            [SourceMode(0), SourceMode(1), TargetMode(10), TargetMode(20)],
            Path(0, 20, 0, 3), Path(1, 10, 1, 2));

    private static WindowsDisplayService.Snapshot SnapshotFrom(byte[] paths, byte[] modes) =>
        new(1, 2, PathSize, ModeSize, Convert.ToBase64String(paths), Convert.ToBase64String(modes), [Tv, Internal]);

    private static WindowsDisplayService Create(
        Func<uint, WindowsDisplayService.Snapshot> capture,
        Func<byte[], byte[], uint, int> set,
        Func<DisplayModeOption, int>? changeMode = null,
        Func<string, byte[]?>? edid = null) =>
        new(new WindowsDisplayOptions("tv", 1, 2, AllowWrites: true, InternalDisplay: new("internal", 3, 4)),
            capture, set, edid, changeMode)
        {
            TopologyVerifyTimeoutMs = 2_000,
            ModeVerifyTimeoutMs = 100,
            VerifyPollIntervalMs = 1,
        };

    /// <summary>
    /// A restore starts from TV-only and has to bring the internal monitor back.
    /// The driver keeps reporting the previous TV-only topology for a few polls,
    /// so a single read would declare the restore failed and the rollback would
    /// reapply TV-only. The restore must wait for the requested topology instead.
    /// </summary>
    [Fact]
    public async Task Restore_waits_for_late_topology_convergence_instead_of_rolling_back_to_tv_only()
    {
        var journal = InternalOnly();
        var all = All();
        var applied = false;
        var lateReads = 0;
        var actions = new List<uint>();
        var service = Create(
            flags =>
            {
                if (flags == WindowsDisplayService.AllPaths) return all;
                if (!applied) return TvOnly();
                // The driver still reports TV-only right after accepting the
                // restore; the internal topology only shows up after 3 reads.
                return lateReads++ < 3 ? TvOnly() : InternalOnly();
            },
            (paths, modes, action) =>
            {
                if (DisplayCallTestHelpers.IsTopology(action)) return WindowsDisplayService.ErrorNotSupported;
                actions.Add(action);
                if ((action & SdcApply) != 0) applied = true;
                return 0;
            });

        var error = await Record.ExceptionAsync(() => service.RestoreAsync(
            new DisplayState(DisplayMode.InternalOnly, PrimaryActive: true, TvActive: false)
            {
                Topology = JsonSerializer.Serialize(journal),
            }));

        Assert.True(error is null,
            $"A converged restore must not fail; saw {error?.GetType().Name}: {error?.Message}. " +
            $"Actions: {string.Join(", ", actions.Select(action => $"0x{action:X2}"))}");
        // No rollback reapply: a premature read must never turn the restore into
        // a second TV-only write.
        Assert.Equal(new uint[] { 0x60, 0xA0 }, actions);
        Assert.Equal(DisplayMode.InternalOnly, service.GetCurrent().Mode);
    }

    /// <summary>
    /// The topology apply succeeds and the TV then refuses the requested mode.
    /// The rollback has to put the internal-only baseline back, and the last
    /// write must be that baseline, never the TV-only proposal that just failed.
    /// </summary>
    [Fact]
    public async Task Mode_failure_after_topology_apply_restores_the_baseline_and_never_reapplies_tv_only()
    {
        var baseline = InternalOnly();
        var all = All();
        var active = baseline;
        var actions = new List<uint>();
        var suppliedPaths = new List<byte[]>();
        var service = Create(
            flags => flags == WindowsDisplayService.AllPaths ? all : active,
            (paths, modes, action) =>
            {
                if (DisplayCallTestHelpers.IsTopology(action)) return WindowsDisplayService.ErrorNotSupported;
                actions.Add(action);
                suppliedPaths.Add(paths.ToArray());
                if ((action & SdcApply) != 0) active = SnapshotFrom(paths, modes);
                return 0;
            },
            _ => DispChangeBadMode,
            _ => null);

        var error = await Assert.ThrowsAsync<DisplayApplyException>(() =>
            service.ApplyAsync(DisplayMode.TvOnly, new DisplayPreference(3840, 2160, 60, null)));

        Assert.Equal(DisplayApplyErrorCode.ModeRejected, error.Code);
        Assert.Equal(new uint[] { 0x60, 0xA0, 0x60, 0xA0 }, actions);
        var baselinePaths = Convert.FromBase64String(baseline.PathsBase64);
        Assert.NotEqual(Convert.ToBase64String(suppliedPaths[1]), Convert.ToBase64String(suppliedPaths[3]));
        Assert.Equal(baselinePaths, suppliedPaths[3]);
        Assert.Equal(DisplayMode.InternalOnly, service.GetCurrent().Mode);
    }

    /// <summary>
    /// The mode change succeeds, but HDMI re-enumerates the TV between the
    /// change and the read-back. Verification must follow the TV to its new
    /// DISPLAYn name instead of treating the stale name as a rejected mode and
    /// rolling the whole activation back.
    /// </summary>
    [Fact]
    public async Task Apply_follows_the_tv_to_its_new_gdi_name_and_does_not_roll_back()
    {
        var baseline = InternalOnly();
        var all = All();
        var active = baseline;
        var actions = new List<uint>();
        var resolverCalls = 0;
        var service = Create(
            flags => flags == WindowsDisplayService.AllPaths ? all : active,
            (paths, modes, action) =>
            {
                if (DisplayCallTestHelpers.IsTopology(action)) return WindowsDisplayService.ErrorNotSupported;
                actions.Add(action);
                if ((action & SdcApply) != 0) active = SnapshotFrom(paths, modes);
                return 0;
            },
            _ => 0,
            _ => null);
        service.GdiDeviceResolver = () =>
        {
            resolverCalls++;
            return resolverCalls == 1 ? OldGdiName : NewGdiName;
        };
        service.GdiModeReader = name => name == NewGdiName ? new DisplayModeOption(3840, 2160, 60) : null;

        var result = await service.ApplyAsync(DisplayMode.TvOnly,
            new DisplayPreference(3840, 2160, 60, null));

        Assert.Equal(DisplayMode.TvOnly, result.Mode);
        Assert.Equal(new uint[] { 0x60, 0xA0 }, actions);
        Assert.Equal(DisplayMode.TvOnly, service.GetCurrent().Mode);
    }

    [Fact]
    public async Task Verification_tracks_the_renamed_device_and_does_not_fail_the_mode()
    {
        var service = Create(
            _ => throw new InvalidOperationException("Capture is not used by mode verification."),
            (_, _, _) => 0);
        service.ModeVerifyTimeoutMs = 1_000;
        var names = new List<string>();
        service.GdiDeviceResolver = () => NewGdiName;
        service.GdiModeReader = name =>
        {
            names.Add(name);
            return name == NewGdiName ? new DisplayModeOption(3840, 2160, 60) : null;
        };

        await service.VerifyDisplayModeAsync(OldGdiName, new DisplayModeOption(3840, 2160, 60));

        Assert.Contains(NewGdiName, names);
    }

    [Fact]
    public async Task Verification_fails_closed_when_no_resolved_name_reports_the_mode()
    {
        var service = Create(
            _ => throw new InvalidOperationException("Capture is not used by mode verification."),
            (_, _, _) => 0);
        service.GdiDeviceResolver = () => NewGdiName;
        service.GdiModeReader = _ => new DisplayModeOption(1920, 1080, 60);

        var error = await Assert.ThrowsAsync<DisplayApplyException>(() =>
            service.VerifyDisplayModeAsync(OldGdiName, new DisplayModeOption(3840, 2160, 60)));

        Assert.Equal(DisplayApplyErrorCode.ModeVerificationFailed, error.Code);
        Assert.Equal(new DisplayModeOption(3840, 2160, 60), error.RequestedMode);
    }

    /// <summary>
    /// Cancellation arrives while the restore is inside its poll wait, not
    /// before the call. The wait has to wake immediately instead of burning the
    /// deadline, and the rollback still restores the pre-restore baseline.
    /// </summary>
    [Fact]
    public async Task Restore_cancelled_while_polling_exits_before_the_deadline_and_still_rolls_back()
    {
        var journal = InternalOnly();
        var all = All();
        var actions = new List<uint>();
        using var source = new CancellationTokenSource();
        var service = Create(
            flags => flags == WindowsDisplayService.AllPaths ? all : TvOnly(),
            (paths, modes, action) =>
            {
                if (DisplayCallTestHelpers.IsTopology(action)) return WindowsDisplayService.ErrorNotSupported;
                actions.Add(action);
                if ((action & SdcApply) != 0)
                {
                    // The target was written, but every active read keeps
                    // reporting the pre-restore topology; cancel during the wait.
                    source.CancelAfter(100);
                }
                return 0;
            });
        service.TopologyVerifyTimeoutMs = 10_000;
        service.VerifyPollIntervalMs = 5_000;

        var watch = Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RestoreAsync(
            new DisplayState(DisplayMode.InternalOnly, PrimaryActive: true, TvActive: false)
            {
                Topology = JsonSerializer.Serialize(journal),
            }, source.Token));
        watch.Stop();

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2),
            $"Cancellation must interrupt the 5 s poll, not wait for it; took {watch.Elapsed}.");
        Assert.Equal(new uint[] { 0x60, 0xA0, 0x60, 0xA0 }, actions);
        Assert.Equal(DisplayMode.TvOnly, service.GetCurrent().Mode);
    }

    /// <summary>
    /// The restore poll must yield the calling thread. The call returns while
    /// the 5 s poll is still pending, a heartbeat runs on the caller, and only
    /// then does cancellation end the restore.
    /// </summary>
    [Fact]
    public async Task Restore_poll_does_not_block_the_calling_thread()
    {
        var journal = InternalOnly();
        var all = All();
        var actions = new List<uint>();
        using var source = new CancellationTokenSource();
        var service = Create(
            flags => flags == WindowsDisplayService.AllPaths ? all : TvOnly(),
            (paths, modes, action) =>
            {
                if (DisplayCallTestHelpers.IsTopology(action)) return WindowsDisplayService.ErrorNotSupported;
                actions.Add(action);
                return 0;
            });
        service.TopologyVerifyTimeoutMs = 10_000;
        service.VerifyPollIntervalMs = 5_000;

        var restore = service.RestoreAsync(
            new DisplayState(DisplayMode.InternalOnly, PrimaryActive: true, TvActive: false)
            {
                Topology = JsonSerializer.Serialize(journal),
            }, source.Token);

        // The restore starts its 5 s poll without holding the caller.
        Assert.False(restore.IsCompleted);
        await Task.Delay(50);
        Assert.False(restore.IsCompleted);

        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => restore);
        Assert.Equal(new uint[] { 0x60, 0xA0, 0x60, 0xA0 }, actions);
    }

    [Fact]
    public async Task Mode_verification_paces_a_flapping_gdi_name_until_the_deadline()
    {
        var service = Create(
            _ => throw new InvalidOperationException("Capture is not used by mode verification."),
            (_, _, _) => 0);
        service.ModeVerifyTimeoutMs = 100;
        service.VerifyPollIntervalMs = 10;
        var resolves = 0;
        service.GdiDeviceResolver = () => ++resolves % 2 == 0 ? NewGdiName : OldGdiName;
        service.GdiModeReader = _ => new DisplayModeOption(1920, 1080, 60);

        var error = await Assert.ThrowsAsync<DisplayApplyException>(() =>
            service.VerifyDisplayModeAsync(OldGdiName, new DisplayModeOption(3840, 2160, 60)));

        Assert.Equal(DisplayApplyErrorCode.ModeVerificationFailed, error.Code);
        Assert.True(resolves <= 20,
            $"The resolver must be paced to one attempt per poll; saw {resolves} calls before the 100 ms deadline.");
    }

    [Fact]
    public async Task Mode_verification_honors_cancellation_while_waiting()
    {
        var service = Create(
            _ => throw new InvalidOperationException("Capture is not used by mode verification."),
            (_, _, _) => 0);
        service.ModeVerifyTimeoutMs = 60_000;
        service.GdiDeviceResolver = () => OldGdiName;
        service.GdiModeReader = _ => new DisplayModeOption(1920, 1080, 60);
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.VerifyDisplayModeAsync(OldGdiName, new DisplayModeOption(3840, 2160, 60), source.Token));
    }

    /// <summary>
    /// The stabilization loop must not hide a rescue decision that stopped
    /// allowing writes. The decision leaves Armed between two polls, so the
    /// restore has to abort with the uncertain-decision exception and must not
    /// start a rollback of its own.
    /// </summary>
    [Fact]
    public async Task Restore_verification_propagates_an_uncertain_decision_without_rollback()
    {
        const string hash = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";
        var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "couchpad-restore-uncertain-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var decisionPath = System.IO.Path.Combine(directory, "decision.json");
            var decisions = new RescueDecisionStore(decisionPath);
            var id = Guid.NewGuid();
            await decisions.InitializeAsync(id, hash);
            var context = new RescueTransactionContext(directory);
            context.Bind(decisionPath, id, hash);

            var journal = InternalOnly();
            var all = All();
            var applied = false;
            var flipped = false;
            var actions = new List<uint>();
            var service = new WindowsDisplayService(
                new WindowsDisplayOptions("tv", 1, 2, AllowWrites: true, InternalDisplay: new("internal", 3, 4)),
                flags =>
                {
                    if (flags == WindowsDisplayService.AllPaths) return all;
                    if (!applied) return TvOnly();
                    if (!flipped)
                    {
                        flipped = true;
                        Assert.True(decisions.TryTransitionAsync(id, hash,
                            RescueDecisionState.Armed, RescueDecisionState.Aborted).GetAwaiter().GetResult());
                        // Keep the first verification read stale so the next poll
                        // reaches the gate with the decision already changed.
                        return TvOnly();
                    }
                    return InternalOnly();
                },
                (paths, modes, action) =>
                {
                    if (DisplayCallTestHelpers.IsTopology(action)) return WindowsDisplayService.ErrorNotSupported;
                    actions.Add(action);
                    if ((action & SdcApply) != 0) applied = true;
                    return 0;
                }, context)
            {
                TopologyVerifyTimeoutMs = 2_000,
                VerifyPollIntervalMs = 1,
            };

            await Assert.ThrowsAsync<RescueDecisionUncertainException>(() => service.RestoreAsync(
                new DisplayState(DisplayMode.InternalOnly, PrimaryActive: true, TvActive: false)
                {
                    Topology = JsonSerializer.Serialize(journal),
                }));

            Assert.Equal(new uint[] { 0x60, 0xA0 }, actions);
            var decision = await decisions.ReadAsync(id, hash);
            Assert.NotNull(decision);
            Assert.Equal(RescueDecisionState.Aborted, decision!.State);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
