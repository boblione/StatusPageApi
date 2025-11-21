var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// Mock endpoints
app.MapGet("/mock/invoices/health", async (HttpContext ctx) =>
{
    var mode = ctx.Request.Query["mode"].ToString();
    if (mode == "slow") await Task.Delay(4000);
    if (mode == "fail") return Results.StatusCode(500);
    return Results.Ok(new { Status = "OK" });
});

app.MapGet("/mock/contracts/health", async (HttpContext ctx) =>
{
    var mode = ctx.Request.Query["mode"].ToString();
    if (mode == "slow") await Task.Delay(4000);
    if (mode == "fail") return Results.StatusCode(500);
    return Results.Ok(new { Status = "OK" });
});

app.MapGet("/mock/customers/health", async (HttpContext ctx) =>
{
    var mode = ctx.Request.Query["mode"].ToString();
    if (mode == "slow") await Task.Delay(4000);
    if (mode == "fail") return Results.StatusCode(500);
    return Results.Ok(new { Status = "OK" });
});

app.Run("http://localhost:5005");
