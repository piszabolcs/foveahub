using System.Runtime.InteropServices;

namespace FoveaHub.Overlay;

/// <summary>One connected monitor. <see cref="DeviceName"/> (\\.\DISPLAY2) is what settings.json stores.</summary>
internal sealed record MonitorDesc(IntPtr Handle, string DeviceName, string FriendlyName, bool IsPrimary, Win32.RECT Bounds, Win32.RECT WorkArea)
{
    /// <summary>The Windows display number (DISPLAY2 → 2), the same number Windows display settings and "Identify" show.</summary>
    public int Number => int.TryParse(new string(DeviceName.Reverse().TakeWhile(char.IsDigit).Reverse().ToArray()), out var n) ? n : 0;

    public string Label =>
        $"{Number}. {FriendlyName} ({Bounds.Width}×{Bounds.Height}{(IsPrimary ? ", " + Infrastructure.Loc.T("mon.primary.tag") : "")})";
}

/// <summary>Lists monitors (with the EDID name where Windows knows it) and resolves a stored device name to a monitor.</summary>
internal static class Monitors
{
    private static List<MonitorDesc>? _cache;
    private static long _cacheTicks;

    /// <summary>All monitors, cached for 2 s (the overlay asks 4 times a second).</summary>
    public static IReadOnlyList<MonitorDesc> All()
    {
        var now = Environment.TickCount64;
        if (_cache is null || now - _cacheTicks > 2000)
        {
            _cache = Enumerate();
            _cacheTicks = now;
        }
        return _cache;
    }

    public static MonitorDesc? Find(string? deviceName) =>
        string.IsNullOrEmpty(deviceName) ? null
            : All().FirstOrDefault(m => string.Equals(m.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));

    public static MonitorDesc? Primary() => All().FirstOrDefault(m => m.IsPrimary) ?? All().FirstOrDefault();

    public static MonitorDesc? FromHandle(IntPtr hmonitor) => All().FirstOrDefault(m => m.Handle == hmonitor);

    private static List<MonitorDesc> Enumerate()
    {
        var names = FriendlyNames();
        var list = new List<MonitorDesc>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, _, _, _) =>
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfo(h, ref mi))
            {
                var friendly = names.TryGetValue(mi.szDevice, out var f) && !string.IsNullOrWhiteSpace(f) ? f : "Monitor";
                list.Add(new MonitorDesc(h, mi.szDevice, friendly, (mi.dwFlags & 1) != 0, mi.rcMonitor, mi.rcWork));
            }
            return true;
        }, IntPtr.Zero);
        return list.OrderBy(m => m.Number).ToList();
    }

    /// <summary>GDI device name (\\.\DISPLAY1) → monitor name from EDID (e.g. "LG ULTRAGEAR"). Empty on any failure.</summary>
    private static Dictionary<string, string> FriendlyNames()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out var nPaths, out var nModes) != 0) return result;
            var paths = new DISPLAYCONFIG_PATH_INFO[nPaths];
            var modes = new DISPLAYCONFIG_MODE_INFO[nModes];
            if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref nPaths, paths, ref nModes, modes, IntPtr.Zero) != 0) return result;

            for (int i = 0; i < nPaths; i++)
            {
                var src = new DISPLAYCONFIG_SOURCE_DEVICE_NAME();
                src.header.type = 1; // GET_SOURCE_NAME
                src.header.size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SOURCE_DEVICE_NAME>();
                src.header.adapterId = paths[i].sourceInfo.adapterId;
                src.header.id = paths[i].sourceInfo.id;
                if (DisplayConfigGetDeviceInfo(ref src) != 0) continue;

                var tgt = new DISPLAYCONFIG_TARGET_DEVICE_NAME();
                tgt.header.type = 2; // GET_TARGET_NAME
                tgt.header.size = (uint)Marshal.SizeOf<DISPLAYCONFIG_TARGET_DEVICE_NAME>();
                tgt.header.adapterId = paths[i].targetInfo.adapterId;
                tgt.header.id = paths[i].targetInfo.id;
                if (DisplayConfigGetDeviceInfo(ref tgt) != 0) continue;

                result.TryAdd(src.viewGdiDeviceName, tgt.monitorFriendlyDeviceName);
            }
        }
        catch
        {
            // Names are cosmetic: fall back to "Monitor".
        }
        return result;
    }

    // ------------------------------------------------------------------ interop

    private const uint QDC_ONLY_ACTIVE_PATHS = 2;

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, IntPtr rect, IntPtr data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public Win32.RECT rcMonitor;
        public Win32.RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID { public uint LowPart; public int HighPart; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_SOURCE_INFO { public LUID adapterId; public uint id; public uint modeInfoIdx; public uint statusFlags; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_TARGET_INFO
    {
        public LUID adapterId; public uint id; public uint modeInfoIdx; public uint outputTechnology; public uint rotation;
        public uint scaling; public uint refreshNumerator; public uint refreshDenominator; public uint scanLineOrdering;
        public int targetAvailable; public uint statusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_INFO { public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo; public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo; public uint flags; }

    /// <summary>64 bytes: type, id, adapter LUID and a 48-byte union we never read.</summary>
    [StructLayout(LayoutKind.Sequential, Size = 64)]
    private struct DISPLAYCONFIG_MODE_INFO { public uint infoType; public uint id; public LUID adapterId; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_DEVICE_INFO_HEADER { public uint type; public uint size; public LUID adapterId; public uint id; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAYCONFIG_SOURCE_DEVICE_NAME
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string viewGdiDeviceName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAYCONFIG_TARGET_DEVICE_NAME
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        public uint flags;
        public uint outputTechnology;
        public ushort edidManufactureId;
        public ushort edidProductCodeId;
        public uint connectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string monitorFriendlyDeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string monitorDevicePath;
    }

    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX info);
    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPaths, out uint numModes);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint numPaths, [Out] DISPLAYCONFIG_PATH_INFO[] paths,
        ref uint numModes, [Out] DISPLAYCONFIG_MODE_INFO[] modes, IntPtr topologyId);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_SOURCE_DEVICE_NAME info);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_TARGET_DEVICE_NAME info);
}
