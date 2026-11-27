using System.Text.Json;
using CouchPad.Platform.Windows;
using CouchPad.Core.Display;
using CouchPad.Core.Automation;

namespace CouchPad.Core.Tests;

public class DisplayTopologySerializationTests
{
    [Fact]
    public void Snapshot_roundtrips_binary_data_and_target_identity()
    {
        var expected = new WindowsDisplayService.Snapshot(1, 2, 72, 64, Convert.ToBase64String(new byte[] { 0, 1, 255 }), Convert.ToBase64String(new byte[] { 5, 0 }), [new(1, -1, 3, "path", "name", 42, 12, 0)]);
        var actual = JsonSerializer.Deserialize<WindowsDisplayService.Snapshot>(JsonSerializer.Serialize(expected));
        Assert.NotNull(actual);
        Assert.Equal(expected.PathsBase64, actual.PathsBase64);
        Assert.Equal(expected.ModesBase64, actual.ModesBase64);
        Assert.Equal(expected.Targets, actual.Targets);
    }
}

public class DisplaySelectionTests
{
    private static WindowsDisplayService.Target Target(uint id, string? path, string? name, ushort? manufacturer, ushort? product) => new(1, 0, id, path, name, manufacturer, product, 0);

    [Fact]
    public void Selects_identity_and_deduplicates_paths()
    {
        var target = Target(4, "path", "TV", 12, 34);
        Assert.Equal(target, WindowsDisplayService.SelectTarget([target, target], "PATH", 12, 34));
    }

    [Fact]
    public void Uses_exact_name_only_when_identity_is_missing()
    {
        var target = Target(4, null, "TV", null, null);
        Assert.Equal(target, WindowsDisplayService.SelectTarget([target], "path", 12, 34, "tv"));
        Assert.Throws<InvalidOperationException>(() => WindowsDisplayService.SelectTarget([Target(4, "other", "TV", 12, 34)], "path", 12, 34, "TV"));
    }

    [Fact]
    public void Refuses_ambiguous_fallback()
    {
        Assert.Throws<InvalidOperationException>(() => WindowsDisplayService.SelectTarget([Target(1, null, "TV", null, null), Target(2, null, "TV", null, null)], "path", 12, 34, "TV"));
    }
}

public class DisplayMappingTests
{
    private static WindowsDisplayService.Target Tv => new(1, 0, 10, "tv", "TV", 1, 2, 0);
    private static byte[] Path(uint source, uint target)
    {
        var data = new byte[72];
        BitConverter.GetBytes(1u).CopyTo(data, 0);
        BitConverter.GetBytes(source).CopyTo(data, 8);
        BitConverter.GetBytes(1u).CopyTo(data, 20);
        BitConverter.GetBytes(target).CopyTo(data, 28);
        return data;
    }
    private static WindowsDisplayService.Snapshot Snapshot(params byte[][] paths) => new(1, 2, 72, 64, Convert.ToBase64String(paths.SelectMany(x => x).ToArray()), "", []);

    [Theory]
    [InlineData(0, DisplayMode.InternalOnly, true, false)]
    [InlineData(1, DisplayMode.TvOnly, false, true)]
    [InlineData(2, DisplayMode.Extend, true, true)]
    [InlineData(3, DisplayMode.Mirror, true, true)]
    public void Maps_active_paths(int scenario, CouchPad.Core.Display.DisplayMode expected, bool primary, bool tv)
    {
        var paths = scenario switch { 0 => new[] { Path(0, 20) }, 1 => new[] { Path(0, 10) }, 2 => new[] { Path(0, 20), Path(1, 10) }, _ => new[] { Path(0, 20), Path(0, 10) } };
        var result = WindowsDisplayService.MapState(Snapshot(paths), Tv);
        Assert.Equal(expected, result.Mode);
        Assert.Equal(primary, result.PrimaryActive);
        Assert.Equal(tv, result.TvActive);
        Assert.NotNull(result.Topology);
    }

    [Fact]
    public void Refuses_more_than_one_non_tv_target() => Assert.Throws<InvalidOperationException>(() => WindowsDisplayService.MapState(Snapshot(Path(0, 20), Path(1, 30)), Tv));

    [Fact]
    public void Refuses_non_selected_internal_display()
    {
        var monitor = new WindowsDisplayService.Target(1, 0, 30, "monitor", "Monitor", 3, 4, 0);
        Assert.Throws<InvalidOperationException>(() => WindowsDisplayService.MapState(Snapshot(Path(0, 20)), Tv, monitor));
    }

    [Fact]
    public void Writes_are_disabled_by_default()
    {
        var service = new WindowsDisplayService(new("tv", 1, 2));
        Assert.Throws<NotSupportedException>(() => { _ = service.ApplyAsync(CouchPad.Core.Display.DisplayMode.TvOnly); });
    }
}



public class DisplayTopologyPlannerTests
{
    private static byte[] Path(uint source, uint target, bool available = true)
    {
        var bytes = new byte[72];
        BitConverter.GetBytes(1u).CopyTo(bytes, 0);
        BitConverter.GetBytes(source).CopyTo(bytes, 8);
        BitConverter.GetBytes(1u).CopyTo(bytes, 20);
        BitConverter.GetBytes(target).CopyTo(bytes, 28);
        BitConverter.GetBytes(available ? 1u : 0u).CopyTo(bytes, 60);
        return bytes;
    }
    private static WindowsDisplayService.Snapshot Snapshot(uint flags, params byte[][] paths) => new(1, flags, 72, 64, Convert.ToBase64String(paths.SelectMany(x => x).ToArray()), "", []);
    private static WindowsDisplayService.Target Tv => new(1, 0, 10, "tv", "TV", 1, 2, 0);

    private static WindowsDisplayService.Target Internal => new(1, 0, 20, "internal", "Monitor", 3, 4, 0);

