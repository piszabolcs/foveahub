using FoveaHub.Startup;

namespace FoveaHub.Tests;

public class WatchdogTests
{
    [Theory]
    [InlineData(0xC0000005, true)]  // access violation, the crash inside the AMD driver on 2026-12-19
    [InlineData(0xC0000409, true)]  // fail fast
    [InlineData(0xE0434352, true)]  // unhandled .NET exception
    [InlineData(0x80131623, true)]  // Environment.FailFast
    [InlineData(0u, false)]         // quit from the tray
    [InlineData(1u, false)]         // Task Manager, taskkill, installer
    [InlineData(0xFFFFFFFF, false)] // Process.Kill, Stop-Process
    [InlineData(0xC000013A, false)] // Ctrl+C
    [InlineData(0xC0000142, false)] // Windows is shutting down
    public void Only_crashes_bring_the_app_back(uint code, bool crash) => Assert.Equal(crash, Watchdog.IsCrash(unchecked((int)code)));

    [Fact]
    public void Restarts_wait_longer_each_time_and_stop_at_the_limit()
    {
        var q = new Queue<DateTime>();
        var t = new DateTime(2026, 12, 19, 12, 0, 0);
        Assert.Equal(5, Watchdog.NextDelay(q, t)?.TotalSeconds);
        Assert.Equal(20, Watchdog.NextDelay(q, t.AddMinutes(1))?.TotalSeconds);
        Assert.Equal(60, Watchdog.NextDelay(q, t.AddMinutes(2))?.TotalSeconds);
        Assert.Null(Watchdog.NextDelay(q, t.AddMinutes(3)));
        Assert.Equal(5, Watchdog.NextDelay(q, t.AddMinutes(30))?.TotalSeconds); // old crashes are forgotten
    }
}