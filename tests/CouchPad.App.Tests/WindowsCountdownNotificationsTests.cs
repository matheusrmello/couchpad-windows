using System.Diagnostics;
using CouchPad.Platform.Windows;

namespace CouchPad.App.Tests;

public sealed class WindowsCountdownNotificationsTests
{
    [Fact]
    public async Task Missing_helper_is_silent_and_does_not_block_automation()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"couchpad-missing-{Guid.NewGuid():N}");
        var helperPath = Path.Combine(directory, "CouchPad.Notifications.Windows.exe");
        using var notifications = new WindowsCountdownNotifications(helperPath);
        var started = Stopwatch.GetTimestamp();

        notifications.Show(TimeSpan.FromSeconds(30), "Mudando para a TV", "Em {0} s");
        notifications.Show(TimeSpan.FromSeconds(20), "Mudando para a TV", "Em {0} s");
        notifications.Cancel();
        notifications.Show(TimeSpan.Zero, "Mudando para a TV", "Em {0} s");
        await Task.Delay(150);

        Assert.False(File.Exists(helperPath));
        Assert.True(Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Failing_helper_is_silent_and_does_not_block_automation()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"couchpad-failing-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var helperPath = Path.Combine(directory, "CouchPad.Notifications.Windows.exe");
        await File.WriteAllTextAsync(helperPath, "not an executable");
        using var notifications = new WindowsCountdownNotifications(helperPath);
        var started = Stopwatch.GetTimestamp();

        notifications.Show(TimeSpan.FromSeconds(30), "Mudando para a TV", "Em {0} s");
        await Task.Delay(150);
        notifications.Cancel();

        Assert.True(Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(2));
        Directory.Delete(directory, recursive: true);
    }
}
