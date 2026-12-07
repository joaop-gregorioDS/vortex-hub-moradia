using HubMoradia.Application.Abstractions;
using System.Text.RegularExpressions;
using HubMoradia.Domain;

namespace HubMoradia.Application.Services;

public record Finding(string Rule, string Severity, string Message, string Source, string? Suggestion);
public record DocClassification(string Type, double Confidence, string Reason);

/// <summary>
/// IA assistiva e rule-checking. Tudo aqui é SUGESTÃO: nenhuma decisão administrativa é tomada
/// pelo sistema — o parecer sempre é registrado por um agente humano competente.
/// Implementação determinística e explicável; um provedor LLM pode ser plugado via IAssistantProvider.
/// </summary>
public class AssistantService
{
    public static readonly Dictionary<string, string[]> TypeKeywords = new()
    {
        ["matricula"] = ["matrícula", "matricula", "registro de imóveis", "cartório", "ofício de registro"],
        ["projeto_arquitetonico"] = ["projeto arquitet", "planta baixa", "área construída", "coeficiente de aproveitamento"],
        ["art_rrt"] = ["art nº", "rrt", "responsabilidade técnica", "crea", "cau"],
        ["certidoes"] = ["certidão negativa", "certidao negativa", "regularidade fiscal"],
        ["viab_agua"] = ["viabilidade", "abastecimento de água", "saneamento", "esgotamento"],
        ["viab_energia"] = ["viabilidade", "energia elétrica", "distribuidora", "ponto de conexão"],
        ["licenca_ambiental"] = ["licença ambiental", "licenca ambiental", "órgão ambiental", "licença prévia"],
        ["projeto_ppci"] = ["ppci", "prevenção e proteção contra incêndio", "corpo de bombeiros", "saídas de emergência"],
        ["habite_se"] = ["habite-se", "carta de habite", "vistoria final"],
    };

    public static readonly Dictionary<string, string> TypeLabels = new()
    {
        ["matricula"] = "Matrícula do imóvel",
        ["projeto_arquitetonico"] = "Projeto arquitetônico",
        ["art_rrt"] = "ART/RRT do responsável técnico",
        ["certidoes"] = "Certidões negativas",
        ["viab_agua"] = "Viabilidade — água e esgoto",
        ["viab_energia"] = "Viabilidade — energia",
        ["licenca_ambiental"] = "Licença ambiental",
        ["projeto_ppci"] = "Projeto PPCI (bombeiros)",
        ["habite_se"] = "Habite-se",
    };

    public DocClassification Classify(string fileName, string? text)
    {
        var hay = ((fileName ?? "") + " " + (text ?? "")).ToLowerInvariant();
        string best = "outro"; var bestHits = 0; string reason = "Sem palavras-chave reconhecidas.";
        foreach (var (type, kws) in TypeKeywords)
        {
            var hits = kws.Where(k => hay.Contains(k)).ToList();
            if (hits.Count > bestHits) { best = type; bestHits = hits.Count; reason = "Termos encontrados: " + string.Join(", ", hits); }
        }
        var conf = bestHits == 0 ? 0.0 : Math.Min(0.95, 0.45 + 0.2 * bestHits);
        return new DocClassification(best, conf, reason);
    }

