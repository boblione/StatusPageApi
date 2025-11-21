// StatusPage.Api/Program.cs
using Polly;
using Polly.Timeout;
using StatusPage.Api.Services;
using StackExchange.Redis;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

// ---- Logging
builder.Logging.ClearProviders();
builder.Logging.AddConsole();

// ---- JSON options (shared)
var jsonOptions = new JsonSerializerOptions {
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    WriteIndented = false,
    PropertyNameCaseInsensitive = true
};
builder.Services.AddSingleton(jsonOptions);

// ---- Application Insights
builder.Services.AddApplicationInsightsTelemetry();

// ---- TelemetryStore (blob persistence for some telemetry events) - create client object only
var blobConn = builder.Configuration["Telemetry:BlobConnectionString"] ?? "UseDevelopmentStorage=true";
var blobContainer = builder.Configuration["Telemetry:BlobContainer"] ?? "statuspage-telemetry";
var telemetryStore = new TelemetryStore(blobConn, blobContainer);
builder.Services.AddSingleton(telemetryStore);

// ---- Redis multiplexer (StackExchange.Redis)
var redisConnectionString = builder.Configuration["Redis:Connection"] ?? "127.0.0.1:6379";
var multiplexer = ConnectionMultiplexer.Connect(redisConnectionString);
builder.Services.AddSingleton<IConnectionMultiplexer>(multiplexer);

// ---- Memory cache
builder.Services.AddMemoryCache();

// ---- Services (TelemetryService will be constructed by DI; TelemetryClient is registered by AddApplicationInsightsTelemetry)
builder.Services.AddSingleton<TelemetryService>();
builder.Services.AddSingleton<CacheService>();
builder.Services.AddScoped<IStatusService, StatusService>();
builder.Services.AddScoped<DownstreamClient>();

// ---- Controllers
builder.Services.AddControllers();

// ---- Polly policies (factory that uses DI-provided TelemetryService)
var timeoutPolicy = Policy.TimeoutAsync<HttpResponseMessage>(TimeSpan.FromSeconds(3));

IAsyncPolicy<HttpResponseMessage> MakePolicy(string serviceName, TelemetryService telemetry) {
    var retry = Policy<HttpResponseMessage>
        .Handle<HttpRequestException>()
        .OrResult(r => (int)r.StatusCode >= 500 || r.StatusCode == System.Net.HttpStatusCode.RequestTimeout)
        .WaitAndRetryAsync(
            3,
            attempt => TimeSpan.FromSeconds(Math.Pow(2, attempt)),
            onRetry: (outcome, timespan, retryCount, context) => {
                telemetry.TrackEvent("HttpRetry", new { Service = serviceName, Retry = retryCount, DelayMs = timespan.TotalMilliseconds });
                Console.WriteLine($"[Polly] Retry #{retryCount} for {serviceName} after {timespan.TotalMilliseconds}ms");
            });

    var circuit = Policy<HttpResponseMessage>
        .Handle<HttpRequestException>()
        .OrResult(r => (int)r.StatusCode >= 500)
        .CircuitBreakerAsync(
            handledEventsAllowedBeforeBreaking: 2,
            durationOfBreak: TimeSpan.FromSeconds(20),
            onBreak: (outcome, breakDelay, context) => {
                telemetry.TrackEvent("CircuitOpen", new { Service = serviceName, DurationSeconds = breakDelay.TotalSeconds });
                Console.WriteLine($"[Polly] Circuit opened for {serviceName} for {breakDelay.TotalSeconds}s");
            },
            onReset: context => {
                telemetry.TrackEvent("CircuitReset", new { Service = serviceName });
                Console.WriteLine($"[Polly] Circuit reset for {serviceName}");
            },
            onHalfOpen: () => {
                telemetry.TrackEvent("CircuitHalfOpen", new { Service = serviceName });
                Console.WriteLine($"[Polly] Circuit half-open for {serviceName}");
            });

    return Policy.WrapAsync(retry, circuit, timeoutPolicy);
}

// ---- HttpClients with DI-aware policy handlers
string baseUrl = builder.Configuration["Downstream:BaseUrl"] ?? "http://localhost:5005";

builder.Services.AddHttpClient("Invoices", c => c.BaseAddress = new Uri(baseUrl))
    .AddPolicyHandler((sp, req) => MakePolicy("Invoices", sp.GetRequiredService<TelemetryService>()));

builder.Services.AddHttpClient("Contracts", c => c.BaseAddress = new Uri(baseUrl))
    .AddPolicyHandler((sp, req) => MakePolicy("Contracts", sp.GetRequiredService<TelemetryService>()));

builder.Services.AddHttpClient("Customer", c => c.BaseAddress = new Uri(baseUrl))
    .AddPolicyHandler((sp, req) => MakePolicy("Customer", sp.GetRequiredService<TelemetryService>()));

// ---- Build app
var app = builder.Build();

// ---- Initialize telemetry store (best-effort). Do not crash app if blob storage unavailable.
try {
    await telemetryStore.InitializeAsync();
}
catch (Exception ex) {
    Console.WriteLine($"[Startup] TelemetryStore.InitializeAsync threw: {ex.GetType().Name} {ex.Message}");
}

// ---- Optional startup cache test (creates TestRedis key via CacheService)
try {
    var cache = app.Services.GetRequiredService<CacheService>();
    await cache.GetOrCreateAsync("TestRedis", () => Task.FromResult<object>("Hello Redis!"), TimeSpan.FromMinutes(5));
    Console.WriteLine("[Startup] Redis test key created: TestRedis");
}
catch (Exception ex) {
    Console.WriteLine($"[Startup] Cache test failed: {ex.GetType().Name} {ex.Message}");
}

// ---- Map controllers & run
app.MapControllers();
app.Run("http://localhost:5086");
