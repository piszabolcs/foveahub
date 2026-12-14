using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using FoveaHub.Infrastructure;

namespace FoveaHub.Startup;

/// <summary>
/// The "FoveaHUB" scheduled task: starts the app at logon with highest privileges, so it runs elevated
/// without a UAC prompt. "Start with Windows" toggles the logon trigger, not the task, so the task can still
/// be started on demand (that is how a normal launch gets elevated silently).
/// </summary>
public static class TaskSchedulerService
{
    public const string TaskName = "FoveaHUB";

    public static bool Exists() => Exists(TaskName);
    public static bool Exists(string name) => Run("/query", "/tn", name).code == 0;

    /// <summary>Creates or replaces the task. Needs elevation.</summary>
    public static bool CreateOrUpdate(bool startAtLogon)
    {
        var user = WindowsIdentity.GetCurrent().Name;
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Author>psz</Author><Description>FoveaHUB indítása bejelentkezéskor, emelt joggal.</Description></RegistrationInfo>
              <Triggers>
                <LogonTrigger><Enabled>{(startAtLogon ? "true" : "false")}</Enabled><UserId>{SecurityElement.Escape(user)}</UserId><Delay>PT5S</Delay></LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author"><UserId>{SecurityElement.Escape(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>false</StartWhenAvailable>
                <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>4</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec><Command>{SecurityElement.Escape(AppPaths.ExePath)}</Command><Arguments>--from-task</Arguments></Exec>
              </Actions>
            </Task>
            """;
        var tmp = Path.Combine(Path.GetTempPath(), $"FoveaHUB_task_{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(tmp, xml, Encoding.Unicode);
            var (code, output) = Run("/create", "/tn", TaskName, "/xml", tmp, "/f");
            if (code != 0) Log.Error($"schtasks /create failed ({code}): {output}");
            else Log.Info($"Scheduled task written (logon trigger {(startAtLogon ? "on" : "off")}).");
            return code == 0;
        }
        finally
        {
            try { File.Delete(tmp); } catch { /* ignore */ }
        }
    }

    /// <summary>True when the task exists and starts this very executable (not another copy, e.g. a dev build).</summary>
    public static bool PointsToThisExe()
    {
        var (code, xml) = Run("/query", "/tn", TaskName, "/xml");
        return code == 0 && xml.Contains($"<Command>{SecurityElement.Escape(AppPaths.ExePath)}</Command>", StringComparison.OrdinalIgnoreCase);
    }

    public static bool Delete() => Delete(TaskName);
    public static bool Delete(string name) => Run("/delete", "/tn", name, "/f").code == 0;

    /// <summary>Starts the task (elevated, no UAC). Used by a non-elevated launch.</summary>
    public static bool RunNow() => Run("/run", "/tn", TaskName).code == 0;

    private static (int code, string output) Run(params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(15000);
            return (p.ExitCode, output.Trim());
        }
        catch (Exception ex)
        {
            Log.Error("schtasks failed", ex);
            return (-1, ex.Message);
        }
    }
}
