using HubMoradia.Application.Abstractions;
using HubMoradia.Application.Services;
using HubMoradia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HubMoradia.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddHubMoradia(this IServiceCollection services, IConfiguration cfg)
    {
        var conn = cfg.GetConnectionString("Hub") ?? cfg["Database:ConnectionString"]
                   ?? "Host=localhost;Port=5433;Database=hubmoradia;Username=hub;Password=hub";
        services.AddDbContext<HubDb>(o => o.UseNpgsql(conn, n => n.MigrationsAssembly(typeof(HubDb).Assembly.FullName)));
        services.AddScoped<IHubDb>(sp => sp.GetRequiredService<HubDb>());
        services.AddScoped<AuditService>();
        services.AddScoped<AssistantService>();
        services.AddScoped<WebhookService>();
        services.AddScoped<ProjectService>();
        services.AddHttpClient();
        return services;
    }
}
