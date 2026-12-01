using System.Diagnostics;
using CouchPad.Core.Automation;
using CouchPad.Core.Display;
using CouchPad.Platform.Windows;

namespace CouchPad.Core.Tests;

public sealed class DisplayServiceFencingTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "couchpad-fence-" + Guid.NewGuid().ToString("N"));
    private const string Hash = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";
    private static byte[] PathFor(uint source, uint target)
    {
        var path = new byte[72];
        BitConverter.GetBytes(1u).CopyTo(path, 0); BitConverter.GetBytes(source).CopyTo(path, 8);
        BitConverter.GetBytes(1u).CopyTo(path, 20); BitConverter.GetBytes(target).CopyTo(path, 28);
        BitConverter.GetBytes(1u).CopyTo(path, 60); BitConverter.GetBytes(1u).CopyTo(path, 68);
        return path;
    }

    /// <summary>
    /// One active monitor path with matching source/target mode records, so a
    /// rollback can verify the restored snapshot like real CCD data.
    /// </summary>
    private static WindowsDisplayService.Snapshot ActiveSnapshot()
    {
        var path = PathFor(0, 20);
        BitConverter.GetBytes(0u).CopyTo(path, 12); // sourceInfo.modeInfoIdx
        BitConverter.GetBytes(1u).CopyTo(path, 32); // targetInfo.modeInfoIdx
        var modes = new byte[128];
        BitConverter.GetBytes(1u).CopyTo(modes, 0);                                  // DISPLAYCONFIG_MODE_INFO_TYPE_SOURCE
        BitConverter.GetBytes(BitConverter.ToUInt32(path, 8)).CopyTo(modes, 4);      // source id
        BitConverter.GetBytes(BitConverter.ToUInt32(path, 0)).CopyTo(modes, 8);      // adapter low
        BitConverter.GetBytes(BitConverter.ToUInt32(path, 4)).CopyTo(modes, 12);     // adapter high
        BitConverter.GetBytes(2u).CopyTo(modes, 64);                                 // DISPLAYCONFIG_MODE_INFO_TYPE_TARGET
        BitConverter.GetBytes(BitConverter.ToUInt32(path, 28)).CopyTo(modes, 68);    // target id
        BitConverter.GetBytes(BitConverter.ToUInt32(path, 20)).CopyTo(modes, 72);    // adapter low
        BitConverter.GetBytes(BitConverter.ToUInt32(path, 24)).CopyTo(modes, 76);    // adapter high
        return new(1, 2, 72, 64, Convert.ToBase64String(path), Convert.ToBase64String(modes),
            [new(1, 0, 10, "tv", "TV", 1, 2, 0), new(1, 0, 20, "monitor", "Monitor", 3, 4, 0)]);
    }
    private static WindowsDisplayService.Snapshot Snapshot(uint flags, params byte[][] paths) => new(
        1, flags, 72, 64, Convert.ToBase64String(paths.SelectMany(p => p).ToArray()), Convert.ToBase64String(new byte[64]),
        [new(1, 0, 10, "tv", "TV", 1, 2, 0), new(1, 0, 20, "monitor", "Monitor", 3, 4, 0)]);

    [Fact]
    public async Task Recovery_request_fences_normal_writer_before_apply()
    {
        if (!OperatingSystem.IsWindows()) return;
        var decisionPath = Path.Combine(_directory, "decision.json");
        var store = new RescueDecisionStore(decisionPath);
        var id = Guid.NewGuid();
        await store.InitializeAsync(id, Hash);
        var context = new RescueTransactionContext(_directory);
        context.Bind(decisionPath, id, Hash);
        await store.TryTransitionAsync(id, Hash, RescueDecisionState.Armed, RescueDecisionState.RecoveryRequested);
        var active = Snapshot(2, PathFor(0, 20));
        var all = Snapshot(1, PathFor(0, 20), PathFor(0, 10), PathFor(1, 10));
        var actions = new List<uint>();
        var service = new WindowsDisplayService(
            new("tv", 1, 2, AllowWrites: true, InternalDisplay: new("monitor", 3, 4)),
            flags => flags == 1 ? all : active,
            (paths, modes, action) =>
            {
                if (DisplayCallTestHelpers.IsTopology(action)) return WindowsDisplayService.ErrorNotSupported;
                actions.Add(action);
                return 0;
            }, context);

        await Assert.ThrowsAsync<RescueDecisionUncertainException>(() => service.ApplyAsync(DisplayMode.TvOnly));
        Assert.Empty(actions);
    }

    [Fact]
    public async Task Revocation_during_verification_propagates_without_rollback()
    {
        if (!OperatingSystem.IsWindows()) return;
        var decisionPath = Path.Combine(_directory, "decision.json");
        var store = new RescueDecisionStore(decisionPath);
        var id = Guid.NewGuid();
        await store.InitializeAsync(id, Hash);
        var context = new RescueTransactionContext(_directory);
        context.Bind(decisionPath, id, Hash);
        var active = Snapshot(2, PathFor(0, 20));
        var all = Snapshot(1, PathFor(0, 20), PathFor(0, 10), PathFor(1, 10));
        var actions = new List<uint>();
        var applied = false;
        var released = false;
        var service = new WindowsDisplayService(
            new("tv", 1, 2, AllowWrites: true, InternalDisplay: new("monitor", 3, 4)),
            flags =>
            {
                if (flags != WindowsDisplayService.AllPaths) return active;
                // Recovery takes over the transaction while verification waits.
                if (applied && !released) { released = true; context.Release(id); }
                return all;
            },
            (paths, modes, action) =>
            {
                if (DisplayCallTestHelpers.IsTopology(action)) return WindowsDisplayService.ErrorNotSupported;
                actions.Add(action);
                if (action == 0xA0) applied = true;
                return 0;
            }, context)
        {
            TopologyVerifyTimeoutMs = 2_000,
            VerifyPollIntervalMs = 1,
        };

        await Assert.ThrowsAsync<RescueDecisionUncertainException>(() => service.ApplyAsync(DisplayMode.TvOnly));

        // An uncertain verification is never swallowed by the polling loop and
        // never starts a competing rollback; only validate and apply happened.
        Assert.Equal(new uint[] { 0x60, 0xA0 }, actions);
    }

    [Fact]
    public async Task Write_revocation_during_topology_poll_cancels_with_only_the_rollback_pair()
    {
        if (!OperatingSystem.IsWindows()) return;
        var (context, _, _, _) = await CreateTransactionAsync();
        var active = ActiveSnapshot();
        var all = Snapshot(1, PathFor(0, 20), PathFor(0, 10), PathFor(1, 10));
        var actions = new List<uint>();
        var applied = false;
        var revoked = false;
        WindowsDisplayService service = null!;
        var capture = (uint flags) =>
        {
            // Revocation arrives while verification is polling: the next poll
            // must observe it, not a later write.
            if (flags != WindowsDisplayService.AllPaths && applied && !revoked)
            {
                revoked = true;
                service.DisableNewWrites();
            }
            return flags == WindowsDisplayService.AllPaths ? all : active;
        };
        var set = (byte[] paths, byte[] modes, uint action) =>
        {
            if (DisplayCallTestHelpers.IsTopology(action)) return WindowsDisplayService.ErrorNotSupported;
            actions.Add(action);
            if (action == 0xA0) applied = true;
            return 0;
        };
        service = new WindowsDisplayService(
            new("tv", 1, 2, AllowWrites: true, InternalDisplay: new("monitor", 3, 4)),
            capture, set, context)
        {
            TopologyVerifyTimeoutMs = 2_000,
            VerifyPollIntervalMs = 1,
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ApplyAsync(DisplayMode.TvOnly));

        // One forward apply, then exactly the restore pair; the cancelled write
        // is never retried.
        Assert.Equal(new uint[] { 0x60, 0xA0, 0x60, 0xA0 }, actions);
        Assert.False(service.CanApply);
        await Assert.ThrowsAsync<NotSupportedException>(() => service.ApplyAsync(DisplayMode.TvOnly));
        Assert.Equal(4, actions.Count);
    }

    [Theory]
    [InlineData("corrupt")]
    [InlineData("missing")]
    [InlineData("recovery-requested")]
    public async Task Uncertain_decision_during_topology_poll_fails_without_rollback(string kind)
    {
        if (!OperatingSystem.IsWindows()) return;
        var (context, store, id, decisionPath) = await CreateTransactionAsync();
        var active = ActiveSnapshot();
        var all = Snapshot(1, PathFor(0, 20), PathFor(0, 10), PathFor(1, 10));
        var actions = new List<uint>();
        var applied = false;
        var mutated = false;
        var capture = (uint flags) =>
        {
            if (flags != WindowsDisplayService.AllPaths && applied && !mutated)
            {
                mutated = true;
                switch (kind)
                {
                    case "corrupt":
                        File.WriteAllText(decisionPath, "{ not a decision");
                        break;
                    case "missing":
                        File.Delete(decisionPath);
                        break;
                    case "recovery-requested":
                        Assert.True(store.TryTransitionAsync(
                            id, Hash, RescueDecisionState.Armed, RescueDecisionState.RecoveryRequested)
                            .GetAwaiter().GetResult());
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(kind));
                }
            }
            return flags == WindowsDisplayService.AllPaths ? all : active;
        };
        var set = (byte[] paths, byte[] modes, uint action) =>
        {
            if (DisplayCallTestHelpers.IsTopology(action)) return WindowsDisplayService.ErrorNotSupported;
            actions.Add(action);
            if (action == 0xA0) applied = true;
            return 0;
        };
        var service = new WindowsDisplayService(
            new("tv", 1, 2, AllowWrites: true, InternalDisplay: new("monitor", 3, 4)),
            capture, set, context)
        {
            TopologyVerifyTimeoutMs = 2_000,
            VerifyPollIntervalMs = 1,
        };

        await Assert.ThrowsAsync<RescueDecisionUncertainException>(() => service.ApplyAsync(DisplayMode.TvOnly));

        // The uncertain poll outcome is never swallowed and never starts a
        // competing rollback: only validate and apply happened.
        Assert.Equal(new uint[] { 0x60, 0xA0 }, actions);
    }

    [Fact]
    public async Task Cancellation_during_topology_poll_stops_quickly_without_late_apply()
    {
        if (!OperatingSystem.IsWindows()) return;
        var (context, _, _, _) = await CreateTransactionAsync();
        var active = ActiveSnapshot();
        var all = Snapshot(1, PathFor(0, 20), PathFor(0, 10), PathFor(1, 10));
        var actions = new List<uint>();
        var applied = false;
        var canceled = false;
        using var cancellation = new CancellationTokenSource();
        var capture = (uint flags) =>
        {
            if (flags != WindowsDisplayService.AllPaths && applied && !canceled)
            {
                canceled = true;
                cancellation.Cancel();
            }
            return flags == WindowsDisplayService.AllPaths ? all : active;
        };
        var set = (byte[] paths, byte[] modes, uint action) =>
        {
            if (DisplayCallTestHelpers.IsTopology(action)) return WindowsDisplayService.ErrorNotSupported;
            actions.Add(action);
            if (action == 0xA0) applied = true;
            return 0;
        };
        var service = new WindowsDisplayService(
            new("tv", 1, 2, AllowWrites: true, InternalDisplay: new("monitor", 3, 4)),
            capture, set, context)
        {
            // Far above the 5 s budget: only cancellation itself can stop the poll.
            TopologyVerifyTimeoutMs = 60_000,
            VerifyPollIntervalMs = 1,
        };

        var stopwatch = Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.ApplyAsync(DisplayMode.TvOnly, preference: null, cancellation.Token));
        stopwatch.Stop();

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"poll took {stopwatch.Elapsed}.");
        // One forward apply plus the rollback restore pair, nothing after it.
        Assert.Equal(new uint[] { 0x60, 0xA0, 0x60, 0xA0 }, actions);
        var settled = actions.Count;
        await Task.Delay(200);
        Assert.Equal(settled, actions.Count);
    }

    private async Task<(RescueTransactionContext Context, RescueDecisionStore Store, Guid Id, string DecisionPath)>
        CreateTransactionAsync()
    {
        var decisionPath = Path.Combine(_directory, "decision.json");
        var store = new RescueDecisionStore(decisionPath);
        var id = Guid.NewGuid();
        await store.InitializeAsync(id, Hash);
        var context = new RescueTransactionContext(_directory);
        context.Bind(decisionPath, id, Hash);
        return (context, store, id, decisionPath);
    }

    public void Dispose()
    {
        if (!Directory.Exists(_directory)) return;
        foreach (var file in Directory.EnumerateFiles(_directory)) File.Delete(file);
        Directory.Delete(_directory);
    }
}
