using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HubMoradia.Infrastructure.Persistence;
using HubMoradia.Domain;
using HubMoradia.Application.Services;
using HubMoradia.Application.Abstractions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace HubMoradia.Api.Endpoints;

public record LoginReq(string Email, string Password);
public record MfaReq(string MfaToken, string Code);
public record NewProjectReq(string Name, string Developer, string Address, int MunicipalityId, int WorkflowId, int Units, double LandArea, double BuiltArea, double Lat, double Lng, string? IfcRef);
public record DecisionReq(bool Approve, string Opinion, string? PendencyText);
public record ResolveReq(string? Note);
public record FindingDecisionReq(string Decision);
public record WorkflowReq(int MunicipalityId, string Name, List<WorkflowStep> Steps);
public record ClientReq(string Name);
public record HookReq(string Name, string Url, string Events);

public static class HubEndpoints
{
    public static string IssueAccess(SymmetricSecurityKey key, AppUser u) => Token(key, u, "access", TimeSpan.FromHours(8));

    private static string Token(SymmetricSecurityKey key, AppUser u, string purpose, TimeSpan life)
    {
        var claims = new List<Claim> { new("uid", u.Id.ToString()), new("purpose", purpose), new(ClaimTypes.Role, u.Role), new(ClaimTypes.Name, u.Name) };
        var t = new JwtSecurityToken("hub-moradia", "hub-moradia-app", claims, expires: DateTime.UtcNow.Add(life),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(t);
    }

    private static async Task<AppUser> Me(ClaimsPrincipal p, IHubDb db)
    {
        if (p.FindFirstValue("purpose") != "access") throw new DomainException("Token inválido para esta operação.", 401);
        var id = int.Parse(p.FindFirstValue("uid") ?? "0");
        return await db.Users.FindAsync(id) ?? throw new DomainException("Usuário não encontrado.", 401);
    }

    private static void RequireRole(AppUser u, params string[] roles)
    {
        if (!roles.Contains(u.Role)) throw new DomainException("Seu perfil não tem permissão para esta operação.", 403);
    }

    private static async Task<Project> VisibleProject(ProjectService svc, IHubDb db, AppUser u, int id)
    {
        if (!await svc.Visible(db.Projects, u).AnyAsync(p => p.Id == id)) throw new DomainException("Empreendimento não encontrado.", 404);
        return await svc.LoadAsync(id);
    }

    public static object ProjectDto(Project p, ProjectService svc, WorkflowStep[]? _ = null)
    {
        var now = DateTime.UtcNow;
        return new
        {
            p.Id, p.Code, p.Name, p.Developer, p.Address, p.MunicipalityId, p.Units, p.LandArea, p.BuiltArea, p.Lat, p.Lng, p.Status,
            p.CurrentStep, p.CreatedAt, p.ReworkCount, p.IfcRef,
            steps = p.Steps.OrderBy(s => s.Index).Select(s => new { s.Index, s.Key, s.Name, s.Role, s.SlaDays, s.Status, s.StartedAt, s.DueAt, s.CompletedAt, s.Opinion, s.DecidedBy, overdue = s.Status is "EmAnalise" or "Devolvida" && s.DueAt < now }),
            summary = svc.Summary(p, now),
        };
    }

    public static void Map(WebApplication app, string storage, string jwtKey, bool demo)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
        var api = app.MapGroup("/api");

        // ===== Autenticação (senha + MFA TOTP) =====
        api.MapPost("/auth/login", async (LoginReq r, IHubDb db, AuditService audit) =>
        {
            var u = await db.Users.FirstOrDefaultAsync(x => x.Email == r.Email.Trim().ToLower());
            if (u is null || !Passwords.Verify(r.Password, u.PasswordHash))
            {
                await audit.LogAsync(Actor.System, "auth.falha", r.Email, "Tentativa de login inválida.");
                return Results.Json(new { error = "Credenciais inválidas." }, statusCode: 401);
            }
            return Results.Ok(new { mfaRequired = true, mfaToken = Token(key, u, "mfa", TimeSpan.FromMinutes(5)) });
        }).RequireRateLimiting("auth");

        api.MapPost("/auth/mfa", async (MfaReq r, IHubDb db, AuditService audit) =>
        {
            ClaimsPrincipal pr;
            try
            {
                pr = new JwtSecurityTokenHandler().ValidateToken(r.MfaToken, new TokenValidationParameters
                {
                    ValidIssuer = "hub-moradia", ValidAudience = "hub-moradia-app", IssuerSigningKey = key, ClockSkew = TimeSpan.FromSeconds(30)
                }, out _);
            }
            catch { return Results.Json(new { error = "Sessão MFA expirada." }, statusCode: 401); }
            if (pr.FindFirstValue("purpose") != "mfa") return Results.Json(new { error = "Token inválido." }, statusCode: 401);
            var u = await db.Users.FindAsync(int.Parse(pr.FindFirstValue("uid")!));
            if (u is null || !Totp.Verify(u.TotpSecret, r.Code, DateTimeOffset.UtcNow))
            {
                await audit.LogAsync(Actor.System, "auth.mfa_falha", u?.Email ?? "?", "Código MFA inválido.");
                return Results.Json(new { error = "Código MFA inválido." }, statusCode: 401);
            }
            await audit.LogAsync(new Actor(u.Name, u.Role), "auth.login", u.Email, "Login com MFA concluído.", "dados de identificação do usuário", "execução de contrato (art. 7º, V, LGPD)");
            return Results.Ok(new { token = Token(key, u, "access", TimeSpan.FromHours(8)), user = new { u.Id, u.Name, u.Email, u.Role, u.MunicipalityId, u.Organization } });
        }).RequireRateLimiting("auth");

        if (demo)
        {
            // Apenas em modo demonstração: facilita o acesso do avaliador. Desativar com Demo=false.
            api.MapGet("/auth/demo-users", async (IHubDb db) =>
                Results.Ok(await db.Users.OrderBy(u => u.Id).Select(u => new { u.Email, u.Name, u.Role }).ToListAsync()));
            api.MapGet("/auth/demo-code", async (string email, IHubDb db) =>
            {
                var u = await db.Users.FirstOrDefaultAsync(x => x.Email == email);
                return u is null ? Results.NotFound() : Results.Ok(new { code = Totp.Code(u.TotpSecret, DateTimeOffset.UtcNow), password = Seed.DemoPassword });
            });
        }

        var sec = api.MapGroup("").RequireAuthorization();

        sec.MapGet("/me", async (ClaimsPrincipal p, IHubDb db) =>
        {
            var u = await Me(p, db);
            return Results.Ok(new { u.Id, u.Name, u.Email, u.Role, u.MunicipalityId, u.Organization });
        });

        sec.MapGet("/municipalities", async (IHubDb db) => Results.Ok(await db.Municipalities.ToListAsync()));

        // ===== Painel gerencial =====
        sec.MapGet("/dashboard", async (ClaimsPrincipal p, IHubDb db, ProjectService svc) =>
        {
            var u = await Me(p, db);
            var now = DateTime.UtcNow;
            var list = await svc.Visible(db.Projects, u).Include(x => x.Steps).Include(x => x.Pendencies)
                .Include(x => x.Documents).ThenInclude(d => d.Findings).ToListAsync();
            var munis = await db.Municipalities.ToDictionaryAsync(m => m.Id);

            var active = list.Where(x => x.Status != "Concluido").ToList();
            var byStep = active.GroupBy(x => x.Steps.First(s => s.Index == x.CurrentStep).Name).Select(g => new { step = g.Key, count = g.Count() }).OrderByDescending(x => x.count);
            var completed = list.SelectMany(x => x.Steps).Where(s => s.Status == "Concluida" && s.CompletedAt != null && s.StartedAt != null).ToList();
            var onTime = completed.Count == 0 ? 0 : completed.Count(s => s.CompletedAt <= s.DueAt) * 100.0 / completed.Count;
            var avgDays = completed.Count == 0 ? 0 : completed.Average(s => (s.CompletedAt!.Value - s.StartedAt!.Value).TotalDays);
            var overdue = active.Where(x => x.Steps.Any(s => s.Index == x.CurrentStep && s.DueAt < now)).ToList();
            var weeks = Enumerable.Range(0, 12).Select(i => now.Date.AddDays(-7 * (11 - i))).Select(start => new
            {
                weekStart = start,
                completed = completed.Count(s => s.CompletedAt >= start && s.CompletedAt < start.AddDays(7)),
            });
            return Results.Ok(new
            {
                total = list.Count, active = active.Count, concluded = list.Count - active.Count, units = list.Sum(x => x.Units),
                overdue = overdue.Count, openPendencies = list.Sum(x => x.Pendencies.Count(y => y.Status == "Aberta")),
                onTimePct = Math.Round(onTime, 1), avgStepDays = Math.Round(avgDays, 1),
                reworkRatePct = list.Count == 0 ? 0 : Math.Round(list.Count(x => x.ReworkCount > 0) * 100.0 / list.Count, 1),
                byStep, weekly = weeks,
                risk = overdue.Select(x => ProjectDto(x, svc)).Take(6),
                map = list.Select(x => new { x.Id, x.Code, x.Name, x.Lat, x.Lng, x.Status, stepName = x.Steps.First(s => s.Index == x.CurrentStep).Name, municipality = munis[x.MunicipalityId].Name, late = overdue.Contains(x) }),
            });
        });

        // ===== Empreendimentos =====
        sec.MapGet("/projects", async (ClaimsPrincipal p, IHubDb db, ProjectService svc, string? q, string? status) =>
        {
            var u = await Me(p, db);
            var qry = svc.Visible(db.Projects, u).Include(x => x.Steps).Include(x => x.Pendencies).Include(x => x.Documents).ThenInclude(d => d.Findings).AsQueryable();
            if (!string.IsNullOrWhiteSpace(q)) qry = qry.Where(x => x.Name.Contains(q) || x.Code.Contains(q) || x.Developer.Contains(q));
            if (!string.IsNullOrWhiteSpace(status)) qry = qry.Where(x => x.Status == status);
            var munis = await db.Municipalities.ToDictionaryAsync(m => m.Id);
            var res = (await qry.OrderByDescending(x => x.CreatedAt).ToListAsync())
                .Select(x => new { project = ProjectDto(x, svc), municipality = munis[x.MunicipalityId].Name + "/" + munis[x.MunicipalityId].Uf });
            return Results.Ok(res);
        });

        sec.MapGet("/projects/{id:int}", async (int id, ClaimsPrincipal p, IHubDb db, ProjectService svc) =>
        {
            var u = await Me(p, db);
            var x = await VisibleProject(svc, db, u, id);
            var m = await db.Municipalities.FindAsync(x.MunicipalityId);
            var wf = await db.Workflows.FindAsync(x.WorkflowId);
            var def = ProjectService.ParseSteps(wf!);
            return Results.Ok(new
            {
                project = ProjectDto(x, svc), municipality = m, workflow = new { wf!.Id, wf.Name, wf.Version, steps = def },
                documents = x.Documents.OrderBy(d => d.Name).Select(d => new
                {
                    d.Id, d.Type, d.Name, d.CurrentVersion, d.ValidUntil, d.Status,
                    versions = d.Versions.OrderByDescending(v => v.Version).Select(v => new { v.Id, v.Version, v.FileName, v.SizeBytes, v.Sha256, v.UploadedBy, v.UploadedAt }),
                    findings = d.Findings.Where(f => f.Version == d.CurrentVersion).Select(f => new { f.Id, f.Rule, f.Severity, f.Message, f.Source, f.Suggestion, f.HumanDecision, f.DecidedBy }),
                }),
                pendencies = x.Pendencies.OrderByDescending(y => y.CreatedAt),
                canDecide = u.Role == x.Steps.First(s => s.Index == x.CurrentStep).Role && x.Steps.First(s => s.Index == x.CurrentStep).Status == "EmAnalise" && x.Status != "Concluido",
            });
        });

        sec.MapPost("/projects", async (NewProjectReq r, ClaimsPrincipal p, IHubDb db, ProjectService svc) =>
        {
            var u = await Me(p, db);
            RequireRole(u, Roles.Incorporadora, Roles.ResponsavelTecnico);
            if (string.IsNullOrWhiteSpace(r.Name) || r.Units <= 0) throw new DomainException("Nome e número de unidades são obrigatórios.");
            var created = await svc.CreateAsync(new Actor(u.Name, u.Role), r.Name.Trim(), u.Organization ?? r.Developer, r.Address, r.MunicipalityId, r.WorkflowId, r.Units, r.LandArea, r.BuiltArea, r.Lat, r.Lng, r.IfcRef);
            return Results.Ok(new { created.Id, created.Code });
        });

        sec.MapPost("/projects/{id:int}/decision", async (int id, DecisionReq r, ClaimsPrincipal p, IHubDb db, ProjectService svc) =>
        {
            var u = await Me(p, db);
            await VisibleProject(svc, db, u, id);
            var x = await svc.DecideAsync(u, id, r.Approve, r.Opinion, r.PendencyText);
            return Results.Ok(ProjectDto(x, svc));
        });

        sec.MapPost("/projects/{id:int}/pendencies/{pid:int}/resolve", async (int id, int pid, ResolveReq r, ClaimsPrincipal p, IHubDb db, ProjectService svc) =>
        {
            var u = await Me(p, db);
            RequireRole(u, Roles.Incorporadora, Roles.ResponsavelTecnico, Roles.Analista);
            await VisibleProject(svc, db, u, id);
            var x = await svc.ResolvePendencyAsync(u, id, pid, r.Note ?? "");
            return Results.Ok(ProjectDto(x, svc));
        });

        sec.MapPost("/projects/{id:int}/documents", async (int id, [FromForm] IFormFile file, [FromForm] string? type, [FromForm] string? validUntil,
            ClaimsPrincipal p, IHubDb db, ProjectService svc) =>
        {
            var u = await Me(p, db);
            var x = await VisibleProject(svc, db, u, id);
            AllowUpload(u, type);
            using var ms = new MemoryStream(); await file.CopyToAsync(ms);
            DateTime? valid = DateTime.TryParse(validUntil, out var dt) ? DateTime.SpecifyKind(dt, DateTimeKind.Utc) : null;
            var doc = await svc.UploadAsync(new Actor(u.Name, u.Role), x, type, Path.GetFileName(file.FileName), ms.ToArray(), valid, storage);
            return Results.Ok(new { doc.Id, doc.Type, doc.Name, doc.CurrentVersion, doc.Status });
        }).DisableAntiforgery(); // autenticação por Bearer (sem cookies): CSRF não se aplica

        sec.MapGet("/documents/versions/{vid:int}/download", async (int vid, ClaimsPrincipal p, IHubDb db, ProjectService svc, AuditService audit) =>
        {
            var u = await Me(p, db);
            var v = await db.DocumentVersions.FindAsync(vid) ?? throw new DomainException("Versão não encontrada.", 404);
            var d = await db.Documents.FindAsync(v.DocumentId);
            if (!await svc.Visible(db.Projects, u).AnyAsync(pp => pp.Id == d!.ProjectId)) throw new DomainException("Acesso negado.", 403);
            await audit.LogAsync(new Actor(u.Name, u.Role), "documento.download", $"doc#{d!.Id}", $"{d.Name} v{v.Version}", "documentos do empreendimento", "execução de contrato (art. 7º, V, LGPD)");
            return Results.File(File.ReadAllBytes(v.StoragePath), "application/octet-stream", v.FileName);
        });

        sec.MapPost("/findings/{fid:int}/decision", async (int fid, FindingDecisionReq r, ClaimsPrincipal p, IHubDb db, AuditService audit) =>
        {
            var u = await Me(p, db);
            RequireRole(u, Roles.Analista, Roles.Concessionaria, Roles.OrgaoExterno, Roles.Caixa);
            if (r.Decision is not ("Aceita" or "Rejeitada")) throw new DomainException("Decisão inválida.");
            var f = await db.Findings.FindAsync(fid) ?? throw new DomainException("Apontamento não encontrado.", 404);
            f.HumanDecision = r.Decision; f.DecidedBy = u.Name;
            await db.SaveChangesAsync();
            await audit.LogAsync(new Actor(u.Name, u.Role), "apontamento.decisao", $"finding#{fid}", $"Sugestão '{f.Rule}' {r.Decision.ToLower()} por humano.");
            return Results.Ok();
        });

        // ===== Fila de trabalho =====
        sec.MapGet("/queue", async (ClaimsPrincipal p, IHubDb db, ProjectService svc) =>
        {
            var u = await Me(p, db);
            var list = await svc.Visible(db.Projects, u).Where(x => x.Status != "Concluido").Include(x => x.Steps).Include(x => x.Pendencies)
                .Include(x => x.Documents).ThenInclude(d => d.Findings).ToListAsync();
            var mine = list.Where(x => x.Steps.First(s => s.Index == x.CurrentStep).Role == u.Role).ToList();
            var now = DateTime.UtcNow;
            return Results.Ok(mine.OrderBy(x => x.Steps.First(s => s.Index == x.CurrentStep).DueAt).Select(x => new
            {
                project = ProjectDto(x, svc),
                step = x.Steps.First(s => s.Index == x.CurrentStep).Name,
                due = x.Steps.First(s => s.Index == x.CurrentStep).DueAt,
                late = x.Steps.First(s => s.Index == x.CurrentStep).DueAt < now,
                waiting = x.Steps.First(s => s.Index == x.CurrentStep).Status == "Devolvida",
            }));
        });

        // ===== Workflows configuráveis por município =====
        sec.MapGet("/workflows", async (IHubDb db, int? municipalityId) =>
        {
            var q = db.Workflows.AsQueryable();
            if (municipalityId is { } m) q = q.Where(w => w.MunicipalityId == m);
            var munis = await db.Municipalities.ToDictionaryAsync(m => m.Id);
            return Results.Ok((await q.OrderBy(w => w.MunicipalityId).ThenBy(w => w.Id).ToListAsync())
                .Select(w => new { w.Id, w.MunicipalityId, municipality = munis[w.MunicipalityId].Name, w.Name, w.Version, w.Active, steps = ProjectService.ParseSteps(w) }));
        });

        sec.MapPut("/workflows/{id:int}", async (int id, WorkflowReq r, ClaimsPrincipal p, IHubDb db, AuditService audit) =>
        {
            var u = await Me(p, db);
            RequireRole(u, Roles.Analista, Roles.Gestor);
            var w = await db.Workflows.FindAsync(id) ?? throw new DomainException("Workflow não encontrado.", 404);
            if (u.Role == Roles.Analista && u.MunicipalityId != w.MunicipalityId) throw new DomainException("Você só configura workflows do seu município.", 403);
            ValidateWorkflow(r.Steps);
            w.StepsJson = JsonSerializer.Serialize(r.Steps, ProjectService.Json); w.Version += 1; w.Name = r.Name;
            await db.SaveChangesAsync();
            await audit.LogAsync(new Actor(u.Name, u.Role), "workflow.atualizado", $"wf#{w.Id}", $"'{w.Name}' agora na versão {w.Version} ({r.Steps.Count} etapas). Processos em andamento mantêm a versão em que iniciaram.");
            return Results.Ok(new { w.Id, w.Version });
        });

        sec.MapPost("/workflows", async (WorkflowReq r, ClaimsPrincipal p, IHubDb db, AuditService audit) =>
        {
            var u = await Me(p, db);
            RequireRole(u, Roles.Analista, Roles.Gestor);
            if (u.Role == Roles.Analista && u.MunicipalityId != r.MunicipalityId) throw new DomainException("Você só configura workflows do seu município.", 403);
            ValidateWorkflow(r.Steps);
            var w = new WorkflowDefinition { MunicipalityId = r.MunicipalityId, Name = r.Name, StepsJson = JsonSerializer.Serialize(r.Steps, ProjectService.Json) };
            db.Workflows.Add(w); await db.SaveChangesAsync();
            await audit.LogAsync(new Actor(u.Name, u.Role), "workflow.criado", $"wf#{w.Id}", $"'{w.Name}' criado com {r.Steps.Count} etapas.");
            return Results.Ok(new { w.Id });
        });

        sec.MapGet("/catalog", () => Results.Ok(new
        {
            roles = Roles.All,
            docTypes = AssistantService.TypeLabels.Select(kv => new { key = kv.Key, label = kv.Value }),
        }));

        // ===== Integrações =====
        sec.MapGet("/integrations", async (ClaimsPrincipal p, IHubDb db) =>
        {
            var u = await Me(p, db);
            RequireRole(u, Roles.Gestor, Roles.Caixa, Roles.Analista);
            return Results.Ok(new
            {
                clients = await db.ApiClients.OrderByDescending(c => c.Id).Select(c => new { c.Id, c.Name, c.KeyPrefix, c.Scopes, c.CreatedAt, c.Active }).ToListAsync(),
                webhooks = await db.Webhooks.Select(w => new { w.Id, w.Name, w.Url, w.Events, w.Active }).ToListAsync(),
                deliveries = await db.WebhookDeliveries.OrderByDescending(d => d.Id).Take(30).Select(d => new { d.Id, d.SubscriptionId, d.Event, d.StatusCode, d.Result, d.At, d.Signature }).ToListAsync(),
            });
        });

        sec.MapPost("/integrations/clients", async (ClientReq r, ClaimsPrincipal p, IHubDb db, AuditService audit) =>
        {
            var u = await Me(p, db);
            RequireRole(u, Roles.Gestor, Roles.Caixa);
            var raw = "hm_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            db.ApiClients.Add(new ApiClient { Name = r.Name, KeyPrefix = raw[..10], KeyHash = Hashing.Sha256Hex(raw), CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
            await audit.LogAsync(new Actor(u.Name, u.Role), "api.chave_criada", r.Name, "Nova chave de API emitida (exibida uma única vez).");
            return Results.Ok(new { apiKey = raw, note = "Guarde esta chave: ela não será exibida novamente." });
        });

        sec.MapPost("/integrations/webhooks", async (HookReq r, ClaimsPrincipal p, IHubDb db, AuditService audit) =>
        {
            var u = await Me(p, db);
            RequireRole(u, Roles.Gestor, Roles.Caixa);
            if (!Uri.TryCreate(r.Url, UriKind.Absolute, out var uri) || (uri.Scheme != "https" && uri.Scheme != "internal"))
                throw new DomainException("Webhooks exigem URL https.");
            var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            db.Webhooks.Add(new WebhookSubscription { Name = r.Name, Url = r.Url, Events = string.IsNullOrWhiteSpace(r.Events) ? "*" : r.Events, Secret = secret });
            await db.SaveChangesAsync();
            await audit.LogAsync(new Actor(u.Name, u.Role), "webhook.criado", r.Name, r.Url);
            return Results.Ok(new { secret, note = "Use este segredo para validar a assinatura HMAC-SHA256 (X-Hub-Signature)." });
        });

        // Simula um módulo externo (concessionária) devolvendo documento pela API pública, com chave de API.
        sec.MapPost("/integrations/simulate-external/{projectId:int}", async (int projectId, ClaimsPrincipal p, IHubDb db, ProjectService svc, IHttpClientFactory hf, HttpContext ctx) =>
        {
            var u = await Me(p, db);
            RequireRole(u, Roles.Gestor, Roles.Caixa, Roles.Analista);
            var x = await VisibleProject(svc, db, u, projectId);
            var raw = "hm_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            var client = new ApiClient { Name = "Módulo externo simulado (efêmero)", KeyPrefix = raw[..10], KeyHash = Hashing.Sha256Hex(raw), CreatedAt = DateTime.UtcNow, Scopes = "documents:write" };
            db.ApiClients.Add(client); await db.SaveChangesAsync();
            var http = hf.CreateClient();
            var req = new HttpRequestMessage(HttpMethod.Post, $"{ctx.Request.Scheme}://{ctx.Request.Host}/api/v1/projects/{x.Code}/documents");
            req.Headers.Add("X-Api-Key", raw);
            var form = new MultipartFormDataContent
            {
                { new StringContent("viab_energia"), "type" },
                { new StringContent(DateTime.UtcNow.AddDays(180).ToString("yyyy-MM-dd")), "validUntil" },
                { new ByteArrayContent(Encoding.UTF8.GetBytes($"Viabilidade técnica de fornecimento de energia elétrica — distribuidora (módulo externo). Ponto de conexão definido para {x.Name}. Conclusão: viável.")), "file", "viabilidade-energia-externa.txt" },
            };
            req.Content = form;
            var res = await http.SendAsync(req);
            client.Active = false; await db.SaveChangesAsync(); // chave efêmera revogada após o teste
            return Results.Ok(new { statusCode = (int)res.StatusCode, body = await res.Content.ReadAsStringAsync() });
        });

        // ===== API pública v1 (X-Api-Key) =====
        var v1 = app.MapGroup("/api/v1").WithTags("API pública v1");
        v1.MapGet("/projects", async (HttpContext c, IHubDb db) =>
        {
            await ApiKey(c, db, "projects:read");
            var list = await db.Projects.OrderBy(x => x.Id).Select(x => new { x.Code, x.Name, x.Status, x.CurrentStep, x.Units, x.Lat, x.Lng, x.CreatedAt }).ToListAsync();
            return Results.Ok(list);
        });
        v1.MapGet("/projects/{code}", async (string code, HttpContext c, IHubDb db, ProjectService svc) =>
        {
            await ApiKey(c, db, "projects:read");
            var x = await db.Projects.Include(y => y.Steps).Include(y => y.Pendencies).Include(y => y.Documents).ThenInclude(d => d.Findings).FirstOrDefaultAsync(y => y.Code == code)
                    ?? throw new DomainException("Empreendimento não encontrado.", 404);
            return Results.Ok(ProjectDto(x, svc));
        });
        v1.MapPost("/projects/{code}/documents", async (string code, HttpContext c, [FromForm] IFormFile file, [FromForm] string? type, [FromForm] string? validUntil, IHubDb db, ProjectService svc) =>
        {
            var client = await ApiKey(c, db, "documents:write");
            var x = await db.Projects.FirstOrDefaultAsync(y => y.Code == code) ?? throw new DomainException("Empreendimento não encontrado.", 404);
            using var ms = new MemoryStream(); await file.CopyToAsync(ms);
            DateTime? valid = DateTime.TryParse(validUntil, out var dt) ? DateTime.SpecifyKind(dt, DateTimeKind.Utc) : null;
            var doc = await svc.UploadAsync(new Actor($"API:{client.Name}", "Integração"), x, type, Path.GetFileName(file.FileName), ms.ToArray(), valid, storage);
            return Results.Ok(new { doc.Type, doc.CurrentVersion, doc.Status });
        }).DisableAntiforgery();

        // ===== Auditoria e LGPD =====
        sec.MapGet("/audit", async (ClaimsPrincipal p, IHubDb db, int? take, string? entity) =>
        {
            var u = await Me(p, db);
            RequireRole(u, Roles.Gestor, Roles.Caixa, Roles.Analista);
            var q = db.Audit.AsQueryable();
            if (!string.IsNullOrWhiteSpace(entity)) q = q.Where(a => a.Entity.Contains(entity));
            return Results.Ok(await q.OrderByDescending(a => a.Id).Take(Math.Clamp(take ?? 100, 1, 500)).ToListAsync());
        });

        sec.MapGet("/audit/verify", async (ClaimsPrincipal p, IHubDb db) =>
        {
            var u = await Me(p, db);
            RequireRole(u, Roles.Gestor, Roles.Caixa, Roles.Analista);
            var chain = await db.Audit.OrderBy(a => a.Id).ToListAsync();
            var (ok, broken) = AuditService.Verify(chain);
            return Results.Ok(new { ok, brokenAt = broken, entries = chain.Count, head = chain.LastOrDefault()?.Hash });
        });

        sec.MapGet("/lgpd/records", async (ClaimsPrincipal p, IHubDb db) =>
        {
            var u = await Me(p, db);
            RequireRole(u, Roles.Gestor, Roles.Caixa);
            var groups = await db.Audit.Where(a => a.DataCategory != null).GroupBy(a => new { a.DataCategory, a.LegalBasis })
                .Select(g => new { category = g.Key.DataCategory, legalBasis = g.Key.LegalBasis, operations = g.Count(), last = g.Max(a => a.At) }).ToListAsync();
            return Results.Ok(new
            {
                roles = new { controller = "Agente financeiro contratante", processor = "Vortex Software (operadora)" },
                principles = new[] { "Finalidade e adequação", "Minimização", "Segurança", "Transparência", "Prestação de contas" },
                categories = groups,
                measures = new[] { "RBAC por perfil e município", "MFA (TOTP)", "Trilha de auditoria encadeada por hash", "Criptografia em trânsito (TLS) e hash SHA-256 de documentos", "Dados de demonstração 100% sintéticos" },
            });
        });

        // ===== Evidências do piloto e marcos =====
        sec.MapGet("/evidence", async (ClaimsPrincipal p, IHubDb db, ProjectService svc) =>
        {
            var u = await Me(p, db);
            var list = await svc.Visible(db.Projects, u).Include(x => x.Steps).Include(x => x.Documents).ThenInclude(d => d.Findings).ToListAsync();
            var steps = list.SelectMany(x => x.Steps).Where(s => s.Status == "Concluida" && s.StartedAt != null && s.CompletedAt != null).ToList();
            var onTime = steps.Count == 0 ? 0 : steps.Count(s => s.CompletedAt <= s.DueAt) * 100.0 / steps.Count;
            var rework = list.Count == 0 ? 0 : list.Count(x => x.ReworkCount > 0) * 100.0 / list.Count;
            var findings = list.SelectMany(x => x.Documents).SelectMany(d => d.Findings).ToList();
            var caught = findings.Count(f => f.Severity == "Impeditivo");
            var audited = await db.Audit.CountAsync();
            return Results.Ok(new
            {
                note = "Linhas de base são HIPÓTESES de partida a validar com o contratante e os municípios no primeiro ciclo do experimento; valores medidos vêm dos dados sintéticos do protótipo.",
                indicators = new object[]
                {
                    new { key = "retrabalho", label = "Processos com retrabalho (devolução)", unit = "%", baseline = 38.0, measured = Math.Round(rework, 1), goal = 20.0, direction = "down" },
                    new { key = "prazo", label = "Etapas concluídas dentro do prazo (SLA)", unit = "%", baseline = 55.0, measured = Math.Round(onTime, 1), goal = 80.0, direction = "up" },
                    new { key = "visibilidade", label = "Processos com status consolidado em tempo real", unit = "%", baseline = 20.0, measured = 100.0, goal = 100.0, direction = "up" },
                    new { key = "impeditivos", label = "Impeditivos detectados automaticamente antes da análise humana", unit = "apont.", baseline = 0.0, measured = (double)caught, goal = (double)caught, direction = "up" },
                    new { key = "rastreabilidade", label = "Ações com registro na trilha de auditoria", unit = "reg.", baseline = 0.0, measured = (double)audited, goal = (double)audited, direction = "up" },
                },
                milestones = Milestones(),
            });
        });
    }

