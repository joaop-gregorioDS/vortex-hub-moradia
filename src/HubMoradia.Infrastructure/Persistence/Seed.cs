using System.Text;
using System.Text.Json;
using HubMoradia.Domain;
using HubMoradia.Application.Services;
using HubMoradia.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HubMoradia.Infrastructure.Persistence;

/// <summary>Dados 100% sintéticos/fictícios para demonstração. Nenhum dado pessoal real.</summary>
public static class Seed
{
    public const string DemoPassword = "Vortex@2026";

    private static WorkflowStep S(string k, string n, string r, int sla, string[]? docs = null, string? d = null) =>
        new(k, n, r, sla, docs ?? [], d);

    public static async Task RunAsync(IServiceProvider sp, string storageRoot)
    {
        var db = sp.GetRequiredService<HubDb>();
        await db.Database.MigrateAsync(); // controle de alteração de esquema: migrações versionadas
        if (await db.Municipalities.AnyAsync()) return;

        var rnd = new Random(243);
        var m1 = new Municipality { Name = "Vila Nova do Cerrado", Uf = "GO", Lat = -16.68, Lng = -49.25, MaxFar = 2.5 };
        var m2 = new Municipality { Name = "Santa Aurora", Uf = "MG", Lat = -19.92, Lng = -43.94, MaxFar = 2.0 };
        var m3 = new Municipality { Name = "Porto Verde", Uf = "SC", Lat = -27.59, Lng = -48.55, MaxFar = 1.8 };
        db.Municipalities.AddRange(m1, m2, m3);
        await db.SaveChangesAsync();

        WorkflowDefinition Wf(Municipality m, string name, params WorkflowStep[] steps) => new()
        { MunicipalityId = m.Id, Name = name, StepsJson = JsonSerializer.Serialize(steps, ProjectService.Json) };

        var wfLic1 = Wf(m1, "Licenciamento de empreendimento habitacional",
            S("cadastro", "Cadastro do empreendimento", Roles.Incorporadora, 3, d: "Identificação do empreendimento, responsáveis e localização."),
            S("conferencia", "Conferência documental", Roles.Analista, 8, ["matricula", "projeto_arquitetonico", "art_rrt", "certidoes"], "Completude e conformidade dos documentos iniciais."),
            S("urbanistica", "Análise urbanística", Roles.Analista, 15, d: "Parâmetros do plano diretor e código de obras."),
            S("concessionarias", "Anuência de concessionárias", Roles.Concessionaria, 20, ["viab_agua", "viab_energia"], "Viabilidade de água/esgoto e energia."),
            S("ambiental_ppci", "Pareceres ambiental e bombeiros", Roles.OrgaoExterno, 20, ["licenca_ambiental", "projeto_ppci"], "Competência exclusiva dos órgãos externos."),
            S("alvara", "Emissão de alvará", Roles.Analista, 5),
            S("caixa", "Análise do agente financeiro", Roles.Caixa, 10, d: "Validação de lastro documental para a operação habitacional."));
        var wfHab1 = Wf(m1, "Habite-se e regularização",
            S("pedido", "Pedido de habite-se", Roles.Incorporadora, 2),
            S("vistoria", "Vistoria final", Roles.Analista, 10),
            S("bombeiros", "Vistoria do Corpo de Bombeiros", Roles.OrgaoExterno, 12, ["projeto_ppci"]),
            S("habitese", "Emissão do habite-se", Roles.Analista, 5));
        var wfLic2 = Wf(m2, "Licenciamento de empreendimento habitacional",
            S("cadastro", "Cadastro do empreendimento", Roles.Incorporadora, 5),
            S("conferencia", "Conferência documental", Roles.Analista, 12, ["matricula", "projeto_arquitetonico", "art_rrt", "certidoes"]),
            S("urbanistica", "Análise urbanística", Roles.Analista, 25),
            S("ambiental_ppci", "Pareceres ambiental e bombeiros", Roles.OrgaoExterno, 30, ["licenca_ambiental", "projeto_ppci"]),
            S("alvara", "Emissão de alvará", Roles.Analista, 8),
            S("caixa", "Análise do agente financeiro", Roles.Caixa, 12));
        var wfLic3 = Wf(m3, "Licenciamento de empreendimento habitacional",
            S("cadastro", "Cadastro do empreendimento", Roles.Incorporadora, 3),
            S("conferencia", "Conferência documental", Roles.Analista, 10, ["matricula", "projeto_arquitetonico", "art_rrt", "certidoes"]),
            S("urbanistica", "Análise urbanística", Roles.Analista, 20),
            S("concessionarias", "Anuência de concessionárias", Roles.Concessionaria, 15, ["viab_agua", "viab_energia"]),
            S("alvara", "Emissão de alvará", Roles.Analista, 6),
            S("caixa", "Análise do agente financeiro", Roles.Caixa, 10));
        db.Workflows.AddRange(wfLic1, wfHab1, wfLic2, wfLic3);
        await db.SaveChangesAsync();

        AppUser U(string email, string name, string role, int? mun = null, string? org = null) => new()
        { Email = email, Name = name, Role = role, MunicipalityId = mun, Organization = org, PasswordHash = Passwords.Hash(DemoPassword), TotpSecret = Totp.NewSecret() };
        db.Users.AddRange(
            U("gestor@demo.hub", "Gestora do Hub (demo)", Roles.Gestor),
            U("financeiro@demo.hub", "Analista do Agente Financeiro (demo)", Roles.Caixa),
            U("analista@vilanova.demo", "Analista Municipal — Vila Nova (demo)", Roles.Analista, m1.Id),
            U("analista@santaaurora.demo", "Analista Municipal — Santa Aurora (demo)", Roles.Analista, m2.Id),
            U("analista@portoverde.demo", "Analista Municipal — Porto Verde (demo)", Roles.Analista, m3.Id),
            U("concessionaria@vilanova.demo", "Concessionária de Água e Energia (demo)", Roles.Concessionaria, m1.Id),
            U("orgao@vilanova.demo", "Órgão Ambiental e Bombeiros (demo)", Roles.OrgaoExterno, m1.Id),
            U("orgao@santaaurora.demo", "Órgão Ambiental e Bombeiros (demo)", Roles.OrgaoExterno, m2.Id),
            U("incorporadora@cerrado.demo", "Incorporadora Cerrado (demo)", Roles.Incorporadora, org: "Cerrado Incorporações"),
            U("rt@cerrado.demo", "Responsável Técnico Cerrado (demo)", Roles.ResponsavelTecnico, org: "Cerrado Incorporações"),
            U("incorporadora@horizonte.demo", "Incorporadora Horizonte (demo)", Roles.Incorporadora, org: "Horizonte Construtora"));

        // Integrações de exemplo (módulo externo simulado)
        db.Webhooks.Add(new WebhookSubscription { Name = "Módulo externo — Concessionária (simulado)", Url = "internal://concessionaria", Events = "step.completed,project.created", Secret = "demo-secret" });
        await db.SaveChangesAsync();

        var projects = sp.GetRequiredService<ProjectService>();
        var now = DateTime.UtcNow;

        // (nome, incorporadora, município, workflow, unidades, terreno, construída, dLat, dLng, etapasConcluídas, falha)
        var specs = new (string n, string dev, Municipality m, WorkflowDefinition w, int u, double land, double built, double dLat, double dLng, int done, string flaw)[]
        {
            ("Residencial Ipê Branco", "Cerrado Incorporações", m1, wfLic1, 240, 12000, 28800, 0.020, 0.015, 7, ""),
            ("Condomínio Vale das Acácias", "Cerrado Incorporações", m1, wfLic1, 180, 9000, 20700, -0.015, 0.030, 5, ""),
            ("Jardins do Pequi", "Cerrado Incorporações", m1, wfLic1, 320, 15000, 40500, 0.040, -0.020, 2, "far"),
            ("Mirante do Buriti", "Horizonte Construtora", m1, wfLic1, 96, 5000, 11500, -0.030, -0.010, 4, ""),
            ("Parque das Gameleiras", "Horizonte Construtora", m1, wfLic1, 400, 22000, 50600, 0.010, 0.050, 2, "art"),
            ("Residencial Aroeira", "Cerrado Incorporações", m1, wfLic1, 150, 8000, 17600, -0.045, 0.020, 1, ""),
            ("Bosque dos Ipês — Habite-se", "Cerrado Incorporações", m1, wfHab1, 200, 10000, 23000, 0.025, -0.040, 2, ""),
            ("Reserva do Cerrado — Habite-se", "Horizonte Construtora", m1, wfHab1, 120, 6500, 14000, -0.020, -0.035, 4, ""),
            ("Vila Serena", "Horizonte Construtora", m2, wfLic2, 260, 14000, 27500, 0.020, 0.020, 4, ""),
            ("Alameda das Palmeiras", "Cerrado Incorporações", m2, wfLic2, 140, 7500, 16500, -0.010, -0.025, 2, "cert"),
            ("Residencial Montanhas", "Horizonte Construtora", m2, wfLic2, 80, 4000, 8800, 0.030, 0.010, 6, ""),
            ("Maré Alta Residence", "Horizonte Construtora", m3, wfLic3, 110, 6000, 10200, 0.012, 0.018, 3, ""),
            ("Costa Verde Habitacional", "Cerrado Incorporações", m3, wfLic3, 300, 16000, 31000, -0.020, 0.025, 1, "far"),
            ("Residencial Ilhéus do Sul", "Horizonte Construtora", m3, wfLic3, 90, 5200, 8900, -0.012, -0.020, 5, ""),
        };

        var sys = Actor.System;
        foreach (var s in specs)
        {
            var steps = ProjectService.ParseSteps(s.w);
            var age = rnd.Next(25, 210);
            var created = now.AddDays(-age);
            var p = await projects.CreateAsync(sys, s.n, s.dev, $"Lote {rnd.Next(1, 40)}, Quadra {rnd.Next(1, 30)} — {s.m.Name}/{s.m.Uf}", s.m.Id, s.w.Id,
                s.u, s.land, s.built, s.m.Lat + s.dLat, s.m.Lng + s.dLng, s.n.Contains("Ipê Branco") ? "ifc://cde.demo/ipe-branco/model.ifc" : null, created);

            // documentos exigidos até a etapa corrente (inclusive)
            var upto = Math.Min(s.done, steps.Count - 1);
            for (var i = 0; i <= upto; i++)
                foreach (var req in steps[i].RequiredDocs)
                {
                    var (txt, valid) = DocText(req, s.flaw, p, s.m, now);
                    await projects.UploadAsync(sys, p, req, $"{req}.txt", Encoding.UTF8.GetBytes(txt), valid, storageRoot);
                }

            // linha do tempo retroativa
            var full = await projects.LoadAsync(p.Id);
            var durations = Enumerable.Range(0, s.done).Select(i => Math.Max(1, steps[i].SlaDays * (0.5 + rnd.NextDouble() * 1.0))).ToList();
            var avail = age - 2.0;
            var scale = durations.Sum() > avail ? avail / durations.Sum() : 1.0;
            var cursor = created;
            for (var i = 0; i < full.Steps.Count; i++)
            {
                var st = full.Steps.First(x => x.Index == i);
                if (i < s.done)
                {
                    var d = durations[i] * scale;
                    st.Status = "Concluida"; st.StartedAt = cursor; st.DueAt = cursor.AddDays(st.SlaDays);
                    cursor = cursor.AddDays(d); st.CompletedAt = cursor; st.DecidedBy = "agente competente (demo)";
                    st.Opinion = "Etapa analisada e aprovada conforme legislação local.";
                }
                else if (i == s.done) { st.Status = "EmAnalise"; st.StartedAt = cursor; st.DueAt = cursor.AddDays(st.SlaDays); }
            }
            if (s.done >= steps.Count) { full.Status = "Concluido"; full.CurrentStep = steps.Count - 1; }
            else full.CurrentStep = s.done;

            if (s.flaw is "art" or "cert" or "far" && s.done < steps.Count) full.ReworkCount += 1;
            if (s.flaw == "far")
            {
                var cur = full.Steps.First(x => x.Index == full.CurrentStep);
                cur.Status = "Devolvida"; cur.Opinion = "Coeficiente de aproveitamento acima do permitido.";
                full.Pendencies.Add(new Pendency { StepKey = cur.Key, Text = "Reduzir área construída ou comprovar outorga onerosa do potencial construtivo adicional.", ToRole = Roles.Incorporadora, CreatedAt = now.AddDays(-4), DueAt = now.AddDays(6), CreatedBy = "Analista Municipal (demo)" });
            }
            full.ReworkCount += s.done >= 4 ? rnd.Next(0, 2) : 0;
            await db.SaveChangesAsync();
        }

        var audit = sp.GetRequiredService<AuditService>();
        await audit.LogAsync(sys, "sistema.seed", "hub", "Ambiente de demonstração carregado com dados sintéticos.");
    }

