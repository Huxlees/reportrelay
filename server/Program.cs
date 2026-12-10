using System.Security.Cryptography;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;
using ReportRelay;

var builder = WebApplication.CreateBuilder(args);
var home = Path.GetFullPath(builder.Configuration["Relay:DataPath"] ?? Path.Combine(builder.Environment.ContentRootPath, "..", ".data"));
Directory.CreateDirectory(home);
builder.Services.AddSingleton(new RelayStore(Path.Combine(home, "relay.sqlite3")));
builder.Services.AddSingleton<LocalOcr>();
builder.Services.AddSingleton<OcrJobs>();
builder.Services.AddSingleton(LabCatalog.Load(builder.Configuration["Relay:CatalogPath"]));
builder.Services.AddDataProtection().SetApplicationName("ReportRelay").PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(home, "keys")));
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = 4 * 1024 * 1024;
    options.ValueCountLimit = 12;
    options.ValueLengthLimit = 512;
});
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 4 * 1024 * 1024 + 65536);
builder.Services.AddProblemDetails();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("new-session", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
var secure = app.Configuration.GetValue<bool>("Relay:SecureCookie");
var protector = app.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("ReportRelay.demo.v1");
const string cookie = "rr-demo";

app.UseExceptionHandler();
app.UseStatusCodePages();
app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.XFrameOptions = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers.ContentSecurityPolicy =
        "default-src 'self'; img-src 'self' blob:; script-src 'self'; style-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.Response.Headers.CacheControl = "no-store";
        if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method)
            && context.Request.Headers["X-ReportRelay"] != "demo")
        {
            await Results.Problem("Refresh the workspace before retrying.", statusCode: 403).ExecuteAsync(context);
            return;
        }
    }
    await next();
});
app.UseRateLimiter();

string? GetSpace(HttpContext context)
{
    if (!context.Request.Cookies.TryGetValue(cookie, out var token)) return null;
    try { return protector.Unprotect(token); }
    catch (CryptographicException) { return null; }
}

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapPost("/api/session", (HttpContext context, RelayStore store) =>
{
    var now = DateTimeOffset.UtcNow;
    if (GetSpace(context) is { } current && store.HasWorkspace(current, now))
        return Results.Ok(new { mode = "synthetic" });

    var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    var expiry = now.AddDays(1);
    if (!store.CreateWorkspace(id, expiry, now))
        return Results.Problem("All demo workspaces are in use. Try again later.", statusCode: 503);
    context.Response.Cookies.Append(cookie, protector.Protect(id), new CookieOptions
    {
        HttpOnly = true, Secure = secure || context.Request.IsHttps, SameSite = SameSiteMode.Strict,
        Path = "/", Expires = expiry, IsEssential = true
    });
    return Results.Ok(new { mode = "synthetic" });
}).RequireRateLimiting("new-session");

var api = app.MapGroup("/api");
api.AddEndpointFilter(async (invocation, next) =>
{
    var context = invocation.HttpContext;
    var store = context.RequestServices.GetRequiredService<RelayStore>();
    if (GetSpace(context) is not { } space || !store.HasWorkspace(space, DateTimeOffset.UtcNow))
        return Results.Problem("Your demo workspace has expired. Reload to start again.", statusCode: 401);
    context.Items["space"] = space;
    return await next(invocation);
});
RelayEndpoints.Map(api);

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapFallback("/api/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html");
app.Run();
