using HubMoradia.Application.Abstractions;
using System.Text;
using System.Text.Json;
using HubMoradia.Domain;
using Microsoft.EntityFrameworkCore;

namespace HubMoradia.Application.Services;

public class DomainException(string message, int status = 400) : Exception(message)
{
    public int Status { get; } = status;
}

public class ProjectService(IHubDb db, AuditService audit, AssistantService ai, WebhookService hooks)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static List<WorkflowStep> ParseSteps(WorkflowDefinition w) =>
        JsonSerializer.Deserialize<List<WorkflowStep>>(w.StepsJson, Json) ?? [];

    public IQueryable<Project> Visible(IQueryable<Project> q, AppUser u) => u.Role switch
    {
        Roles.Caixa or Roles.Gestor => q,
        Roles.Incorporadora or Roles.ResponsavelTecnico => q.Where(p => p.Developer == u.Organization),
        _ => q.Where(p => p.MunicipalityId == u.MunicipalityId),
    };

    public async Task<Project> CreateAsync(Actor actor, string name, string developer, string address, int municipalityId, int workflowId,
        int units, double land, double built, double lat, double lng, string? ifcRef, DateTime? createdAt = null)
    {
        var wf = await db.Workflows.FindAsync(workflowId) ?? throw new DomainException("Workflow inexistente.");
        if (wf.MunicipalityId != municipalityId) throw new DomainException("Workflow não pertence ao município.");
        var steps = ParseSteps(wf);
        var now = createdAt ?? DateTime.UtcNow;
        var count = await db.Projects.CountAsync() + 1;
        var p = new Project
        {
            Code = $"HM-{now:yyyy}-{count:D4}", Name = name, Developer = developer, Address = address, MunicipalityId = municipalityId,
            WorkflowId = workflowId, Units = units, LandArea = land, BuiltArea = built, Lat = lat, Lng = lng, IfcRef = ifcRef,
            CreatedAt = now, CurrentStep = 0,
        };
        for (var i = 0; i < steps.Count; i++)
            p.Steps.Add(new StepInstance { Index = i, Key = steps[i].Key, Name = steps[i].Name, Role = steps[i].Role, SlaDays = steps[i].SlaDays });
        StartStep(p.Steps[0], now);
        db.Projects.Add(p);
        await db.SaveChangesAsync();
        await audit.LogAsync(actor, "projeto.criado", p.Code, $"Empreendimento '{name}' criado com workflow '{wf.Name}' v{wf.Version}.",
            "dados empresariais/cadastrais", "execução de contrato (art. 7º, V, LGPD)");
        await hooks.EmitAsync("project.created", new { p.Id, p.Code, p.Name });
        return p;
    }

    private static void StartStep(StepInstance s, DateTime at)
    {
        s.Status = "EmAnalise"; s.StartedAt = at; s.DueAt = at.AddDays(s.SlaDays);
    }

    public async Task<ProjectDocument> UploadAsync(Actor actor, Project p, string? type, string fileName, byte[] content,
        DateTime? validUntil, string storageRoot)
    {
        var text = TryExtractText(fileName, content);
        var cls = ai.Classify(fileName, text);
        var finalType = string.IsNullOrWhiteSpace(type) ? cls.Type : type!;

        var doc = await db.Documents.Include(d => d.Versions).Include(d => d.Findings)
            .FirstOrDefaultAsync(d => d.ProjectId == p.Id && d.Type == finalType);
        if (doc is null)
        {
            doc = new ProjectDocument
            {
                ProjectId = p.Id, Type = finalType,
                Name = AssistantService.TypeLabels.GetValueOrDefault(finalType, finalType),
            };
            db.Documents.Add(doc);
        }
        doc.CurrentVersion += 1;
        doc.ValidUntil = validUntil;

        var dir = Path.Combine(storageRoot, p.Id.ToString());
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"{Guid.NewGuid():N}{Path.GetExtension(fileName)}");
        await File.WriteAllBytesAsync(path, content);

        var ver = new DocumentVersion
        {
            Version = doc.CurrentVersion, FileName = fileName, SizeBytes = content.LongLength, Sha256 = Hashing.Sha256Hex(content),
            UploadedBy = actor.Name, UploadedAt = DateTime.UtcNow, ExtractedText = text, StoragePath = path,
        };
        doc.Versions.Add(ver);

        var city = await db.Municipalities.FindAsync(p.MunicipalityId);
        var findings = ai.Check(finalType, text, validUntil, city, p.BuiltArea, p.LandArea, DateTime.UtcNow);
        if (string.IsNullOrWhiteSpace(type) && cls.Confidence > 0)
            findings.Insert(0, new Finding("classificacao", "Info", $"Documento classificado como '{AssistantService.TypeLabels.GetValueOrDefault(cls.Type, cls.Type)}' ({cls.Confidence:P0}). {cls.Reason}", "ia-assistiva", null));
        foreach (var f in findings)
            doc.Findings.Add(new RuleFinding { Version = doc.CurrentVersion, Rule = f.Rule, Severity = f.Severity, Message = f.Message, Source = f.Source, Suggestion = f.Suggestion });
        doc.Status = AssistantService.StatusFrom(findings, validUntil, DateTime.UtcNow);

        await db.SaveChangesAsync();
        await audit.LogAsync(actor, "documento.versao", p.Code, $"{doc.Name} v{doc.CurrentVersion} ({fileName}, sha256 {ver.Sha256[..12]}…) — {doc.Status}",
            "documentos do empreendimento", "execução de contrato (art. 7º, V, LGPD)");
        await hooks.EmitAsync("document.uploaded", new { p.Code, doc.Type, doc.CurrentVersion, doc.Status });
        return doc;
    }

    private static string? TryExtractText(string fileName, byte[] content)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (ext is ".txt" or ".md" or ".json" or ".xml" or ".csv" or ".ifc")
            return Encoding.UTF8.GetString(content);
        return null; // PDFs/imagens: sem OCR neste MVP — o rule-check sinaliza para conferência manual.
    }

    public async Task<Project> LoadAsync(int id) =>
        await db.Projects.Include(p => p.Steps).Include(p => p.Documents).ThenInclude(d => d.Versions)
            .Include(p => p.Documents).ThenInclude(d => d.Findings).Include(p => p.Pendencies)
            .FirstOrDefaultAsync(p => p.Id == id) ?? throw new DomainException("Empreendimento não encontrado.", 404);

    /// <summary>Parecer do agente competente. Aprovar avança o fluxo; devolver abre pendência. Sempre auditado.</summary>
    public async Task<Project> DecideAsync(AppUser user, int projectId, bool approve, string opinion, string? pendencyText)
    {
        var p = await LoadAsync(projectId);
        var step = p.Steps.OrderBy(s => s.Index).FirstOrDefault(s => s.Index == p.CurrentStep)
                   ?? throw new DomainException("Etapa atual inexistente.");
        if (p.Status == "Concluido") throw new DomainException("Processo já concluído.", 409);
        if (step.Role != user.Role) throw new DomainException($"A etapa '{step.Name}' é de competência do perfil {step.Role}.", 403);
        if (step.Status != "EmAnalise") throw new DomainException("A etapa não está em análise (há pendências abertas?).", 409);
        if (string.IsNullOrWhiteSpace(opinion)) throw new DomainException("O parecer é obrigatório e fica registrado na trilha.");

        var actor = new Actor(user.Name, user.Role);
        var wf = await db.Workflows.FindAsync(p.WorkflowId);
        var def = ParseSteps(wf!).First(s => s.Key == step.Key);

        if (approve)
        {
            var missing = new List<string>();
            foreach (var req in def.RequiredDocs)
            {
                var d = p.Documents.FirstOrDefault(x => x.Type == req);
                if (d is null) missing.Add($"{AssistantService.TypeLabels.GetValueOrDefault(req, req)} (não enviado)");
                else if (d.Status != "Conforme") missing.Add($"{d.Name} ({d.Status})");
            }
            if (missing.Count > 0) throw new DomainException("Não é possível aprovar: " + string.Join("; ", missing) + ".", 409);
            if (p.Pendencies.Any(x => x.Status == "Aberta" && x.StepKey == step.Key))
                throw new DomainException("Existem pendências abertas nesta etapa.", 409);

            step.Status = "Concluida"; step.CompletedAt = DateTime.UtcNow; step.Opinion = opinion; step.DecidedBy = user.Name;
            if (step.Index + 1 < p.Steps.Count)
            {
                p.CurrentStep = step.Index + 1;
                StartStep(p.Steps.First(s => s.Index == p.CurrentStep), DateTime.UtcNow);
            }
            else p.Status = "Concluido";
            await db.SaveChangesAsync();
            await audit.LogAsync(actor, "etapa.aprovada", p.Code, $"Etapa '{step.Name}' aprovada. Parecer: {opinion}");
            await hooks.EmitAsync("step.completed", new { p.Code, step = step.Key, next = p.Status == "Concluido" ? null : p.Steps.First(s => s.Index == p.CurrentStep).Key });
        }
        else
        {
            step.Status = "Devolvida"; step.Opinion = opinion; step.DecidedBy = user.Name;
            p.ReworkCount += 1;
            p.Pendencies.Add(new Pendency
            {
                StepKey = step.Key, Text = string.IsNullOrWhiteSpace(pendencyText) ? opinion : pendencyText!,
                ToRole = Roles.Incorporadora, CreatedAt = DateTime.UtcNow, DueAt = DateTime.UtcNow.AddDays(10), CreatedBy = user.Name,
            });
            await db.SaveChangesAsync();
            await audit.LogAsync(actor, "etapa.devolvida", p.Code, $"Etapa '{step.Name}' devolvida com exigência. Parecer: {opinion}");
            await hooks.EmitAsync("step.returned", new { p.Code, step = step.Key });
        }
        return p;
    }

    public async Task<Project> ResolvePendencyAsync(AppUser user, int projectId, int pendencyId, string note)
    {
        var p = await LoadAsync(projectId);
        var pend = p.Pendencies.FirstOrDefault(x => x.Id == pendencyId) ?? throw new DomainException("Pendência não encontrada.", 404);
        if (pend.Status == "Resolvida") return p;
        pend.Status = "Resolvida";
        var step = p.Steps.First(s => s.Key == pend.StepKey);
        if (step.Status == "Devolvida" && !p.Pendencies.Any(x => x.Status == "Aberta" && x.StepKey == pend.StepKey))
        {
            step.Status = "EmAnalise";
            step.DueAt = DateTime.UtcNow.AddDays(Math.Max(3, step.SlaDays / 2)); // reanálise com prazo reduzido
        }
        await db.SaveChangesAsync();
        await audit.LogAsync(new Actor(user.Name, user.Role), "pendencia.resolvida", p.Code, $"Pendência #{pend.Id} resolvida. {note}");
        return p;
    }

    public ProjectSummary Summary(Project p, DateTime now)
    {
        var done = p.Steps.Count(s => s.Status == "Concluida");
        var overdue = p.Steps.Count(s => s.Status is "EmAnalise" or "Devolvida" && s.DueAt is { } d && d < now);
        var blocking = p.Documents.SelectMany(d => d.Findings.Where(f => f.Version == d.CurrentVersion && f.Severity == "Impeditivo")).Count();
        var open = p.Pendencies.Count(x => x.Status == "Aberta");
        return new ProjectSummary(done, p.Steps.Count, open, overdue, blocking,
            ai.Summarize(p.Name, done, p.Steps.Count, open, overdue, blocking));
    }
}

public record ProjectSummary(int Done, int Total, int OpenPendencies, int Overdue, int Blocking, string Narrative);
