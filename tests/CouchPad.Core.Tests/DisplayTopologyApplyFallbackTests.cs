using System.ComponentModel;
using CouchPad.Core.Display;
using CouchPad.Platform.Windows;

namespace CouchPad.Core.Tests;

/// <summary>
/// Covers the fallback contract of the topology-flag path: the standard Win+P
/// flags are tried first, and only a driver that reports them unavailable may
/// be answered by the supplied configuration. Any other error is a real
/// failure and must roll back, never be hidden by the fallback.
/// </summary>
public sealed class WindowsDisplayTopologyFallbackTests
{
    private const int PathSize = 72;
    private const int ModeSize = 64;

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

    private static byte[] SourceMode(uint id, uint width = 1920)
    {
        var bytes = new byte[ModeSize];
        BitConverter.GetBytes(1u).CopyTo(bytes, 0);
        BitConverter.GetBytes(id).CopyTo(bytes, 4);
        BitConverter.GetBytes(1u).CopyTo(bytes, 8);
        BitConverter.GetBytes(width).CopyTo(bytes, 16);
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
            modes.Length == 0 ? string.Empty : Convert.ToBase64String(modes.SelectMany(m => m).ToArray()),
            [Tv, Internal]);

    private static WindowsDisplayService CreateService(
        Func<uint, WindowsDisplayService.Snapshot> capture,
        Func<byte[], byte[], uint, int> set) =>
        new(new("tv", 1, 2, AllowWrites: true, InternalDisplay: new("internal", 3, 4)), capture, set)
        {
            TopologyVerifyTimeoutMs = 100,
            ModeVerifyTimeoutMs = 100,
            VerifyPollIntervalMs = 1,
        };

    /// <summary>Active internal, TV connected but inactive, both capturable.</summary>
    private static (WindowsDisplayService.Snapshot Active, WindowsDisplayService.Snapshot All, WindowsDisplayService.Snapshot TvOnly) Fixture()
    {
        var modes = new[] { SourceMode(0), TargetMode(20), SourceMode(1), TargetMode(10) };
        var active = Snapshot(2, modes, Path(0, 20, 0, 1));
        var all = Snapshot(WindowsDisplayService.AllPaths, modes, Path(0, 20, 0, 1), Path(1, 10, 2, 3));
        var tvOnly = Snapshot(2, new[] { SourceMode(1), TargetMode(10) }, Path(1, 10, 0, 1));
        return (active, all, tvOnly);
    }

    [Fact]
    public async Task Topology_validate_success_but_apply_unavailable_falls_back_to_supplied_configuration()
    {
        var (active, all, tvOnly) = Fixture();
        var calls = new List<uint>();
        var applied = false;
        var service = CreateService(
            flags => flags == WindowsDisplayService.AllPaths ? all : applied ? tvOnly : active,
            (_, _, action) =>
            {
                calls.Add(action);
                if (DisplayCallTestHelpers.IsTopology(action))
                    return (action & WindowsDisplayService.SdcApply) != 0
                        ? WindowsDisplayService.ErrorNotSupported
                        : 0;
                if (action == WindowsDisplayService.SuppliedApplyFlags) applied = true;
                return 0;
            });

        var result = await service.ApplyAsync(DisplayMode.TvOnly);

        Assert.Equal(DisplayMode.TvOnly, result.Mode);
        Assert.Equal(
            new[]
            {
                WindowsDisplayService.TopologyValidateFlags(DisplayMode.TvOnly),
                WindowsDisplayService.TopologyApplyFlags(DisplayMode.TvOnly),
                WindowsDisplayService.SuppliedValidateFlags,
                WindowsDisplayService.SuppliedApplyFlags,
            },
            calls);
    }

    [Fact]
    public async Task Topology_apply_hard_error_is_not_hidden_and_rolls_back()
    {
        var (active, all, _) = Fixture();
        var calls = new List<uint>();
        var service = CreateService(
            flags => flags == WindowsDisplayService.AllPaths ? all : active,
            (_, _, action) =>
            {
                calls.Add(action);
                if (DisplayCallTestHelpers.IsTopology(action))
                    return (action & WindowsDisplayService.SdcApply) != 0 ? 5 : 0; // ERROR_ACCESS_DENIED
                return 0;
            });

        var error = await Assert.ThrowsAsync<Win32Exception>(() => service.ApplyAsync(DisplayMode.TvOnly));

        Assert.False(DisplayApplyFailure.IsUnchanged(error));
        // The refused flag is returned as-is; the supplied configuration only
        // appears again as the rollback of the baseline.
        Assert.Equal(
            new[]
            {
                WindowsDisplayService.TopologyValidateFlags(DisplayMode.TvOnly),
                WindowsDisplayService.TopologyApplyFlags(DisplayMode.TvOnly),
                WindowsDisplayService.SuppliedValidateFlags,
                WindowsDisplayService.SuppliedApplyFlags,
            },
            calls);
    }