    /// <summary>Rule-checking: verificação automática de regras e conformidade do documento.</summary>
    public List<Finding> Check(string type, string? text, DateTime? validUntil, Municipality? city, double builtArea, double landArea, DateTime now)
    {
        var f = new List<Finding>();
        var t = text ?? "";

        if (validUntil is { } v && v.Date < now.Date)
            f.Add(new("validade", "Impeditivo", $"Documento vencido em {v:dd/MM/yyyy}.", "rule-check", "Solicitar nova emissão e anexar como nova versão."));
        else if (validUntil is { } v2 && (v2.Date - now.Date).TotalDays <= 30)
            f.Add(new("validade", "Alerta", $"Documento vence em {(v2.Date - now.Date).TotalDays:0} dia(s).", "rule-check", "Programar renovação antes do fim da análise."));

        if (string.IsNullOrWhiteSpace(t))
        {
            f.Add(new("legibilidade", "Alerta", "Não foi possível extrair texto para verificação automática.", "rule-check",
                "Anexar versão pesquisável (PDF com texto) ou conferir manualmente."));
            return f;
        }

        switch (type)
        {
            case "matricula":
                if (!Regex.IsMatch(t, @"matr[ií]cula\s*(n[ºo°.]*)?\s*[\d.]{3,}", RegexOptions.IgnoreCase))
                    f.Add(new("matricula.numero", "Impeditivo", "Número da matrícula não identificado.", "rule-check", "Conferir se o documento contém o número de matrícula."));
                if (!Regex.IsMatch(t, @"(propriet[aá]rio|titular)", RegexOptions.IgnoreCase))
                    f.Add(new("matricula.titular", "Alerta", "Proprietário/titular não identificado.", "ia-assistiva", "Verificar cadeia dominial."));
                break;

            case "art_rrt":
                if (!Regex.IsMatch(t, @"(CREA|CAU)[\s/-]*[A-Z]{0,2}[\s-]*\d{3,}", RegexOptions.IgnoreCase))
                    f.Add(new("art.registro", "Impeditivo", "Registro profissional (CREA/CAU) não identificado.", "rule-check", "Anexar ART/RRT com registro legível."));
                if (!Regex.IsMatch(t, @"(ART|RRT)\s*(n[ºo°.]*)?\s*[\w-]{5,}", RegexOptions.IgnoreCase))
                    f.Add(new("art.numero", "Alerta", "Número da ART/RRT não identificado.", "rule-check", null));
                break;

            case "projeto_arquitetonico":
                var area = Regex.Match(t, @"[aá]rea constru[ií]da[^\d]{0,20}([\d.,]+)", RegexOptions.IgnoreCase);
                if (!area.Success)
                    f.Add(new("projeto.area", "Alerta", "Área construída não identificada no projeto.", "rule-check", "Incluir quadro de áreas."));
                if (city is not null && landArea > 0)
                {
                    var far = builtArea / landArea;
                    if (far > city.MaxFar)
                        f.Add(new("urbanistico.coeficiente", "Impeditivo",
                            $"Coeficiente de aproveitamento {far:0.00} excede o máximo do município ({city.MaxFar:0.00}).",
                            "rule-check", "Reduzir área construída ou solicitar outorga onerosa, conforme legislação local."));
                    else if (far > city.MaxFar * 0.95)
                        f.Add(new("urbanistico.coeficiente", "Alerta", $"Coeficiente {far:0.00} próximo ao limite ({city.MaxFar:0.00}).", "rule-check", null));
                }
                break;

            case "viab_agua":
            case "viab_energia":
                if (!Regex.IsMatch(t, @"(favor[aá]vel|vi[aá]vel|atendimento\s+poss[ií]vel)", RegexOptions.IgnoreCase))
                    f.Add(new("viabilidade.conclusao", "Alerta", "Conclusão de viabilidade não identificada.", "ia-assistiva", "Conferir parecer final da concessionária."));
                if (Regex.IsMatch(t, @"(inv[ií]vel|n[aã]o\s+vi[aá]vel|indispon[ií]vel)", RegexOptions.IgnoreCase))
                    f.Add(new("viabilidade.negativa", "Impeditivo", "Documento indica inviabilidade de atendimento.", "ia-assistiva", "Abrir pendência para o empreendedor tratar com a concessionária."));
                break;

            case "licenca_ambiental":
                if (!Regex.IsMatch(t, @"(licen[cç]a\s+(pr[eé]via|de\s+instala[cç][aã]o|de\s+opera[cç][aã]o|ambiental))", RegexOptions.IgnoreCase))
                    f.Add(new("ambiental.tipo", "Alerta", "Tipo de licença ambiental não identificado.", "ia-assistiva",
                        "Competência exclusiva do órgão ambiental — conferir o ato original."));
                break;

            case "projeto_ppci":
                if (!Regex.IsMatch(t, @"(aprovad|prot[oó]colo|CBM|bombeiros)", RegexOptions.IgnoreCase))
                    f.Add(new("ppci.protocolo", "Alerta", "Protocolo/aprovação do Corpo de Bombeiros não identificado.", "rule-check", null));
                break;
        }

        if (!f.Any(x => x.Severity == "Impeditivo"))
            f.Add(new("conformidade", "Info", "Nenhuma não-conformidade automática encontrada. Revisão humana continua necessária.", "rule-check", null));
        return f;
    }

    public static string StatusFrom(IEnumerable<Finding> findings, DateTime? validUntil, DateTime now)
    {
        if (validUntil is { } v && v.Date < now.Date) return "Vencido";
        return findings.Any(x => x.Severity == "Impeditivo") ? "Inconforme" : "Conforme";
    }

    /// <summary>Resumo executivo explicável do status do empreendimento (apoio à decisão).</summary>
    public string Summarize(string projectName, int doneSteps, int totalSteps, int openPendencies, int overdueSteps, int blockingFindings)
    {
        var parts = new List<string> { $"{projectName}: {doneSteps}/{totalSteps} etapas concluídas." };
        if (blockingFindings > 0) parts.Add($"{blockingFindings} apontamento(s) impeditivo(s) em documentos aguardam tratamento.");
        if (openPendencies > 0) parts.Add($"{openPendencies} pendência(s) aberta(s).");
        if (overdueSteps > 0) parts.Add($"{overdueSteps} etapa(s) fora do prazo previsto.");
        if (parts.Count == 1) parts.Add("Sem pendências ou atrasos no momento.");
        parts.Add("Sugestão automática — a decisão é do ente competente.");
        return string.Join(" ", parts);
    }
}
