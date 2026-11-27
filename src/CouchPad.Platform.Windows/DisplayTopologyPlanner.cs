using System.Buffers.Binary;
using CouchPad.Core.Display;

namespace CouchPad.Platform.Windows;

/// <summary>
/// Builds an unvalidated CCD path/mode proposal; never calls Windows or changes
/// a display. Instead of assembling a configuration from scratch it transforms
/// the captured active snapshot (a configuration the driver already accepted):
/// only the paths of the selected targets are kept, their mode records are
/// copied and reindexed, and the source desktop positions are rewritten
/// sequentially so a single target never keeps the offset of a wider layout.
/// </summary>
public static class DisplayTopologyPlanner
{
    private const int PathSize = 72;
    private const int ModeSize = 64;
    private const uint InvalidIndex = uint.MaxValue;
    private const uint Active = 1;
    private const uint SourceMode = 1;
    private const uint TargetMode = 2;
    private readonly record struct Key(uint Low, int High, uint Id);
    private readonly record struct BasePath(byte[] Path, byte[]? Modes);

    /// <summary>
    /// Paths plus the mode records they reference. <see cref="ModesResolved"/> is
    /// false when the active snapshot had no usable base for a selected target:
    /// the paths then keep <c>modeInfoIdx = 0xFFFFFFFF</c> and <see cref="Modes"/>
    /// is empty, exactly as before this proposal carried modes.
    /// </summary>
    public sealed record Proposal(DisplayMode Mode, byte[] Paths, byte[] Modes, bool ModesResolved);

