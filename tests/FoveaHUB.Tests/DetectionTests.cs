using FoveaHub.Collection;
using FoveaHub.Detection;
using FoveaHub.Settings;

namespace FoveaHub.Tests;

public class FrameAggregatorTests
{
    private const double Tps = 1000; // 1 tick = 1 ms, keeps the arithmetic readable

    private static (FrameAggregator agg, Action<long> setNow) Make()
    {
        long now = 0;
        var agg = new FrameAggregator(() => now, Tps);
        return (agg, t => now = t);
    }

    private static void Feed(FrameAggregator agg, Action<long> setNow, int pid, double ms, int count, ref long ts, double? gpuMs = null)
    {
        for (int i = 0; i < count; i++)
        {
            ts += (long)Math.Round(ms);
            setNow(ts);
            agg.Add(new FrameSample(pid, "game.exe", ts, ms, gpuMs));
        }
    }

    [Fact]
    public void Steady_10ms_frames_give_100_fps()
    {
        var (agg, setNow) = Make();
        long ts = 0;
        Feed(agg, setNow, 1, 10, 500, ref ts);
        var s = agg.Stats(1, 5)!;
        Assert.Equal(100, s.Fps!.Value, 0);
        Assert.Equal(10, s.FrametimeMs!.Value, 3);
        Assert.Equal(100, s.Low1Fps!.Value, 3);
        Assert.Null(s.Low01Fps); // fewer than 1000 frames
    }

    [Fact]
    public void One_percent_low_uses_the_slowest_frames()
    {
        var (agg, setNow) = Make();
        long ts = 0;
        // 990 frames of 9 ms + 10 frames of 50 ms = 1000 frames, 9.41 s: all inside the 10 s buffer
        Feed(agg, setNow, 1, 9, 495, ref ts);
        Feed(agg, setNow, 1, 50, 10, ref ts);
        Feed(agg, setNow, 1, 9, 495, ref ts);
        var s = agg.Stats(1, 5)!;
        Assert.Equal(1000.0 / 50, s.Low1Fps!.Value, 3);   // top 1% = the ten 50 ms frames
        Assert.Equal(1000.0 / 50, s.Low01Fps!.Value, 3);  // top 0.1% = one 50 ms frame
        Assert.Equal(9, s.P99FrametimeMs!.Value, 3);      // 99th percentile is still a 9 ms frame (index 989)
        Assert.Equal(1000.0 / 9, s.Fps!.Value, 0);        // last second is clean
    }

    [Fact]
    public void Fewer_than_100_frames_gives_null_low()
    {
        var (agg, setNow) = Make();
        long ts = 0;
        Feed(agg, setNow, 1, 16, 50, ref ts);
        Assert.Null(agg.Stats(1, 5)!.Low1Fps);
    }

    [Fact]
    public void Silent_process_reports_zero_fps()
    {
        var (agg, setNow) = Make();
        long ts = 0;
        Feed(agg, setNow, 1, 10, 200, ref ts);
        setNow(ts + 3000);
        Assert.Equal(0, agg.Stats(1, 5)!.Fps);
        Assert.Equal(0, agg.Candidates().Single().Fps);
    }

    [Fact]
    public void Candidates_report_gpu_busy_share()
    {
        var (agg, setNow) = Make();
        long ts = 0;
        Feed(agg, setNow, 7, 10, 200, ref ts, gpuMs: 8);
        var c = agg.Candidates().Single();
        Assert.Equal(80, c.GpuBusyPct!.Value, 1);
    }
}

public class GameDetectorTests
{
    private static Candidate C(int pid, string name, double fps, double? gpuBusy = 50) => new(pid, name, fps, gpuBusy, 0);

    private static GameDetector Make(Action<DetectionSettings>? tweak = null)
    {
        var s = new DetectionSettings();
        tweak?.Invoke(s);
        return new GameDetector(s);
    }

    [Fact]
    public void Goes_active_after_detect_seconds_with_fps_and_gpu_load()
    {
        var d = Make();
        var game = new[] { C(10, "game.exe", 60) };
        for (double t = 0; t < 4.9; t += 0.25) d.Tick(t, game, 80, _ => true);
        Assert.Equal(OverlayState.Idle, d.State);
        d.Tick(5.0, game, 80, _ => true);
        Assert.Equal(OverlayState.Active, d.State);
        Assert.Equal(10, d.GamePid);
    }

    [Fact]
    public void Low_gpu_load_stays_idle()
    {
        var d = Make();
        var app = new[] { C(10, "someapp.exe", 60) };
        for (double t = 0; t < 10; t += 0.25) d.Tick(t, app, 10, _ => true);
        Assert.Equal(OverlayState.Idle, d.State);
    }

    [Fact]
    public void Light_game_with_its_own_video_memory_is_detected_despite_low_gpu_load()
    {
        var d = Make();
        var game = new[] { C(10, "LOTF2-Win64-Shipping.exe", 60) };
        for (double t = 0; t <= 5.5; t += 0.25) d.Tick(t, game, 35, _ => true, vramMbOf: pid => pid == 10 ? 3900 : null);
        Assert.Equal(OverlayState.Active, d.State);
        Assert.Equal("LOTF2-Win64-Shipping.exe", d.GameName);

        var small = Make();
        var app = new[] { C(11, "someapp.exe", 60) };
        for (double t = 0; t <= 10; t += 0.25) small.Tick(t, app, 35, _ => true, vramMbOf: _ => 400);
        Assert.Equal(OverlayState.Idle, small.State); // a light app with little video memory stays idle
    }

