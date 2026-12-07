using HubMoradia.Application.Abstractions;
using HubMoradia.Domain;
using Microsoft.EntityFrameworkCore;

namespace HubMoradia.Infrastructure.Persistence;

public class HubDb(DbContextOptions<HubDb> options) : DbContext(options), IHubDb
{
    public DbSet<Municipality> Municipalities => Set<Municipality>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<WorkflowDefinition> Workflows => Set<WorkflowDefinition>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<StepInstance> StepInstances => Set<StepInstance>();
    public DbSet<ProjectDocument> Documents => Set<ProjectDocument>();
    public DbSet<DocumentVersion> DocumentVersions => Set<DocumentVersion>();
    public DbSet<RuleFinding> Findings => Set<RuleFinding>();
    public DbSet<Pendency> Pendencies => Set<Pendency>();
    public DbSet<AuditEntry> Audit => Set<AuditEntry>();
    public DbSet<ApiClient> ApiClients => Set<ApiClient>();
    public DbSet<WebhookSubscription> Webhooks => Set<WebhookSubscription>();
    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<AuditEntry>().HasIndex(a => a.Entity);
        b.Entity<DocumentVersion>().Property(v => v.Sha256).HasMaxLength(64);
        b.Entity<AppUser>().HasIndex(u => u.Email).IsUnique();
        b.Entity<Project>().HasIndex(p => p.Code).IsUnique();
        b.Entity<Project>().HasMany(p => p.Steps).WithOne().HasForeignKey(s => s.ProjectId);
        b.Entity<Project>().HasMany(p => p.Documents).WithOne().HasForeignKey(d => d.ProjectId);
        b.Entity<Project>().HasMany(p => p.Pendencies).WithOne().HasForeignKey(d => d.ProjectId);
        b.Entity<ProjectDocument>().HasMany(d => d.Versions).WithOne().HasForeignKey(v => v.DocumentId);
        b.Entity<ProjectDocument>().HasMany(d => d.Findings).WithOne().HasForeignKey(f => f.DocumentId);
    }
}
