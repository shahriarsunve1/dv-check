using System.Net;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using dv_check.Data;
using dv_check.Endpoints;
using dv_check.Finance;
using dv_check.Security;
using dv_check.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Prometheus;

var builder = WebApplication.CreateBuilder(args);

var username = builder.Configuration["Finance:Username"];
var password = builder.Configuration["Finance:Password"];
if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
{
    throw new InvalidOperationException(
        "Set Finance__Username and Finance__Password before starting the finance app.");
}

if (password.Length < 16)
{
    throw new InvalidOperationException("Finance__Password must be at least 16 characters long.");
}

var currency = builder.Configuration["Finance:Currency"] ?? "BDT";
if (currency.Length != 3 || currency.Any(character => character is < 'A' or > 'Z'))
{
    throw new InvalidOperationException("Finance__Currency must be a three-letter uppercase currency code.");
}

var configuredDatabasePath = builder.Configuration["Finance:DatabasePath"]
    ?? Path.Combine("data", "finance.db");
var databasePath = Path.GetFullPath(
    Path.IsPathRooted(configuredDatabasePath)
        ? configuredDatabasePath
        : Path.Combine(builder.Environment.ContentRootPath, configuredDatabasePath));
var databaseDirectory = Path.GetDirectoryName(databasePath)
    ?? throw new InvalidOperationException("Finance__DatabasePath must include a directory.");
Directory.CreateDirectory(databaseDirectory);
var keyDirectory = Path.Combine(databaseDirectory, "keys");
Directory.CreateDirectory(keyDirectory);

var account = new ConfiguredFinanceAccount(username, string.Empty);
var passwordHasher = new PasswordHasher<ConfiguredFinanceAccount>();
account = account with { PasswordHash = passwordHasher.HashPassword(account, password) };
var cookiePrefix = builder.Environment.IsDevelopment() ? string.Empty : "__Host-";

builder.Services.AddSingleton(account);
builder.Services.AddSingleton<IPasswordHasher<ConfiguredFinanceAccount>>(passwordHasher);
builder.Services.AddSingleton(new FinanceSettings(currency));
builder.Services.AddDbContext<FinanceDbContext>(options =>
{
    var connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = databasePath,
        ForeignKeys = true
    }.ToString();
    options.UseSqlite(connectionString);
});
builder.Services.AddScoped<IFinanceService, FinanceService>();
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keyDirectory))
    .SetApplicationName("dv-check-finance");

builder.Services.AddOpenApi();
builder.Services.AddValidation();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = $"{cookiePrefix}dv-check-finance-csrf";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
});
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = $"{cookiePrefix}dv-check-finance";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.ExpireTimeSpan = TimeSpan.FromHours(12);
        options.SlidingExpiration = false;
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization();
// Prometheus metrics are served by a separate Kestrel listener on an internal port. It is
// not published by Docker and not proxied by Caddy, so only containers on the same Docker
// network (Prometheus) can read it; the public port never exposes /metrics.
builder.Services.AddMetricServer(options =>
    options.Port = ushort.Parse(builder.Configuration["Metrics:Port"] ?? "9091"));
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Parse("172.16.0.0"), 12));
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("finance-login", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers.XFrameOptions = "DENY";
    context.Response.Headers.ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; " +
        "connect-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.Response.Headers.CacheControl = "no-store";
    }

    await next();
});

// Liveness/readiness probe. Registered before the HTTPS requirement so Docker can
// call it over plain HTTP from inside the container. Exposes only healthy/unhealthy.
app.Map("/health", branch => branch.Run(async context =>
{
    context.Response.Headers.CacheControl = "no-store";
    var database = context.RequestServices.GetRequiredService<FinanceDbContext>();
    bool healthy;
    try
    {
        healthy = await database.Database.CanConnectAsync(context.RequestAborted);
    }
    catch (Exception) when (!context.RequestAborted.IsCancellationRequested)
    {
        healthy = false;
    }

    context.Response.StatusCode = healthy
        ? StatusCodes.Status200OK
        : StatusCodes.Status503ServiceUnavailable;
    await context.Response.WriteAsJsonAsync(
        new { status = healthy ? "healthy" : "unhealthy" },
        context.RequestAborted);
}));

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.Use(async (context, next) =>
    {
        if (!context.Request.IsHttps)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(
                new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "HTTPS is required."
                },
                context.RequestAborted);
            return;
        }

        await next();
    });
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseHttpMetrics();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapAuthEndpoints();
app.MapFinanceEndpoints();

await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<FinanceDbContext>();
    await database.Database.MigrateAsync();
}

app.Run();

public partial class Program
{
}
