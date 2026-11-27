using CouchPad.Platform.Windows;

namespace CouchPad.Core.Tests;

/// <summary>
/// Classifies the action passed to the display set seam. Supplied-configuration
/// calls carry SDC_USE_SUPPLIED_DISPLAY_CONFIG (0x20); the topology-flag path
/// never does. Fixtures that exercise the supplied configuration answer the
/// flag call with "not supported" and record nothing, so the previous
/// expectations hold.
/// </summary>
internal static class DisplayCallTestHelpers
{
    internal static bool IsTopology(uint action) => (action & WindowsDisplayService.SdcUseSuppliedConfig) == 0;
}
