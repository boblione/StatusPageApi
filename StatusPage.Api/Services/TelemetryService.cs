// StatusPage.Api/Services/TelemetryService.cs
using Microsoft.ApplicationInsights;
using Microsoft.ApplicationInsights.DataContracts;
using System.Text.Json;

namespace StatusPage.Api.Services;

public class TelemetryService
{
    private readonly TelemetryClient _client;
    private readonly TelemetryStore? _store;

    public TelemetryService(TelemetryClient client, TelemetryStore? store = null)
    {
        _client = client;
        _store = store;
    }

    public void TrackEvent(string name, object? data = null)
    {
        var payload = data is null ? "{}" : JsonSerializer.Serialize(data);
        _client.TrackEvent(name, new Dictionary<string, string> { ["data"] = payload });
        Console.WriteLine($"[Telemetry] Event: {name} - {payload}");

        if (_store != null && (name == "CacheMiss" || name == "DependencyFailure")) {
            // best-effort persist to blob (fire-and-forget style)
            _ = _store.SaveEventAsync(name, data ?? new { });
        }
    }

    public void TrackDependency(string dependencyName, bool success, long latencyMs, object? meta = null)
    {
        var metaJson = meta is null ? "{}" : JsonSerializer.Serialize(meta);
        var dependencyTelemetry = new DependencyTelemetry {
            Name = dependencyName,
            Type = "HTTP",
            Target = dependencyName,
            Duration = TimeSpan.FromMilliseconds(latencyMs),
            Timestamp = DateTimeOffset.UtcNow,
            Success = success
        };
        _client.TrackDependency(dependencyTelemetry);

        _client.TrackEvent("DependencyEvent", new Dictionary<string, string> {
            ["dependencyName"] = dependencyName,
            ["success"] = success.ToString(),
            ["latencyMs"] = latencyMs.ToString(),
            ["meta"] = metaJson
        });

        Console.WriteLine($"[Telemetry] Dependency: {dependencyName}, Success: {success}, Latency: {latencyMs}ms, Meta: {metaJson}");
    }

    public void TrackException(Exception ex, object? context = null)
    {
        var ctx = context is null ? "{}" : JsonSerializer.Serialize(context);
        _client.TrackException(ex);
        Console.WriteLine($"[Telemetry] Exception: {ex.GetType().Name} - {ex.Message}. Context: {ctx}");
    }
}
