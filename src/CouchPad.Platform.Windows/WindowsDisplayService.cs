using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using CouchPad.Core.Display;
using CouchPad.Core.Automation;

namespace CouchPad.Platform.Windows;

/// <summary>Serviço CCD; escrita opt-in, ainda requer validação em hardware.</summary>
public sealed class WindowsDisplayService : IDisplayService, IDisplayWriteControl
{
    private const uint ActivePaths = 2;
    public const uint AllPaths = 1;
    private const int PathSize = 72, ModeSize = 64, InsufficientBuffer = 122;
    private const int DevModeSize = 220;
    private const uint EnumCurrentSettings = 0xFFFFFFFF;
    private const uint CdsUpdateRegistry = 0x1;
    private const int DispChangeSuccessful = 0;
    private const int DispChangeBadMode = -2;
    private const int BadModeRetries = 2;
    private const int BadModeRetryDelayMs = 250;
    private const long DisplayReadyTimeoutMs = 10_000;
    // The CCD driver completes the topology change asynchronously: SetDisplayConfig
    // can return success while an immediate QueryDisplayConfig still reports the
    // previous topology, and EnumDisplaySettings can still report the old timing.
    // Verification therefore polls until the read converges instead of trusting a
    // single immediate read; the deadline keeps the fail-closed outcome intact.
    private const int DefaultTopologyVerifyTimeoutMs = 6_000;
    private const int DefaultModeVerifyTimeoutMs = 3_000;
    private const int DefaultVerifyPollIntervalMs = 200;
    // Cap the per-verification diagnostics so the local log stays readable.
    private const int DiagnosticsMaxPolls = 8;
    private const uint DisplayDeviceAttachedToDesktop = 0x1;
    private const uint DmPelsWidth = 0x80000, DmPelsHeight = 0x100000, DmDisplayFrequency = 0x400000;
    // Topology flags are the primitive Win+P uses: Windows owns the layout, so
    // it really collapses the paths a supplied configuration leaves active.
    private const uint TopologyInternal = 0x01, TopologyClone = 0x02, TopologyExtend = 0x04, TopologyExternal = 0x08;
    internal const uint SdcUseSuppliedConfig = 0x20;
    internal const uint SdcValidate = 0x40;
    internal const uint SdcApply = 0x80;
    // A driver that cannot express the requested topology through the standard
    // flag answers one of these codes: 31 ERROR_GEN_FAILURE, 50
    // ERROR_NOT_SUPPORTED, 87 ERROR_INVALID_PARAMETER.
    internal const int ErrorGenFailure = 31, ErrorNotSupported = 50, ErrorInvalidParameter = 87;

    internal static int DevModeSizeBytes => Marshal.SizeOf<DevMode>();
    internal static int DisplayDeviceSizeBytes => Marshal.SizeOf<DisplayDevice>();

    private readonly WindowsDisplayOptions _options;
    private readonly RescueTransactionContext? _transaction;
    private readonly bool _recoveryWriter;
    private readonly CancellationTokenSource _writesRevoked = new();
    private readonly Func<uint, Snapshot>? _captureOverride;
    private readonly Func<byte[], byte[], uint, int>? _setOverride;
    private readonly Func<string, byte[]?>? _edidOverride;
    private readonly Func<DisplayModeOption, int>? _changeModeOverride;
    private readonly Lazy<IReadOnlyList<DisplayModeOption>> _edidModes;

    /// <summary>
    /// Test seam: the verification windows are wall-clock deadlines, so tests
    /// shrink them instead of sleeping through the production budget.
    /// </summary>
    internal int TopologyVerifyTimeoutMs { get; set; } = DefaultTopologyVerifyTimeoutMs;

    internal int ModeVerifyTimeoutMs { get; set; } = DefaultModeVerifyTimeoutMs;

    internal int VerifyPollIntervalMs { get; set; } = DefaultVerifyPollIntervalMs;

    /// <summary>
    /// Test seams for the GDI read-back only. The mode reader replaces
    /// <c>EnumDisplaySettings</c> and the resolver replaces the native attached
    /// device lookup; production leaves both null and uses the native calls.
    /// </summary>
    internal Func<string, DisplayModeOption?>? GdiModeReader { get; set; }

    internal Func<string?>? GdiDeviceResolver { get; set; }

    /// <summary>
    /// Diagnostics record the real CCD/GDI calls. The internal test seams replace
    /// those calls, so they run with diagnostics off and tests stay side-effect
    /// free (no writes into %LOCALAPPDATA%).
    /// </summary>
    private bool DiagnosticsEnabled => _setOverride is null;

    public WindowsDisplayService(WindowsDisplayOptions options, RescueTransactionContext? transaction = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _transaction = transaction;
        _edidModes = new Lazy<IReadOnlyList<DisplayModeOption>>(LoadEdidModes);
    }

    private WindowsDisplayService(WindowsDisplayOptions options, RescueTransactionContext transaction, bool recoveryWriter)
        : this(options, transaction) => _recoveryWriter = recoveryWriter;

    internal static WindowsDisplayService ForRecovery(WindowsDisplayOptions options, RescueTransactionContext transaction) =>
        new(options, transaction, recoveryWriter: true);

    internal WindowsDisplayService(WindowsDisplayOptions options, Func<uint, Snapshot> capture, Func<byte[], byte[], uint, int> set,
        RescueTransactionContext? transaction = null) : this(options, transaction)
    {
        _captureOverride = capture ?? throw new ArgumentNullException(nameof(capture));
        _setOverride = set ?? throw new ArgumentNullException(nameof(set));
    }

    internal WindowsDisplayService(WindowsDisplayOptions options, Func<string, byte[]?>? edidOverride) : this(options) =>
        _edidOverride = edidOverride;

    /// <summary>
    /// Test seam: display writes, a fixed EDID and an optional mode-change result,
    /// still with no real hardware. The mode-change override replaces the native
    /// change together with its read-back verification.
    /// </summary>
    internal WindowsDisplayService(WindowsDisplayOptions options, Func<uint, Snapshot> capture, Func<byte[], byte[], uint, int> set,
        Func<string, byte[]?>? edidOverride, Func<DisplayModeOption, int>? changeModeOverride = null) : this(options, capture, set)
    {
        _edidOverride = edidOverride;
        _changeModeOverride = changeModeOverride;
    }

    public DisplayState GetCurrent()
    {
        var all = Capture(AllPaths);
        var target = SelectTarget(all.Targets, _options.DevicePath, _options.EdidManufacturer, _options.EdidProduct, _options.ExactName);
        var selector = _options.InternalDisplay ?? throw new InvalidOperationException("Internal display selector is required.");
        var internalDisplay = SelectTarget(all.Targets, selector.DevicePath, selector.EdidManufacturer, selector.EdidProduct, selector.ExactName);
        return MapState(Capture(ActivePaths), target, internalDisplay);
    }