    public static Proposal Create(WindowsDisplayService.Snapshot baseline, WindowsDisplayService.Snapshot available, WindowsDisplayService.Target tv, WindowsDisplayService.Target internalDisplay, DisplayMode mode)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(available);
        ArgumentNullException.ThrowIfNull(tv);
        ArgumentNullException.ThrowIfNull(internalDisplay);
        if (mode is not (DisplayMode.TvOnly or DisplayMode.InternalOnly or DisplayMode.Extend or DisplayMode.Mirror))
            throw new ArgumentOutOfRangeException(nameof(mode));
        var current = ReadPaths(baseline, 2);
        var candidates = ReadPaths(available, 1);
        var baselineModes = ReadModes(baseline);
        var availableModes = ReadModes(available);
        var tvKey = new Key(tv.AdapterLow, tv.AdapterHigh, tv.Id);
        var internalKey = new Key(internalDisplay.AdapterLow, internalDisplay.AdapterHigh, internalDisplay.Id);
        if (internalKey == tvKey) throw new InvalidOperationException("Display identities must differ.");
        if (current.Any(p => TargetOf(p) != internalKey && TargetOf(p) != tvKey))
            throw new InvalidOperationException("Unexpected active display.");
        var internalCandidates = candidates.Where(p => TargetOf(p) == internalKey && Read(p, 60) != 0).ToArray();
        var tvCandidates = candidates.Where(p => TargetOf(p) == tvKey && Read(p, 60) != 0).ToArray();
        if (internalCandidates.Length == 0 || tvCandidates.Length == 0) throw new InvalidOperationException("Selected display is unavailable.");
        var activeInternal = current.FirstOrDefault(p => TargetOf(p) == internalKey);
        var activeTv = current.FirstOrDefault(p => TargetOf(p) == tvKey);
        var internalBase = FindBase(activeInternal, internalCandidates, baselineModes, availableModes, activeInternal is null ? null : SourceOf(activeInternal));
        var tvBase = FindBase(activeTv, tvCandidates, baselineModes, availableModes, activeTv is null ? null : SourceOf(activeTv));
        Proposal? proposal;
        if (mode == DisplayMode.TvOnly)
        {
            proposal = tvBase is { } onlyTv ? Build(mode, [onlyTv]) : null;
        }
        else if (mode == DisplayMode.InternalOnly)
        {
            proposal = internalBase is { } onlyInternal ? Build(mode, [onlyInternal]) : null;
        }
        else if (mode == DisplayMode.Extend)
        {
            if (internalBase is { } duplicateInternal && tvBase is { } duplicateTv && SourceOf(duplicateInternal.Path) == SourceOf(duplicateTv.Path))
                throw new InvalidOperationException("No available path pair for this topology.");
            proposal = internalBase is { } extendInternal && tvBase is { } extendTv ? Build(mode, [extendInternal, extendTv]) : null;
        }
        else
        {
            // A clone keeps both targets on a single source; anything else cannot
            // be expressed by trimming the active configuration.
            proposal = internalBase is { } mirrorInternal && tvBase is { } mirrorTv && SourceOf(mirrorInternal.Path) == SourceOf(mirrorTv.Path)
                ? Build(mode, [mirrorInternal, mirrorTv])
                : null;
        }
        return proposal ?? NoModeInfo(mode, current, candidates, tvKey, internalKey);
    }

    /// <summary>
    /// The active snapshot is the only source of truth: it already holds a
    /// configuration the driver accepted. The available enumeration is only a
    /// fallback when the target was not active but still carries a usable mode.
    /// </summary>
    private static BasePath? FindBase(byte[]? active, byte[][] candidates, byte[]? baselineModes, byte[]? availableModes, Key? preferredSource)
    {
        if (active is not null && baselineModes is not null) return new BasePath(active, baselineModes);
        if (availableModes is null) return null;
        var path = candidates
            .OrderByDescending(p => preferredSource is { } source && SourceOf(p) == source)
            .FirstOrDefault();
        return path is null ? null : new BasePath(path, availableModes);
    }

    private static Proposal? Build(DisplayMode mode, BasePath[] kept)
    {
        var sources = new List<byte[]>();
        var targets = new List<byte[]>();
        var sourceSlots = new int[kept.Length];
        var targetSlots = new int[kept.Length];
        for (var i = 0; i < kept.Length; i++)
        {
            var path = kept[i].Path;
            var source = TryMode(kept[i].Modes, Read(path, 12), SourceMode, KeyOf(path, 0));
            var target = TryMode(kept[i].Modes, Read(path, 32), TargetMode, KeyOf(path, 20));
            if (source is null || target is null) return null;
            sourceSlots[i] = IndexOfOrAdd(sources, source);
            targetSlots[i] = IndexOfOrAdd(targets, target);
        }
        // A lone source that keeps the position it had in a larger layout (the TV
        // at 1920,0 in extend, for instance) is rejected by the driver. Lay the
        // kept sources out from the origin, preserving their size and format.
        var x = 0;
        foreach (var source in sources)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(28), (uint)x);
            BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(32), 0);
            x += checked((int)Read(source, 16));
        }
        var output = new byte[kept.Length * PathSize];
        for (var i = 0; i < kept.Length; i++)
        {
            var path = kept[i].Path.AsSpan().ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(path.AsSpan(12), (uint)sourceSlots[i]);
            BinaryPrimitives.WriteUInt32LittleEndian(path.AsSpan(32), (uint)(sources.Count + targetSlots[i]));
            BinaryPrimitives.WriteUInt32LittleEndian(path.AsSpan(68), Read(path, 68) | Active);
            path.CopyTo(output, i * PathSize);
        }
        // Sources first, then targets; the path indices above point accordingly.
        var modes = new byte[(sources.Count + targets.Count) * ModeSize];
        for (var i = 0; i < sources.Count; i++) sources[i].CopyTo(modes, i * ModeSize);
        for (var i = 0; i < targets.Count; i++) targets[i].CopyTo(modes, (sources.Count + i) * ModeSize);
        return new Proposal(mode, output, modes, true);
    }

    /// <summary>
    /// Keeps the previous paths-only behaviour when no captured base carried mode
    /// information: Windows receives the enumeration paths with invalid mode
    /// indices and is free to accept or ignore them.
    /// </summary>
    private static Proposal NoModeInfo(DisplayMode mode, byte[][] current, byte[][] candidates, Key tvKey, Key internalKey)
    {
        var orderedInternal = candidates.Where(p => TargetOf(p) == internalKey && Read(p, 60) != 0)
            .OrderByDescending(p => current.Any(c => TargetOf(c) == internalKey && SourceOf(c) == SourceOf(p))).ToArray();
        var orderedTv = candidates.Where(p => TargetOf(p) == tvKey && Read(p, 60) != 0)
            .OrderByDescending(p => current.Any(c => TargetOf(c) == tvKey && SourceOf(c) == SourceOf(p))).ToArray();
        byte[][] selected;
        if (mode == DisplayMode.TvOnly)
        {
            selected = [orderedTv[0]];
        }
        else if (mode == DisplayMode.InternalOnly)
        {
            selected = [orderedInternal[0]];
        }
        else
        {
            var pairs = from primary in orderedInternal from target in orderedTv
                where (SourceOf(primary) == SourceOf(target)) == (mode == DisplayMode.Mirror)
                select new[] { primary, target };
            selected = pairs.FirstOrDefault() ?? throw new InvalidOperationException("No available path pair for this topology.");
        }
        var output = new byte[selected.Length * PathSize];
        for (var i = 0; i < selected.Length; i++)
        {
            var path = selected[i].AsSpan().ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(path.AsSpan(12), InvalidIndex);
            BinaryPrimitives.WriteUInt32LittleEndian(path.AsSpan(32), InvalidIndex);
            BinaryPrimitives.WriteUInt32LittleEndian(path.AsSpan(68), Read(path, 68) | Active);
            path.CopyTo(output, i * PathSize);
        }
        return new Proposal(mode, output, [], false);
    }

    /// <summary>Copies a referenced mode record, checking it belongs to the path it was reached from.</summary>
    private static byte[]? TryMode(byte[]? modes, uint rawIndex, uint expectedType, Key expectedKey)
    {
        if (modes is null || rawIndex == InvalidIndex) return null;
        var index = rawIndex & 0xFFFF;
        var offset = checked((int)index * ModeSize);
        if (offset + ModeSize > modes.Length) return null;
        if (Read(modes, offset) != expectedType ||
            Read(modes, offset + 4) != expectedKey.Id ||
            Read(modes, offset + 8) != expectedKey.Low ||
            unchecked((int)Read(modes, offset + 12)) != expectedKey.High)
            return null;
        return modes.AsSpan(offset, ModeSize).ToArray();
    }

    private static int IndexOfOrAdd(List<byte[]> records, byte[] record)
    {
        for (var i = 0; i < records.Count; i++)
            if (records[i].AsSpan().SequenceEqual(record)) return i;
        records.Add(record);
        return records.Count - 1;
    }

    private static byte[][] ReadPaths(WindowsDisplayService.Snapshot snapshot, uint flags)
    {
        if (snapshot.SchemaVersion != 1 || snapshot.QueryFlags != flags || snapshot.PathSize != PathSize || snapshot.ModeSize != ModeSize)
            throw new InvalidOperationException("Unsupported display snapshot.");
        var bytes = Convert.FromBase64String(snapshot.PathsBase64);
        if (bytes.Length == 0 || bytes.Length % PathSize != 0) throw new InvalidOperationException("Invalid display paths.");
        return Enumerable.Range(0, bytes.Length / PathSize).Select(i => bytes.AsSpan(i * PathSize, PathSize).ToArray()).ToArray();
    }

    /// <summary>Mode records are optional: an empty snapshot has none to reuse.</summary>
    private static byte[]? ReadModes(WindowsDisplayService.Snapshot snapshot)
    {
        var bytes = Convert.FromBase64String(snapshot.ModesBase64);
        if (bytes.Length == 0) return null;
        if (bytes.Length % ModeSize != 0) throw new InvalidOperationException("Invalid display modes.");
        return bytes;
    }

    private static uint Read(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset));
    private static Key KeyOf(byte[] bytes, int offset) => new(Read(bytes, offset), unchecked((int)Read(bytes, offset + 4)), Read(bytes, offset + 8));
    private static Key SourceOf(byte[] path) => KeyOf(path, 0);
    private static Key TargetOf(byte[] path) => KeyOf(path, 20);
}
