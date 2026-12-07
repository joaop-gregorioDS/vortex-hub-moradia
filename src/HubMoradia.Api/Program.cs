using System.Globalization;
using System.Text;
using System.Threading.RateLimiting;
using HubMoradia.Api.Endpoints;
using HubMoradia.Infrastructure;
using HubMoradia.Infrastructure.Persistence;
using HubMoradia.Application.Services;
using HubMoradia.Application.Abstractions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

// Mensagens e números em pt-BR, independentemente da cultura do servidor/container.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = new CultureInfo("pt-BR");

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;

builder.Services.AddHubMoradia(cfg); // Infrastructure: EF Core + PostgreSQL + serviços de aplicação

var jwtKey = cfg["Jwt:Key"] ?? "dev-only-key-change-me-dev-only-key-change-me-32+";
builder.Services.AddSingleton(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidIssuer = "hub-moradia", ValidateAudience = true, ValidAudience = "hub-moradia-app",
        ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
        ClockSkew = TimeSpan.FromSeconds(30),
    };
});
builder.Services.AddAuthorization();
builder.Services.AddAntiforgery();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { Title = "Vortex Hub Moradia — API", Version = "v1", Description = "API aberta para integração com GovTechs, startups e módulos externos (autenticação por X-Api-Key em /api/v1)." });
});
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    // Camada Anti-abuso/DDoS da aplicação: limites globais por IP (taxa e concorrência).
    // A defesa volumétrica (L3/L4) fica no WAF/CDN e no Nginx (ver deploy/nginx-antiddos.conf).
    o.GlobalLimiter = PartitionedRateLimiter.CreateChained(
        PartitionedRateLimiter.Create<HttpContext, string>(ctx => RateLimitPartition.GetSlidingWindowLimiter(
            ctx.Connection.RemoteIpAddress?.ToString() ?? "x",
            _ => new SlidingWindowRateLimiterOptions { PermitLimit = 600, Window = TimeSpan.FromMinutes(1), SegmentsPerWindow = 6, QueueLimit = 0 })),
        PartitionedRateLimiter.Create<HttpContext, string>(ctx => RateLimitPartition.GetConcurrencyLimiter(
            ctx.Connection.RemoteIpAddress?.ToString() ?? "x",
            _ => new ConcurrencyLimiterOptions { PermitLimit = 40, QueueLimit = 0 })));
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "x",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    o.KnownNetworks.Clear(); o.KnownProxies.Clear(); // a app só é exposta atrás do Nginx do host (127.0.0.1)
});
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins("http://localhost:5173", "http://127.0.0.1:5173").AllowAnyHeader().AllowAnyMethod()));
builder.WebHost.ConfigureKestrel(k =>
{
    k.Limits.MaxRequestBodySize = 25 * 1024 * 1024;
    k.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);   // mitiga slowloris
    k.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(30);
    k.Limits.MaxConcurrentConnections = 500;
    k.Limits.MinRequestBodyDataRate = new Microsoft.AspNetCore.Server.Kestrel.Core.MinDataRate(240, TimeSpan.FromSeconds(10));
});

var app = builder.Build();
var storage = Path.GetFullPath(cfg["Storage:Path"] ?? "App_Data/files");
Directory.CreateDirectory(storage);

using (var scope = app.Services.CreateScope())
    await Seed.RunAsync(scope.ServiceProvider, storage);

app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff"; h["X-Frame-Options"] = "DENY"; h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (DomainException ex) when (!ctx.Response.HasStarted)
    {
        ctx.Response.StatusCode = ex.Status; await ctx.Response.WriteAsJsonAsync(new { error = ex.Message });
    }
});
app.UseForwardedHeaders();
app.UseCors();
app.UseRateLimiter();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.UseSwagger();
app.UseSwaggerUI(c => { c.SwaggerEndpoint("/swagger/v1/swagger.json", "Hub Moradia API v1"); c.RoutePrefix = "docs"; });

HubEndpoints.Map(app, storage, jwtKey, cfg.GetValue("Demo", true));
SsoEndpoints.Map(app, new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)), cfg.GetSection("Sso").Get<SsoOptions>() ?? new SsoOptions());
app.MapGet("/health", () => Results.Ok(new { status = "ok", at = DateTime.UtcNow }));
app.MapFallbackToFile("index.html");
app.Run();

public partial class Program { }