    public static DisplayState MapState(Snapshot snapshot, Target tv, Target? internalDisplay = null)
    {
        ArgumentNullException.ThrowIfNull(tv);
        if (internalDisplay is not null &&
            (tv.AdapterLow, tv.AdapterHigh, tv.Id) == (internalDisplay.AdapterLow, internalDisplay.AdapterHigh, internalDisplay.Id))
            throw new InvalidOperationException("Display identities must differ.");
        if (snapshot.SchemaVersion != 1 || snapshot.QueryFlags != ActivePaths || snapshot.PathSize != PathSize || snapshot.ModeSize != ModeSize)
            throw new InvalidOperationException("Unsupported display snapshot.");
        var paths = Convert.FromBase64String(snapshot.PathsBase64);
        var modes = Convert.FromBase64String(snapshot.ModesBase64);
        if (paths.Length == 0 || paths.Length % PathSize != 0 || modes.Length % ModeSize != 0)
            throw new InvalidOperationException("Invalid display snapshot.");
        var active = new List<(uint Low, int High, uint Source, bool Tv)>();
        for (var offset = 0; offset < paths.Length; offset += PathSize)
        {
            var isTv = BitConverter.ToUInt32(paths, offset + 20) == tv.AdapterLow && BitConverter.ToInt32(paths, offset + 24) == tv.AdapterHigh && BitConverter.ToUInt32(paths, offset + 28) == tv.Id;
            var isInternal = internalDisplay is not null && BitConverter.ToUInt32(paths, offset + 20) == internalDisplay.AdapterLow &&
                BitConverter.ToInt32(paths, offset + 24) == internalDisplay.AdapterHigh && BitConverter.ToUInt32(paths, offset + 28) == internalDisplay.Id;
            if (internalDisplay is not null && !isTv && !isInternal)
                throw new InvalidOperationException("Unexpected active display.");
            active.Add((BitConverter.ToUInt32(paths, offset), BitConverter.ToInt32(paths, offset + 4), BitConverter.ToUInt32(paths, offset + 8), isTv));
        }
        var tvPaths = active.Where(x => x.Tv).ToArray();
        var primaryPaths = active.Where(x => !x.Tv).ToArray();
        if (tvPaths.Length > 1 || primaryPaths.Length > 1 || (tvPaths.Length == 0 && primaryPaths.Length == 0))
            throw new InvalidOperationException("Unsupported or ambiguous active display topology.");
        var mode = tvPaths.Length == 0 ? DisplayMode.InternalOnly : primaryPaths.Length == 0 ? DisplayMode.TvOnly :
            (tvPaths[0].Low, tvPaths[0].High, tvPaths[0].Source) == (primaryPaths[0].Low, primaryPaths[0].High, primaryPaths[0].Source) ? DisplayMode.Mirror : DisplayMode.Extend;
        return new DisplayState(mode, primaryPaths.Length == 1, tvPaths.Length == 1) { Topology = JsonSerializer.Serialize(snapshot) };
    }