    [Theory]
    [InlineData(DisplayMode.TvOnly, 1, 0)]
    [InlineData(DisplayMode.Mirror, 2, 0)]
    [InlineData(DisplayMode.Extend, 2, 1)]
    public void Builds_proposal_for_inactive_tv(DisplayMode mode, int count, uint tvSource)
    {
        var baseline = Snapshot(2, Path(0, 20));
        var all = Snapshot(1, Path(0, 20), Path(0, 10), Path(1, 10));
        var result = DisplayTopologyPlanner.Create(baseline, all, Tv, Internal, mode);
        Assert.Equal(72 * count, result.Paths.Length);
        var last = (count - 1) * 72;
        Assert.Equal(tvSource, BitConverter.ToUInt32(result.Paths, last + 8));
        Assert.Equal(10u, BitConverter.ToUInt32(result.Paths, last + 28));
        Assert.Equal(uint.MaxValue, BitConverter.ToUInt32(result.Paths, last + 12));
        Assert.Equal(uint.MaxValue, BitConverter.ToUInt32(result.Paths, last + 32));
        Assert.Equal(1u, BitConverter.ToUInt32(result.Paths, last + 68) & 1);
        Assert.Equal(0u, BitConverter.ToUInt32(Convert.FromBase64String(all.PathsBase64), 72 + 68));
        // The fixture captures no mode records, so the proposal must stay paths-only.
        Assert.False(result.ModesResolved);
        Assert.Empty(result.Modes);
    }

    [Fact]
    public void Rejects_unavailable_target() => Assert.Throws<InvalidOperationException>(() => DisplayTopologyPlanner.Create(Snapshot(2, Path(0, 20)), Snapshot(1, Path(0, 20), Path(0, 10, false)), Tv, Internal, DisplayMode.Mirror));

    [Fact]
    public void Rejects_missing_distinct_source_for_extend() => Assert.Throws<InvalidOperationException>(() => DisplayTopologyPlanner.Create(Snapshot(2, Path(0, 20)), Snapshot(1, Path(0, 20), Path(0, 10)), Tv, Internal, DisplayMode.Extend));
}

public class DisplayTransactionTests
{
    [Fact]
    public void Recovery_ownership_uncertain_does_not_start_competing_rollback()
    {
        var rolledBack = false;
        Assert.Throws<RescueDecisionUncertainException>(() => DisplayTransaction.Execute(
            () => { }, () => { }, () => throw new RescueDecisionUncertainException("uncertain"),
            () => rolledBack = true, default));
        Assert.False(rolledBack);
    }

    [Fact]
    public void Uncertain_rollback_ownership_is_not_hidden_by_aggregate()
    {
        Assert.Throws<RescueDecisionUncertainException>(() => DisplayTransaction.Execute(
            () => { }, () => throw new InvalidOperationException("apply"), () => { },
            () => throw new RescueDecisionUncertainException("uncertain"), default));
    }

    [Fact]
    public void Failure_after_apply_rolls_back()
    {
        var steps = new List<string>();
        Assert.Throws<InvalidOperationException>(() => DisplayTransaction.Execute(() => steps.Add("validate"), () => steps.Add("apply"), () => throw new InvalidOperationException(), () => steps.Add("rollback"), default));
        Assert.Equal(new[] { "validate", "apply", "rollback" }, steps);
    }
    [Fact]
    public void Validation_failure_does_not_mutate_or_rollback()
    {
        var steps = new List<string>();
        Assert.Throws<InvalidOperationException>(() => DisplayTransaction.Execute(() => throw new InvalidOperationException(), () => steps.Add("apply"), () => { }, () => steps.Add("rollback"), default));
        Assert.Empty(steps);
    }
    [Fact]
    public void Cancellation_after_apply_rolls_back()
    {
        using var source = new CancellationTokenSource();
        var rolledBack = false;
        Assert.Throws<OperationCanceledException>(() => DisplayTransaction.Execute(() => { }, source.Cancel, () => { }, () => rolledBack = true, source.Token));
        Assert.True(rolledBack);
    }
    [Fact]
    public void Rollback_failure_preserves_both_errors()
    {
        var error = Assert.Throws<AggregateException>(() => DisplayTransaction.Execute(() => { }, () => throw new InvalidOperationException("apply"), () => { }, () => throw new InvalidOperationException("rollback"), default));
        Assert.Equal(2, error.InnerExceptions.Count);
    }
}

