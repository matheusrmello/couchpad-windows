using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace CouchPad.Platform.Windows;

/// <summary>
/// Reads and writes the per-monitor DPI scale that Windows keeps under
/// <c>HKCU\Control Panel\Desktop\PerMonitorSettings</c>. The subkey name is a
/// hash of the monitor identity, so it cannot be created here: callers must
/// find an existing key. Non-Windows and any registry error are fail-safe
/// (<see langword="null"/> or <see langword="false"/>), never an exception.
/// </summary>
public static class PerMonitorDpi
{
    public const string SettingsPath = @"Control Panel\Desktop\PerMonitorSettings";

    /// <summary>Maior escala representável no índice legado (DpiValue 4 = 200%).</summary>
    public const int MaximumRegistryPercent = 200;

    private const string DesktopPath = @"Control Panel\Desktop";
    private const string DpiValueName = "DpiValue";
    private const string Win8DpiScalingName = "Win8DpiScaling";
    private const int RecommendedDpiValue = -1;
    private const int FirstCustomDpiValue = 0;
    private const int LastCustomDpiValue = 4;

    private const int PercentStep = 25;
    private const int BasePercent = 100;
    private const int EffectiveDpi = 0;

    // Tipos usados pelo app Configurações para mudar a escala na hora; não
    // constam do enum público de DISPLAYCONFIG_DEVICE_INFO_TYPE.
    private const int GetDpiScale = -3;
    private const int SetDpiScale = -4;

    private const uint WmSettingChange = 0x001A;
    private const uint SmtoAbortIfHung = 0x0002;
    private const uint BroadcastTimeoutMs = 1000;
    private static readonly IntPtr HwndBroadcast = new(0xFFFF);
    private const string WindowMetricsSetting = "WindowMetrics";

    /// <summary>
    /// Returns the unique <c>PerMonitorSettings</c> subkey that starts with
    /// <paramref name="prefix"/> followed by <c>_</c> (the EDID identity), or
    /// <see langword="null"/> when Windows has never stored a DPI profile for
    /// the monitor or more than one key matches.
    /// </summary>
    public static string? FindKey(string prefix) => FindKey(prefix, out _);

