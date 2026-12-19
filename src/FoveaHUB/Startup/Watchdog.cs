using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using FoveaHub.Infrastructure;

namespace FoveaHub.Startup;

/// <summary>
/// A second, windowless process that waits for the app and starts it again after a crash. A crash inside a GPU driver
/// (e.g. the driver is replaced while its sensors are read) ends the process at once and cannot be caught from inside.
/// Only crash exit codes count: quitting the app or ending it in Task Manager does not bring it back.
/// </summary>
public static class Watchdog
{
    public const string Switch = "--watch";
    /// <summary>On a restarted app: its watcher is already there.</summary>
    public const string WatchedSwitch = "--watched";

    /// <summary>Waits before each restart. A driver installation takes about half a minute, so the waits grow.</summary>
    private static readonly TimeSpan[] Delays = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(60)];
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    /// <summary>Starts the watcher for this process, with the same rights. <paramref name="args"/> are reused for a restart.</summary>
    public static void Start(string[] args)
    {
        if (args.Contains(WatchedSwitch)) return;
        try
        {
            var psi = new ProcessStartInfo(AppPaths.ExePath) { UseShellExecute = false, CreateNoWindow = true };
            psi.ArgumentList.Add(Switch);
            psi.ArgumentList.Add(Environment.ProcessId.ToString());
            foreach (var a in args) psi.ArgumentList.Add(a);
            // The user declined UAC once; a restart must not ask again.
            if (!Elevation.IsElevated && !args.Contains("--no-elevate")) psi.ArgumentList.Add("--no-elevate");
            using var p = Process.Start(psi);
        }
        catch (Exception ex)
        {
            Log.Error("Crash watcher did not start", ex);
        }
    }

    /// <summary>The watcher process: returns when the app ended normally or crashes too often.</summary>
    public static int Run(string pidText, string[] appArgs)
    {
        var dd = Array.IndexOf(appArgs, "--data-dir");
        if (dd >= 0 && dd + 1 < appArgs.Length) AppPaths.UseDataDir(appArgs[dd + 1]);

        if (!int.TryParse(pidText, out var pid)) return 1;
        Process app;
        try { app = Process.GetProcessById(pid); }
        catch (ArgumentException) { return 1; }

        var crashes = new Queue<DateTime>();
        while (true)
        {
            int code;
            using (app)
            {
                _ = app.SafeHandle; // opened while it runs, otherwise the exit code is lost
                while (!app.WaitForExit(2000)) CloseErrorBox();
                code = app.ExitCode;
            }
            if (!IsCrash(code)) return 0;

            if (NextDelay(crashes, DateTime.UtcNow) is not { } delay)
            {
                Log.Error($"The app crashed again (0x{code:X8}); {Delays.Length} restarts in {Window.TotalMinutes:0} minutes did not help, giving up.");
                return 2;
            }
            Log.Error($"The app crashed (0x{code:X8}); restarting in {delay.TotalSeconds:0} s.");
            Thread.Sleep(delay);

            // Started by hand in the meantime: that instance has its own watcher.
            if (AppPaths.InstanceRunning()) return 0;

            var psi = new ProcessStartInfo(AppPaths.ExePath) { UseShellExecute = false };
            foreach (var a in appArgs) psi.ArgumentList.Add(a);
            psi.ArgumentList.Add(WatchedSwitch);
            try { app = Process.Start(psi)!; }
            catch (Exception ex)
            {
                Log.Error("Restart after the crash failed", ex);
                return 3;
            }
        }
    }

    /// <summary>
    /// Where Windows Error Reporting is off, a fatal .NET error opens a "FoveaHUB.exe - System Error" box (ignoring SetErrorMode)
    /// and the crashed process stays alive until the box is closed. Closing it lets the process end with its real exit code.
    /// </summary>
    private static void CloseErrorBox()
    {
        const uint WM_CLOSE = 0x10;
        var prefix = Path.GetFileName(AppPaths.ExePath) + " - ";
        EnumWindows((h, _) =>
        {
            var sb = new StringBuilder(128);
            if (GetWindowText(h, sb, sb.Capacity) > 0 && sb.ToString().StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                PostMessage(h, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            return true;
        }, IntPtr.Zero);
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);

    /// <summary>The wait before the next restart, or null when the limit inside the time window is reached.</summary>
    public static TimeSpan? NextDelay(Queue<DateTime> crashes, DateTime now)
    {
        while (crashes.Count > 0 && now - crashes.Peek() > Window) crashes.Dequeue();
        if (crashes.Count >= Delays.Length) return null;
        var delay = Delays[crashes.Count];
        crashes.Enqueue(now);
        return delay;
    }

    /// <summary>
    /// NTSTATUS errors (0xC…, e.g. access violation), unhandled .NET exceptions (0xE0434352) and runtime failures (0x8013…).
    /// Not 0/1/-1 (quit, taskkill, Process.Kill), and not the codes of Ctrl+C or a process ended by Windows shutdown.
    /// </summary>
    public static bool IsCrash(int exitCode)
    {
        uint c = unchecked((uint)exitCode);
        if (c is 0xC000013A or 0xC0000142 or 0xC000026B) return false;
        return c >> 28 == 0xC || c == 0xE0434352 || c >> 16 == 0x8013;
    }
}