using HubMoradia.Domain;
using Microsoft.EntityFrameworkCore;

namespace HubMoradia.Application.Abstractions;

/// <summary>Porta de persistência da camada de aplicação (implementada pela Infrastructure com EF Core).</summary>
public interface IHubDb
{
    DbSet<Municipality> Municipalities { get; }
    DbSet<AppUser> Users { get; }
    DbSet<WorkflowDefinition> Workflows { get; }
    DbSet<Project> Projects { get; }
    DbSet<StepInstance> StepInstances { get; }
    DbSet<ProjectDocument> Documents { get; }
    DbSet<DocumentVersion> DocumentVersions { get; }
    DbSet<RuleFinding> Findings { get; }
    DbSet<Pendency> Pendencies { get; }
    DbSet<AuditEntry> Audit { get; }
    DbSet<ApiClient> ApiClients { get; }
    DbSet<WebhookSubscription> Webhooks { get; }
    DbSet<WebhookDelivery> WebhookDeliveries { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