    /// <summary>
    /// Unique matching subkey; <paramref name="ambiguous"/> is true when more
    /// than one key matches, so the caller never writes to another monitor's
    /// profile.
    /// </summary>
    public static string? FindKey(string prefix, out bool ambiguous)
    {
        ambiguous = false;
        if (string.IsNullOrWhiteSpace(prefix) || !OperatingSystem.IsWindows())
            return null;

        var wanted = prefix + "_";
        try
        {
            using var settings = Registry.CurrentUser.OpenSubKey(SettingsPath, writable: false);
            if (settings is null)
                return null;

            string? found = null;
            foreach (var name in settings.GetSubKeyNames())
            {
                if (!name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (found is not null)
                {
                    ambiguous = true;
                    return null;
                }
                found = name;
            }

            return found;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Reads the stored scale as a percentage (100..200), or <see langword="null"/>.</summary>
    public static int? ReadPercent(string key) =>
        ReadDpiValue(key) is { } value ? FromDpiValue(value) : null;

    /// <summary>
    /// Stores <paramref name="percent"/> as <c>DpiValue</c>, forces
    /// <c>Win8DpiScaling=1</c> and broadcasts <c>WM_SETTINGCHANGE</c>. Returns
    /// <see langword="false"/> for an unknown scale or any registry failure.
    /// The change may only take effect for apps started afterwards or after a
    /// sign-out.
    /// </summary>
    public static bool Apply(string key, int percent) => Apply(key, percent, out _);

    /// <summary>
    /// Applies <paramref name="percent"/> and, when an effective-scale reader is
    /// supplied, closes the loop: writes an index, measures the per-monitor scale
    /// and adjusts until it matches. <c>DpiValue</c> is an index whose meaning is
    /// not the absolute percentage (it depends on the monitor's recommended
    /// scale), so the written value alone cannot prove the result.
    /// <paramref name="achieved"/> is the measured percentage, or null when the
    /// scale could not be measured.
    /// </summary>
    public static bool Apply(string key, int percent, out int? achieved, Func<int?>? readEffectivePercent = null)
    {
        var result = ApplyAsync(key, percent,
            readEffectivePercent is null ? null : () => Task.FromResult(readEffectivePercent()),
            CancellationToken.None).GetAwaiter().GetResult();
        achieved = result.AchievedPercent;
        return result.Success;
    }

    /// <summary>
    /// Async registry fallback. The settle loop waits with <see cref="Task.Delay(TimeSpan, CancellationToken)"/>
    /// so the caller's thread is not blocked while Windows publishes the scale.
    /// </summary>
    public static async Task<(bool Success, int? AchievedPercent)> ApplyAsync(
        string key, int percent, Func<Task<int?>>? readEffectivePercent = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key) || !OperatingSystem.IsWindows())
            return (false, null);

        try
        {
            return await ApplyCoreAsync(percent,
                () => ReadDpiValue(key),
                value => OperatingSystem.IsWindows() && WriteAndBroadcast(key, value),
                readEffectivePercent,
                TimeSpan.FromMilliseconds(800),
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch
        {
            return (false, null);
        }
    }

    /// <summary>
    /// Closed-loop write. <paramref name="readIndex"/> returns the stored
    /// <c>DpiValue</c>, <paramref name="writeIndex"/> writes one and
    /// <paramref name="readEffectivePercent"/> measures the result. When the
    /// requested percentage is not reachable, the closest measured index stays
    /// applied and <paramref name="achieved"/> reports what Windows really used.
    /// </summary>
    internal static bool ApplyCore(
        int percent,
        Func<int?> readIndex,
        Func<int, bool> writeIndex,
        Func<int?>? readEffectivePercent,
        TimeSpan settle,
        out int? achieved)
    {
        var result = ApplyCoreAsync(percent, readIndex, writeIndex,
            readEffectivePercent is null ? null : () => Task.FromResult(readEffectivePercent()),
            settle, CancellationToken.None).GetAwaiter().GetResult();
        achieved = result.AchievedPercent;
        return result.Success;
    }

    /// <summary>Async closed-loop core; polls with <see cref="Task.Delay(TimeSpan, CancellationToken)"/>.</summary>
    internal static async Task<(bool Success, int? AchievedPercent)> ApplyCoreAsync(
        int percent,
        Func<int?> readIndex,
        Func<int, bool> writeIndex,
        Func<Task<int?>>? readEffectivePercent,
        TimeSpan settle,
        CancellationToken cancellationToken)
    {
        var desired = ToDpiValue(percent);
        if (desired < 0)
            return (false, null);

        if (readEffectivePercent is null)
        {
            // Sem medição não há calibração possível; mantém a gravação nominal.
            return (writeIndex(desired), null);
        }

        var originalIndex = readIndex();
        var current = await readEffectivePercent().ConfigureAwait(false);
        if (current is null)
        {
            // Sem leitura efetiva não há como calibrar; grava o índice nominal.
            return (writeIndex(desired), null);
        }

        if (current == percent)
            return (true, current);

        var observed = new List<(int Index, int Percent)>();
        if (IsKnownIndex(originalIndex))
            observed.Add((originalIndex!.Value, current.Value));

        var order = new List<int>();
        void Consider(int index)
        {
            if (IsKnownIndex(index) && !order.Contains(index))
                order.Add(index);
        }

        // Predição de 25 pontos por índice a partir do estado atual. Se o alvo
        // está abaixo do atual, a escala recomendada (-1) é o único valor que
        // pode ficar abaixo do índice 0, então ela vem logo em seguida.
        var predicted = IsCustomIndex(originalIndex)
            ? originalIndex!.Value + (percent - current.Value) / PercentStep
            : desired;
        Consider(Math.Clamp(predicted, FirstCustomDpiValue, LastCustomDpiValue));
        if (percent < current)
            Consider(RecommendedDpiValue);
        Consider(desired);
        for (var index = FirstCustomDpiValue; index <= LastCustomDpiValue; index++)
            Consider(index);
        Consider(RecommendedDpiValue);

        var last = current.Value;
        var lastIndex = originalIndex;
        var writeFailed = false;
        foreach (var index in order)
        {
            if (observed.Any(point => point.Index == index))
                continue;

            if (!writeIndex(index))
            {
                writeFailed = true;
                break;
            }

            // A mudança de escala não é síncrona com o broadcast: espera ela
            // aparecer, até o orçamento, em vez de dormir um tempo fixo.
            int? read = null;
            var deadline = DateTime.UtcNow + settle;
            while (true)
            {
                read = await readEffectivePercent().ConfigureAwait(false);
                if (read is null || read.Value != last || settle <= TimeSpan.Zero ||
                    DateTime.UtcNow >= deadline)
                    break;
                await Task.Delay(100, cancellationToken).ConfigureAwait(false);
            }
            if (read is not { } measured)
                break;

            last = measured;
            lastIndex = index;
            observed.Add((index, measured));
            if (measured == percent)
                return (true, measured);

            // A escala é monotônica: quando o menor e o maior valores possíveis
            // já foram medidos e ficam do mesmo lado do alvo, não há para onde ir.
            var minimum = observed.Min(point => point.Percent);
            var maximum = observed.Max(point => point.Percent);
            var atFloor = observed.Any(point => point.Index == RecommendedDpiValue) &&
                observed.Any(point => point.Index == FirstCustomDpiValue);
            var atCeiling = observed.Any(point => point.Index == RecommendedDpiValue) &&
                observed.Any(point => point.Index == LastCustomDpiValue);
            if ((minimum > percent && atFloor) || (maximum < percent && atCeiling))
                break;
        }

        if (observed.Count == 0 || writeFailed)
            return (false, null);

        // Mantém o mais próximo; no empate, preserva o índice original.
        var closest = observed
            .OrderBy(point => Math.Abs(point.Percent - percent))
            .ThenBy(point => point.Index == originalIndex ? 0 : 1)
            .ThenBy(point => point.Index)
            .First();
        if (closest.Index != lastIndex && !writeIndex(closest.Index))
            return (false, null);

        return (true, closest.Percent);
    }

    private static bool IsCustomIndex(int? index) =>
        index is >= FirstCustomDpiValue and <= LastCustomDpiValue;

    private static bool IsKnownIndex(int? index) =>
        index is RecommendedDpiValue || IsCustomIndex(index);

    /// <summary>
    /// Escalas que o Windows expõe no seletor por monitor. O valor absoluto é
    /// reconstruído a partir do passo relativo devolvido por
    /// <c>DisplayConfigGetDeviceInfo</c>.
    /// </summary>
    public static readonly int[] ScalePercents =
        [100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500];

    /// <summary>
    /// Escala de um source: os passos são relativos à escala recomendada do
    /// monitor na resolução atual, não percentuais absolutos.
    /// <see cref="CurRel"/> e <see cref="CurrentPercent"/> ficam nulos quando o
    /// driver devolve um valor atual inválido (ex.: sentinela após logon), em
    /// vez de serem presos na faixa.
    /// </summary>
    public readonly record struct ScaleInfo(
        int MinRel,
        int? CurRel,
        int MaxRel,
        int RecommendedPercent,
        int? CurrentPercent,
        int MinimumPercent,
        int MaximumPercent);

    /// <summary>
    /// Lê a escala do source pelo mesmo caminho do app Configurações
    /// (<c>DisplayConfigGetDeviceInfo</c> tipo -3); null quando o driver não
    /// responde. A escala é propriedade do source, não do target.
    /// </summary>
    public static ScaleInfo? GetScale(uint adapterLow, int adapterHigh, uint sourceId)
    {
        if (!OperatingSystem.IsWindows())
            return null;

        try
        {
            var packet = new SourceDpiScaleGet
            {
                Header = new DeviceInfoHeader
                {
                    Type = GetDpiScale,
                    Size = (uint)Marshal.SizeOf<SourceDpiScaleGet>(),
                    AdapterId = new Luid { LowPart = adapterLow, HighPart = adapterHigh },
                    Id = sourceId,
                },
            };
            if (DisplayConfigGetDeviceInfo(ref packet) != 0)
                return null;

            return ParseScale(packet.MinScaleRel, packet.CurScaleRel, packet.MaxScaleRel);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Valida a leitura crua do driver. Faixa incoerente é rejeitada e um valor
    /// atual fora de [min,max] fica desconhecido: nunca é preso nem vira alvo.
    /// </summary>
    internal static ScaleInfo? ParseScale(int minRel, int curRel, int maxRel)
    {
        if (minRel > 0 || maxRel < 0)
            return null;

        var minAbs = Math.Abs(minRel);
        if (minAbs + maxRel >= ScalePercents.Length)
            return null;

        var valid = curRel >= minRel && curRel <= maxRel;
        return new ScaleInfo(
            minRel,
            valid ? curRel : null,
            maxRel,
            ScalePercents[minAbs],
            valid ? ScalePercents[minAbs + curRel] : null,
            ScalePercents[minAbs + minRel],
            ScalePercents[minAbs + maxRel]);
    }

    /// <summary>
    /// Aplica a escala absoluta no source. Percentual fora da faixa do monitor
    /// é preso ao limite e o retorno informa o que o Windows realmente aplicou.
    /// </summary>
    public static bool SetScale(uint adapterLow, int adapterHigh, uint sourceId, int percent,
        out int? appliedPercent, Func<int?>? readEffectivePercent = null)
    {
        appliedPercent = null;
        if (GetScale(adapterLow, adapterHigh, sourceId) is not { } info)
            return false;

        return SetScaleCore(percent, info,
            step => SetScaleRelative(adapterLow, adapterHigh, sourceId, step),
            () => GetScale(adapterLow, adapterHigh, sourceId),
            readEffectivePercent,
            out appliedPercent);
    }

    /// <summary>Async scale apply whose only wait is the caller's settle reader.</summary>
    public static async Task<(bool Success, int? AppliedPercent)> SetScaleAsync(
        uint adapterLow, int adapterHigh, uint sourceId, int percent,
        Func<Task<int?>>? readEffectivePercent = null, CancellationToken cancellationToken = default)
    {
        if (GetScale(adapterLow, adapterHigh, sourceId) is not { } info)
            return (false, null);

        var target = ClampPercent(percent, info);
        if (RelativeStepFor(target, info) is not { } step)
            return (false, null);

        // Só dispensa a escrita quando a leitura atual é válida e já está no
        // alvo; com o atual desconhecido a escrita é sempre tentada.
        if (!(info.CurRel == step && info.CurrentPercent == target))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!SetScaleRelative(adapterLow, adapterHigh, sourceId, step))
                return (false, null);
        }

        if (GetScale(adapterLow, adapterHigh, sourceId) is { CurrentPercent: { } confirmed })
            return (true, confirmed);

        // O device-info pode continuar devolvendo lixo (visto após logon): usa
        // a medição independente ou segue sem confirmação.
        if (readEffectivePercent is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return (true, await readEffectivePercent().ConfigureAwait(false));
        }

        return (true, null);
    }

    /// <summary>
    /// Núcleo testável do apply: escreve, relê e confirma. Um atual
    /// desconhecido nunca dispensa a escrita nem vira percentual efetivo; sem
    /// confirmação independente o retorno fica nulo em vez de assumir o alvo.
    /// </summary>
    internal static bool SetScaleCore(
        int percent,
        ScaleInfo info,
        Func<int, bool> write,
        Func<ScaleInfo?> reread,
        Func<int?>? readEffectivePercent,
        out int? appliedPercent)
    {
        appliedPercent = null;
        var target = ClampPercent(percent, info);
        if (RelativeStepFor(target, info) is not { } step)
            return false;

        // Só dispensa a escrita quando a leitura atual é válida e já está no
        // alvo; com o atual desconhecido a escrita é sempre tentada.
        if (!(info.CurRel == step && info.CurrentPercent == target))
        {
            if (!write(step))
                return false;
        }

        if (reread() is { CurrentPercent: { } confirmed })
        {
            appliedPercent = confirmed;
            return true;
        }

        // O device-info pode continuar devolvendo lixo (visto após logon): usa
        // a medição independente ou segue sem confirmação.
        if (readEffectivePercent is not null && readEffectivePercent() is { } measured)
            appliedPercent = measured;

        return true;
    }

    /// <summary>Escreve o passo relativo bruto (usado pelo rollback).</summary>
    public static bool SetScaleRelative(uint adapterLow, int adapterHigh, uint sourceId, int relativeStep)
    {
        if (!OperatingSystem.IsWindows())
            return false;

        try
        {
            var packet = new SourceDpiScaleSet
            {
                Header = new DeviceInfoHeader
                {
                    Type = SetDpiScale,
                    Size = (uint)Marshal.SizeOf<SourceDpiScaleSet>(),
                    AdapterId = new Luid { LowPart = adapterLow, HighPart = adapterHigh },
                    Id = sourceId,
                },
                ScaleRel = relativeStep,
            };
            return DisplayConfigSetDeviceInfo(ref packet) == 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Passo relativo que representa o percentual dentro da faixa do monitor.</summary>
    internal static int? RelativeStepFor(int percent, ScaleInfo info)
    {
        var target = Array.IndexOf(ScalePercents, percent);
        var recommended = Array.IndexOf(ScalePercents, info.RecommendedPercent);
        if (target < 0 || recommended < 0)
            return null;

        var step = target - recommended;
        return step >= info.MinRel && step <= info.MaxRel ? step : null;
    }

    /// <summary>Percentual absoluto de um passo relativo, para leitura e testes.</summary>
    internal static int? PercentFor(int relativeStep, ScaleInfo info)
    {
        var recommended = Array.IndexOf(ScalePercents, info.RecommendedPercent);
        if (recommended < 0)
            return null;

        var index = recommended + relativeStep;
        return index >= 0 && index < ScalePercents.Length ? ScalePercents[index] : null;
    }

    internal static int ClampPercent(int percent, ScaleInfo info)
    {
        var clamped = Math.Clamp(percent, info.MinimumPercent, info.MaximumPercent);
        if (Array.IndexOf(ScalePercents, clamped) >= 0)
            return clamped;

        // Percentual fora da lista: usa o passo mais próximo dentro da faixa.
        var best = info.MinimumPercent;
        foreach (var candidate in ScalePercents)
        {
            if (candidate < info.MinimumPercent || candidate > info.MaximumPercent)
                continue;
            if (Math.Abs(candidate - percent) < Math.Abs(best - percent))
                best = candidate;
        }
        return best;
    }

    /// <summary>
    /// Effective per-monitor scale in percent for a GDI device such as
    /// <c>\\.\DISPLAY1</c>, read through <c>GetDpiForMonitor</c>; null when the
    /// monitor is not attached or the query fails.
    /// </summary>
    public static int? ReadEffectivePercent(string? deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName) || !OperatingSystem.IsWindows())
            return null;

        try
        {
            var wanted = deviceName.Trim();
            var found = IntPtr.Zero;
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
            {
                var info = new MonitorInfoEx
                {
                    cbSize = Marshal.SizeOf<MonitorInfoEx>(),
                    szDevice = string.Empty,
                };
                if (!GetMonitorInfo(monitor, ref info))
                    return true;
                if (!string.Equals(info.szDevice, wanted, StringComparison.OrdinalIgnoreCase))
                    return true;

                found = monitor;
                return false;
            }, IntPtr.Zero);

            if (found == IntPtr.Zero)
                return null;
            if (GetDpiForMonitor(found, EffectiveDpi, out var dpiX, out _) != 0)
                return null;

            return (int)Math.Round(dpiX * 100.0 / 96.0);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Maps a supported percentage to the Windows <c>DpiValue</c>; unknown scales yield -1.</summary>
    public static int ToDpiValue(int percent) => percent switch
    {
        BasePercent => 0,
        BasePercent + PercentStep => 1,
        BasePercent + (PercentStep * 2) => 2,
        BasePercent + (PercentStep * 3) => 3,
        BasePercent + (PercentStep * 4) => 4,
        _ => -1,
    };

    /// <summary>
    /// Maps a Windows <c>DpiValue</c> to a percentage; -1 (recommended) and any
    /// value outside 0..4 yield <see langword="null"/>.
    /// </summary>
    public static int? FromDpiValue(int value) => value switch
    {
        FirstCustomDpiValue => BasePercent,
        FirstCustomDpiValue + 1 => BasePercent + PercentStep,
        FirstCustomDpiValue + 2 => BasePercent + (PercentStep * 2),
        FirstCustomDpiValue + 3 => BasePercent + (PercentStep * 3),
        LastCustomDpiValue => BasePercent + (PercentStep * 4),
        _ => null,
    };

    /// <summary>Reads the raw <c>DpiValue</c> (-1 means "recommended"), or null when absent.</summary>
    internal static int? ReadDpiValue(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || !OperatingSystem.IsWindows())
            return null;

        try
        {
            using var settings = Registry.CurrentUser.OpenSubKey($@"{SettingsPath}\{key}", writable: false);
            return settings?.GetValue(DpiValueName) switch
            {
                int value => value,
                string text when int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) => parsed,
                _ => null,
            };
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Writes the raw <c>DpiValue</c> and broadcasts the change; used to undo an apply.</summary>
    internal static bool WriteDpiValue(string key, int value)
    {
        if (string.IsNullOrWhiteSpace(key) || !OperatingSystem.IsWindows())
            return false;

        try
        {
            if (!TryWriteDpiValue(key, value))
                return false;

            BroadcastSettingChange();
            return true;
        }
        catch
        {
            return false;
        }
    }

    [SupportedOSPlatform("windows")]
    private static bool WriteAndBroadcast(string key, int value)
    {
        if (!TryWriteDpiValue(key, value))
            return false;

        using var desktop = Registry.CurrentUser.OpenSubKey(DesktopPath, writable: true);
        if (desktop is null)
            return false;
        desktop.SetValue(Win8DpiScalingName, 1, RegistryValueKind.DWord);

        BroadcastSettingChange();
        return true;
    }

    [SupportedOSPlatform("windows")]
    private static bool TryWriteDpiValue(string key, int value)
    {
        using var settings = Registry.CurrentUser.OpenSubKey($@"{SettingsPath}\{key}", writable: true);
        if (settings is null)
            return false;

        settings.SetValue(DpiValueName, value, RegistryValueKind.DWord);
        return true;
    }

    private static void BroadcastSettingChange() => SendMessageTimeout(
        HwndBroadcast, WmSettingChange, IntPtr.Zero, WindowMetricsSetting, SmtoAbortIfHung, BroadcastTimeoutMs, out _);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd, uint msg, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfoHeader
    {
        public int Type;
        public uint Size;
        public Luid AdapterId;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SourceDpiScaleGet
    {
        public DeviceInfoHeader Header;
        public int MinScaleRel;
        public int CurScaleRel;
        public int MaxScaleRel;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SourceDpiScaleSet
    {
        public DeviceInfoHeader Header;
        public int ScaleRel;
    }

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref SourceDpiScaleGet packet);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigSetDeviceInfo(ref SourceDpiScaleSet packet);

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, IntPtr lprcMonitor, IntPtr dwData);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(
        IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfoEx lpmi);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int cbSize;
        public MonitorRect rcMonitor;
        public MonitorRect rcWork;
        public uint dwFlags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }
}