public class WindowsDisplayServiceFakeTests
{
    private static byte[] Path(uint source, uint target)
    {
        var bytes = new byte[72];
        BitConverter.GetBytes(1u).CopyTo(bytes, 0);
        BitConverter.GetBytes(source).CopyTo(bytes, 8);
        BitConverter.GetBytes(1u).CopyTo(bytes, 20);
        BitConverter.GetBytes(target).CopyTo(bytes, 28);
        BitConverter.GetBytes(1u).CopyTo(bytes, 32);
        BitConverter.GetBytes(1u).CopyTo(bytes, 60);
        BitConverter.GetBytes(1u).CopyTo(bytes, 68);
        return bytes;
    }
    private static WindowsDisplayService.Snapshot Snapshot(uint flags, params byte[][] paths)
    {
        var modes = new byte[128];
        BitConverter.GetBytes(1u).CopyTo(modes, 0);
        BitConverter.GetBytes(1u).CopyTo(modes, 8);
        BitConverter.GetBytes(2u).CopyTo(modes, 64);
        BitConverter.GetBytes(20u).CopyTo(modes, 68);
        BitConverter.GetBytes(1u).CopyTo(modes, 72);
        return new(1, flags, 72, 64, Convert.ToBase64String(paths.SelectMany(p => p).ToArray()), Convert.ToBase64String(modes), [new(1, 0, 10, "tv", "TV", 1, 2, 0), new(1, 0, 20, "internal", "Monitor", 3, 4, 0)]);
    }
    private static WindowsDisplayService Create(Func<byte[], byte[], uint, int> set)
    {
        var active = Snapshot(2, Path(0, 20));
        var all = Snapshot(1, Path(0, 20), Path(0, 10), Path(1, 10));
        return new(new("tv", 1, 2, AllowWrites: true, InternalDisplay: new("internal", 3, 4)),
            flags => flags == 1 ? all : active,
            (paths, modes, action) => DisplayCallTestHelpers.IsTopology(action) ? WindowsDisplayService.ErrorNotSupported : set(paths, modes, action))
        {
            // Verification polls on wall-clock deadlines, so tests shrink them.
            TopologyVerifyTimeoutMs = 100,
            ModeVerifyTimeoutMs = 100,
            VerifyPollIntervalMs = 1,
        };
    }
    [Fact]
    public async Task Revocation_during_apply_rolls_back_and_blocks_further_applies()
    {
        var actions = new List<uint>();
        WindowsDisplayService? service = null;
        service = Create((p, m, action) => { actions.Add(action); if (actions.Count == 2) service!.DisableNewWrites(); return 0; });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ApplyAsync(DisplayMode.TvOnly));
        Assert.Equal(new uint[] { 0x60, 0xA0, 0x60, 0xA0 }, actions);
        Assert.False(service.CanApply);
        await Assert.ThrowsAsync<NotSupportedException>(() => service.ApplyAsync(DisplayMode.TvOnly));
    }
    [Fact]
    public async Task Validation_failure_prevents_apply()
    {
        var actions = new List<uint>();
        var service = Create((p, m, action) => { actions.Add(action); return 87; });
        var error = await Assert.ThrowsAsync<System.ComponentModel.Win32Exception>(() => service.ApplyAsync(DisplayMode.TvOnly));
        Assert.Equal(87, error.NativeErrorCode);
        Assert.Equal("SetDisplayConfig.Validate", error.Data[RescueFailureLog.NativeOperationKey]);
        Assert.True(DisplayApplyFailure.IsUnchanged(error));
        Assert.Equal(new uint[] { 0x60 }, actions);
    }
    [Fact]
    public async Task Mirror_apply_is_refused_without_calling_backend()
    {
        var actions = new List<uint>();
        var service = Create((p, m, action) => { actions.Add(action); return 0; });
        var error = await Assert.ThrowsAsync<NotSupportedException>(() => service.ApplyAsync(DisplayMode.Mirror));
        Assert.True(DisplayApplyFailure.IsUnchanged(error));
        Assert.Empty(actions);
    }
    [Fact]
    public async Task Verification_failure_restores_baseline()
    {
        var actions = new List<uint>();
        var service = Create((p, m, action) => { actions.Add(action); return 0; });
        var error = await Assert.ThrowsAsync<DisplayApplyException>(() => service.ApplyAsync(DisplayMode.TvOnly));
        Assert.Equal(DisplayApplyErrorCode.TopologyVerificationFailed, error.Code);
        Assert.Equal(new uint[] { 0x60, 0xA0, 0x60, 0xA0 }, actions);
        Assert.Equal(DisplayMode.InternalOnly, service.GetCurrent().Mode);
    }
    [Fact]
    public async Task Late_topology_convergence_is_accepted()
    {
        var active = Snapshot(2, Path(0, 20));
        var tvOnly = Snapshot(2, Path(0, 10));
        var all = Snapshot(1, Path(0, 20), Path(0, 10), Path(1, 10));
        var applied = false;
        var lateReads = 0;
        var service = new WindowsDisplayService(
            new("tv", 1, 2, AllowWrites: true, InternalDisplay: new("internal", 3, 4)),
            flags =>
            {
                if (flags == 1) return all;
                if (!applied) return active;
                // The driver keeps reporting the previous topology for a moment.
                return lateReads++ < 3 ? active : tvOnly;
            },
            (p, m, action) => { if (DisplayCallTestHelpers.IsTopology(action)) return WindowsDisplayService.ErrorNotSupported; if (action == 0xA0) applied = true; return 0; })
        {
            TopologyVerifyTimeoutMs = 2_000,
            ModeVerifyTimeoutMs = 100,
            VerifyPollIntervalMs = 1,
        };

        var result = await service.ApplyAsync(DisplayMode.TvOnly);

        Assert.Equal(DisplayMode.TvOnly, result.Mode);
        Assert.True(lateReads >= 4, $"The verification should retry before converging, saw {lateReads} reads.");
    }
    [Fact]
    public async Task Cancel_after_apply_restores_baseline()
    {
        using var source = new CancellationTokenSource();
        var actions = new List<uint>();
        var service = Create((p, m, action) => { actions.Add(action); if (actions.Count == 2) source.Cancel(); return 0; });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ApplyAsync(DisplayMode.TvOnly, cancellationToken: source.Token));
        Assert.Equal(new uint[] { 0x60, 0xA0, 0x60, 0xA0 }, actions);
    }
}

