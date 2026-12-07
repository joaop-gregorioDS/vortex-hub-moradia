namespace HubMoradia.Domain;

public static class Roles
{
    public const string Incorporadora = "Incorporadora";
    public const string ResponsavelTecnico = "ResponsavelTecnico";
    public const string Analista = "Analista";           // técnico/analista do município
    public const string Concessionaria = "Concessionaria";
    public const string OrgaoExterno = "OrgaoExterno";   // ambiental, bombeiros etc.
    public const string Caixa = "Caixa";
    public const string Gestor = "Gestor";

    public static readonly string[] All =
        [Incorporadora, ResponsavelTecnico, Analista, Concessionaria, OrgaoExterno, Caixa, Gestor];
}

public class Municipality
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Uf { get; set; } = "";
    public double Lat { get; set; }
    public double Lng { get; set; }
    /// <summary>Coeficiente de aproveitamento máximo (parâmetro do plano diretor, usado no rule-checking).</summary>
    public double MaxFar { get; set; } = 2.0;
}

public class AppUser
{
    public int Id { get; set; }
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    public string Role { get; set; } = "";
    public int? MunicipalityId { get; set; }
    /// <summary>Organização do usuário (ex.: incorporadora) — limita a visibilidade dos empreendimentos.</summary>
    public string? Organization { get; set; }
    public string PasswordHash { get; set; } = "";
    public string TotpSecret { get; set; } = "";
}

/// <summary>Workflow configurável por município (etapas, prazos, documentos exigidos, responsáveis).</summary>
public class WorkflowDefinition
{
    public int Id { get; set; }
    public int MunicipalityId { get; set; }
    public string Name { get; set; } = "";
    public int Version { get; set; } = 1;
    public bool Active { get; set; } = true;
    public string StepsJson { get; set; } = "[]";
}

public record WorkflowStep(string Key, string Name, string Role, int SlaDays, string[] RequiredDocs, string? Description = null);

public class Project
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Developer { get; set; } = "";
    public string Address { get; set; } = "";
    public int MunicipalityId { get; set; }
    public int WorkflowId { get; set; }
    public int Units { get; set; }
    public double LandArea { get; set; }
    public double BuiltArea { get; set; }
    public double Lat { get; set; }
    public double Lng { get; set; }
    public int CurrentStep { get; set; }
    public string Status { get; set; } = "EmAndamento"; // EmAndamento | Concluido | Devolvido
    public DateTime CreatedAt { get; set; }
    public int ReworkCount { get; set; }
    /// <summary>Referência opcional a modelo IFC/CDE — BIM nunca é obrigatório.</summary>
    public string? IfcRef { get; set; }
    public List<StepInstance> Steps { get; set; } = [];
    public List<ProjectDocument> Documents { get; set; } = [];
    public List<Pendency> Pendencies { get; set; } = [];
}

public class StepInstance
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public int Index { get; set; }
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Role { get; set; } = "";
    public int SlaDays { get; set; }
    public string Status { get; set; } = "Pendente"; // Pendente | EmAnalise | Concluida | Devolvida
    public DateTime? StartedAt { get; set; }
    public DateTime? DueAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? Opinion { get; set; }
    public string? DecidedBy { get; set; }
}

public class ProjectDocument
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public string Type { get; set; } = "";
    public string Name { get; set; } = "";
    public int CurrentVersion { get; set; }
    public DateTime? ValidUntil { get; set; }
    public string Status { get; set; } = "Pendente"; // Pendente | Conforme | Inconforme | Vencido
    public List<DocumentVersion> Versions { get; set; } = [];
    public List<RuleFinding> Findings { get; set; } = [];
}

public class DocumentVersion
{
    public int Id { get; set; }
    public int DocumentId { get; set; }
    public int Version { get; set; }
    public string FileName { get; set; } = "";
    public long SizeBytes { get; set; }
    public string Sha256 { get; set; } = "";
    public string UploadedBy { get; set; } = "";
    public DateTime UploadedAt { get; set; }
    /// <summary>Texto extraído (quando legível) para classificação e rule-checking.</summary>
    public string? ExtractedText { get; set; }
    public string StoragePath { get; set; } = "";
}

public class RuleFinding
{
    public int Id { get; set; }
    public int DocumentId { get; set; }
    public int Version { get; set; }
    public string Rule { get; set; } = "";
    public string Severity { get; set; } = "Info"; // Info | Alerta | Impeditivo
    public string Message { get; set; } = "";
    public string Source { get; set; } = "rule-check"; // rule-check | ia-assistiva
    public string? Suggestion { get; set; }
    public string HumanDecision { get; set; } = "Pendente"; // Pendente | Aceita | Rejeitada
    public string? DecidedBy { get; set; }
}

public class Pendency
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public string StepKey { get; set; } = "";
    public string Text { get; set; } = "";
    public string ToRole { get; set; } = "";
    public string Status { get; set; } = "Aberta"; // Aberta | Resolvida
    public DateTime CreatedAt { get; set; }
    public DateTime? DueAt { get; set; }
    public string CreatedBy { get; set; } = "";
}

/// <summary>Trilha de auditoria encadeada por hash (qualquer adulteração quebra a cadeia).</summary>
public class AuditEntry
{
    public long Id { get; set; }
    public DateTime At { get; set; }
    public string Actor { get; set; } = "";
    public string Role { get; set; } = "";
    public string Action { get; set; } = "";
    public string Entity { get; set; } = "";
    public string Detail { get; set; } = "";
    /// <summary>Categoria de dado pessoal tratada (registro de tratamento LGPD, art. 37).</summary>
    public string? DataCategory { get; set; }
    public string? LegalBasis { get; set; }
    public string PrevHash { get; set; } = "";
    public string Hash { get; set; } = "";
}

public class ApiClient
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string KeyPrefix { get; set; } = "";
    public string KeyHash { get; set; } = "";
    public string Scopes { get; set; } = "projects:read,documents:write";
    public DateTime CreatedAt { get; set; }
    public bool Active { get; set; } = true;
}

public class WebhookSubscription
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public string Events { get; set; } = "*";
    public string Secret { get; set; } = "";
    public bool Active { get; set; } = true;
}

public class WebhookDelivery
{
    public int Id { get; set; }
    public int SubscriptionId { get; set; }
    public string Event { get; set; } = "";
    public string Payload { get; set; } = "";
    public string Signature { get; set; } = "";
    public int? StatusCode { get; set; }
    public string Result { get; set; } = "";
    public DateTime At { get; set; }
}