    public Snapshot Capture(uint queryFlags)
    {
        if (queryFlags is not (ActivePaths or AllPaths)) throw new ArgumentOutOfRangeException(nameof(queryFlags));
        if (_captureOverride is not null) return _captureOverride(queryFlags);
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            Check(GetDisplayConfigBufferSizes(queryFlags, out var pathCount, out var modeCount), "GetDisplayConfigBufferSizes");
            var paths = new byte[checked((int)pathCount * PathSize)];
            var modes = new byte[checked((int)modeCount * ModeSize)];
            var p = GCHandle.Alloc(paths, GCHandleType.Pinned);
            var m = GCHandle.Alloc(modes, GCHandleType.Pinned);
            try
            {
                var result = QueryDisplayConfig(queryFlags, ref pathCount, p.AddrOfPinnedObject(), ref modeCount, m.AddrOfPinnedObject(), IntPtr.Zero);
                if (result == InsufficientBuffer) continue;
                Check(result, "QueryDisplayConfig");
                Array.Resize(ref paths, checked((int)pathCount * PathSize));
                Array.Resize(ref modes, checked((int)modeCount * ModeSize));
                var targets = new List<Target>();
                for (var i = 0; i < pathCount; i++)
                {
                    int offset = checked((int)i * PathSize);
                    var info = new TargetName { Header = new Header { Type = 2, Size = (uint)Marshal.SizeOf<TargetName>(), AdapterLow = BitConverter.ToUInt32(paths, offset + 20), AdapterHigh = BitConverter.ToInt32(paths, offset + 24), Id = BitConverter.ToUInt32(paths, offset + 28) }, FriendlyName = "", DevicePath = "" };
                    var status = DisplayConfigGetDeviceInfo(ref info);
                    targets.Add(new Target(info.Header.AdapterLow, info.Header.AdapterHigh, info.Header.Id, status == 0 ? info.DevicePath : null, status == 0 ? info.FriendlyName : null, status == 0 && (info.Flags & 4) != 0 ? info.Manufacturer : null, status == 0 && (info.Flags & 4) != 0 ? info.Product : null, status)
                    {
                        IsActive = (BitConverter.ToUInt32(paths, offset + 68) & 1) != 0,
                        IsAvailable = BitConverter.ToUInt32(paths, offset + 60) != 0,
                        IsHdmi = BitConverter.ToUInt32(paths, offset + 36) == 5,
                    });
                }
                return new Snapshot(1, queryFlags, PathSize, ModeSize, Convert.ToBase64String(paths), Convert.ToBase64String(modes), targets);
            }
            finally { p.Free(); m.Free(); }
        }
        throw new InvalidOperationException("Display configuration changed repeatedly during capture.");
    }

    public static Target SelectTarget(IEnumerable<Target> targets, string devicePath, ushort manufacturer, ushort product, string? exactName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(devicePath);
        var unique = targets.Where(t => t.Status == 0).DistinctBy(t => (t.AdapterLow, t.AdapterHigh, t.Id)).ToArray();
        var matches = unique.Where(t => string.Equals(t.DevicePath, devicePath, StringComparison.OrdinalIgnoreCase) && t.EdidManufacturer == manufacturer && t.EdidProduct == product).ToArray();
        if (matches.Length == 1) return matches[0];
        if (matches.Length > 1) throw new InvalidOperationException("Ambiguous display identity.");
        matches = unique.Where(t => exactName is not null && string.Equals(t.FriendlyName, exactName, StringComparison.OrdinalIgnoreCase)
            && (string.IsNullOrEmpty(t.DevicePath) || t.EdidManufacturer is null || t.EdidProduct is null)
            && (string.IsNullOrEmpty(t.DevicePath) || string.Equals(t.DevicePath, devicePath, StringComparison.OrdinalIgnoreCase))
            && (t.EdidManufacturer is null || t.EdidManufacturer == manufacturer)
            && (t.EdidProduct is null || t.EdidProduct == product)).ToArray();
        return matches.Length == 1 ? matches[0] : throw new InvalidOperationException("Display identity missing or ambiguous.");
    }

    private readonly SemaphoreSlim _writeGate = new(1, 1);

    public IReadOnlyList<DisplayModeOption> GetAvailableModes() => MergeModes(_edidModes.Value, EnumerateWindowsModes());

    /// <summary>Somente o que o EDID anuncia; vazio quando o EDID não está disponível.</summary>
    public IReadOnlyList<DisplayModeOption> GetTvAdvertisedModes() => _edidModes.Value;

    private IReadOnlyList<DisplayModeOption> LoadEdidModes()
    {
        try
        {
            var edid = _edidOverride is not null ? _edidOverride(_options.DevicePath) : EdidReader.ReadForDevice(_options);
            return edid is null ? Array.Empty<DisplayModeOption>() : EdidModeParser.Parse(edid);
        }
        catch
        {
            return Array.Empty<DisplayModeOption>();
        }
    }

    /// <summary>
    /// Merges the modes advertised by the EDID with the modes Windows exposes for
    /// the TV, dropping duplicates and sorting by pixel area then refresh rate
    /// descending. Pure and deterministic.
    /// </summary>
    internal static IReadOnlyList<DisplayModeOption> MergeModes(
        IReadOnlyList<DisplayModeOption> edid,
        IReadOnlyList<DisplayModeOption> windows)
    {
        ArgumentNullException.ThrowIfNull(edid);
        ArgumentNullException.ThrowIfNull(windows);
        var seen = new HashSet<(int Width, int Height, int RefreshHz)>();
        var merged = new List<DisplayModeOption>(edid.Count + windows.Count);
        foreach (var mode in edid.Concat(windows))
        {
            if (mode.Width <= 0 || mode.Height <= 0 || mode.RefreshHz <= 0) continue;
            if (seen.Add((mode.Width, mode.Height, mode.RefreshHz))) merged.Add(mode);
        }
        return merged
            .OrderByDescending(mode => (long)mode.Width * mode.Height)
            .ThenByDescending(mode => mode.RefreshHz)
            .ThenByDescending(mode => mode.Width)
            .ToArray();
    }

    /// <summary>Reads every 32-bit mode Windows exposes for the TV; empty when the TV has no GDI device.</summary>
    private IReadOnlyList<DisplayModeOption> EnumerateWindowsModes()
    {
        if (!OperatingSystem.IsWindows()) return Array.Empty<DisplayModeOption>();
        string? deviceName;
        try
        {
            deviceName = TryResolveGdiDeviceName();
        }
        catch
        {
            return Array.Empty<DisplayModeOption>();
        }
        if (string.IsNullOrEmpty(deviceName)) return Array.Empty<DisplayModeOption>();

        var modes = new List<DisplayModeOption>();
        for (uint index = 0; index < 512; index++)
        {
            var candidate = CreateDevMode();
            if (!EnumDisplaySettingsW(deviceName, index, ref candidate)) break;
            if (candidate.dmBitsPerPel != 32 ||
                candidate.dmPelsWidth == 0 ||
                candidate.dmPelsHeight == 0 ||
                candidate.dmDisplayFrequency == 0)
                continue;
            modes.Add(new DisplayModeOption((int)candidate.dmPelsWidth, (int)candidate.dmPelsHeight, (int)candidate.dmDisplayFrequency));
        }
        return modes;
    }

    public Task<DisplayState> ApplyAsync(DisplayMode mode, DisplayPreference? preference = null, CancellationToken cancellationToken = default)
    {
        if (mode == DisplayMode.Mirror)
        {
            var error = new NotSupportedException("Applying mirrored displays is disabled.");
            DisplayApplyFailure.MarkUnchanged(error);
            throw error;
        }
        if (!_options.AllowWrites || _writesRevoked.IsCancellationRequested)
        {
            var error = new NotSupportedException("Display writes are disabled for this session.");
            DisplayApplyFailure.MarkUnchanged(error);
            throw error;
        }
        if (_setOverride is null && _transaction is null) throw new RescueDecisionUncertainException("A guarded transaction is required.");
        return ApplyWithRevocationAsync(mode, preference, cancellationToken);
    }

    public bool CanApply => _options.AllowWrites && !_writesRevoked.IsCancellationRequested;

    public void DisableNewWrites() => _writesRevoked.Cancel();

    private async Task<DisplayState> ApplyWithRevocationAsync(DisplayMode mode, DisplayPreference? preference, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _writesRevoked.Token);
        var attempted = false;
        try { return await ApplyCoreAsync(mode, preference, linked.Token, () => attempted = true).ConfigureAwait(false); }
        catch (Exception ex) when (!attempted && ex is not RescueDecisionUncertainException)
        {
            DisplayApplyFailure.MarkUnchanged(ex);
            throw;
        }
    }

    private async Task<DisplayState> ApplyCoreAsync(DisplayMode mode, DisplayPreference? preference, CancellationToken cancellationToken, Action markAttempted)
    {
        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var mutation = _transaction is not null
                ? await DisplayMutationLock.AcquireAsync(_transaction.MutationLockPath, cancellationToken).ConfigureAwait(false)
                : null;
            cancellationToken.ThrowIfCancellationRequested();
            await EnsureMutationAllowedAsync(cancellationToken).ConfigureAwait(false);
            var normalized = (preference ?? DisplayPreference.Auto).Normalize();
            var all = Capture(AllPaths);
            var tv = SelectTarget(all.Targets, _options.DevicePath, _options.EdidManufacturer, _options.EdidProduct, _options.ExactName);
            var before = Capture(ActivePaths);
            var selector = _options.InternalDisplay ?? throw new InvalidOperationException("Internal display selector is required.");
            var internalDisplay = SelectTarget(all.Targets, selector.DevicePath, selector.EdidManufacturer, selector.EdidProduct, selector.ExactName);
            var proposal = DisplayTopologyPlanner.Create(before, all, tv, internalDisplay, mode);
            var requestedMode = ResolveRequestedMode(normalized);
            if (DiagnosticsEnabled)
            {
                var ids = FindTvPathIds(proposal.Paths, tv);
                DisplayDiagnostics.Write("apply-begin",
                    ("mode", mode.ToString()),
                    ("requestedMode", requestedMode is null ? null : $"{requestedMode.Width}x{requestedMode.Height}@{requestedMode.RefreshHz}"),
                    ("paths", proposal.Paths.Length / PathSize),
                    ("modes", proposal.Modes.Length / ModeSize),
                    ("modesResolved", proposal.ModesResolved),
                    ("reason", proposal.ModesResolved ? null : "no-mode-info"),
                    ("sourceId", ids?.SourceId),
                    ("targetId", ids?.TargetId));
            }
            // The EDID cached in the registry can be stale: it may report a lower
            // pixel clock or omit a VIC while the sink is already running that
            // mode. Only the active sink is authoritative, so the EDID is
            // consultive — it never blocks the apply, it only refines the
            // classification of a refusal after the change is attempted.
            var advertised = requestedMode is null || IsModeAdvertised(requestedMode, _edidModes.Value);
            // Resolve the per-monitor DPI key before touching the display. Windows
            // only creates that profile after the TV has been configured once, so
            // the scale is best-effort: a missing profile or EDID skip only the
            // scale and never block the display/audio activation.
            var scalePercent = normalized.ScalePercent;
            string? dpiKey = null;
            int? previousDpi = null;
            if (scalePercent is null)
            {
                if (DiagnosticsEnabled)
                    DisplayDiagnostics.Write("scale-skip", ("mode", mode.ToString()), ("reason", "no-scale-requested"));
            }
            else
            {
                byte[]? edid = null;
                string? prefix = null;
                var ambiguous = false;
                try
                {
                    edid = _edidOverride?.Invoke(_options.DevicePath) ?? EdidReader.ReadForDevice(_options);
                    prefix = edid is null ? null : EdidIdentity.BuildDpiPrefix(edid);
                    dpiKey = prefix is null ? null : PerMonitorDpi.FindKey(prefix, out ambiguous);
                    previousDpi = dpiKey is null ? null : PerMonitorDpi.ReadDpiValue(dpiKey);
                }
                catch
                {
                    dpiKey = null;
                    previousDpi = null;
                }
                if (dpiKey is null && DiagnosticsEnabled)
                {
                    DisplayDiagnostics.Write("scale-skip",
                        ("mode", mode.ToString()),
                        ("reason", edid is null
                            ? "edid-unavailable"
                            : prefix is null
                                ? "identity-incomplete"
                                : ambiguous
                                    ? "dpi-key-ambiguous"
                                    : "dpi-key-missing"));
                }
            }

            string? gdiDeviceName = null;
            int? achievedScale = null;
            int? previousScaleRel = null;
            (uint AdapterLow, int AdapterHigh, uint SourceId)? tvSource = null;
            var scaleVia = "device-info";
            DisplayState? after = null;
            var useSuppliedTopology = false;
            await DisplayTransaction.ExecuteAsync(
                async () => useSuppliedTopology = await ValidateTopologyAsync(mode, proposal, cancellationToken),
                async () =>
                {
                    markAttempted();
                    await ApplyTopologyAsync(mode, proposal, useSuppliedTopology, cancellationToken);
                    await EnsureMutationAllowedAsync(cancellationToken);
                    if (requestedMode is not null)
                        gdiDeviceName = await ApplyDisplayModeAsync(requestedMode, advertised, cancellationToken);
                    if (scalePercent is { } scale && dpiKey is not null)
                    {
                        // A escala é propriedade do source e o Windows a aplica na
                        // hora pelo mesmo caminho do app Configurações
                        // (DisplayConfigSetDeviceInfo -4, passo relativo à
                        // recomendada). O registro é só fallback quando o driver
                        // não responde: gravar DpiValue em runtime não aplica nada.
                        var scaleDevice = gdiDeviceName;
                        if (string.IsNullOrEmpty(scaleDevice) && _changeModeOverride is null)
                            scaleDevice = TryResolveAttachedGdiDeviceName();
                        Func<int?>? readEffective = string.IsNullOrEmpty(scaleDevice)
                            ? null
                            : () =>
                            {
                                var percent = PerMonitorDpi.ReadEffectivePercent(scaleDevice);
                                if (percent is null)
                                {
                                    // A topologia pode renumerar o DISPLAYn: re-resolve.
                                    scaleDevice = TryResolveAttachedGdiDeviceName() ?? scaleDevice;
                                    percent = PerMonitorDpi.ReadEffectivePercent(scaleDevice);
                                }
                                return percent;
                            };
                        // Confirmação pós-escrita: o device-info pode devolver lixo
                        // após logon, então a medição espera a escala assentar.
                        Func<Task<int?>>? confirmEffective = readEffective is null
                            ? null
                            : async () =>
                            {
                                await Task.Delay(250, cancellationToken).ConfigureAwait(false);
                                return readEffective();
                            };

                        var activePaths = Capture(ActivePaths);
                        tvSource = FindTvSource(Convert.FromBase64String(activePaths.PathsBase64), tv);
                        var scaleApplied = false;
                        if (tvSource is { } source)
                        {
                            previousScaleRel = PerMonitorDpi.GetScale(
                                source.AdapterLow, source.AdapterHigh, source.SourceId)?.CurRel;
                            var scaleResult = await PerMonitorDpi.SetScaleAsync(
                                source.AdapterLow, source.AdapterHigh, source.SourceId, scale,
                                confirmEffective, cancellationToken).ConfigureAwait(false);
                            scaleApplied = scaleResult.Success;
                            achievedScale = scaleResult.AppliedPercent;
                        }
                        if (!scaleApplied)
                        {
                            scaleVia = "registry";
                            // O índice legado só representa até 200%; acima disso o
                            // fallback fica no teto e o scale-clamped reporta.
                            var registry = await PerMonitorDpi.ApplyAsync(dpiKey,
                                Math.Min(scale, PerMonitorDpi.MaximumRegistryPercent),
                                readEffective is null ? null : () => Task.FromResult(readEffective()),
                                cancellationToken).ConfigureAwait(false);
                            scaleApplied = registry.Success;
                            achievedScale = registry.AchievedPercent;
                        }
                        if (DiagnosticsEnabled)
                        {
                            DisplayDiagnostics.Write("scale-apply",
                                ("mode", mode.ToString()),
                                ("percent", scale),
                                ("effective", achievedScale),
                                ("via", scaleVia),
                                ("index", PerMonitorDpi.ReadDpiValue(dpiKey)),
                                ("previousDpiValue", previousDpi),
                                ("result", scaleApplied));
                            if (scaleApplied && achievedScale is null)
                                DisplayDiagnostics.Write("scale-unverified",
                                    ("mode", mode.ToString()),
                                    ("percent", scale),
                                    ("via", scaleVia));
                            else if (scaleApplied && achievedScale is { } effective && effective != scale)
                                DisplayDiagnostics.Write("scale-clamped",
                                    ("mode", mode.ToString()),
                                    ("percent", scale),
                                    ("effective", effective));
                        }
                        if (!scaleApplied)
                            throw new DisplayApplyException(DisplayApplyErrorCode.ScaleFailed, "Failed to apply the TV display scale.");
                    }
                },
                async () =>
                {
                    after = await WaitForTopologyAsync(mode, cancellationToken);
                    if (requestedMode is not null &&
                        (_changeModeOverride is null || (GdiModeReader is not null && GdiDeviceResolver is not null)))
                        await VerifyDisplayModeAsync(gdiDeviceName!, requestedMode, cancellationToken);
                    // Só o caminho de registro pode ser conferido pelo índice
                    // gravado; no device-info sem leitura confiável a escala fica
                    // explicitamente não verificada (scale-unverified), sem falso
                    // sucesso nem falha por um índice que não vale para ele.
                    if (scalePercent is { } expectedScale && dpiKey is not null && scaleVia == "registry" &&
                        achievedScale is null && PerMonitorDpi.ReadPercent(dpiKey) != expectedScale)
                        throw new DisplayApplyException(DisplayApplyErrorCode.ScaleFailed, "TV display scale verification failed.");
                    await EnsureMutationAllowedAsync(cancellationToken);
                },
                async () =>
                {
                    await RestoreSnapshotAsync(before);
                    if (previousScaleRel is { } rel && tvSource is { } source)
                        PerMonitorDpi.SetScaleRelative(source.AdapterLow, source.AdapterHigh, source.SourceId, rel);
                    if (previousDpi is { } value && dpiKey is not null) PerMonitorDpi.WriteDpiValue(dpiKey, value);
                },
                cancellationToken);
            return after!;
        }
        finally { _writeGate.Release(); }
    }

    private static DisplayModeOption? ResolveRequestedMode(DisplayPreference preference) =>
        preference.Width is { } width && preference.Height is { } height && preference.RefreshHz is { } refresh
            ? new DisplayModeOption(width, height, refresh)
            : null;

    /// <summary>Windows topology flag for the requested mode, the same primitive Win+P uses.</summary>
    internal static uint TopologyFlagFor(DisplayMode mode) => mode switch
    {
        DisplayMode.TvOnly => TopologyExternal,
        DisplayMode.InternalOnly => TopologyInternal,
        DisplayMode.Extend => TopologyExtend,
        DisplayMode.Mirror => TopologyClone,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    /// <summary>
    /// Validate-only call: Windows answers support without touching the display.
    /// SDC_ALLOW_CHANGES is deliberately absent: it is incompatible with a pure
    /// topology flag and makes the driver answer ERROR_INVALID_PARAMETER (87).
    /// </summary>
    internal static uint TopologyValidateFlags(DisplayMode mode) =>
        TopologyFlagFor(mode) | SdcValidate;

    /// <summary>Apply call: Windows picks the paths. No SDC_SAVE_TO_DATABASE.</summary>
    internal static uint TopologyApplyFlags(DisplayMode mode) =>
        TopologyFlagFor(mode) | SdcApply;

    /// <summary>
    /// Supplied configuration: the caller owns the layout through the path
    /// array. This is exactly the rollback pair — SDC_TOPOLOGY_SUPPLIED (0x10)
    /// is deliberately absent because the driver rejects it (87) while
    /// 0x60/0xA0 are proven on hardware. No SDC_ALLOW_CHANGES either.
    /// </summary>
    internal static uint SuppliedValidateFlags => SdcUseSuppliedConfig | SdcValidate;

    internal static uint SuppliedApplyFlags => SdcUseSuppliedConfig | SdcApply;

    /// <summary>Restore reuses the supplied pair: same flags, proven on hardware.</summary>
    internal static uint RestoreValidateFlags => SuppliedValidateFlags;

    internal static uint RestoreApplyFlags => SuppliedApplyFlags;

    /// <summary>
    /// True when the driver refused the topology flag itself, so the supplied
    /// configuration is the documented fallback. Any other code is a real
    /// failure and must not be hidden by the fallback.
    /// </summary>
    internal static bool IsTopologyUnavailable(int error) =>
        error is ErrorGenFailure or ErrorNotSupported or ErrorInvalidParameter;

    public Task RestoreAsync(DisplayState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!_options.AllowWrites) throw new NotSupportedException("Display writes are disabled.");
        if (_setOverride is null && _transaction is null) throw new RescueDecisionUncertainException("A guarded transaction is required.");
        var target = JsonSerializer.Deserialize<Snapshot>(state.Topology ?? throw new InvalidOperationException("Missing display topology."))
            ?? throw new InvalidOperationException("Invalid display topology.");
        return RestoreCoreAsync(target, cancellationToken);
    }

    private async Task RestoreCoreAsync(Snapshot expected, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var mutation = _transaction is not null
                ? await DisplayMutationLock.AcquireAsync(_transaction.MutationLockPath, cancellationToken).ConfigureAwait(false)
                : null;
            cancellationToken.ThrowIfCancellationRequested();
            await EnsureMutationAllowedAsync(cancellationToken).ConfigureAwait(false);
            var before = Capture(ActivePaths);
            // Adapter LUIDs and source ids can change across reboots or driver
            // resets. Rebind the journal snapshot to the current identities
            // before validating or applying anything.
            var target = DisplaySnapshotRehydrator.Rehydrate(expected, Capture(AllPaths));
            if (DisplaySnapshotComparer.SemanticallyEqual(target, before)) return;
            var (paths, modes) = DecodeSnapshot(target);
            await DisplayTransaction.ExecuteAsync(
                async () => await SetConfigurationAsync(paths, modes, RestoreValidateFlags, cancellationToken).ConfigureAwait(false),
                async () =>
                {
                    await SetConfigurationAsync(paths, modes, RestoreApplyFlags, cancellationToken).ConfigureAwait(false);
                    await EnsureMutationAllowedAsync(cancellationToken).ConfigureAwait(false);
                },
                async () =>
                {
                    await VerifySnapshotAsync(target, cancellationToken).ConfigureAwait(false);
                    await EnsureMutationAllowedAsync(cancellationToken).ConfigureAwait(false);
                },
                async () => await RestoreSnapshotAsync(before).ConfigureAwait(false),
                cancellationToken).ConfigureAwait(false);
        }
        finally { _writeGate.Release(); }
    }

    /// <summary>
    /// Reapplies a captured snapshot during rollback. It deliberately does not
    /// receive the activation token: once a write was attempted, the baseline
    /// restore must be allowed to finish and verify even when the activation was
    /// canceled. Aborting that verification by cancellation could leave the
    /// machine on the failed topology. An uncertain rescue decision still
    /// propagates through the gate and stops the rollback.
    /// </summary>
    private async Task RestoreSnapshotAsync(Snapshot snapshot, CancellationToken cancellationToken = default)
    {
        var (paths, modes) = DecodeSnapshot(snapshot);
        await SetConfigurationAsync(paths, modes, RestoreValidateFlags, cancellationToken).ConfigureAwait(false);
        await SetConfigurationAsync(paths, modes, RestoreApplyFlags, cancellationToken).ConfigureAwait(false);
        await VerifySnapshotAsync(snapshot, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Polls the active topology until it matches the restored snapshot or the
    /// same stabilization window used by the apply expires. The CCD driver can
    /// still report the previous topology right after accepting the restore, so
    /// a single read would abort a valid restore and the rollback would reapply
    /// the pre-restore (TV-only) state. Every poll revalidates the journal gate;
    /// an uncertain decision is never swallowed. The wait is cancellable so an
    /// aborted activation does not keep the caller waiting for the full window.
    /// </summary>
    private async Task VerifySnapshotAsync(Snapshot expected, CancellationToken cancellationToken = default)
    {
        var deadline = Environment.TickCount64 + TopologyVerifyTimeoutMs;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await EnsureMutationAllowedAsync(cancellationToken).ConfigureAwait(false);
            if (DisplaySnapshotComparer.SemanticallyEqual(expected, Capture(ActivePaths))) return;
            if (Environment.TickCount64 >= deadline)
                throw new InvalidOperationException("Restored display configuration could not be verified.");
            await Task.Delay(VerifyPollIntervalMs, cancellationToken).ConfigureAwait(false);
        }
    }

    private static (byte[] Paths, byte[] Modes) DecodeSnapshot(Snapshot snapshot)
    {
        if (snapshot.SchemaVersion != 1 || snapshot.QueryFlags != ActivePaths || snapshot.PathSize != PathSize || snapshot.ModeSize != ModeSize)
            throw new InvalidOperationException("Unsupported display snapshot.");
        var paths = Convert.FromBase64String(snapshot.PathsBase64);
        var modes = Convert.FromBase64String(snapshot.ModesBase64);
        if (paths.Length == 0 || paths.Length % PathSize != 0 || modes.Length == 0 || modes.Length % ModeSize != 0)
            throw new InvalidOperationException("Invalid display snapshot.");
        return (paths, modes);
    }

    /// <summary>
    /// Runs one supplied-configuration call with the exact native flags passed
    /// to it: validate and apply are selected from the flags themselves, so the
    /// seam and the local log always show what Windows really received.
    /// </summary>
    private async Task<int> SetConfigurationAsync(byte[] paths, byte[] modes, uint flags,
        CancellationToken cancellationToken)
    {
        var apply = (flags & SdcApply) != 0;
        if (apply && _transaction is not null)
        {
            var result = 0;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            await _transaction.ExecuteIfStateAsync(_recoveryWriter ? RescueDecisionState.RecoveryRequested : RescueDecisionState.Armed,
                () => result = SetConfigurationCore(paths, modes, flags), deadline.Token).ConfigureAwait(false);
            return result;
        }
        if (apply) await EnsureMutationAllowedAsync(cancellationToken).ConfigureAwait(false);
        return SetConfigurationCore(paths, modes, flags);
    }

    private int SetConfigurationCore(byte[] paths, byte[] modes, uint flags)
    {
        var operation = (flags & SdcValidate) != 0 ? "SetDisplayConfig.Validate" : "SetDisplayConfig.Apply";
        if (_setOverride is not null)
        {
            var overridden = _setOverride(paths, modes, flags);
            Check(overridden, operation);
            return overridden;
        }
        var pathPin = GCHandle.Alloc(paths, GCHandleType.Pinned);
        var modePin = GCHandle.Alloc(modes, GCHandleType.Pinned);
        try
        {
            var result = SetDisplayConfig((uint)(paths.Length / PathSize), pathPin.AddrOfPinnedObject(), (uint)(modes.Length / ModeSize), modes.Length == 0 ? IntPtr.Zero : modePin.AddrOfPinnedObject(), flags);
            // Log the raw return code before Check so a failure keeps its evidence.
            var fields = new List<(string, object?)>
            {
                ("action", $"0x{flags:X3}"),
                ("pathsBytes", paths.Length),
                ("modesBytes", modes.Length),
                ("result", result),
            };
            if (result != 0) fields.Add(("win32", result));
            DisplayDiagnostics.Write("setconfig", fields.ToArray());
            Check(result, operation);
            return result;
        }
        finally { pathPin.Free(); modePin.Free(); }
    }

    /// <summary>
    /// Validates the requested topology through the standard Windows flags, the
    /// primitive Win+P uses. A driver that refuses the flag is answered by the
    /// supplied path/mode proposal instead, which keeps the previous behaviour
    /// as the fallback. Returns true when the apply must use the supplied
    /// configuration.
    /// </summary>
    private async Task<bool> ValidateTopologyAsync(DisplayMode mode, DisplayTopologyPlanner.Proposal proposal,
        CancellationToken cancellationToken)
    {
        var flags = TopologyValidateFlags(mode);
        var result = SetTopologyCore(flags);
        LogTopologyApply("validate", mode, "flags", flags, result);
        if (result == 0) return false;
        if (!IsTopologyUnavailable(result)) Check(result, "SetDisplayConfig.ValidateTopology");
        var supplied = await SetConfigurationAsync(proposal.Paths, proposal.Modes, SuppliedValidateFlags,
            cancellationToken).ConfigureAwait(false);
        LogTopologyApply("validate", mode, "supplied", SuppliedValidateFlags, supplied);
        return true;
    }

    /// <summary>
    /// Applies the requested topology. The standard flags own the layout, so
    /// Windows removes the paths a supplied configuration only overwrites; the
    /// supplied configuration is used when validation already reported the flag
    /// unavailable, or when the flag itself becomes unavailable at apply time.
    /// </summary>
    private async Task ApplyTopologyAsync(DisplayMode mode, DisplayTopologyPlanner.Proposal proposal,
        bool useSupplied, CancellationToken cancellationToken)
    {
        if (useSupplied)
        {
            var supplied = await SetConfigurationAsync(proposal.Paths, proposal.Modes, SuppliedApplyFlags,
                cancellationToken).ConfigureAwait(false);
            LogTopologyApply("apply", mode, "supplied", SuppliedApplyFlags, supplied);
            return;
        }
        var flags = TopologyApplyFlags(mode);
        var result = await SetTopologyAsync(flags, cancellationToken).ConfigureAwait(false);
        LogTopologyApply("apply", mode, "flags", flags, result);
        if (result == 0) return;
        if (!IsTopologyUnavailable(result)) Check(result, "SetDisplayConfig.ApplyTopology");
        var validate = await SetConfigurationAsync(proposal.Paths, proposal.Modes, SuppliedValidateFlags,
            cancellationToken).ConfigureAwait(false);
        LogTopologyApply("apply", mode, "supplied", SuppliedValidateFlags, validate);
        var applied = await SetConfigurationAsync(proposal.Paths, proposal.Modes, SuppliedApplyFlags,
            cancellationToken).ConfigureAwait(false);
        LogTopologyApply("apply", mode, "supplied", SuppliedApplyFlags, applied);
    }

    /// <summary>Topology applies share the supplied path's rescue gating.</summary>
    private async Task<int> SetTopologyAsync(uint flags, CancellationToken cancellationToken)
    {
        if (_transaction is null) return SetTopologyCore(flags);
        var result = 0;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        await _transaction.ExecuteIfStateAsync(_recoveryWriter ? RescueDecisionState.RecoveryRequested : RescueDecisionState.Armed,
            () => result = SetTopologyCore(flags), deadline.Token).ConfigureAwait(false);
        return result;
    }

    private int SetTopologyCore(uint flags)
    {
        if (_setOverride is not null) return _setOverride([], [], flags);
        return SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, flags);
    }

    /// <summary>
    /// Records which topology path was used. The flag call carries the raw
    /// return code, so a fallback keeps the evidence that triggered it.
    /// </summary>
    private void LogTopologyApply(string stage, DisplayMode mode, string via, uint flags, int result)
    {
        if (!DiagnosticsEnabled) return;
        DisplayDiagnostics.Write("topology-apply",
            ("stage", stage),
            ("mode", mode.ToString()),
            ("via", via),
            ("flags", $"0x{flags:X3}"),
            ("result", result));
    }

    /// <summary>
    /// True when the requested mode appears in the EDID list. An empty list means
    /// the EDID is unavailable, so the answer stays open. Consultive only: the
    /// EDID is a registry cache that can be stale, so this never blocks an apply.
    /// </summary>
    internal static bool IsModeAdvertised(DisplayModeOption requested, IReadOnlyList<DisplayModeOption> advertised) =>
        advertised.Count == 0 ||
        advertised.Any(mode => mode.Width == requested.Width &&
            mode.Height == requested.Height &&
            RefreshMatches((uint)mode.RefreshHz, requested.RefreshHz));

    /// <summary>
    /// Applies the requested mode. The EDID boolean only classifies a
    /// DISP_CHANGE_BADMODE refusal: a mode the stale EDID does not advertise is
    /// reported as unsupported for the current link, while any other refusal is a
    /// plain rejection.
    /// </summary>
    private async Task<string> ApplyDisplayModeAsync(DisplayModeOption mode, bool advertised,
        CancellationToken cancellationToken)
    {
        if (_changeModeOverride is not null)
        {
            var changeResult = _changeModeOverride(mode);
            // The read-back seam still runs through VerifyDisplayMode when a
            // mode reader is configured; hand it the device name the real
            // apply would have used.
            var appliedName = changeResult == DispChangeSuccessful && GdiDeviceResolver is not null
                ? GdiDeviceResolver() ?? string.Empty
                : string.Empty;
            return ClassifyModeChange(changeResult, appliedName, mode, advertised);
        }

        var deviceName = await WaitForDisplayReadyAsync(TryResolveAttachedGdiDeviceName, mode, cancellationToken)
            .ConfigureAwait(false);
        if (DiagnosticsEnabled)
            DisplayDiagnostics.Write("mode-begin",
                ("device", deviceName),
                ("width", mode.Width),
                ("height", mode.Height),
                ("hz", mode.RefreshHz));
        var devMode = FindDisplayMode(deviceName, mode) ?? throw DisplayApplyException.ForMode(
            DisplayApplyErrorCode.UnsupportedMode,
            mode,
            $"Requested TV display mode {mode.Width}x{mode.Height}@{mode.RefreshHz} Hz is unavailable.");

        devMode.dmFields |= DmPelsWidth | DmPelsHeight | DmDisplayFrequency;
        var result = ChangeDisplaySettingsExW(deviceName, ref devMode, IntPtr.Zero, CdsUpdateRegistry, IntPtr.Zero);
        LogModeResult(deviceName, result, 0);
        for (var retry = 0; result == DispChangeBadMode && retry < BadModeRetries; retry++)
        {
            // A just-attached TV can answer DISP_CHANGE_BADMODE while Windows is
            // still publishing its modes, so re-resolve the device and retry.
            await Task.Delay(BadModeRetryDelayMs, cancellationToken).ConfigureAwait(false);
            deviceName = TryResolveAttachedGdiDeviceName() ?? throw DisplayApplyException.ForMode(
                DisplayApplyErrorCode.DisplayNotReady, mode, "TV display is no longer attached to the desktop.", result);
            result = ChangeDisplaySettingsExW(deviceName, ref devMode, IntPtr.Zero, CdsUpdateRegistry, IntPtr.Zero);
            LogModeResult(deviceName, result, retry + 1);
        }

        return ClassifyModeChange(result, deviceName, mode, advertised);
    }

    /// <summary>Records the mode-change return code together with the mode Windows reports right after it.</summary>
    private void LogModeResult(string deviceName, int result, int attempt)
    {
        if (!DiagnosticsEnabled) return;
        var current = CreateDevMode();
        var read = EnumDisplaySettingsW(deviceName, EnumCurrentSettings, ref current);
        DisplayDiagnostics.Write("mode-result",
            ("device", deviceName),
            ("attempt", attempt),
            ("result", result),
            ("current", read ? $"{current.dmPelsWidth}x{current.dmPelsHeight}@{current.dmDisplayFrequency}" : null));
    }

    private static string ClassifyModeChange(int result, string deviceName, DisplayModeOption mode, bool advertised)
    {
        if (result == DispChangeSuccessful) return deviceName;
        // DISP_CHANGE_BADMODE after the retries means the sink refused a mode
        // Windows still lists. When the (possibly outdated) EDID does not
        // advertise it either, the current link is the likely limit; the UI maps
        // that code to the signal-input guidance.
        if (result == DispChangeBadMode && !advertised)
            throw DisplayApplyException.ForMode(
                DisplayApplyErrorCode.UnsupportedMode,
                mode,
                $"The active TV sink refused {mode.Width}x{mode.Height}@{mode.RefreshHz} Hz and the EDID does not advertise it.",
                result);
        throw DisplayApplyException.ForMode(
            DisplayApplyErrorCode.ModeRejected, mode, $"Changing the TV display mode failed ({result}).", result);
    }

    private DevMode? FindDisplayMode(string deviceName, DisplayModeOption mode)
    {
        for (uint index = 0; ; index++)
        {
            var candidate = CreateDevMode();
            if (!EnumDisplaySettingsW(deviceName, index, ref candidate)) return null;
            if (candidate.dmPelsWidth == (uint)mode.Width &&
                candidate.dmPelsHeight == (uint)mode.Height &&
                RefreshMatches(candidate.dmDisplayFrequency, mode.RefreshHz))
                return candidate;
        }
    }

    /// <summary>
    /// Polls the active topology until it matches the requested mode or the
    /// deadline expires. Windows accepts the CCD apply before the driver has
    /// finished deactivating the previous target, so an immediate single read
    /// can still report the old topology and would abort a valid activation.
    /// The window only widens stabilization: if the topology never converges
    /// the apply still fails closed and the caller rolls back.
    /// </summary>
    private async Task<DisplayState> WaitForTopologyAsync(DisplayMode mode, CancellationToken cancellationToken)
    {
        var deadline = Environment.TickCount64 + TopologyVerifyTimeoutMs;
        var poll = 0;
        while (true)
        {
            // Keep revocation responsive while waiting: a revoked writer or a
            // journal that no longer permits mutation must abort immediately.
            cancellationToken.ThrowIfCancellationRequested();
            await EnsureMutationAllowedAsync(cancellationToken).ConfigureAwait(false);
            var after = GetCurrent();
            LogTopologyPoll(poll, after);
            poll++;
            if (after.Mode == mode) return after;
            if (Environment.TickCount64 >= deadline)
                throw new DisplayApplyException(DisplayApplyErrorCode.TopologyVerificationFailed, "Display verification failed.");
            await Task.Delay(VerifyPollIntervalMs, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Records the observed topology and the active path count of the first
    /// polls. The extra capture is read-only and ignored on failure so the
    /// verification outcome never depends on diagnostics.
    /// </summary>
    private void LogTopologyPoll(int poll, DisplayState observed)
    {
        if (!DiagnosticsEnabled || poll >= DiagnosticsMaxPolls) return;
        DisplayDiagnostics.Write("apply-verify",
            ("mode", observed.Mode.ToString()),
            ("poll", poll),
            ("primaryActive", observed.PrimaryActive),
            ("tvActive", observed.TvActive));
        try
        {
            var active = Capture(ActivePaths);
            DisplayDiagnostics.Write("verify-poll",
                ("mode", observed.Mode.ToString()),
                ("activePaths", Convert.FromBase64String(active.PathsBase64).Length / PathSize),
                ("poll", poll));
        }
        catch (Exception ex)
        {
            DisplayDiagnostics.Write("verify-poll",
                ("mode", observed.Mode.ToString()),
                ("activePaths", null),
                ("error", ex.GetType().Name),
                ("poll", poll));
        }
    }

    /// <summary>
    /// Locates the TV path in an encoded proposal and returns its source/target
    /// ids (DISPLAYCONFIG_PATH_INFO sourceInfo.id and targetInfo.id).
    /// </summary>
    /// <summary>Adapter LUID e source id que hoje alimentam a TV (a escala é do source).</summary>
    private static (uint AdapterLow, int AdapterHigh, uint SourceId)? FindTvSource(byte[] paths, Target tv)
    {
        for (var offset = 0; offset + PathSize <= paths.Length; offset += PathSize)
        {
            if (BitConverter.ToUInt32(paths, offset + 20) != tv.AdapterLow ||
                BitConverter.ToInt32(paths, offset + 24) != tv.AdapterHigh ||
                BitConverter.ToUInt32(paths, offset + 28) != tv.Id)
                continue;
            return (BitConverter.ToUInt32(paths, offset), BitConverter.ToInt32(paths, offset + 4),
                BitConverter.ToUInt32(paths, offset + 8));
        }
        return null;
    }

    private static (uint SourceId, uint TargetId)? FindTvPathIds(byte[] paths, Target tv)
    {
        for (var offset = 0; offset + PathSize <= paths.Length; offset += PathSize)
        {
            if (BitConverter.ToUInt32(paths, offset + 20) != tv.AdapterLow ||
                BitConverter.ToInt32(paths, offset + 24) != tv.AdapterHigh ||
                BitConverter.ToUInt32(paths, offset + 28) != tv.Id)
                continue;
            return (BitConverter.ToUInt32(paths, offset + 8), BitConverter.ToUInt32(paths, offset + 28));
        }
        return null;
    }

    /// <summary>
    /// Same asynchronous-read caveat as the topology: the GDI current mode can
    /// still report the previous timing right after the change is accepted, so
    /// the read-back polls for a short window before failing closed.
    /// </summary>
    internal async Task VerifyDisplayModeAsync(string deviceName, DisplayModeOption mode,
        CancellationToken cancellationToken = default)
    {
        var deadline = Environment.TickCount64 + ModeVerifyTimeoutMs;
        var pollInterval = Math.Max(1, VerifyPollIntervalMs);
        long? lastResolve = null;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (DisplayModeMatches(deviceName, mode)) return;
            if (Environment.TickCount64 >= deadline)
                throw DisplayApplyException.ForMode(
                    DisplayApplyErrorCode.ModeVerificationFailed, mode, "TV display mode verification failed.");
            // An HDMI re-enumeration can rename DISPLAYn after the mode change,
            // so the name that answered at apply time may stop existing. Resolve
            // the current name and retry it immediately: a renamed device is a
            // stale-name read, not a rejected mode, and must not trigger a
            // rollback. Re-resolving is paced to one attempt per poll interval,
            // so a flapping name cannot spin the loop until the deadline.
            var now = Environment.TickCount64;
            if (lastResolve is null || now - lastResolve >= pollInterval)
            {
                lastResolve = now;
                var currentName = (GdiDeviceResolver ?? TryResolveAttachedGdiDeviceName)();
                if (!string.IsNullOrEmpty(currentName) &&
                    !string.Equals(currentName, deviceName, StringComparison.OrdinalIgnoreCase))
                {
                    deviceName = currentName;
                    continue;
                }
            }
            await Task.Delay(pollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    private bool DisplayModeMatches(string deviceName, DisplayModeOption mode)
    {
        if (GdiModeReader is not null)
        {
            var current = GdiModeReader(deviceName);
            return current is not null &&
                current.Width == mode.Width &&
                current.Height == mode.Height &&
                RefreshMatches((uint)current.RefreshHz, mode.RefreshHz);
        }
        var devMode = CreateDevMode();
        return EnumDisplaySettingsW(deviceName, EnumCurrentSettings, ref devMode) &&
            devMode.dmPelsWidth == (uint)mode.Width &&
            devMode.dmPelsHeight == (uint)mode.Height &&
            RefreshMatches(devMode.dmDisplayFrequency, mode.RefreshHz);
    }

    /// <summary>
    /// Waits up to 10 s for the TV to be attached to the desktop and answer with a
    /// usable current mode. The device is re-resolved on every poll because a TV
    /// can attach or re-enumerate after the CCD apply.
    /// </summary>
    private static async Task<string> WaitForDisplayReadyAsync(Func<string?> resolveDevice, DisplayModeOption mode,
        CancellationToken cancellationToken = default)
    {
        var deadline = Environment.TickCount64 + DisplayReadyTimeoutMs;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var deviceName = resolveDevice();
            if (!string.IsNullOrEmpty(deviceName))
            {
                var current = CreateDevMode();
                if (EnumDisplaySettingsW(deviceName, EnumCurrentSettings, ref current) &&
                    current.dmPelsWidth > 0 && current.dmPelsHeight > 0)
                    return deviceName;
            }
            if (Environment.TickCount64 >= deadline)
                throw DisplayApplyException.ForMode(
                    DisplayApplyErrorCode.DisplayNotReady, mode, "TV display did not become ready.");
            await Task.Delay(50, cancellationToken).ConfigureAwait(false);
        }
    }

    // EDID timings round 59.94 Hz to 60, so an exact match is too strict.
    private static bool RefreshMatches(uint actual, int expected) => Math.Abs((long)actual - expected) <= 1;

    /// <summary>Read-only lookup used to enumerate modes; may fall back to a detached adapter.</summary>
    private string? TryResolveGdiDeviceName()
    {
        var monitorId = ExtractMonitorId(_options.DevicePath);
        string? fallback = null;
        for (uint adapterIndex = 0; ; adapterIndex++)
        {
            var adapter = CreateDisplayDevice();
            if (!EnumDisplayDevicesW(null, adapterIndex, ref adapter, 0)) break;
            if (!AdapterMatchesTvDevice(monitorId, adapter)) continue;
            if (IsAttachedToDesktop(adapter.StateFlags)) return adapter.DeviceName;
            fallback ??= adapter.DeviceName;
        }
        return fallback;
    }

    /// <summary>
    /// Resolver for display writes: only an adapter attached to the desktop is
    /// safe. A detached adapter answers DISP_CHANGE_BADMODE, so callers treat
    /// "none attached" as <see cref="DisplayApplyErrorCode.DisplayNotReady"/>.
    /// </summary>
    private string? TryResolveAttachedGdiDeviceName()
    {
        var monitorId = ExtractMonitorId(_options.DevicePath);
        for (uint adapterIndex = 0; ; adapterIndex++)
        {
            var adapter = CreateDisplayDevice();
            if (!EnumDisplayDevicesW(null, adapterIndex, ref adapter, 0)) return null;
            if (AdapterMatchesTvDevice(monitorId, adapter) && IsAttachedToDesktop(adapter.StateFlags))
                return adapter.DeviceName;
        }
    }

    private bool AdapterMatchesTvDevice(string? monitorId, DisplayDevice adapter)
    {
        if (IsTvDevice(monitorId, adapter.DeviceID, adapter.DeviceString)) return true;
        for (uint monitorIndex = 0; ; monitorIndex++)
        {
            var monitor = CreateDisplayDevice();
            if (!EnumDisplayDevicesW(adapter.DeviceName, monitorIndex, ref monitor, 0)) return false;
            if (IsTvDevice(monitorId, monitor.DeviceID, monitor.DeviceString)) return true;
        }
    }

    private static bool IsAttachedToDesktop(uint stateFlags) =>
        (stateFlags & DisplayDeviceAttachedToDesktop) != 0;

    private bool IsTvDevice(string? monitorId, string? deviceId, string? deviceString)
    {
        if (!string.IsNullOrEmpty(deviceId))
        {
            if (!string.IsNullOrEmpty(_options.DevicePath) &&
                string.Equals(deviceId, _options.DevicePath, StringComparison.OrdinalIgnoreCase))
                return true;
            if (!string.IsNullOrEmpty(monitorId) &&
                deviceId.Contains(monitorId, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return !string.IsNullOrEmpty(_options.ExactName) &&
            !string.IsNullOrEmpty(deviceString) &&
            string.Equals(deviceString, _options.ExactName, StringComparison.OrdinalIgnoreCase);
    }

    private static string? ExtractMonitorId(string? devicePath)
    {
        const string marker = "DISPLAY#";
        if (string.IsNullOrEmpty(devicePath)) return null;
        var start = devicePath.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;
        start += marker.Length;
        var end = devicePath.IndexOf('#', start);
        return end > start ? devicePath[start..end] : null;
    }

    private static DevMode CreateDevMode() => new()
    {
        dmDeviceName = string.Empty,
        dmFormName = string.Empty,
        dmSize = (ushort)DevModeSize,
    };

    private static DisplayDevice CreateDisplayDevice() => new()
    {
        cb = Marshal.SizeOf<DisplayDevice>(),
        DeviceName = string.Empty,
        DeviceString = string.Empty,
        DeviceID = string.Empty,
        DeviceKey = string.Empty,
    };

    private async Task EnsureMutationAllowedAsync(CancellationToken cancellationToken)
    {
        if (_setOverride is not null && _transaction is null) return;
        if (_transaction is null) throw new RescueDecisionUncertainException("A guarded transaction is required.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            await _transaction.RequireAsync(
                _recoveryWriter ? RescueDecisionState.RecoveryRequested : RescueDecisionState.Armed,
                deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new RescueDecisionUncertainException("Rescue decision could not be verified in time.", ex);
        }
    }

    [DllImport("user32.dll")]
    private static extern int SetDisplayConfig(uint pathCount, IntPtr paths, uint modeCount, IntPtr modes, uint flags);
    private static void Check(int error, string operation)
    {
        if (error == 0) return;
        var exception = new Win32Exception(error);
        exception.Data[RescueFailureLog.NativeOperationKey] = operation;
        throw exception;
    }
    public sealed record Target(uint AdapterLow, int AdapterHigh, uint Id, string? DevicePath, string? FriendlyName, ushort? EdidManufacturer, ushort? EdidProduct, int Status)
    {
        [System.Text.Json.Serialization.JsonIgnore] public bool IsActive { get; init; }
        [System.Text.Json.Serialization.JsonIgnore] public bool IsAvailable { get; init; }
        [System.Text.Json.Serialization.JsonIgnore] public bool IsHdmi { get; init; }
    }
    public sealed record Snapshot(int SchemaVersion, uint QueryFlags, int PathSize, int ModeSize, string PathsBase64, string ModesBase64, List<Target> Targets);
    [StructLayout(LayoutKind.Sequential)] private struct Header { public uint Type, Size, AdapterLow; public int AdapterHigh; public uint Id; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct TargetName { public Header Header; public uint Flags, Technology; public ushort Manufacturer, Product; public uint Connector; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string FriendlyName; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DevicePath; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }
    // DEVMODEW: 64 name + 8 versions + 4 fields + 16 printer/position + 10 extras
    // + 64 form + 2 logpixels + 12 mode + 8 flags/frequency + 32 icm/panning = 220.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public uint dmFields;
        public DevModePosition Position;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public ushort dmLogPixels;
        public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public uint dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct DevModePosition { public int X, Y; public uint Orientation, FixedOutput; }
    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint paths, IntPtr pathInfo, ref uint modes, IntPtr modeInfo, IntPtr topology);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int DisplayConfigGetDeviceInfo(ref TargetName request);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevicesW(string? deviceName, uint devNum, ref DisplayDevice displayDevice, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplaySettingsW(string deviceName, uint modeNum, ref DevMode devMode);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettingsExW(string? deviceName, ref DevMode devMode, IntPtr hwnd, uint flags, IntPtr param);
}

public sealed record WindowsDisplayOptions(string DevicePath, ushort EdidManufacturer, ushort EdidProduct, string? ExactName = null, bool AllowWrites = false, DisplaySelector? InternalDisplay = null);
public sealed record DisplaySelector(string DevicePath, ushort EdidManufacturer, ushort EdidProduct, string? ExactName = null);
