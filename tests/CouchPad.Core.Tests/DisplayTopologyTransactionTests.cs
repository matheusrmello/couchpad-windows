using CouchPad.Core.Automation;
using CouchPad.Core.Display;
using CouchPad.Platform.Windows;

namespace CouchPad.Core.Tests;

/// <summary>
/// The topology-flag apply runs through the rescue transaction gate, unlike the
/// supplied-configuration path covered by the fencing tests. These tests use a
/// real <see cref="RescueTransactionContext"/> and an accepted topology, so the
/// gate has to answer instead of the driver: it applies while the decision stays
/// <see cref="RescueDecisionState.Armed"/>, and once the decision leaves Armed
/// between the validation call and the apply it refuses with
/// <see cref="RescueDecisionUncertainException"/> and no native apply happens.
/// </summary>
public sealed class WindowsDisplayTopologyTransactionTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "couchpad-topology-tx-" + Guid.NewGuid().ToString("N"));
    private const string Hash = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";
    private const int PathSize = 72;
    private const int ModeSize = 64;

    private static WindowsDisplayService.Target Tv => new(1, 0, 10, "tv", "TV", 1, 2, 0);

    private static WindowsDisplayService.Target Internal => new(1, 0, 20, "internal", "Monitor", 3, 4, 0);

    private static byte[] PathBytes(uint source, uint target, uint sourceMode, uint targetMode)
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
            modes.Length == 0 ? string.Empty : Convert.ToBase64String(modes.SelectMany(m => m).ToArray()),
            [Tv, Internal]);

    [Fact]
    public async Task Accepted_topology_flag_applies_inside_an_armed_rescue_transaction()
    {
        if (!OperatingSystem.IsWindows()) return;
        var decisionPath = Path.Combine(_directory, "decision.json");
        var store = new RescueDecisionStore(decisionPath);
        var id = Guid.NewGuid();
        await store.InitializeAsync(id, Hash);
        var context = new RescueTransactionContext(_directory);
        context.Bind(decisionPath, id, Hash);

        var modes = new[] { SourceMode(0), TargetMode(20), SourceMode(1), TargetMode(10) };
        var active = Snapshot(2, modes, PathBytes(0, 20, 0, 1));
        var all = Snapshot(WindowsDisplayService.AllPaths, modes, PathBytes(0, 20, 0, 1), PathBytes(1, 10, 2, 3));
        var tvOnly = Snapshot(2, [SourceMode(1), TargetMode(10)], PathBytes(1, 10, 0, 1));
        var calls = new List<uint>();
        var applied = false;
        var service = new WindowsDisplayService(
            new("tv", 1, 2, AllowWrites: true, InternalDisplay: new("internal", 3, 4)),
            flags => flags == WindowsDisplayService.AllPaths ? all : applied ? tvOnly : active,
            (_, _, action) =>
            {
                calls.Add(action);
                if (action == WindowsDisplayService.TopologyApplyFlags(DisplayMode.TvOnly)) applied = true;
                return 0;
            }, context)
        {
            TopologyVerifyTimeoutMs = 100,
            ModeVerifyTimeoutMs = 100,
            VerifyPollIntervalMs = 1,
        };

        var result = await service.ApplyAsync(DisplayMode.TvOnly);

        Assert.Equal(DisplayMode.TvOnly, result.Mode);
        Assert.Equal(
            new[]
            {
                WindowsDisplayService.TopologyValidateFlags(DisplayMode.TvOnly),
                WindowsDisplayService.TopologyApplyFlags(DisplayMode.TvOnly),
            },
            calls);
        var decision = await store.ReadAsync(id, Hash);
        Assert.NotNull(decision);
        Assert.Equal(RescueDecisionState.Armed, decision!.State);
    }

    /// <summary>
    /// The decision can leave <see cref="RescueDecisionState.Armed"/> between the
    /// validation call and the apply, when the rescue process commits or aborts.
    /// The gate then has to refuse the topology write, so the test flips the
    /// decision from inside the validation call: a gate bypassed to
    /// <c>SetTopologyCore</c> would add the apply call and swallow the refusal.
    /// </summary>
    [Theory]
    [InlineData(RescueDecisionState.Committed)]
    [InlineData(RescueDecisionState.Aborted)]
    public async Task Accepted_topology_flag_is_refused_once_the_decision_left_armed(RescueDecisionState left)
    {
        if (!OperatingSystem.IsWindows()) return;
        var decisionPath = Path.Combine(_directory, "decision.json");
        var store = new RescueDecisionStore(decisionPath);
        var id = Guid.NewGuid();
        await store.InitializeAsync(id, Hash);
        var context = new RescueTransactionContext(_directory);
        context.Bind(decisionPath, id, Hash);

        var modes = new[] { SourceMode(0), TargetMode(20), SourceMode(1), TargetMode(10) };
        var active = Snapshot(2, modes, PathBytes(0, 20, 0, 1));
        var all = Snapshot(WindowsDisplayService.AllPaths, modes, PathBytes(0, 20, 0, 1), PathBytes(1, 10, 2, 3));
        var tvOnly = Snapshot(2, [SourceMode(1), TargetMode(10)], PathBytes(1, 10, 0, 1));
        var calls = new List<uint>();
        var applied = false;
        var service = new WindowsDisplayService(
            new("tv", 1, 2, AllowWrites: true, InternalDisplay: new("internal", 3, 4)),
            flags => flags == WindowsDisplayService.AllPaths ? all : applied ? tvOnly : active,
            (_, _, action) =>
            {
                // A competing rescue process owns the decision from here on.
                if (action == WindowsDisplayService.TopologyValidateFlags(DisplayMode.TvOnly))
                {
                    Assert.True(store.TryTransitionAsync(id, Hash, RescueDecisionState.Armed, left)
                        .GetAwaiter().GetResult());
                }
                calls.Add(action);
                if (action == WindowsDisplayService.TopologyApplyFlags(DisplayMode.TvOnly)) applied = true;
                return 0;
            }, context)
        {
            TopologyVerifyTimeoutMs = 100,
            ModeVerifyTimeoutMs = 100,
            VerifyPollIntervalMs = 1,
        };

        await Assert.ThrowsAsync<RescueDecisionUncertainException>(
            () => service.ApplyAsync(DisplayMode.TvOnly));

        // Only the validation call happened: no apply, neither through the
        // topology flag nor through the supplied configuration pair.
        Assert.Equal(new[] { WindowsDisplayService.TopologyValidateFlags(DisplayMode.TvOnly) }, calls);
        var decision = await store.ReadAsync(id, Hash);
        Assert.NotNull(decision);
        Assert.Equal(left, decision!.State);
        Assert.Equal(1, decision.Revision);
    }

    public void Dispose()
    {
        if (!Directory.Exists(_directory)) return;
        foreach (var file in Directory.EnumerateFiles(_directory)) File.Delete(file);
        Directory.Delete(_directory);
    }
}