public class DisplayTopologyFromEveryBaselineTests
{
    private static byte[] Path(uint source, uint target)
    {
        var b = new byte[72];
        BitConverter.GetBytes(1u).CopyTo(b, 0);
        BitConverter.GetBytes(source).CopyTo(b, 8);
        BitConverter.GetBytes(1u).CopyTo(b, 20);
        BitConverter.GetBytes(target).CopyTo(b, 28);
        BitConverter.GetBytes(1u).CopyTo(b, 60);
        return b;
    }
    private static WindowsDisplayService.Snapshot Snapshot(uint flags, params byte[][] paths) => new(1, flags, 72, 64, Convert.ToBase64String(paths.SelectMany(x => x).ToArray()), "", []);
    [Theory]
    [InlineData(0, DisplayMode.TvOnly)] [InlineData(0, DisplayMode.Extend)] [InlineData(0, DisplayMode.Mirror)]
    [InlineData(1, DisplayMode.TvOnly)] [InlineData(1, DisplayMode.Extend)] [InlineData(1, DisplayMode.Mirror)]
    [InlineData(2, DisplayMode.TvOnly)] [InlineData(2, DisplayMode.Extend)] [InlineData(2, DisplayMode.Mirror)]
    [InlineData(3, DisplayMode.TvOnly)] [InlineData(3, DisplayMode.Extend)] [InlineData(3, DisplayMode.Mirror)]
    public void Plans_from_any_baseline(int baselineMode, DisplayMode requested)
    {
        var current = baselineMode switch { 0 => new[] { Path(0, 20) }, 1 => new[] { Path(0, 10) }, 2 => new[] { Path(0, 20), Path(1, 10) }, _ => new[] { Path(0, 20), Path(0, 10) } };
        var all = Snapshot(1, Path(0, 20), Path(1, 20), Path(0, 10), Path(1, 10));
        var tv = new WindowsDisplayService.Target(1, 0, 10, "tv", "TV", 1, 2, 0);
        var monitor = new WindowsDisplayService.Target(1, 0, 20, "monitor", "Monitor", 3, 4, 0);
        var result = DisplayTopologyPlanner.Create(Snapshot(2, current), all, tv, monitor, requested);
        Assert.Equal(requested == DisplayMode.TvOnly ? 72 : 144, result.Paths.Length);
        if (requested != DisplayMode.TvOnly)
            Assert.Equal(requested == DisplayMode.Mirror, BitConverter.ToUInt32(result.Paths, 8) == BitConverter.ToUInt32(result.Paths, 80));
    }
}

public class DisplaySnapshotComparerTests
{
    private static WindowsDisplayService.Snapshot Create()
    {
        var path = new byte[72]; var modes = new byte[128];
        BitConverter.GetBytes(1u).CopyTo(path, 0); BitConverter.GetBytes(7u).CopyTo(path, 8);
        BitConverter.GetBytes(1u).CopyTo(path, 20); BitConverter.GetBytes(10u).CopyTo(path, 28);
        BitConverter.GetBytes(1u).CopyTo(path, 32); BitConverter.GetBytes(1u).CopyTo(path, 68);
        BitConverter.GetBytes(1u).CopyTo(modes, 0); BitConverter.GetBytes(7u).CopyTo(modes, 4); BitConverter.GetBytes(1u).CopyTo(modes, 8);
        BitConverter.GetBytes(1920u).CopyTo(modes, 16);
        BitConverter.GetBytes(2u).CopyTo(modes, 64); BitConverter.GetBytes(10u).CopyTo(modes, 68); BitConverter.GetBytes(1u).CopyTo(modes, 72);
        return new(1, 2, 72, 64, Convert.ToBase64String(path), Convert.ToBase64String(modes), []);
    }
    [Fact]
    public void Ignores_status_but_detects_mode_and_identity_changes()
    {
        var expected = Create(); var paths = Convert.FromBase64String(expected.PathsBase64);
        BitConverter.GetBytes(99u).CopyTo(paths, 16);
        Assert.True(DisplaySnapshotComparer.SemanticallyEqual(expected, expected with { PathsBase64 = Convert.ToBase64String(paths) }));
        var modes = Convert.FromBase64String(expected.ModesBase64); BitConverter.GetBytes(1280u).CopyTo(modes, 16);
        Assert.False(DisplaySnapshotComparer.SemanticallyEqual(expected, expected with { ModesBase64 = Convert.ToBase64String(modes) }));
        BitConverter.GetBytes(11u).CopyTo(paths, 28);
        Assert.Throws<InvalidOperationException>(() => DisplaySnapshotComparer.SemanticallyEqual(expected, expected with { PathsBase64 = Convert.ToBase64String(paths) }));
    }

    [Fact]
    public void Normalizes_equivalent_target_frequencies_and_reserved_bits()
    {
        var expected = Create();
        var first = Convert.FromBase64String(expected.ModesBase64);
        BitConverter.GetBytes(60000u).CopyTo(first, 88);
        BitConverter.GetBytes(1000u).CopyTo(first, 92);
        BitConverter.GetBytes(120000u).CopyTo(first, 96);
        BitConverter.GetBytes(2000u).CopyTo(first, 100);
        var second = (byte[])first.Clone();
        BitConverter.GetBytes(60u).CopyTo(second, 88);
        BitConverter.GetBytes(1u).CopyTo(second, 92);
        BitConverter.GetBytes(60u).CopyTo(second, 96);
        BitConverter.GetBytes(1u).CopyTo(second, 100);
        BitConverter.GetBytes(0xFFC00000u).CopyTo(second, 120);
        var left = expected with { ModesBase64 = Convert.ToBase64String(first) };
        var right = expected with { ModesBase64 = Convert.ToBase64String(second) };
        Assert.True(DisplaySnapshotComparer.SemanticallyEqual(left, right));
        BitConverter.GetBytes(59u).CopyTo(second, 96);
        Assert.False(DisplaySnapshotComparer.SemanticallyEqual(left, right with { ModesBase64 = Convert.ToBase64String(second) }));
    }
}

public class RescueWatchdogLoopTests
{
    [Theory]
    [InlineData(RescueWatchdogLoop.Signal.Commit)]
    [InlineData(RescueWatchdogLoop.Signal.Abort)]
    public async Task Release_signal_does_not_restore(RescueWatchdogLoop.Signal signal)
    {
        var pending = new TaskCompletionSource(); var restored = false;
        var outcome = await RescueWatchdogLoop.RunAsync(pending.Task, pending.Task, Task.FromResult(signal), () => { restored = true; return Task.CompletedTask; });
        Assert.Equal(RescueWatchdogLoop.Outcome.Released, outcome);
        Assert.False(restored);
    }
    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public async Task Death_timeout_or_abandon_restores(int condition)
    {
        var pending = new TaskCompletionSource(); var signal = new TaskCompletionSource<RescueWatchdogLoop.Signal>(); var restored = 0;
        var parent = condition == 0 ? Task.CompletedTask : pending.Task;
        var timeout = condition == 1 ? Task.CompletedTask : pending.Task;
        if (condition == 2) signal.SetResult(RescueWatchdogLoop.Signal.Abandon);
        var outcome = await RescueWatchdogLoop.RunAsync(parent, timeout, signal.Task, () => { restored++; return Task.CompletedTask; });
        Assert.Equal(RescueWatchdogLoop.Outcome.Restored, outcome);
        Assert.Equal(1, restored);
    }
    [Fact]
    public async Task Simultaneous_death_and_commit_fails_closed()
    {
        var restored = false;
        var outcome = await RescueWatchdogLoop.RunAsync(Task.CompletedTask, new TaskCompletionSource().Task, Task.FromResult(RescueWatchdogLoop.Signal.Commit), () => { restored = true; return Task.CompletedTask; });
        Assert.Equal(RescueWatchdogLoop.Outcome.Restored, outcome);
        Assert.True(restored);
    }
}

