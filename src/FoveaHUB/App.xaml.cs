using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using FoveaHub.Infrastructure;
using FoveaHub.Settings;
using FoveaHub.Startup;

namespace FoveaHub;

/// <summary>
/// Entry point. Launch order:
///  1. utility switches (--diag, --install-task, --remove-task) run and exit;
///  2. an already running instance is asked to show its settings, then this one exits;
///  3. a non-elevated launch hands over to the scheduled task (elevated, no UAC) or relaunches with runas;
///  4. otherwise the app starts in the tray.
/// </summary>
public partial class App : Application
{
    private static string MutexName => @"Local\FoveaHUB.SingleInstance.psz" + AppPaths.InstanceSuffix;
    private Mutex? _mutex;
    private AppController? _controller;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = e.Args;
        // --data-dir <path>: separate settings/sessions/log and a separate instance (development, demos).
        var dd = Array.IndexOf(args, "--data-dir");
        if (dd >= 0 && dd + 1 < args.Length) AppPaths.UseDataDir(args[dd + 1]);
        else LegacyMigration.MigrateData(LegacyMigration.LegacyDataDir, AppPaths.DataDir);

        DispatcherUnhandledException += (_, ex) =>
        {
            Log.Error("Unhandled UI exception", ex.Exception);
            ex.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log.Error("Unhandled exception", ex.ExceptionObject as Exception);

        if (args.Length >= 2 && args[0] == "--diag")
        {
            Diagnostics.Run(args[1], args.Length >= 3 && int.TryParse(args[2], out var sec) ? sec : 5);
            Shutdown();
            return;
        }
        if (args.Length >= 2 && args[0] == "--snapshot")
        {
            Snapshot.Run(args[1]);
            Shutdown();
            return;
        }
        if (args.Length >= 2 && args[0] == "--export-icons")
        {
            UI.Brand.Export(args[1]);
            Shutdown();
            return;
        }
        if (args.Contains("--install-task"))
        {
            var store = new SettingsStore();
            var ok = TaskSchedulerService.CreateOrUpdate(store.Load().General.StartWithWindows);
            Shutdown(ok ? 0 : 1);
            return;
        }
        if (args.Contains("--remove-task"))
        {
            TaskSchedulerService.Delete();
            Shutdown();
            return;
        }

        if (AnotherInstanceRunning())
        {
            HotkeyService.SignalRunningInstance();
            Shutdown();
            return;
        }

        if (!Elevation.IsElevated && !args.Contains("--no-elevate") && TryElevate(args))
        {
            Shutdown();
            return;
        }

        _mutex = new Mutex(true, MutexName, out var created);
        if (!created)
        {
            HotkeyService.SignalRunningInstance();
            Shutdown();
            return;
        }

        if (AppPaths.InstanceSuffix.Length == 0) LegacyMigration.RemoveLegacyTask();

        _controller = new AppController();
        _controller.Start();

        var ui = Array.IndexOf(args, "--ui-snapshot");
        if (ui >= 0 && ui + 1 < args.Length)
            Snapshot.RunUi(_controller, args[ui + 1], ui + 2 < args.Length && int.TryParse(args[ui + 2], out var w) ? w : 2);
    }

    private static bool AnotherInstanceRunning()
    {
        try
        {
            if (Mutex.TryOpenExisting(MutexName, out var m)) { m.Dispose(); return true; }
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true; // exists, owned by the elevated instance
        }
    }

    /// <summary>Hands over to an elevated instance. False when the user declined UAC: continue without elevation.</summary>
    private static bool TryElevate(string[] args)
    {
        // The task starts the installed copy with its default data dir: only for a normal launch.
        bool normalLaunch = AppPaths.InstanceSuffix.Length == 0 && !args.Contains("--ui-snapshot");
        if (normalLaunch && TaskSchedulerService.Exists() && TaskSchedulerService.RunNow())
        {
            Log.Info("Started elevated through the scheduled task.");
            return true;
        }
        try
        {
            var psi = new ProcessStartInfo(AppPaths.ExePath) { UseShellExecute = true, Verb = "runas" };
            psi.ArgumentList.Add("--elevated-relaunch");
            foreach (var a in args) psi.ArgumentList.Add(a);
            Process.Start(psi);
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            Log.Info("UAC declined; running without elevation (no CPU temperature, FPS only if permitted).");
            return false;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _controller?.Dispose();
        try { _mutex?.ReleaseMutex(); } catch { /* not owned */ }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
