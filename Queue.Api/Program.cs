using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using G54.Queue;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<QueueDb>(options => options.UseNpgsql(builder.Configuration.GetConnectionString("Queue")
    ?? throw new InvalidOperationException("Configure ConnectionStrings__Queue.")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<QueueService>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.AddPolicy("tickets", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local", _ => new FixedWindowRateLimiterOptions
        { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }));
});
var app = builder.Build();
if (args.Contains("--migrate"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<QueueDb>();
    await db.Database.MigrateAsync();
    if (args.Contains("--seed-demo"))
    {
        if (!app.Environment.IsDevelopment()) throw new InvalidOperationException("Demo seed requires Development.");
        await DemoCustomers.Seed(db);
    }
    return;
}

var key = app.Configuration["Queue:ServiceKey"];
if (string.IsNullOrWhiteSpace(key) || key.Length < 32) throw new InvalidOperationException("Configure Queue__ServiceKey (32+ characters).");
static bool Matches(string? secret, string value) => secret is { Length: >= 32 } &&
    CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(secret)), SHA256.HashData(Encoding.UTF8.GetBytes(value)));

app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.CacheControl = "no-store";
    ctx.Response.Headers.XContentTypeOptions = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
    if (ctx.Request.Path.StartsWithSegments("/internal") && !Matches(key, ctx.Request.Headers["X-Queue-Key"].ToString()))
    { ctx.Response.StatusCode = 401; return; }
    try { await next(); }
    catch (QueueError ex) { ctx.Response.StatusCode = ex.Status; await ctx.Response.WriteAsJsonAsync(new { errorCode = ex.Message }); }
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRateLimiter();
app.MapGet("/health", () => Results.Ok());
app.MapGet("/public/services", (QueueService s, CancellationToken ct) => s.Services(ct));
app.MapGet("/public/board", (QueueService s, CancellationToken ct) => s.Board(ct));
app.MapPost("/public/tickets", (TicketRequest r, QueueService s, CancellationToken ct) => s.Issue(r, ct)).RequireRateLimiting("tickets");
var devices = app.MapGroup("/devices/{counter:int}").AddEndpointFilter(async (ctx, next) =>
{
    var counter = ctx.HttpContext.Request.RouteValues["counter"];
    if (!Matches(app.Configuration[$"Queue:Devices:{counter}"], ctx.HttpContext.Request.Headers["X-Device-Key"].ToString()))
        return Results.Unauthorized();
    return await next(ctx);
});
devices.MapGet("/rating", async (int counter, QueueService s, CancellationToken ct) => (await s.Prompt(counter, ct) is { } prompt ? Results.Json(prompt) : Results.Text("null", "application/json")));
devices.MapPost("/rating", (int counter, Feedback f, QueueService s, CancellationToken ct) => s.Rate(counter, f, ct));
app.MapGet("/internal/counters/{employee:guid}", (Guid employee, QueueService s, CancellationToken ct) => s.State(employee, ct));
app.MapPost("/internal/commands", (DeskCommand cmd, QueueService s, CancellationToken ct) => s.Command(cmd, ct));
app.MapGet("/internal/pending", (QueueService s, CancellationToken ct) => s.Pending(ct));
app.MapPost("/internal/ack/{id:guid}/{version:int}", (Guid id, int version, QueueService s, CancellationToken ct) => s.Ack(id, version, ct));
app.MapPost("/internal/lobby", (LobbyScope scope, QueueService s, CancellationToken ct) => s.Lobby(scope, ct));
app.MapPost("/internal/desks", (DeskUpdate update, QueueService s, CancellationToken ct) => s.UpdateDesk(update, ct));
app.MapGet("/internal/ratings", (QueueService s, CancellationToken ct) => s.Ratings(ct));
app.MapFallbackToFile("index.html");
await app.RunAsync();