public class RescueFailureLogTests
{
    [Fact]
    public void Writes_local_stage_without_exception_message_or_unknown_stage()
    {
        var directory = Path.Combine(Path.GetTempPath(), "couchpad-rescue-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            RescueFailureLog.TryWrite(directory, "restore", new InvalidOperationException("private payload"));
            RescueFailureLog.TryWrite(directory, "untrusted text", new IOException("private payload"));
            var query = new System.ComponentModel.Win32Exception(5, "private payload");
            query.Data[RescueFailureLog.NativeOperationKey] = "QueryDisplayConfig";
            var rollback = new System.ComponentModel.Win32Exception(87, "private payload");
            rollback.Data[RescueFailureLog.NativeOperationKey] = "untrusted text";
            var topology = new System.ComponentModel.Win32Exception(50, "private payload");
            topology.Data[RescueFailureLog.NativeOperationKey] = "SetDisplayConfig.ValidateTopology";
            RescueFailureLog.TryWrite(directory, "startup", new AggregateException(query, rollback));
            RescueFailureLog.TryWrite(directory, "startup", topology);
            var log = File.ReadAllText(Path.Combine(directory, "rescue-failures.log"));
            Assert.Contains("stage=restore", log);
            Assert.Contains("stage=unknown", log);
            Assert.DoesNotContain("private payload", log);
            Assert.DoesNotContain("untrusted text", log);
            Assert.Contains("api=QueryDisplayConfig win32=5", log);
            Assert.Contains("api=unknown win32=87", log);
            Assert.Contains("api=SetDisplayConfig.ValidateTopology win32=50", log);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }
}

public class DisplayTopologyPlannerModeTests
{
    private const int PathSize = 72;
    private const int ModeSize = 64;
    private const uint InvalidIndex = uint.MaxValue;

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
        return bytes;
    }

    /// <summary>64-byte source mode record with the desktop position the driver cares about.</summary>
    private static byte[] SourceMode(uint id, uint width, uint height, int x, int y = 0)
    {
        var bytes = new byte[ModeSize];
        BitConverter.GetBytes(1u).CopyTo(bytes, 0);
        BitConverter.GetBytes(id).CopyTo(bytes, 4);
        BitConverter.GetBytes(1u).CopyTo(bytes, 8);
        BitConverter.GetBytes(width).CopyTo(bytes, 16);
        BitConverter.GetBytes(height).CopyTo(bytes, 20);
        BitConverter.GetBytes(1u).CopyTo(bytes, 24);
        BitConverter.GetBytes(x).CopyTo(bytes, 28);
        BitConverter.GetBytes(y).CopyTo(bytes, 32);
        return bytes;
    }

    private static byte[] TargetMode(uint id)
    {
        var bytes = new byte[ModeSize];
        BitConverter.GetBytes(2u).CopyTo(bytes, 0);
        BitConverter.GetBytes(id).CopyTo(bytes, 4);
        BitConverter.GetBytes(1u).CopyTo(bytes, 8);
        BitConverter.GetBytes(594_000_000u).CopyTo(bytes, 16);
        BitConverter.GetBytes(3840u).CopyTo(bytes, 40);
        return bytes;
    }

    private static byte[] WithPosition(byte[] source, int x, int y = 0)
    {
        var copy = (byte[])source.Clone();
        BitConverter.GetBytes((uint)x).CopyTo(copy, 28);
        BitConverter.GetBytes((uint)y).CopyTo(copy, 32);
        return copy;
    }

    private static WindowsDisplayService.Snapshot Snapshot(uint flags, byte[][] modes, params byte[][] paths) =>
        new(1, flags, PathSize, ModeSize, Convert.ToBase64String(paths.SelectMany(p => p).ToArray()),
            modes.Length == 0 ? string.Empty : Convert.ToBase64String(modes.SelectMany(m => m).ToArray()),
            [Tv, Internal]);

    [Fact]
    public void Tv_only_moves_the_source_that_was_offscreen_in_extend_to_the_origin()
    {
        var internalSource = SourceMode(0, 1920, 1080, 0);
        var tvSource = SourceMode(1, 1920, 1080, 1920);
        var target20 = TargetMode(20);
        var target10 = TargetMode(10);
        var modes = new[] { internalSource, target20, tvSource, target10 };
        var baseline = Snapshot(2, modes, Path(0, 20, 0, 1), Path(1, 10, 2, 3));
        var available = Snapshot(1, modes, Path(0, 20, 0, 1), Path(1, 10, 2, 3));

        var result = DisplayTopologyPlanner.Create(baseline, available, Tv, Internal, DisplayMode.TvOnly);

        Assert.True(result.ModesResolved);
        Assert.Equal(PathSize, result.Paths.Length);
        Assert.Equal(2 * ModeSize, result.Modes.Length);
        Assert.Equal(0u, BitConverter.ToUInt32(result.Paths, 12));
        Assert.Equal(1u, BitConverter.ToUInt32(result.Paths, 32));
        Assert.Equal(1u, BitConverter.ToUInt32(result.Paths, 68) & 1);
        var source = result.Modes.AsSpan(0, ModeSize);
        Assert.Equal(0u, BitConverter.ToUInt32(source[28..]));
        Assert.Equal(0u, BitConverter.ToUInt32(source[32..]));
        Assert.Equal(1920u, BitConverter.ToUInt32(source[16..]));
        Assert.Equal(1080u, BitConverter.ToUInt32(source[20..]));
        Assert.Equal(1u, BitConverter.ToUInt32(source[24..]));
        // Everything but the position is copied verbatim from the active snapshot.
        Assert.True(source.SequenceEqual(WithPosition(tvSource, 0)));
        Assert.True(result.Modes.AsSpan(ModeSize, ModeSize).SequenceEqual(target10));
    }