    private static object[] Milestones() =>
    [
        new { n = 1, months = "Mês 1–2", name = "Descoberta, desenho do piloto e arquitetura", deliverables = "Mapeamento da jornada no município-piloto; fluxos priorizados; arquitetura e plano de segurança/LGPD", acceptance = "Workflows aprovados pelo contratante e pelo município", pct = 8, amount = 118_400 },
        new { n = 2, months = "Mês 3–4", name = "Núcleo: workflow, documentos e perfis", deliverables = "Motor de workflow configurável; gestão documental versionada; perfis e MFA; trilha de auditoria", acceptance = "Fluxo ponta a ponta executado com dados de teste", pct = 22, amount = 325_600 },
        new { n = 3, months = "Mês 5–6", name = "IA assistiva, rule-checking, APIs e webhooks", deliverables = "Checklists inteligentes; rule-checking; API pública documentada; webhooks assinados", acceptance = "≥ 90% das regras acordadas cobertas e explicáveis", pct = 22, amount = 325_600 },
        new { n = 4, months = "Mês 7–8", name = "Piloto em ambiente real (recorte municipal)", deliverables = "Operação com usuários reais do município; treinamento; suporte", acceptance = "Processos reais tramitados na plataforma", pct = 18, amount = 266_400 },
        new { n = 5, months = "Mês 9–10", name = "Módulos externos e ponto de extensão BIM/CDE/IFC", deliverables = "Ao menos 1 módulo de GovTech integrado; conector CDE/IFC opcional em piloto", acceptance = "Integração operando via API/webhooks", pct = 15, amount = 222_000 },
        new { n = 6, months = "Mês 11–12", name = "Evidências, relatório final e transição", deliverables = "Painel de evidências; relatório de resultados; plano de escala e contrato de fornecimento", acceptance = "Relatório aceito; decisão de escala pelo contratante", pct = 15, amount = 222_000 },
    ];

