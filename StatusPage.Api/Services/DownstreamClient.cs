// StatusPage.Api/Services/DownstreamClient.cs
using StatusPage.Api.Models;
using System.Threading;

namespace StatusPage.Api.Services;

public class DownstreamClient
{
    private readonly IHttpClientFactory _http;
    private readonly TelemetryService _telemetry;

    public DownstreamClient(IHttpClientFactory http, TelemetryService telemetry)
    {
        _http = http;
        _telemetry = telemetry;
    }

    // Map logical service name -> path (keeps one place to change)
    private static string MapPath(string serviceName) {
        return serviceName switch {
            "Customer" => "customers",   // matches MockServices
            _ => serviceName.ToLower()
        };
    }

    public async Task<ServiceStatus> CheckServiceAsync(string name, CancellationToken cancellationToken = default)
    {
        var client = _http.CreateClient(name);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var path = MapPath(name);

        try {
            var resp = await client.GetAsync($"/mock/{path}/health", cancellationToken);
            sw.Stop();

            var success = resp.IsSuccessStatusCode;
            _telemetry.TrackDependency(name, success, sw.ElapsedMilliseconds);

            if (success) {
                return new ServiceStatus {
                    Name = name,
                    State = "Running",
                    LatencyMs = sw.ElapsedMilliseconds,
                    CheckedAt = DateTime.UtcNow,
                    Message = null
                };
            }
            else {
                return new ServiceStatus {
                    Name = name,
                    State = "Degraded",
                    LatencyMs = sw.ElapsedMilliseconds,
                    CheckedAt = DateTime.UtcNow,
                    Message = $"Status code: {(int)resp.StatusCode}"
                };
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
            sw.Stop();
            _telemetry.TrackDependency(name, false, sw.ElapsedMilliseconds);
            return new ServiceStatus {
                Name = name,
                State = "Down",
                LatencyMs = sw.ElapsedMilliseconds,
                CheckedAt = DateTime.UtcNow,
                Message = "Request cancelled"
            };
        }
        catch (Exception ex) {
            sw.Stop();
            _telemetry.TrackDependency(name, false, sw.ElapsedMilliseconds);
            _telemetry.TrackException(ex, new { Service = name });
            return new ServiceStatus {
                Name = name,
                State = "Down",
                LatencyMs = sw.ElapsedMilliseconds,
                CheckedAt = DateTime.UtcNow,
                Message = ex.Message
            };
        }
    }
}