    [Fact]
    public void Extend_lays_the_kept_sources_side_by_side_and_reindexes_modes()
    {
        var internalSource = SourceMode(0, 1920, 1080, 0);
        var tvSource = SourceMode(1, 2560, 1440, 5000);
        var target20 = TargetMode(20);
        var target10 = TargetMode(10);
        var modes = new[] { internalSource, target20, tvSource, target10 };
        var baseline = Snapshot(2, modes, Path(0, 20, 0, 1), Path(1, 10, 2, 3));
        var available = Snapshot(1, modes, Path(0, 20, 0, 1), Path(1, 10, 2, 3));

        var result = DisplayTopologyPlanner.Create(baseline, available, Tv, Internal, DisplayMode.Extend);

        Assert.True(result.ModesResolved);
        Assert.Equal(2 * PathSize, result.Paths.Length);
        Assert.Equal(4 * ModeSize, result.Modes.Length);
        // Sources occupy indices 0..1 (internal, TV); targets 2..3.
        Assert.Equal(0u, BitConverter.ToUInt32(result.Paths, 12));
        Assert.Equal(2u, BitConverter.ToUInt32(result.Paths, 32));
        Assert.Equal(1u, BitConverter.ToUInt32(result.Paths, PathSize + 12));
        Assert.Equal(3u, BitConverter.ToUInt32(result.Paths, PathSize + 32));
        var internalResult = result.Modes.AsSpan(0, ModeSize);
        var tvResult = result.Modes.AsSpan(ModeSize, ModeSize);
        Assert.Equal(0u, BitConverter.ToUInt32(internalResult[28..]));
        Assert.Equal(1920u, BitConverter.ToUInt32(tvResult[28..]));
        Assert.Equal(0u, BitConverter.ToUInt32(tvResult[32..]));
        Assert.Equal(2560u, BitConverter.ToUInt32(tvResult[16..]));
        Assert.True(internalResult.SequenceEqual(WithPosition(internalSource, 0)));
        Assert.True(tvResult.SequenceEqual(WithPosition(tvSource, 1920)));
        Assert.True(result.Modes.AsSpan(2 * ModeSize, ModeSize).SequenceEqual(target20));
        Assert.True(result.Modes.AsSpan(3 * ModeSize, ModeSize).SequenceEqual(target10));
    }

    [Fact]
    public void Mirror_keeps_a_single_source_record()
    {
        var source = SourceMode(0, 1920, 1080, 0);
        var target20 = TargetMode(20);
        var target10 = TargetMode(10);
        var modes = new[] { source, target20, target10 };
        var baseline = Snapshot(2, modes, Path(0, 20, 0, 1), Path(0, 10, 0, 2));
        var available = Snapshot(1, modes, Path(0, 20, 0, 1), Path(0, 10, 0, 2));

        var result = DisplayTopologyPlanner.Create(baseline, available, Tv, Internal, DisplayMode.Mirror);

        Assert.True(result.ModesResolved);
        Assert.Equal(2 * PathSize, result.Paths.Length);
        Assert.Equal(3 * ModeSize, result.Modes.Length);
        Assert.Equal(0u, BitConverter.ToUInt32(result.Paths, 12));
        Assert.Equal(0u, BitConverter.ToUInt32(result.Paths, PathSize + 12));
        Assert.Equal(1u, BitConverter.ToUInt32(result.Paths, 32));
        Assert.Equal(2u, BitConverter.ToUInt32(result.Paths, PathSize + 32));
        Assert.True(result.Modes.AsSpan(0, ModeSize).SequenceEqual(source));
    }

    [Fact]
    public void Missing_mode_info_falls_back_to_paths_only()
    {
        var baseline = Snapshot(2, [], Path(0, 20, 0, 0));
        var available = Snapshot(1, [], Path(0, 20, 0, 0), Path(0, 10, 0, 0));

        var result = DisplayTopologyPlanner.Create(baseline, available, Tv, Internal, DisplayMode.TvOnly);

        Assert.False(result.ModesResolved);
        Assert.Empty(result.Modes);
        Assert.Equal(PathSize, result.Paths.Length);
        Assert.Equal(InvalidIndex, BitConverter.ToUInt32(result.Paths, 12));
        Assert.Equal(InvalidIndex, BitConverter.ToUInt32(result.Paths, 32));
        Assert.Equal(1u, BitConverter.ToUInt32(result.Paths, 68) & 1);
    }

    [Fact]
    public void Mode_record_from_a_different_identity_is_not_reused()
    {
        // The path references record 0, but that record belongs to another source.
        var baseline = Snapshot(2, [SourceMode(99, 1920, 1080, 0), TargetMode(10)], Path(0, 10, 0, 1));
        var available = Snapshot(1, [SourceMode(99, 1920, 1080, 0), TargetMode(10)], Path(0, 10, 0, 1), Path(0, 20, 0, 1));

        var result = DisplayTopologyPlanner.Create(baseline, available, Tv, Internal, DisplayMode.TvOnly);

        Assert.False(result.ModesResolved);
        Assert.Empty(result.Modes);
        Assert.Equal(InvalidIndex, BitConverter.ToUInt32(result.Paths, 12));
        Assert.Equal(InvalidIndex, BitConverter.ToUInt32(result.Paths, 32));
    }
}

public class WindowsDisplayServiceModeForwardingTests
{
    private static WindowsDisplayService.Target Tv => new(1, 0, 10, "tv", "TV", 1, 2, 0);

