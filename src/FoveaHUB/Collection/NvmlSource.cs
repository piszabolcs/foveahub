using System.Runtime.InteropServices;
using System.Text;
using FoveaHub.Infrastructure;

namespace FoveaHub.Collection;

/// <summary>
/// NVIDIA extras LibreHardwareMonitor does not expose, read straight from nvml.dll (installed with the driver):
/// enforced power limit, what holds the clocks back, performance state and the energy counter.
/// Loads lazily and switches itself off for good on the first failure (no NVIDIA driver, old driver).
/// </summary>
public sealed class NvmlSource : IDisposable
{
    private bool _tried, _ok;
    private readonly Dictionary<string, IntPtr> _devices = new(StringComparer.OrdinalIgnoreCase);
    private bool _eventReasonsV2 = true;

    public SensorSnapshot Enrich(SensorSnapshot s, string gpuName)
    {
        if (!Init() || !_devices.TryGetValue(gpuName, out var dev)) return s;
        try
        {
            double? limit = nvmlDeviceGetEnforcedPowerLimit(dev, out var mw) == 0 && mw > 0 ? mw / 1000.0 : null;
            int? pstate = nvmlDeviceGetPerformanceState(dev, out var ps) == 0 && ps is >= 0 and < 32 ? ps : null;
            double? energy = nvmlDeviceGetTotalEnergyConsumption(dev, out var mj) == 0 && mj > 0 ? mj / 1000.0 : null;
            return s with { GpuPowerLimitW = limit, GpuPState = pstate, GpuEnergyJ = energy, GpuThrottleReasons = Reasons(dev) };
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or SEHException)
        {
            _ok = false;
            Log.Error("NVML read failed, NVIDIA extras off", ex);
            return s;
        }
    }

    private ulong? Reasons(IntPtr dev)
    {
        if (_eventReasonsV2)
        {
            try { return nvmlDeviceGetCurrentClocksEventReasons(dev, out var r) == 0 ? r : null; }
            catch (EntryPointNotFoundException) { _eventReasonsV2 = false; }
        }
        return nvmlDeviceGetCurrentClocksThrottleReasons(dev, out var t) == 0 ? t : null;
    }

    private bool Init()
    {
        if (_tried) return _ok;
        _tried = true;
        try
        {
            if (nvmlInit_v2() != 0) return false;
            if (nvmlDeviceGetCount_v2(out var count) != 0) return false;
            var buf = new byte[96];
            for (uint i = 0; i < count; i++)
            {
                if (nvmlDeviceGetHandleByIndex_v2(i, out var dev) != 0) continue;
                Array.Clear(buf);
                if (nvmlDeviceGetName(dev, buf, (uint)buf.Length) != 0) continue;
                var name = Encoding.ASCII.GetString(buf).TrimEnd('\0');
                _devices.TryAdd(name, dev);
            }
            _ok = _devices.Count > 0;
            if (_ok) Log.Info($"NVML: {string.Join(", ", _devices.Keys)}");
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            _ok = false; // not an NVIDIA system
        }
        return _ok;
    }

    public void Dispose()
    {
        if (!_ok) return;
        try { nvmlShutdown(); } catch { /* driver gone */ }
        _ok = false;
    }

    // ---- clocks event reasons (nvml.h) ---------------------------------------------------------------------

    public const ulong GpuIdle = 0x1, AppClocks = 0x2, SwPowerCap = 0x4, HwSlowdown = 0x8, SyncBoost = 0x10,
        SwThermal = 0x20, HwThermal = 0x40, HwPowerBrake = 0x80, DisplayClocks = 0x100;

    /// <summary>
    /// The one reason worth showing, most serious first: "thermal", "hw" (hardware slowdown / power brake), "power" (power cap),
    /// "app", "sync", "display", "idle"; "none" when nothing holds the clocks back.
    /// </summary>
    public static string ReasonKey(ulong bits)
    {
        if ((bits & (SwThermal | HwThermal)) != 0) return "thermal";
        if ((bits & (HwSlowdown | HwPowerBrake)) != 0) return "hw";
        if ((bits & SwPowerCap) != 0) return "power";
        if ((bits & AppClocks) != 0) return "app";
        if ((bits & SyncBoost) != 0) return "sync";
        if ((bits & DisplayClocks) != 0) return "display";
        if ((bits & GpuIdle) != 0) return "idle";
        return "none";
    }

    // ---- nvml.dll ------------------------------------------------------------------------------------------

    private const string Dll = "nvml.dll";
    [DllImport(Dll)] private static extern int nvmlInit_v2();
    [DllImport(Dll)] private static extern int nvmlShutdown();
    [DllImport(Dll)] private static extern int nvmlDeviceGetCount_v2(out uint count);
    [DllImport(Dll)] private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
    [DllImport(Dll)] private static extern int nvmlDeviceGetName(IntPtr device, byte[] name, uint length);
    [DllImport(Dll)] private static extern int nvmlDeviceGetEnforcedPowerLimit(IntPtr device, out uint milliwatts);
    [DllImport(Dll)] private static extern int nvmlDeviceGetPerformanceState(IntPtr device, out int pstate);
    [DllImport(Dll)] private static extern int nvmlDeviceGetTotalEnergyConsumption(IntPtr device, out ulong millijoules);
    [DllImport(Dll)] private static extern int nvmlDeviceGetCurrentClocksEventReasons(IntPtr device, out ulong reasons);
    [DllImport(Dll)] private static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr device, out ulong reasons);
}
