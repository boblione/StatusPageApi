using Microsoft.AspNetCore.Mvc;
using StackExchange.Redis;
using StatusPage.Api.Services;
using StatusPage.Api.Models;

namespace StatusPage.Api.Controllers;

[ApiController]
[Route("api")]
public class StatusController : ControllerBase
{
    private readonly IStatusService _statusService;
    private readonly CacheService _cache;
    private readonly IConnectionMultiplexer _redis;

    public StatusController(IStatusService statusService, CacheService cache, IConnectionMultiplexer redis)
    {
        _statusService = statusService;
        _cache = cache;
        _redis = redis;
    }

    [HttpGet("status")]
    public async Task<IActionResult> GetStatus()
    {
        var status = await _statusService.GetStatusAsync();
        await _cache.GetOrCreateAsync("AllStatus", () => Task.FromResult<object>(status), TimeSpan.FromMinutes(5));
        return Ok(status);
    }

    [HttpGet("redis/{key}")]
    public async Task<IActionResult> GetFromRedis(string key)
    {
        Console.WriteLine($"[Diagnostic] /api/redis/{key} called");

        string? rawViaCacheService = null;
        try
        {
            rawViaCacheService = await _cache.GetRawJsonAsync(key);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Diagnostic] CacheService.GetRawJsonAsync threw: {ex.GetType().Name} {ex.Message}");
        }

        var db = _redis.GetDatabase();
        string? rawDirect = null;
        bool keyExists = false;
        try
        {
            keyExists = await db.KeyExistsAsync(key);
            var val = await db.StringGetAsync(key);
            rawDirect = val.HasValue ? val.ToString() : null;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Diagnostic] Direct Redis get threw: {ex.GetType().Name} {ex.Message}");
        }

        Console.WriteLine($"[Diagnostic] KeyExists (direct): {keyExists}");
        Console.WriteLine($"[Diagnostic] Raw via CacheService: {(rawViaCacheService ?? "<null>")}");
        Console.WriteLine($"[Diagnostic] Raw via Direct DB: {(rawDirect ?? "<null>")}");

        if (rawViaCacheService == null && rawDirect == null)
            return NotFound(new { Key = key, Found = false, Message = "Key not found by either path." });

        var selected = rawDirect ?? rawViaCacheService;

        if (!string.IsNullOrEmpty(selected) && selected.Length >= 2 && selected.StartsWith('"') && selected.EndsWith('"'))
        {
            try
            {
                var unquoted = System.Text.Json.JsonSerializer.Deserialize<string>(selected);
                if (unquoted != null) selected = unquoted;
            }
            catch { }
        }

        return Content(selected ?? "null", "application/json");
    }
}