    [Fact]
    public void Browser_video_never_activates()
    {
        var d = Make();
        var edge = new[] { C(10, "msedge.exe", 60) };
        for (double t = 0; t < 10; t += 0.25) d.Tick(t, edge, 90, _ => true);
        Assert.Equal(OverlayState.Idle, d.State);
    }

    [Fact]
    public void User_blacklist_without_exe_suffix_works()
    {
        var d = Make(s => s.Blacklist.Add("Tool"));
        var tool = new[] { C(10, "tool.exe", 120) };
        for (double t = 0; t < 10; t += 0.25) d.Tick(t, tool, 90, _ => true);
        Assert.Equal(OverlayState.Idle, d.State);
    }

    [Fact]
    public void Whitelisted_activates_in_two_seconds_without_gpu_condition()
    {
        var d = Make(s => s.Whitelist.Add("indie.exe"));
        var g = new[] { C(10, "indie.exe", 60) };
        for (double t = 0; t <= 2.0; t += 0.25) d.Tick(t, g, 5, _ => true);
        Assert.Equal(OverlayState.Active, d.State);
    }

    [Fact]
    public void Dip_in_fps_resets_detection()
    {
        var d = Make();
        d.Tick(0, [C(10, "game.exe", 60)], 80, _ => true);
        d.Tick(3, [C(10, "game.exe", 60)], 80, _ => true);
        d.Tick(3.25, [C(10, "game.exe", 5)], 80, _ => true);
        d.Tick(5.5, [C(10, "game.exe", 60)], 80, _ => true);
        Assert.Equal(OverlayState.Idle, d.State);
        d.Tick(10.5, [C(10, "game.exe", 60)], 80, _ => true);
        Assert.Equal(OverlayState.Active, d.State);
    }

    [Fact]
    public void Picks_the_process_with_most_gpu_work_not_highest_fps()
    {
        var d = Make();
        var both = new[] { C(10, "game.exe", 60, gpuBusy: 90), C(20, "chatapp.exe", 144, gpuBusy: 2) };
        for (double t = 0; t <= 5; t += 0.25) d.Tick(t, both, 95, _ => true);
        Assert.Equal(10, d.GamePid);
    }

    [Fact]
    public void Exits_immediately_when_process_dies()
    {
        var d = Activated(out var t);
        d.Tick(t + 0.25, [], 10, _ => false);
        Assert.Equal(OverlayState.Idle, d.State);
    }

    [Fact]
    public void Loading_screen_shorter_than_exit_delay_keeps_active()
    {
        var d = Activated(out var t);
        for (double x = t; x < t + 8; x += 0.25) d.Tick(x, [C(10, "game.exe", 5)], 10, _ => true);
        d.Tick(t + 8.25, [C(10, "game.exe", 60)], 80, _ => true);
        Assert.Equal(OverlayState.Active, d.State);
    }

    [Fact]
    public void Goes_idle_after_exit_delay_without_frames()
    {
        var d = Activated(out var t);
        for (double x = t; x <= t + 10.5; x += 0.25) d.Tick(x, [], 10, _ => true);
        Assert.Equal(OverlayState.Idle, d.State);
    }

    [Fact]
    public void Launcher_to_game_pid_change_redetects()
    {
        var d = Activated(out var t);
        d.Tick(t + 0.25, [C(11, "game.exe", 60)], 80, pid => pid != 10);
        Assert.Equal(OverlayState.Idle, d.State);
        for (double x = t + 0.5; x <= t + 6; x += 0.25) d.Tick(x, [C(11, "game.exe", 60)], 80, _ => true);
        Assert.Equal(11, d.GamePid);
    }

    [Fact]
    public void No_permission_mode_uses_running_whitelist()
    {
        var d = Make(s => s.Whitelist.Add("game.exe"));
        d.Tick(0, [], null, _ => true, [(10, "game.exe")]);
        Assert.Equal(OverlayState.Active, d.State);
        d.Tick(5, [], null, _ => true, [(10, "game.exe")]);
        Assert.Equal(OverlayState.Active, d.State);
    }

    [Fact]
    public void No_permission_mode_does_not_flap_on_stale_whitelist_scan()
    {
        var d = Make(s => s.Whitelist.Add("game.exe"));
        bool alive = true;
        d.Tick(0, [], null, _ => alive, [(10, "game.exe")]);
        Assert.Equal(OverlayState.Active, d.State);
        alive = false;
        int changes = 0;
        d.StateChanged += (_, _, _) => changes++;
        for (double t = 0.25; t < 2; t += 0.25) d.Tick(t, [], null, _ => alive, [(10, "game.exe")]); // scan not refreshed yet
        Assert.Equal(OverlayState.Idle, d.State);
        Assert.Equal(1, changes);
    }

    private static GameDetector Activated(out double t)
    {
        var d = Make();
        t = 0;
        for (; t <= 5; t += 0.25) d.Tick(t, [C(10, "game.exe", 60)], 80, _ => true);
        Assert.Equal(OverlayState.Active, d.State);
        return d;
    }
}
