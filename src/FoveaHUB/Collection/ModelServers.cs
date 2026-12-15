using System.Net.Http;
using System.Text.Json;

namespace FoveaHub.Collection;

/// <summary>A model loaded in a local model server.</summary>
/// <param name="VramGb">Part of the model in video memory; null when the server does not say.</param>
public sealed record LoadedModel(string Server, string Name, double? SizeGb, double? VramGb);

/// <summary>
/// Asks the local model servers which model is loaded: Ollama (GET 127.0.0.1:11434/api/ps) and
/// LM Studio (GET 127.0.0.1:1234/api/v0/models). Only this computer, every 2 s on a background task,
/// 400 ms timeout; a server that is not running costs one refused connection.
/// </summary>
public sealed class ModelServers : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMilliseconds(400) };
    private readonly CancellationTokenSource _cts = new();
    private volatile IReadOnlyList<LoadedModel> _latest = [];
    public volatile bool Enabled = true;

    public IReadOnlyList<LoadedModel> Latest => _latest;

    public void Start() => _ = Task.Run(Loop);

    private async Task Loop()
    {
        while (!_cts.IsCancellationRequested)
        {
            if (Enabled)
            {
                var list = new List<LoadedModel>();
                list.AddRange(ParseOllama(await Get("http://127.0.0.1:11434/api/ps")));
                list.AddRange(ParseLmStudio(await Get("http://127.0.0.1:1234/api/v0/models")));
                var key = string.Join(", ", list.Select(m => $"{m.Name} ({m.Server})"));
                if (key != _lastKey) { _lastKey = key; Infrastructure.Log.Info($"Loaded models: {(key.Length > 0 ? key : "none")}"); }
                _latest = list;
            }
            else _latest = [];
            try { await Task.Delay(2000, _cts.Token); } catch (OperationCanceledException) { return; }
        }
    }

    private string _lastKey = "";
    private string? _lastError;

    private async Task<string?> Get(string url)
    {
        try { return await _http.GetStringAsync(url, _cts.Token); }
        catch (Exception ex)
        {
            // Not running, timeout or cancelled. Logged once per kind, so a missing server does not fill the log.
            var kind = $"{new Uri(url).Port}:{ex.GetType().Name}";
            if (kind != _lastError && ex is not HttpRequestException) { _lastError = kind; Infrastructure.Log.Info($"Model server {url}: {ex.GetType().Name} {ex.Message}"); }
            return null;
        }
    }

    /// <summary>{"models":[{"name":"llama3.1:8b","size":5.6e9,"size_vram":5.6e9}, ...]}</summary>
    public static IEnumerable<LoadedModel> ParseOllama(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("models", out var models) || models.ValueKind != JsonValueKind.Array) return [];
            var list = new List<LoadedModel>();
            foreach (var m in models.EnumerateArray())
            {
                var name = Str(m, "name") ?? Str(m, "model");
                if (name is null) continue;
                list.Add(new LoadedModel("Ollama", name, Gb(m, "size"), Gb(m, "size_vram")));
            }
            return list;
        }
        catch (JsonException) { return []; }
    }

    /// <summary>{"data":[{"id":"qwen2.5-7b-instruct","state":"loaded", ...}, ...]}; only the loaded ones.</summary>
    public static IEnumerable<LoadedModel> ParseLmStudio(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return [];
            var list = new List<LoadedModel>();
            foreach (var m in data.EnumerateArray())
            {
                if (!string.Equals(Str(m, "state"), "loaded", StringComparison.OrdinalIgnoreCase)) continue;
                var name = Str(m, "id");
                if (name is null) continue;
                list.Add(new LoadedModel("LM Studio", name, null, null));
            }
            return list;
        }
        catch (JsonException) { return []; }
    }

    private static string? Str(JsonElement e, string p) =>
        e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? Gb(JsonElement e, string p) =>
        e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? d / 1073741824.0 : null;

    public void Dispose()
    {
        _cts.Cancel();
        _http.Dispose();
    }
}
