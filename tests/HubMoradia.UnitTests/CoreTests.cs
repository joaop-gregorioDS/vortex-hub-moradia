using HubMoradia.Domain;
using HubMoradia.Application.Services;
using Xunit;

namespace HubMoradia.UnitTests;

public class CoreTests
{
    [Fact]
    public void Totp_matches_rfc6238_vector()
    {
        // Segredo ASCII "12345678901234567890" em base32 (RFC 6238, SHA1), T=59s => 94287082 (8 dígitos) => 6 dígitos: 287082
        const string secret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";
        Assert.Equal("287082", Totp.Code(secret, DateTimeOffset.FromUnixTimeSeconds(59)));
        Assert.True(Totp.Verify(secret, "287082", DateTimeOffset.FromUnixTimeSeconds(70)));
        Assert.False(Totp.Verify(secret, "000000", DateTimeOffset.FromUnixTimeSeconds(59)));
    }

    [Fact]
    public void Password_hash_roundtrip()
    {
        var h = Passwords.Hash("Vortex@2026");
        Assert.True(Passwords.Verify("Vortex@2026", h));
        Assert.False(Passwords.Verify("errada", h));
    }

    private static List<AuditEntry> Chain(int n)
    {
        var list = new List<AuditEntry>(); var prev = "GENESIS";
        for (var i = 1; i <= n; i++)
        {
            var e = new AuditEntry { Id = i, At = new DateTime(2026, 11, 1, 10, 0, i, DateTimeKind.Utc), Actor = "a", Role = "r", Action = "x", Entity = "e", Detail = $"d{i}", PrevHash = prev };
            e.Hash = AuditService.ComputeHash(e); prev = e.Hash; list.Add(e);
        }
        return list;
    }

    [Fact]
    public void Audit_chain_detects_tampering()
    {
        var c = Chain(5);
        Assert.True(AuditService.Verify(c).ok);
        c[2].Detail = "adulterado";
        var (ok, broken) = AuditService.Verify(c);
        Assert.False(ok); Assert.Equal(3, broken);
    }

    [Fact]
    public void Audit_chain_detects_deleted_entry()
    {
        var c = Chain(5); c.RemoveAt(1);
        Assert.False(AuditService.Verify(c).ok);
    }

    private readonly AssistantService _ai = new();
    private static readonly Municipality City = new() { Name = "X", Uf = "GO", MaxFar = 2.5 };

    [Fact]
    public void Rule_check_flags_far_above_limit()
    {
        var f = _ai.Check("projeto_arquitetonico", "Área construída: 40.500 m²", null, City, 40500, 15000, DateTime.UtcNow);
        Assert.Contains(f, x => x.Rule == "urbanistico.coeficiente" && x.Severity == "Impeditivo");
    }

    [Fact]
    public void Rule_check_flags_expired_document()
    {
        var f = _ai.Check("certidoes", "Certidão negativa", DateTime.UtcNow.AddDays(-3), City, 0, 0, DateTime.UtcNow);
        Assert.Contains(f, x => x.Rule == "validade" && x.Severity == "Impeditivo");
        Assert.Equal("Vencido", AssistantService.StatusFrom(f, DateTime.UtcNow.AddDays(-3), DateTime.UtcNow));
    }

    [Fact]
    public void Rule_check_requires_professional_registration_on_art()
    {
        var f = _ai.Check("art_rrt", "Termo de responsabilidade técnica sem registro", null, City, 0, 0, DateTime.UtcNow);
        Assert.Contains(f, x => x.Rule == "art.registro");
        var ok = _ai.Check("art_rrt", "ART nº 2026ABC123 CREA-GO 123456/D", null, City, 0, 0, DateTime.UtcNow);
        Assert.DoesNotContain(ok, x => x.Severity == "Impeditivo");
    }

    [Fact]
    public void Classifier_identifies_document_type()
    {
        var c = _ai.Classify("arquivo.txt", "Carta de viabilidade — abastecimento de água e esgotamento sanitário");
        Assert.Equal("viab_agua", c.Type);
        Assert.Equal("outro", _ai.Classify("x.bin", null).Type);
    }
}
