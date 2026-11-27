using System.Globalization;
using System.Text.Json;
using CouchPad.Core.Storage;

namespace CouchPad.Platform.Windows;

/// <summary>
/// Best-effort, local-only trail for the display apply path (no telemetry). It
/// records only API return codes and observable state, never influences the
/// flow and never fails: every write is swallowed.
/// </summary>
internal static class DisplayDiagnostics
{
    private const string FileName = "display-diagnostics.log";
    private static readonly object Gate = new();

    /// <summary>%LOCALAPPDATA%\CouchPad\logs\display-diagnostics.log</summary>
    internal static string FilePath => Path.Combine(AppPaths.LogsDirectory(), FileName);

    /// <summary>Appends one JSON line; any failure is ignored so the display outcome is unchanged.</summary>
    internal static void Write(string evt, params (string Key, object? Value)[] fields)
    {
        try
        {
            var line = new Dictionary<string, object?>(fields.Length + 2)
            {
                ["timestamp"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                ["evt"] = evt,
            };
            foreach (var (key, value) in fields) line[key] = value;

            var directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            lock (Gate)
            {
                File.AppendAllText(FilePath, JsonSerializer.Serialize(line) + Environment.NewLine);
            }
        }
        catch
        {
            // Diagnostics must never hide or change a display operation.
        }
    }
}
