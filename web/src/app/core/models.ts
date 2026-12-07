export type Role = 'Incorporadora' | 'ResponsavelTecnico' | 'Analista' | 'Concessionaria' | 'OrgaoExterno' | 'Caixa' | 'Gestor';

export interface User { id: number; name: string; email: string; role: Role; municipalityId?: number; organization?: string }

export interface Step {
  index: number; key: string; name: string; role: Role; slaDays: number; status: string;
  startedAt?: string; dueAt?: string; completedAt?: string; opinion?: string; decidedBy?: string; overdue: boolean;
}
export interface Summary { done: number; total: number; openPendencies: number; overdue: number; blocking: number; narrative: string }
export interface Project {
  id: number; code: string; name: string; developer: string; address: string; municipalityId: number; units: number;
  landArea: number; builtArea: number; lat: number; lng: number; status: string; currentStep: number; createdAt: string;
  reworkCount: number; ifcRef?: string; steps: Step[]; summary: Summary;
}
export interface Finding { id: number; rule: string; severity: string; message: string; source: string; suggestion?: string; humanDecision: string; decidedBy?: string }
export interface DocVersion { id: number; version: number; fileName: string; sizeBytes: number; sha256: string; uploadedBy: string; uploadedAt: string }
export interface ProjectDocument { id: number; type: string; name: string; currentVersion: number; validUntil?: string; status: string; versions: DocVersion[]; findings: Finding[] }
export interface Pendency { id: number; stepKey: string; text: string; toRole: Role; status: string; createdAt: string; dueAt?: string; createdBy: string }
export interface Municipality { id: number; name: string; uf: string; lat: number; lng: number; maxFar: number }
export interface WorkflowStep { key: string; name: string; role: Role; slaDays: number; requiredDocs: string[]; description?: string }
export interface Workflow { id: number; municipalityId: number; municipality: string; name: string; version: number; active: boolean; steps: WorkflowStep[] }

export interface ProjectDetail {
  project: Project; municipality: Municipality; workflow: { id: number; name: string; version: number; steps: WorkflowStep[] };
  documents: ProjectDocument[]; pendencies: Pendency[]; canDecide: boolean;
}
export interface MapPoint { id: number; code: string; name: string; lat: number; lng: number; status: string; stepName: string; municipality: string; late: boolean }
export interface Dashboard {
  total: number; active: number; concluded: number; units: number; overdue: number; openPendencies: number;
  onTimePct: number; avgStepDays: number; reworkRatePct: number;
  byStep: { step: string; count: number }[]; weekly: { weekStart: string; completed: number }[]; risk: Project[]; map: MapPoint[];
}
export interface Catalog { roles: Role[]; docTypes: { key: string; label: string }[] }
export interface AuditEntry { id: number; at: string; actor: string; role: string; action: string; entity: string; detail: string; hash: string }

export const ROLE_LABEL: Record<string, string> = {
  Incorporadora: 'Incorporadora', ResponsavelTecnico: 'Responsável técnico', Analista: 'Município (analista)',
  Concessionaria: 'Concessionária', OrgaoExterno: 'Órgão externo', Caixa: 'Agente financeiro', Gestor: 'Gestor do Hub', Integracao: 'Integração',
};
export const STATUS_LABEL: Record<string, string> = {
  Pendente: 'Pendente', EmAnalise: 'Em análise', Concluida: 'Concluída', Devolvida: 'Devolvida',
  EmAndamento: 'Em andamento', Concluido: 'Concluído', Conforme: 'Conforme', Inconforme: 'Inconforme', Vencido: 'Vencido',
};
