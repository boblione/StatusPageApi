namespace StatusPage.Api.Models;

public class ServiceStatus
{
    public string Name { get; set; } = string.Empty;
    public string State { get; set; } = "Unknown";
    public long LatencyMs { get; set; }
    public DateTime CheckedAt { get; set; }
    public string? Message { get; set; }
}
