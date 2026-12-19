using System.Globalization;

namespace FoveaHub.Collection;

/// <summary>
/// Turns PresentMon CSV lines into FrameSamples. Column positions come from the header,
/// never from fixed indexes, so a PresentMon update that reorders columns does not break it.
/// </summary>
public sealed class PresentMonCsvParser
{
    private int _iApp = -1, _iPid = -1, _iQpc = -1, _iBetween = -1, _iGpuBusy = -1, _columnCount;
    private readonly Func<int, string?>? _nameOf;

    /// <param name="nameOf">Name of a pid ("game.exe") for lines PresentMon writes as &lt;unknown&gt;: protected processes,
    /// e.g. games with Easy Anti-Cheat, whose name PresentMon cannot read. Null drops those lines.</param>
    public PresentMonCsvParser(Func<int, string?>? nameOf = null) => _nameOf = nameOf;

    public bool HasHeader => _iApp >= 0;

    /// <summary>Feeds one line. Returns a sample for data lines, null for the header and for anything unusable.</summary>
    public FrameSample? Parse(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;

        if (line.StartsWith("Application,", StringComparison.Ordinal))
        {
            ReadHeader(line);
            return null;
        }
        if (!HasHeader) return null;

        // Process names cannot contain commas, and the numeric columns never do,
        // so a plain split is safe and much cheaper than a full CSV reader.
        var parts = line.Split(',');
        if (parts.Length < _columnCount) return null;

        if (!int.TryParse(parts[_iPid], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pid)) return null;
        if (!double.TryParse(parts[_iBetween], NumberStyles.Float, CultureInfo.InvariantCulture, out var between)) return null;
        if (between <= 0 || double.IsNaN(between)) return null;

        long qpc = 0;
        if (_iQpc >= 0) long.TryParse(parts[_iQpc], NumberStyles.Integer, CultureInfo.InvariantCulture, out qpc);

        double? gpuBusy = null;
        if (_iGpuBusy >= 0 && double.TryParse(parts[_iGpuBusy], NumberStyles.Float, CultureInfo.InvariantCulture, out var gb))
            gpuBusy = gb;

        var name = parts[_iApp];
        if (name.Length == 0 || name == "<unknown>") name = _nameOf?.Invoke(pid) ?? "";
        if (name.Length == 0) return null;

        return new FrameSample(pid, name, qpc, between, gpuBusy);
    }

    private void ReadHeader(string header)
    {
        var cols = header.Split(',');
        _columnCount = cols.Length;
        int Find(params string[] names)
        {
            foreach (var n in names)
            {
                var i = Array.FindIndex(cols, c => string.Equals(c.Trim(), n, StringComparison.OrdinalIgnoreCase));
                if (i >= 0) return i;
            }
            return -1;
        }
        _iApp = Find("Application");
        _iPid = Find("ProcessID");
        _iBetween = Find("MsBetweenPresents");
        _iQpc = Find("CPUStartQPC", "TimeInQPC");
        _iGpuBusy = Find("MsGPUBusy", "MsGPUActive");

        if (_iPid < 0 || _iBetween < 0) _iApp = -1; // unusable header, wait for a better one
    }
}