    private static (string text, DateTime? valid) DocText(string type, string flaw, Project p, Municipality m, DateTime now)
    {
        switch (type)
        {
            case "matricula":
                return ($"CARTÓRIO DE REGISTRO DE IMÓVEIS — {m.Name}/{m.Uf}\nMatrícula nº {10000 + p.Id * 37}\nProprietário: {p.Developer}\nImóvel: {p.Address}. Área do terreno {p.LandArea:N0} m².\n", null);
            case "projeto_arquitetonico":
                return ($"PROJETO ARQUITETÔNICO — {p.Name}\nÁrea construída: {p.BuiltArea:N0} m²\nCoeficiente de aproveitamento calculado conforme plano diretor.\nPlanta baixa e cortes anexos.\n", null);
            case "art_rrt":
                return (flaw == "art"
                    ? $"Termo de Responsabilidade Técnica do projeto {p.Name}. Profissional responsável: engenheiro civil. (registro profissional não informado)"
                    : $"ART nº 2026{p.Id:D6}-A Responsabilidade técnica pelo projeto {p.Name}. CREA-GO 12345{p.Id}/D", now.AddDays(365));
            case "certidoes":
                return ($"Certidão negativa de débitos — regularidade fiscal de {p.Developer}.", flaw == "cert" ? now.AddDays(-12) : now.AddDays(75));
            case "viab_agua":
                return ($"Carta de viabilidade — abastecimento de água e esgotamento sanitário para {p.Name}. Conclusão: FAVORÁVEL ao atendimento.", now.AddDays(300));
            case "viab_energia":
                return ($"Viabilidade técnica de fornecimento de energia elétrica — distribuidora. Ponto de conexão definido. Conclusão: viável.", now.AddDays(180));
            case "licenca_ambiental":
                return ($"Licença Prévia — órgão ambiental competente. Licença ambiental para {p.Name}.", now.AddDays(400));
            case "projeto_ppci":
                return ($"PPCI — Prevenção e Proteção Contra Incêndio. Projeto aprovado pelo Corpo de Bombeiros, protocolo CBM-{p.Id:D5}.", now.AddDays(500));
            default: return ($"Documento {type}", null);
        }
    }
}
