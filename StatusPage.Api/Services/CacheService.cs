// StatusPage.Api/Services/CacheService.cs
using Microsoft.Extensions.Caching.Memory;
using StackExchange.Redis;
using System.Collections.Concurrent;
using System.Text.Json;

namespace StatusPage.Api.Services;

public class CacheService
{
    private readonly IMemoryCache _memory;
    private readonly IDatabase _redisDb;
    private readonly TelemetryService _telemetry;
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();

    public CacheService(IMemoryCache memory, IConnectionMultiplexer redis, TelemetryService telemetry, JsonSerializerOptions jsonOptions)
    {
        _memory = memory;
        _redisDb = redis.GetDatabase();
        _telemetry = telemetry;
        _jsonOptions = jsonOptions;
    }

    public async Task<T> GetOrCreateAsync<T>(string key, Func<Task<T>> factory, TimeSpan ttl)
    {
        if (_memory.TryGetValue(key, out T? memoryCached))
        {
            _telemetry.TrackEvent("CacheHit", new { Key = key });
            return memoryCached!;
        }

        var sem = _locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await sem.WaitAsync();
        try
        {
            if (_memory.TryGetValue(key, out T? memoryCached2))
            {
                _telemetry.TrackEvent("CacheHitAfterLock", new { Key = key });
                return memoryCached2!;
            }

            var redisVal = await _redisDb.StringGetAsync(key);
            if (redisVal.HasValue)
            {
                try
                {
                    var deserialized = JsonSerializer.Deserialize<T?>(redisVal!, _jsonOptions);
                    if (deserialized is T validValue)
                    {
                        _memory.Set(key, validValue, ttl);
                        _telemetry.TrackEvent("CacheHitRedis", new { Key = key });
                        Console.WriteLine($"[Redis] Cache hit for key: {key}");
                        return validValue;
                    }

                    _telemetry.TrackEvent("CacheMissDueToDeserialize", new { Key = key });
                    Console.WriteLine($"[CacheService] Redis value for '{key}' could not be deserialized - calling factory.");
                }
                catch (Exception ex)
                {
                    _telemetry.TrackEvent("CacheDeserializeFailed", new { Key = key, Error = ex.Message });
                    Console.WriteLine($"[CacheService] Deserialize failed for key '{key}': {ex.GetType().Name} {ex.Message}");
                }
            }

            _telemetry.TrackEvent("CacheMiss", new { Key = key });
            Console.WriteLine($"[Cache] Miss for key: {key}, calling factory...");

            var result = await factory();

            _memory.Set(key, result, ttl);
            var json = JsonSerializer.Serialize(result, _jsonOptions);
            await _redisDb.StringSetAsync(key, json, ttl);

            _telemetry.TrackEvent("CacheSet", new { Key = key, TtlSeconds = ttl.TotalSeconds });
            Console.WriteLine($"[Redis] Cache set for key: {key}");

            return result;
        }
        finally
        {
            sem.Release();
        }
    }

    public async Task<string?> GetRawJsonAsync(string key)
    {
        var v = await _redisDb.StringGetAsync(key);
        return v.HasValue ? v.ToString() : null;
    }

    public async Task RemoveAsync(string key)
    {
        _memory.Remove(key);
        await _redisDb.KeyDeleteAsync(key);
        _telemetry.TrackEvent("CacheRemove", new { Key = key });
    }
}
