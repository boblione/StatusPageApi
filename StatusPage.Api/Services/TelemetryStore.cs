// StatusPage.Api/Services/TelemetryStore.cs
using Azure;
using Azure.Storage.Blobs;
using System.Text.Json;

namespace StatusPage.Api.Services;

public class TelemetryStore
{
    private readonly BlobContainerClient _container;
    private readonly string _containerName;
    private bool _initialized;

    public TelemetryStore(string connectionString, string containerName)
    {
        _containerName = string.IsNullOrWhiteSpace(containerName) ? "telemetry" : containerName;
        _container = new BlobContainerClient(connectionString ?? string.Empty, _containerName);
        _initialized = false;
    }

    /// <summary>
    /// Best-effort initialization. Will not throw on network errors; errors are logged.
    /// </summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized) { return; }

        try {
            await _container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
            _initialized = true;
            Console.WriteLine($"[TelemetryStore] Blob container '{_containerName}' is ready.");
        }
        catch (RequestFailedException ex) {
            Console.WriteLine($"[TelemetryStore] Warning: could not create container '{_containerName}': {ex.Message}");
        }
        catch (Exception ex) {
            Console.WriteLine($"[TelemetryStore] Unexpected error while creating container '{_containerName}': {ex.GetType().Name} {ex.Message}");
        }
    }

    public async Task SaveEventAsync(string eventName, object data)
    {
        try {
            var json = JsonSerializer.Serialize(new { Event = eventName, Data = data, Timestamp = DateTime.UtcNow });
            var blobName = $"{eventName}_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}.json";
            var blobClient = _container.GetBlobClient(blobName);
            await using var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
            await blobClient.UploadAsync(ms, overwrite: true);
        }
        catch (RequestFailedException ex) {
            Console.WriteLine($"[TelemetryStore] Failed to save event '{eventName}' to blob storage: {ex.Message}");
        }
        catch (Exception ex) {
            Console.WriteLine($"[TelemetryStore] Unexpected error saving event '{eventName}': {ex.GetType().Name} {ex.Message}");
        }
    }
}
