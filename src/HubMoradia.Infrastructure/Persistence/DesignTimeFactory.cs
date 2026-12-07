using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HubMoradia.Infrastructure.Persistence;

/// <summary>Usado só pelo `dotnet ef` para gerar migrações (não abre conexão).</summary>
public class DesignTimeFactory : IDesignTimeDbContextFactory<HubDb>
{
    public HubDb CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<HubDb>().UseNpgsql("Host=localhost;Database=design;Username=x;Password=x").Options);
}