    private static WindowsDisplayService.Target Internal => new(1, 0, 20, "internal", "Monitor", 3, 4, 0);

    private static byte[] Path(uint source, uint target, uint sourceMode, uint targetMode)
    {
        var bytes = new byte[72];
        BitConverter.GetBytes(1u).CopyTo(bytes, 0);
        BitConverter.GetBytes(source).CopyTo(bytes, 8);
        BitConverter.GetBytes(sourceMode).CopyTo(bytes, 12);
        BitConverter.GetBytes(1u).CopyTo(bytes, 20);
        BitConverter.GetBytes(target).CopyTo(bytes, 28);
        BitConverter.GetBytes(targetMode).CopyTo(bytes, 32);
        BitConverter.GetBytes(1u).CopyTo(bytes, 60);
        return bytes;
    }

    private static byte[] Mode(uint type, uint id)
    {
        var bytes = new byte[64];
        BitConverter.GetBytes(type).CopyTo(bytes, 0);
        BitConverter.GetBytes(id).CopyTo(bytes, 4);
        BitConverter.GetBytes(1u).CopyTo(bytes, 8);
        return bytes;
    }

    private static WindowsDisplayService.Snapshot Snapshot(uint flags, byte[][] modes, params byte[][] paths) =>
        new(1, flags, 72, 64, Convert.ToBase64String(paths.SelectMany(p => p).ToArray()),
            modes.Length == 0 ? string.Empty : Convert.ToBase64String(modes.SelectMany(m => m).ToArray()), [Tv, Internal]);

    [Fact]
    public async Task Apply_forwards_resolved_modes_to_validate_and_apply()
    {
        var s0 = Mode(1, 0);
        var t20 = Mode(2, 20);
        var s1 = Mode(1, 1);
        var t10 = Mode(2, 10);
        var active = Snapshot(2, [s0, t20, s1, t10], Path(0, 20, 0, 1), Path(1, 10, 2, 3));
        var tvOnly = Snapshot(2, [s1, t10], Path(1, 10, 0, 1));
        var all = Snapshot(1, [s0, t20, s1, t10], Path(0, 20, 0, 1), Path(1, 10, 2, 3));
        var calls = new List<(byte[] Modes, uint Action)>();
        var applied = false;
        var service = new WindowsDisplayService(
            new("tv", 1, 2, AllowWrites: true, InternalDisplay: new("internal", 3, 4)),
            flags => flags == 1 ? all : applied ? tvOnly : active,
            (p, m, action) =>
            {
                if (DisplayCallTestHelpers.IsTopology(action)) return WindowsDisplayService.ErrorNotSupported;
                calls.Add((m, action));
                if (action == 0xA0) applied = true;
                return 0;
            })
        {
            TopologyVerifyTimeoutMs = 100,
            ModeVerifyTimeoutMs = 100,
            VerifyPollIntervalMs = 1,
        };

        var result = await service.ApplyAsync(DisplayMode.TvOnly);

        Assert.Equal(DisplayMode.TvOnly, result.Mode);
        Assert.Equal(new uint[] { 0x60, 0xA0 }, calls.Select(c => c.Action));
        Assert.All(calls, call =>
        {
            Assert.Equal(2 * 64, call.Modes.Length);
            Assert.True(call.Modes.AsSpan(0, 64).SequenceEqual(s1));
            Assert.True(call.Modes.AsSpan(64, 64).SequenceEqual(t10));
        });
    }
}

public class DisplayTopologyFlagTests
{
    [Theory]
    [InlineData(DisplayMode.TvOnly, 0x08u)]
    [InlineData(DisplayMode.InternalOnly, 0x01u)]
    [InlineData(DisplayMode.Extend, 0x04u)]
    [InlineData(DisplayMode.Mirror, 0x02u)]
    public void Maps_each_mode_to_its_windows_topology_flag(DisplayMode mode, uint expected) =>
        Assert.Equal(expected, WindowsDisplayService.TopologyFlagFor(mode));

    [Theory]
    [InlineData(DisplayMode.TvOnly, 0x08u, 0x88u)]
    [InlineData(DisplayMode.InternalOnly, 0x01u, 0x81u)]
    [InlineData(DisplayMode.Extend, 0x04u, 0x84u)]
    [InlineData(DisplayMode.Mirror, 0x02u, 0x82u)]
    public void Apply_flags_add_only_apply(DisplayMode mode, uint flag, uint expected)
    {
        // No SDC_SAVE_TO_DATABASE and no SDC_ALLOW_CHANGES: the driver rejected
        // both combinations (87) and the fallback covers a refusal.
        Assert.Equal(expected, WindowsDisplayService.TopologyApplyFlags(mode));
        Assert.Equal(flag | WindowsDisplayService.SdcApply, WindowsDisplayService.TopologyApplyFlags(mode));
    }

    [Theory]
    [InlineData(DisplayMode.TvOnly, 0x08u, 0x48u)]
    [InlineData(DisplayMode.InternalOnly, 0x01u, 0x41u)]
    [InlineData(DisplayMode.Extend, 0x04u, 0x44u)]
    [InlineData(DisplayMode.Mirror, 0x02u, 0x42u)]
    public void Validate_flags_add_only_validate(DisplayMode mode, uint flag, uint expected)
    {
        Assert.Equal(expected, WindowsDisplayService.TopologyValidateFlags(mode));
        Assert.Equal(flag | WindowsDisplayService.SdcValidate, WindowsDisplayService.TopologyValidateFlags(mode));
    }

    [Fact]
    public void Supplied_flags_are_identical_to_the_rollback_pair()
    {
        // Hardware evidence: 0x70 (with SDC_TOPOLOGY_SUPPLIED) is refused with
        // 87, while the rollback pair 0x60/0xA0 returns 0.
        Assert.Equal(0x60u, WindowsDisplayService.SuppliedValidateFlags);
        Assert.Equal(0xA0u, WindowsDisplayService.SuppliedApplyFlags);
        Assert.Equal(WindowsDisplayService.SuppliedValidateFlags, WindowsDisplayService.RestoreValidateFlags);
        Assert.Equal(WindowsDisplayService.SuppliedApplyFlags, WindowsDisplayService.RestoreApplyFlags);
    }

