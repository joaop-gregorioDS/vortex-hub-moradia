using HubMoradia.Application.Abstractions;
using HubMoradia.Domain;
using Microsoft.EntityFrameworkCore;

namespace HubMoradia.Application.Services;

public record Actor(string Name, string Role)
{
    public static readonly Actor System = new("sistema", "Sistema");
}

public class AuditService(IHubDb db)
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public async Task<AuditEntry> LogAsync(Actor actor, string action, string entity, string detail,
        string? dataCategory = null, string? legalBasis = null)
    {
        await Gate.WaitAsync();
        try
        {
            var prev = await db.Audit.OrderByDescending(a => a.Id).Select(a => a.Hash).FirstOrDefaultAsync() ?? "GENESIS";
            var e = new AuditEntry
            {
                At = new DateTime(DateTime.UtcNow.Ticks / 10 * 10, DateTimeKind.Utc), /* precisão de microssegundos: igual ao Postgres, mantém o hash estável */ Actor = actor.Name, Role = actor.Role, Action = action, Entity = entity,
                Detail = detail, DataCategory = dataCategory, LegalBasis = legalBasis, PrevHash = prev
            };
            e.Hash = ComputeHash(e);
            db.Audit.Add(e);
            await db.SaveChangesAsync();
            return e;
        }
        finally { Gate.Release(); }
    }

    public static string ComputeHash(AuditEntry e) =>
        Hashing.Sha256Hex($"{e.PrevHash}|{e.At.Ticks}|{e.Actor}|{e.Role}|{e.Action}|{e.Entity}|{e.Detail}|{e.DataCategory}|{e.LegalBasis}");

    /// <summary>Verifica a integridade da cadeia; retorna o primeiro id inválido, se houver.</summary>
    public static (bool ok, long? brokenAt) Verify(IEnumerable<AuditEntry> chainOrdered)
    {
        var prev = "GENESIS";
        foreach (var e in chainOrdered)
        {
            if (e.PrevHash != prev || e.Hash != ComputeHash(e)) return (false, e.Id);
            prev = e.Hash;
        }
        return (true, null);
    }
}
