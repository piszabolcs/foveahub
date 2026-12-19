using FoveaHub.Collection;
using FoveaHub.Settings;

namespace FoveaHub.Detection;

/// <summary>
/// AI mode: on when a process runs a local model on the GPU, off when it stops. A process counts when it holds at least
/// MinVramGb of dedicated video memory and either is a known AI program or keeps the GPU at least MinGpuLoadPct busy;
/// a model reported by Ollama / LM Studio also counts. On after 3 s, off after 10 s, so short bursts do not flicker.
/// Games always win: the controller only asks for AI mode when no game is detected, and a process that presents frames is never AI work unless listed.
/// </summary>
public sealed class AiDetector
{
    public const double EnterSeconds = 3, ExitSeconds = 10;

    private double? _candidateSince, _lastSeen;

    public bool Active { get; private set; }
    /// <summary>The AI process shown on the card (largest video memory), e.g. "ollama.exe".</summary>
    public string? ProcessName { get; private set; }
    public int? Pid { get; private set; }

    public event Action<bool, string?>? Changed;

    public void Tick(double now, IReadOnlyList<GpuProcess> processes, AiSettings settings, IReadOnlyCollection<string> blacklist,
        bool modelLoaded, int? gamePid, IReadOnlyCollection<int>? presenting = null)
    {
        var candidate = settings.Enabled ? Pick(processes, settings, blacklist, modelLoaded, gamePid, presenting) : null;
        if (candidate is not null)
        {
            ProcessName = candidate.Name;
            Pid = candidate.Pid;
            _lastSeen = now;
            _candidateSince ??= now;
            if (!Active && now - _candidateSince >= EnterSeconds) Set(true);
        }
        else
        {
            _candidateSince = null;
            if (Active && (!settings.Enabled || _lastSeen is null || now - _lastSeen >= ExitSeconds)) Set(false);
        }
    }

    public static GpuProcess? Pick(IReadOnlyList<GpuProcess> processes, AiSettings settings, IReadOnlyCollection<string> blacklist,
        bool modelLoaded, int? gamePid, IReadOnlyCollection<int>? presenting = null)
    {
        var known = new HashSet<string>(settings.Processes, StringComparer.OrdinalIgnoreCase);
        double minMb = settings.MinVramGb * 1024;
        GpuProcess? best = null;
        foreach (var p in processes)
        {
            if (p.Pid == gamePid || blacklist.Contains(p.Name) || p.DedicatedMb < minMb) continue;
            bool isKnown = known.Contains(p.Name);
            // A program that draws frames (a game the detector has not taken yet) is not AI work, unless it is a known AI program.
            if (!isKnown && presenting is not null && presenting.Contains(p.Pid)) continue;
            bool busy = p.LoadPct >= settings.MinGpuLoadPct;
            bool served = modelLoaded && isKnown;
            if (!(isKnown || busy || served)) continue;
            if (best is null || p.DedicatedMb > best.DedicatedMb) best = p;
        }
        return best;
    }

    private void Set(bool active)
    {
        Active = active;
        if (!active) { ProcessName = null; Pid = null; _lastSeen = null; }
        Changed?.Invoke(active, ProcessName);
    }
}