    [Fact]
    public void No_path_uses_allow_changes_or_topology_supplied()
    {
        var all = new[]
        {
            DisplayMode.TvOnly, DisplayMode.InternalOnly, DisplayMode.Extend, DisplayMode.Mirror,
        }.SelectMany(mode => new[] { WindowsDisplayService.TopologyValidateFlags(mode), WindowsDisplayService.TopologyApplyFlags(mode) })
            .Append(WindowsDisplayService.SuppliedValidateFlags)
            .Append(WindowsDisplayService.SuppliedApplyFlags)
            .Append(WindowsDisplayService.RestoreValidateFlags)
            .Append(WindowsDisplayService.RestoreApplyFlags);
        foreach (var flags in all)
        {
            Assert.Equal(0u, flags & 0x400); // SDC_ALLOW_CHANGES
            Assert.Equal(0u, flags & 0x10);  // SDC_TOPOLOGY_SUPPLIED
        }
    }

    [Fact]
    public void Fallback_accepts_only_unavailable_topology_codes()
    {
        Assert.True(WindowsDisplayService.IsTopologyUnavailable(WindowsDisplayService.ErrorGenFailure));
        Assert.True(WindowsDisplayService.IsTopologyUnavailable(WindowsDisplayService.ErrorNotSupported));
        Assert.True(WindowsDisplayService.IsTopologyUnavailable(WindowsDisplayService.ErrorInvalidParameter));
        Assert.False(WindowsDisplayService.IsTopologyUnavailable(0));
        Assert.False(WindowsDisplayService.IsTopologyUnavailable(5));
    }
}

public class WindowsDisplayTopologyApplyTests
{
    private static byte[] Path(uint source, uint target)
    {
        var bytes = new byte[72];
        BitConverter.GetBytes(1u).CopyTo(bytes, 0);
        BitConverter.GetBytes(source).CopyTo(bytes, 8);
        BitConverter.GetBytes(1u).CopyTo(bytes, 20);
        BitConverter.GetBytes(target).CopyTo(bytes, 28);
        BitConverter.GetBytes(1u).CopyTo(bytes, 32);
        BitConverter.GetBytes(1u).CopyTo(bytes, 60);
        BitConverter.GetBytes(1u).CopyTo(bytes, 68);
        return bytes;
    }

    private static WindowsDisplayService.Snapshot Snapshot(uint flags, params byte[][] paths)
    {
        var modes = new byte[128];
        BitConverter.GetBytes(1u).CopyTo(modes, 0);
        BitConverter.GetBytes(1u).CopyTo(modes, 8);
        BitConverter.GetBytes(2u).CopyTo(modes, 64);
        BitConverter.GetBytes(20u).CopyTo(modes, 68);
        BitConverter.GetBytes(1u).CopyTo(modes, 72);
        return new(1, flags, 72, 64, Convert.ToBase64String(paths.SelectMany(p => p).ToArray()), Convert.ToBase64String(modes),
            [new(1, 0, 10, "tv", "TV", 1, 2, 0), new(1, 0, 20, "internal", "Monitor", 3, 4, 0)]);
    }

    [Fact]
    public async Task Flags_apply_without_the_supplied_configuration()
    {
        var active = Snapshot(2, Path(0, 20));
        var tvOnly = Snapshot(2, Path(0, 10));
        var all = Snapshot(1, Path(0, 20), Path(0, 10), Path(1, 10));
        var calls = new List<uint>();
        var applied = false;
        var service = new WindowsDisplayService(
            new("tv", 1, 2, AllowWrites: true, InternalDisplay: new("internal", 3, 4)),
            flags => flags == 1 ? all : applied ? tvOnly : active,
            (_, _, action) =>
            {
                calls.Add(action);
                if (action == WindowsDisplayService.TopologyApplyFlags(DisplayMode.TvOnly)) applied = true;
                return 0;
            })
        {
            TopologyVerifyTimeoutMs = 100,
            ModeVerifyTimeoutMs = 100,
            VerifyPollIntervalMs = 1,
        };

        var result = await service.ApplyAsync(DisplayMode.TvOnly);

        Assert.Equal(DisplayMode.TvOnly, result.Mode);
        Assert.Equal(
            new[] { WindowsDisplayService.TopologyValidateFlags(DisplayMode.TvOnly), WindowsDisplayService.TopologyApplyFlags(DisplayMode.TvOnly) },
            calls);
    }

    [Fact]
    public async Task Unavailable_topology_flag_falls_back_to_the_supplied_configuration()
    {
        var active = Snapshot(2, Path(0, 20));
        var tvOnly = Snapshot(2, Path(0, 10));
        var all = Snapshot(1, Path(0, 20), Path(0, 10), Path(1, 10));
        var topologyCalls = 0;
        var supplied = new List<uint>();
        var applied = false;
        var service = new WindowsDisplayService(
            new("tv", 1, 2, AllowWrites: true, InternalDisplay: new("internal", 3, 4)),
            flags => flags == 1 ? all : applied ? tvOnly : active,
            (_, _, action) =>
            {
                if (DisplayCallTestHelpers.IsTopology(action)) { topologyCalls++; return WindowsDisplayService.ErrorNotSupported; }
                supplied.Add(action);
                if (action == 0xA0) applied = true;
                return 0;
            })
        {
            TopologyVerifyTimeoutMs = 100,
            ModeVerifyTimeoutMs = 100,
            VerifyPollIntervalMs = 1,
        };

        var result = await service.ApplyAsync(DisplayMode.TvOnly);

        Assert.Equal(DisplayMode.TvOnly, result.Mode);
        Assert.Equal(1, topologyCalls);
        Assert.Equal(new uint[] { 0x60, 0xA0 }, supplied);
    }
}