    private static void AllowUpload(AppUser u, string? type)
    {
        var ok = u.Role switch
        {
            Roles.Incorporadora or Roles.ResponsavelTecnico => true,
            Roles.Concessionaria => type is "viab_agua" or "viab_energia",
            Roles.OrgaoExterno => type is "licenca_ambiental" or "projeto_ppci",
            _ => false,
        };
        if (!ok) throw new DomainException("Seu perfil não pode enviar este tipo de documento.", 403);
    }

    private static void ValidateWorkflow(List<WorkflowStep> steps)
    {
        if (steps.Count is < 2 or > 20) throw new DomainException("O workflow deve ter entre 2 e 20 etapas.");
        if (steps.Select(s => s.Key).Distinct().Count() != steps.Count) throw new DomainException("As chaves das etapas devem ser únicas.");
        foreach (var s in steps)
        {
            if (!Roles.All.Contains(s.Role)) throw new DomainException($"Perfil inválido na etapa '{s.Name}'.");
            if (s.SlaDays is < 1 or > 180) throw new DomainException($"Prazo inválido na etapa '{s.Name}'.");
            foreach (var d in s.RequiredDocs) if (!AssistantService.TypeLabels.ContainsKey(d)) throw new DomainException($"Tipo de documento desconhecido: {d}.");
        }
    }

    private static async Task<ApiClient> ApiKey(HttpContext c, IHubDb db, string scope)
    {
        var raw = c.Request.Headers["X-Api-Key"].ToString();
        if (string.IsNullOrEmpty(raw)) throw new DomainException("Informe X-Api-Key.", 401);
        var h = Hashing.Sha256Hex(raw);
        var client = await db.ApiClients.FirstOrDefaultAsync(x => x.KeyHash == h && x.Active) ?? throw new DomainException("Chave de API inválida.", 401);
        if (!client.Scopes.Split(',').Contains(scope)) throw new DomainException($"Escopo insuficiente (requer {scope}).", 403);
        return client;
    }
}
