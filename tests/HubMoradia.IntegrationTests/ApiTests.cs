using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;
using Xunit;

namespace HubMoradia.IntegrationTests;

/// <summary>Sobe a API real contra um PostgreSQL efêmero (Testcontainers), aplicando as migrações e o seed.</summary>
public sealed class HubFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _pg.StartAsync();
        var storage = Path.Combine(Path.GetTempPath(), "hubm-tests-" + Guid.NewGuid().ToString("N"));
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Hub", _pg.GetConnectionString());
            b.UseSetting("Storage:Path", storage);
            b.UseSetting("Demo", "true");
        });
        _ = Factory.CreateClient(); // força o startup (migrações + seed)
    }

    public async Task DisposeAsync() { await Factory.DisposeAsync(); await _pg.DisposeAsync(); }
}

public class ApiTests(HubFixture fx) : IClassFixture<HubFixture>
{
    private static readonly JsonSerializerOptions J = new(JsonSerializerDefaults.Web);

    private async Task<HttpClient> LoginAs(string email)
    {
        var c = fx.Factory.CreateClient();
        var demo = await c.GetFromJsonAsync<JsonElement>($"/api/auth/demo-code?email={email}");
        var l = await (await c.PostAsJsonAsync("/api/auth/login", new { email, password = demo.GetProperty("password").GetString() })).Content.ReadFromJsonAsync<JsonElement>();
        var m = await c.PostAsJsonAsync("/api/auth/mfa", new { mfaToken = l.GetProperty("mfaToken").GetString(), code = demo.GetProperty("code").GetString() });
        m.EnsureSuccessStatusCode();
        var token = (await m.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    [Fact]
    public async Task Health_responde_ok()
    {
        var r = await fx.Factory.CreateClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Fact]
    public async Task Login_exige_codigo_mfa_valido()
    {
        var c = fx.Factory.CreateClient();
        var l = await (await c.PostAsJsonAsync("/api/auth/login", new { email = "gestor@demo.hub", password = "Vortex@2026" })).Content.ReadFromJsonAsync<JsonElement>();
        var m = await c.PostAsJsonAsync("/api/auth/mfa", new { mfaToken = l.GetProperty("mfaToken").GetString(), code = "000000" });
        Assert.Equal(HttpStatusCode.Unauthorized, m.StatusCode);
    }

    [Fact]
    public async Task Rotas_protegidas_exigem_token()
    {
        var r = await fx.Factory.CreateClient().GetAsync("/api/dashboard");
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Painel_traz_dados_do_seed()
    {
        var c = await LoginAs("gestor@demo.hub");
        var d = await c.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal(14, d.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Etapa_so_pode_ser_decidida_pelo_perfil_competente()
    {
        var c = await LoginAs("financeiro@demo.hub");
        // projeto 6 (Residencial Aroeira) está na Conferência documental, competência do município
        var r = await c.PostAsJsonAsync("/api/projects/6/decision", new { approve = true, opinion = "ok" });
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    [Fact]
    public async Task Aprovacao_bloqueada_quando_faltam_documentos()
    {
        var inc = await LoginAs("incorporadora@cerrado.demo");
        var created = await (await inc.PostAsJsonAsync("/api/projects", new
        {
            name = "Teste de integração", developer = "", address = "Rua 1", municipalityId = 1, workflowId = 1,
            units = 10, landArea = 1000, builtArea = 1500, lat = -16.7, lng = -49.2,
        })).Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetInt32();
        (await inc.PostAsJsonAsync($"/api/projects/{id}/decision", new { approve = true, opinion = "Cadastro conferido" })).EnsureSuccessStatusCode();

        var analista = await LoginAs("analista@vilanova.demo");
        var r = await analista.PostAsJsonAsync($"/api/projects/{id}/decision", new { approve = true, opinion = "ok" });
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        Assert.Contains("não enviado", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Trilha_de_auditoria_permanece_integra()
    {
        var c = await LoginAs("gestor@demo.hub");
        var v = await c.GetFromJsonAsync<JsonElement>("/api/audit/verify");
        Assert.True(v.GetProperty("ok").GetBoolean());
    }
}
