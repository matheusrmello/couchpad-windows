using System.Text.Json;
using CouchPad.Core.Audio;
using CouchPad.Core.Automation;
using CouchPad.Core.Display;
using CouchPad.Platform.Windows;

namespace CouchPad.Core.Tests;

/// <summary>
/// Regression coverage for the rescue restore path. The driver completes a CCD
/// change asynchronously, so the first active-path read after SetDisplayConfig
/// can still report the previous topology. Restore verification must wait for
/// that read to converge, must not turn a late convergence into a rollback to
/// the pre-restore (TV-only) state, and must keep the journal until the restore
/// is confirmed.
/// </summary>
public sealed class RescueRestoreStabilizationTests : IDisposable
{
    private const int PathSize = 72;
    private const int ModeSize = 64;
    private const uint AllPaths = WindowsDisplayService.AllPaths;

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "couchpad-restore-stab-" + Guid.NewGuid().ToString("N"));

    private static WindowsDisplayService.Target Tv => new(1, 0, 10, "tv", "TV", 1, 2, 0);

    private static WindowsDisplayService.Target Internal => new(1, 0, 20, "internal", "Monitor", 3, 4, 0);

    private static byte[] PathBytes(uint source, uint target)
    {
        var bytes = new byte[PathSize];
        BitConverter.GetBytes(1u).CopyTo(bytes, 0);
        BitConverter.GetBytes(source).CopyTo(bytes, 8);
        BitConverter.GetBytes(0u).CopyTo(bytes, 12);
        BitConverter.GetBytes(1u).CopyTo(bytes, 20);
        BitConverter.GetBytes(target).CopyTo(bytes, 28);
        BitConverter.GetBytes(1u).CopyTo(bytes, 32);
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

    private static WindowsDisplayService.Snapshot Snapshot(
        uint flags, byte[] path, byte[]? sourceMode, byte[]? targetMode) =>
        new(1, flags, PathSize, ModeSize, Convert.ToBase64String(path),
            sourceMode is null || targetMode is null
                ? string.Empty
                : Convert.ToBase64String([.. sourceMode, .. targetMode]),
            [Tv, Internal]);

    private static WindowsDisplayService.Snapshot TvOnly() =>
        Snapshot(2, PathBytes(1, 10), SourceMode(1), TargetMode(10));

    private static WindowsDisplayService.Snapshot InternalOnly() =>
        Snapshot(2, PathBytes(0, 20), SourceMode(0), TargetMode(20));

    private static WindowsDisplayService.Snapshot Available() =>
        new(1, AllPaths, PathSize, ModeSize,
            Convert.ToBase64String([.. PathBytes(0, 20), .. PathBytes(1, 10)]),
            string.Empty, [Tv, Internal]);

    private static DisplayState RestoreState(WindowsDisplayService.Snapshot target) =>
        new(DisplayMode.InternalOnly, true, false) { Topology = JsonSerializer.Serialize(target) };

    private WindowsDisplayService CreateService(
        Func<uint, WindowsDisplayService.Snapshot> captureAction,
        Action<byte[], uint> record)
    {
        var service = new WindowsDisplayService(
            new("tv", 1, 2, AllowWrites: true, InternalDisplay: new("internal", 3, 4)),
            captureAction,
            (paths, _, action) => { record(paths, action); return 0; })
        {
            TopologyVerifyTimeoutMs = 2_000,
            ModeVerifyTimeoutMs = 100,
            VerifyPollIntervalMs = 1,
        };
        return service;
    }

    private static SessionJournalEntry Entry(WindowsDisplayService.Snapshot target) =>
        new(SessionJournalEntry.ActiveState, DisplayMode.TvOnly, AudioMode.MoveToHdmi, DateTimeOffset.UtcNow)
        {
            RestoreDisplay = new(DisplayMode.InternalOnly, true, false) { Topology = JsonSerializer.Serialize(target) },
            RestoreAudioBaseline = new AudioBaseline(1, "monitor", "monitor", "monitor",
                [new("monitor", .5f, false)]),
        };

    [Fact]
    public async Task Restore_accepts_a_topology_that_stabilizes_after_a_few_reads()
    {
        var before = TvOnly();
        var target = InternalOnly();
        var available = Available();
        var applied = false;
        var lateReads = 0;
        var calls = new List<(string Paths, uint Action)>();
        var service = CreateService(
            flags =>
            {
                if (flags == AllPaths) return available;
                if (!applied) return before;
                // The driver still reports the pre-restore topology for a moment.
                return lateReads++ < 3 ? before : target;
            },
            (paths, action) => { calls.Add((Convert.ToBase64String(paths), action)); if (action == 0xA0) applied = true; });

        await service.RestoreAsync(RestoreState(target));

        Assert.Equal(DisplayMode.InternalOnly, service.GetCurrent().Mode);
        // The rollback pair would carry the TV-only path; a late convergence must
        // never reach it after the target was applied.
        Assert.All(calls, call => Assert.Equal(Convert.ToBase64String(PathBytes(0, 20)), call.Paths));
        Assert.Equal(
            new[] { WindowsDisplayService.RestoreValidateFlags, WindowsDisplayService.RestoreApplyFlags },
            calls.Select(call => call.Action));
    }

    [Fact]
    public async Task Restore_verification_waits_until_the_read_is_stable_before_clearing_the_journal()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(_directory, "state", "session.json"))!);
        var journalPath = Path.Combine(_directory, "state", "session.json");
        var store = new JsonSessionJournalStore(journalPath);
        var before = TvOnly();
        var target = InternalOnly();
        var available = Available();
        store.Save(Entry(target));
        var applied = false;
        var lateReads = 0;
        var journalPresentAtVerification = false;
        var service = CreateService(
            flags =>
            {
                if (flags == AllPaths) return available;
                if (!applied) return before;
                if (!journalPresentAtVerification)
                    journalPresentAtVerification = store.Inspect().Status == SessionJournalStatus.Present;
                return lateReads++ < 3 ? before : target;
            },
            (_, action) => { if (action == 0xA0) applied = true; });

        await StartupRecovery.RunAsync(store, (entry, cancellationToken) =>
            service.RestoreAsync(entry.RestoreDisplay!, cancellationToken));

        Assert.True(journalPresentAtVerification, "The journal must remain present while restore verification is still converging.");
        Assert.Equal(SessionJournalStatus.Missing, store.Inspect().Status);
        Assert.Equal(DisplayMode.InternalOnly, service.GetCurrent().Mode);
    }

    [Fact]
    public async Task Unconfirmed_restore_preserves_the_journal_and_never_records_recovered()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(_directory, "state", "session.json"))!);
        var journalPath = Path.Combine(_directory, "state", "session.json");
        var store = new JsonSessionJournalStore(journalPath);
        var before = TvOnly();
        var target = InternalOnly();
        var available = Available();
        var entry = Entry(target);
        store.Save(entry);
        var hash = RescueDecisionStore.ComputeBaselineSha256(entry);
        var decisionPath = Path.Combine(_directory, "rescue-decisions", Guid.NewGuid().ToString("N") + ".json");
        var decisions = new RescueDecisionStore(decisionPath);
        var id = Guid.NewGuid();
        await decisions.InitializeAsync(id, hash);
        Assert.True(await decisions.TryTransitionAsync(id, hash, RescueDecisionState.Armed, RescueDecisionState.RecoveryRequested));
        var service = CreateService(
            flags => flags == AllPaths ? available : before,
            (_, _) => { });
        // The target is applied, but every active-path read still reports the
        // pre-restore topology: the restore can never be confirmed.

        await Assert.ThrowsAsync<InvalidOperationException>(() => StartupRecovery.RunAsync(store,
            (restore, cancellationToken) => service.RestoreAsync(restore.RestoreDisplay!, cancellationToken)));

        Assert.Equal(SessionJournalStatus.Present, store.Inspect().Status);
        var decision = await decisions.ReadAsync(id, hash);
        Assert.NotNull(decision);
        Assert.Equal(RescueDecisionState.RecoveryRequested, decision!.State);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }
}