    [Fact]
    public async Task Topology_validate_hard_error_marks_failure_unchanged_without_mutation()
    {
        var (active, all, _) = Fixture();
        var calls = new List<uint>();
        var service = CreateService(
            flags => flags == WindowsDisplayService.AllPaths ? all : active,
            (_, _, action) =>
            {
                calls.Add(action);
                return DisplayCallTestHelpers.IsTopology(action) ? 5 : 0;
            });

        var error = await Assert.ThrowsAsync<Win32Exception>(() => service.ApplyAsync(DisplayMode.TvOnly));

        Assert.True(DisplayApplyFailure.IsUnchanged(error));
        Assert.Equal(new[] { WindowsDisplayService.TopologyValidateFlags(DisplayMode.TvOnly) }, calls);
    }
}

/// <summary>
/// Planner branch coverage for the cases the main serialization suite does not
/// exercise: mode reuse from the enumeration when a target was inactive, and
/// malformed/out-of-range mode tables that must fall back safely.
/// </summary>
public sealed class DisplayTopologyPlannerFallbackTests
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

    private static byte[] SourceMode(uint id, uint width)
    {
        var bytes = new byte[ModeSize];
        BitConverter.GetBytes(1u).CopyTo(bytes, 0);
        BitConverter.GetBytes(id).CopyTo(bytes, 4);
        BitConverter.GetBytes(1u).CopyTo(bytes, 8);
        BitConverter.GetBytes(width).CopyTo(bytes, 16);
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
            modes.Length == 0 ? string.Empty : Convert.ToBase64String(modes.SelectMany(m => m).ToArray()),
            [Tv, Internal]);

    [Fact]
    public void Extend_uses_modes_from_the_enumeration_when_the_tv_was_inactive()
    {
        var active = Snapshot(2,
            [SourceMode(0, 1920), TargetMode(20)], Path(0, 20, 0, 1));
        var all = Snapshot(WindowsDisplayService.AllPaths,
            [SourceMode(0, 1920), TargetMode(20), SourceMode(1, 2560), TargetMode(10)],
            Path(0, 20, 0, 1), Path(1, 10, 2, 3));

        var result = DisplayTopologyPlanner.Create(active, all, Tv, Internal, DisplayMode.Extend);

        Assert.True(result.ModesResolved);
        Assert.Equal(2 * PathSize, result.Paths.Length);
        Assert.Equal(4 * ModeSize, result.Modes.Length);
        Assert.Equal(0u, BitConverter.ToUInt32(result.Paths, 12));
        Assert.Equal(1u, BitConverter.ToUInt32(result.Paths, PathSize + 12));
        // The inactive TV base comes from the enumeration and is laid out after
        // the internal source instead of keeping an off-screen position.
        Assert.Equal(1920u, BitConverter.ToUInt32(result.Modes.AsSpan(ModeSize + 28)));
        Assert.Equal(2560u, BitConverter.ToUInt32(result.Modes.AsSpan(ModeSize + 16)));
        Assert.True(result.Modes.AsSpan(2 * ModeSize, ModeSize).SequenceEqual(TargetMode(20)));
        Assert.True(result.Modes.AsSpan(3 * ModeSize, ModeSize).SequenceEqual(TargetMode(10)));
    }

    [Fact]
    public void Internal_only_keeps_only_the_internal_source_and_reindexes_modes()
    {
        var modes = new[] { SourceMode(0, 1920), TargetMode(20), SourceMode(1, 1920), TargetMode(10) };
        var active = Snapshot(2, modes, Path(0, 20, 0, 1), Path(1, 10, 2, 3));
        var all = Snapshot(WindowsDisplayService.AllPaths, modes, Path(0, 20, 0, 1), Path(1, 10, 2, 3));

        var result = DisplayTopologyPlanner.Create(active, all, Tv, Internal, DisplayMode.InternalOnly);

        Assert.True(result.ModesResolved);
        Assert.Equal(PathSize, result.Paths.Length);
        Assert.Equal(2 * ModeSize, result.Modes.Length);
        Assert.Equal(0u, BitConverter.ToUInt32(result.Paths, 12));
        Assert.Equal(1u, BitConverter.ToUInt32(result.Paths, 32));
        Assert.Equal(20u, BitConverter.ToUInt32(result.Paths, 28));
        Assert.True(result.Modes.AsSpan(0, ModeSize).SequenceEqual(SourceMode(0, 1920)));
        Assert.True(result.Modes.AsSpan(ModeSize, ModeSize).SequenceEqual(TargetMode(20)));
    }

    [Fact]
    public void Internal_only_uses_the_enumeration_when_the_internal_was_inactive()
    {
        var active = Snapshot(2, [SourceMode(1, 1920), TargetMode(10)], Path(1, 10, 0, 1));
        var all = Snapshot(WindowsDisplayService.AllPaths,
            [SourceMode(0, 2560), TargetMode(20), SourceMode(1, 1920), TargetMode(10)],
            Path(0, 20, 0, 1), Path(1, 10, 2, 3));

        var result = DisplayTopologyPlanner.Create(active, all, Tv, Internal, DisplayMode.InternalOnly);

        Assert.True(result.ModesResolved);
        Assert.Equal(PathSize, result.Paths.Length);
        Assert.Equal(2 * ModeSize, result.Modes.Length);
        Assert.Equal(2560u, BitConverter.ToUInt32(result.Modes.AsSpan(16)));
        Assert.Equal(20u, BitConverter.ToUInt32(result.Paths, 28));
    }

    [Fact]
    public void Internal_only_falls_back_to_paths_only_without_modes()
    {
        var active = Snapshot(2, [], Path(0, 20, 0, 1), Path(1, 10, 2, 3));
        var all = Snapshot(WindowsDisplayService.AllPaths, [], Path(0, 20, 0, 1), Path(1, 10, 2, 3));

        var result = DisplayTopologyPlanner.Create(active, all, Tv, Internal, DisplayMode.InternalOnly);

        Assert.False(result.ModesResolved);
        Assert.Empty(result.Modes);
        Assert.Equal(PathSize, result.Paths.Length);
        Assert.Equal(InvalidIndex, BitConverter.ToUInt32(result.Paths, 12));
        Assert.Equal(InvalidIndex, BitConverter.ToUInt32(result.Paths, 32));
        Assert.Equal(20u, BitConverter.ToUInt32(result.Paths, 28));
    }

    [Fact]
    public void Mirror_requires_a_shared_source()
    {
        var modes = new[] { SourceMode(0, 1920), TargetMode(20), SourceMode(1, 1920), TargetMode(10) };
        var active = Snapshot(2, modes, Path(0, 20, 0, 1), Path(1, 10, 2, 3));
        var all = Snapshot(WindowsDisplayService.AllPaths, modes, Path(0, 20, 0, 1), Path(1, 10, 2, 3));

        Assert.Throws<InvalidOperationException>(() =>
            DisplayTopologyPlanner.Create(active, all, Tv, Internal, DisplayMode.Mirror));
    }

    [Fact]
    public void Rejects_a_mode_table_that_is_not_64_byte_aligned()
    {
        var paths = new[] { Path(0, 20, 0, 1), Path(1, 10, 2, 3) };
        var baseline = new WindowsDisplayService.Snapshot(
            1, 2, PathSize, ModeSize,
            Convert.ToBase64String(paths.SelectMany(p => p).ToArray()),
            Convert.ToBase64String(new byte[63]), [Tv, Internal]);
        var available = Snapshot(WindowsDisplayService.AllPaths, [], paths);

        Assert.Throws<InvalidOperationException>(() =>
            DisplayTopologyPlanner.Create(baseline, available, Tv, Internal, DisplayMode.TvOnly));
    }

    [Fact]
    public void Ignores_a_mode_index_outside_the_table()
    {
        var modes = new[] { SourceMode(0, 1920), TargetMode(20) };
        var active = Snapshot(2, modes, Path(0, 20, 0, 1));
        // The TV path points to source record 9, which does not exist.
        var all = Snapshot(WindowsDisplayService.AllPaths, modes, Path(0, 20, 0, 1), Path(1, 10, 9, 1));

        var result = DisplayTopologyPlanner.Create(active, all, Tv, Internal, DisplayMode.TvOnly);

        Assert.False(result.ModesResolved);
        Assert.Empty(result.Modes);
        Assert.Equal(InvalidIndex, BitConverter.ToUInt32(result.Paths, 12));
        Assert.Equal(InvalidIndex, BitConverter.ToUInt32(result.Paths, 32));
    }
}
