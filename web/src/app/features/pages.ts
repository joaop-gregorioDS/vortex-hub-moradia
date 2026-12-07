import { HttpClient, httpResource } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthService, errMsg } from '../core/auth';
import { BrlPipe, DatePipePt, DateTimePipePt, NumPipe, RolePipe } from '../core/format';
import { AuditEntry, Catalog, Project, Workflow, WorkflowStep } from '../core/models';
import { Icon, Progress, Toast } from '../shared/ui';

/* ---------------- Minha fila ---------------- */
interface QueueRow { project: Project; step: string; due: string; late: boolean; waiting: boolean }
@Component({
  selector: 'hm-queue',
  imports: [DatePipePt, RolePipe],
  template: `
  <div class="top"><div><h1>Minha fila de trabalho</h1><p>Empreendimentos cuja etapa atual é de competência do seu perfil ({{ auth.user()?.role | role }}), ordenados por prazo.</p></div></div>
  <div class="card scroll-x">
    <table class="tbl"><thead><tr><th>Código</th><th>Empreendimento</th><th>Etapa</th><th>Prazo</th><th>Alertas</th><th></th></tr></thead>
      <tbody>@for (r of rows.value() ?? []; track r.project.id) {
        <tr class="click" (click)="router.navigate(['/projetos', r.project.id])">
          <td class="mono">{{ r.project.code }}</td><td><b>{{ r.project.name }}</b><div class="muted small">{{ r.project.developer }}</div></td><td>{{ r.step }}</td>
          <td>@if (r.waiting) { <span class="chip warn">Aguardando empreendedor</span> } @else { <span class="chip" [class.bad]="r.late" [class.info]="!r.late">{{ r.due | dt }}{{ r.late ? ' · atrasado' : '' }}</span> }</td>
          <td>@if (r.project.summary.blocking) { <span class="chip bad">{{ r.project.summary.blocking }} impeditivo(s)</span> }
              @if (r.project.summary.openPendencies) { <span class="chip warn">{{ r.project.summary.openPendencies }} pend.</span> }</td>
          <td><button class="btn sm">Abrir</button></td>
        </tr>
      } @empty { <tr><td colspan="6" class="muted">{{ rows.isLoading() ? 'Carregando…' : 'Nada aguardando você agora.' }}</td></tr> }</tbody></table>
  </div>`,
})
export class QueuePage { auth = inject(AuthService); router = inject(Router); rows = httpResource<QueueRow[]>(() => '/api/queue'); }

/* ---------------- Workflows ---------------- */
@Component({
  selector: 'hm-workflows',
  imports: [FormsModule, RolePipe, Icon],
  template: `
  <div class="top"><div><h1>Workflows por município</h1><p>Cada município define etapas, responsáveis, prazos e documentos exigidos — conforme plano diretor, código de obras e normas locais.</p></div></div>
  @for (w of wfs.value() ?? []; track w.id) {
    <div class="card stack">
      <div class="row between">
        <div><h2>{{ w.municipality }} — {{ w.name }}</h2><div class="muted small">Versão {{ w.version }} · {{ w.steps.length }} etapas · SLA total {{ sla(w.steps) }} dias</div></div>
        @if (editId() !== w.id) {
          @if (canEdit(w)) { <button class="btn ghost sm" (click)="start(w)">Editar fluxo</button> } @else { <span class="chip">Somente leitura</span> }
        } @else { <div class="row"><button class="btn sm" (click)="save(w)">Salvar nova versão</button><button class="btn ghost sm" (click)="editId.set(null)">Cancelar</button></div> }
      </div>
      @if (editId() === w.id) {
        <div class="field"><label>Nome do fluxo</label><input class="input" [(ngModel)]="name" /></div>
        @if (err()) { <div class="err">{{ err() }}</div> }
        @for (s of steps(); track $index; let i = $index) {
          <div class="finding" style="flex-wrap:wrap">
            <div class="grid g4" style="flex:1">
              <div class="field"><label>Nome</label><input class="input" [(ngModel)]="s.name" /></div>
              <div class="field"><label>Chave</label><input class="input" [(ngModel)]="s.key" /></div>
              <div class="field"><label>Responsável</label><select class="input" [(ngModel)]="s.role">@for (r of cat.value()?.roles ?? []; track r) { <option [value]="r">{{ r | role }}</option> }</select></div>
              <div class="field"><label>Prazo (dias)</label><input type="number" min="1" class="input" [(ngModel)]="s.slaDays" /></div>
            </div>
            <div class="row" style="width:100%">@for (t of cat.value()?.docTypes ?? []; track t.key) {
              <label class="chip" style="cursor:pointer"><input type="checkbox" [checked]="s.requiredDocs.includes(t.key)" (change)="toggleDoc(s, t.key)" /> {{ t.label }}</label>
            }</div>
            <div class="row"><button class="btn ghost sm" (click)="move(i, -1)" aria-label="Subir">↑</button><button class="btn ghost sm" (click)="move(i, 1)" aria-label="Descer">↓</button>
              <button class="btn ghost sm" (click)="remove(i)">Remover</button></div>
          </div>
        }
        <button class="btn ghost sm" style="align-self:flex-start" (click)="add()"><hm-icon name="plus" /> Adicionar etapa</button>
      } @else {
        @for (s of w.steps; track s.key; let i = $index) {
          <div class="row between finding">
            <div><b>{{ i + 1 }}. {{ s.name }}</b>@if (s.description) { <div class="muted small">{{ s.description }}</div> }
              @if (s.requiredDocs.length) { <div class="small muted">Exige: {{ labels(s.requiredDocs) }}</div> }</div>
            <div class="row"><span class="chip">{{ s.role | role }}</span><span class="chip info">{{ s.slaDays }} dias</span></div>
          </div>
        }
      }
    </div>
  }`,
})
export class WorkflowsPage {
  private http = inject(HttpClient); private auth = inject(AuthService); private toast = inject(Toast);
  wfs = httpResource<Workflow[]>(() => '/api/workflows');
  cat = httpResource<Catalog>(() => '/api/catalog');
  editId = signal<number | null>(null); steps = signal<WorkflowStep[]>([]); name = ''; err = signal<string | null>(null);
  canEdit(w: Workflow) { const u = this.auth.user(); return u?.role === 'Gestor' || (u?.role === 'Analista' && u.municipalityId === w.municipalityId); }
  sla(s: WorkflowStep[]) { return s.reduce((a, x) => a + x.slaDays, 0); }
  labels(keys: string[]) { return keys.map(k => this.cat.value()?.docTypes.find(t => t.key === k)?.label ?? k).join(' · '); }
  start(w: Workflow) { this.editId.set(w.id); this.steps.set(w.steps.map(s => ({ ...s, requiredDocs: [...s.requiredDocs] }))); this.name = w.name; this.err.set(null); }
  toggleDoc(s: WorkflowStep, k: string) { s.requiredDocs = s.requiredDocs.includes(k) ? s.requiredDocs.filter(x => x !== k) : [...s.requiredDocs, k]; }
  move(i: number, d: number) { this.steps.update(a => { const b = [...a], j = i + d; if (j < 0 || j >= b.length) return b; [b[i], b[j]] = [b[j], b[i]]; return b; }); }
  remove(i: number) { this.steps.update(a => a.filter((_, j) => j !== i)); }
  add() { this.steps.update(a => [...a, { key: `etapa_${a.length + 1}`, name: 'Nova etapa', role: 'Analista', slaDays: 10, requiredDocs: [] }]); }
  async save(w: Workflow) {
    this.err.set(null);
    try {
      await firstValueFrom(this.http.put(`/api/workflows/${w.id}`, { municipalityId: w.municipalityId, name: this.name, steps: this.steps() }));
      this.toast.show('Workflow salvo em nova versão. Processos em andamento mantêm a versão em que iniciaram.'); this.editId.set(null); this.wfs.reload();
    } catch (e) { this.err.set(errMsg(e)); }
  }
}

/* ---------------- Integrações ---------------- */
interface Integrations {
  clients: { id: number; name: string; keyPrefix: string; scopes: string; active: boolean }[];
  webhooks: { id: number; name: string; url: string; events: string }[];
  deliveries: { id: number; event: string; statusCode?: number; result: string; at: string; signature: string }[];
}
@Component({
  selector: 'hm-integrations',
  imports: [FormsModule, DateTimePipePt],
  template: `
  <div class="top"><div><h1>Integrações e API aberta</h1><p>O Hub é a espinha dorsal: outros módulos e GovTechs se conectam por API REST (OpenAPI) e webhooks assinados.</p></div></div>
  @if (err()) { <div class="err">{{ err() }}</div> }
  @if (data.value(); as d) {
    <div class="grid g2">
      <div class="card stack"><h2>API pública v1</h2>
        <div class="muted small">Autenticação por cabeçalho <code class="k">X-Api-Key</code>. Escopos: <code class="k">projects:read</code>, <code class="k">documents:write</code>.</div>
        <div class="row"><a class="btn ghost sm" href="/docs" target="_blank" rel="noreferrer">Abrir documentação OpenAPI</a></div>
        <pre class="mono notice" style="margin:0;white-space:pre-wrap">GET  /api/v1/projects
GET  /api/v1/projects/{{ '{' }}code{{ '}' }}
POST /api/v1/projects/{{ '{' }}code{{ '}' }}/documents   (multipart)</pre>
        @if (admin()) {
          <div class="row"><input class="input" style="flex:1" placeholder="Nome do módulo" aria-label="Nome da integração" [(ngModel)]="name" />
            <button class="btn sm" [disabled]="!name.trim()" (click)="newKey()">Emitir chave</button></div>
          @if (key()) { <div class="notice">Chave (exibida uma única vez): <code class="k">{{ key() }}</code></div> }
        }
        <table class="tbl"><thead><tr><th>Cliente</th><th>Prefixo</th><th>Escopos</th><th>Estado</th></tr></thead>
          <tbody>@for (c of d.clients; track c.id) { <tr><td>{{ c.name }}</td><td class="mono">{{ c.keyPrefix }}…</td><td class="small">{{ c.scopes }}</td><td><span class="chip" [class.ok]="c.active">{{ c.active ? 'Ativa' : 'Revogada' }}</span></td></tr> }</tbody></table>
      </div>
      <div class="card stack"><h2>Webhooks assinados</h2>
        <div class="muted small">Eventos: <code class="k">project.created</code> <code class="k">document.uploaded</code> <code class="k">step.completed</code> <code class="k">step.returned</code>. Assinatura HMAC no cabeçalho <code class="k">X-Hub-Signature</code>.</div>
        <table class="tbl"><thead><tr><th>Módulo</th><th>URL</th><th>Eventos</th></tr></thead>
          <tbody>@for (w of d.webhooks; track w.id) { <tr><td>{{ w.name }}</td><td class="mono small">{{ w.url }}</td><td class="small">{{ w.events }}</td></tr> }</tbody></table>
      </div>
    </div>
    <div class="card stack"><h2>Módulo externo simulado</h2>
      <div class="muted small">Simula uma concessionária (sistema terceiro) enviando um documento de viabilidade pela API pública, com chave efêmera. O documento passa pela mesma classificação, rule-checking e auditoria.</div>
      <div class="row">
        <select class="input" style="max-width:360px" aria-label="Empreendimento" [(ngModel)]="projectId">
          <option [ngValue]="0">Escolha um empreendimento…</option>
          @for (r of projects.value() ?? []; track r.project.id) { <option [ngValue]="r.project.id">{{ r.project.code }} — {{ r.project.name }}</option> }
        </select>
        <button class="btn" [disabled]="!projectId" (click)="simulate()">Simular chamada do módulo externo</button>
      </div>
      @if (sim()) { <pre class="mono notice" style="margin:0;white-space:pre-wrap">{{ sim() }}</pre> }
    </div>
    <div class="card scroll-x"><h2>Entregas de webhook</h2>
      <table class="tbl"><thead><tr><th>Quando</th><th>Evento</th><th>Status</th><th>Resultado</th><th>Assinatura</th></tr></thead>
        <tbody>@for (x of d.deliveries; track x.id) { <tr><td class="small">{{ x.at | dtt }}</td><td><span class="chip info">{{ x.event }}</span></td><td>{{ x.statusCode ?? '—' }}</td><td class="small">{{ x.result }}</td><td class="mono">{{ x.signature.slice(0, 16) }}…</td></tr> }</tbody></table>
    </div>
  }`,
})
export class IntegrationsPage {
  private http = inject(HttpClient); private auth = inject(AuthService); private toast = inject(Toast);
  data = httpResource<Integrations>(() => '/api/integrations');
  projects = httpResource<{ project: Project }[]>(() => '/api/projects?status=EmAndamento');
  admin = computed(() => ['Gestor', 'Caixa'].includes(this.auth.user()?.role ?? ''));
  name = ''; projectId = 0; key = signal<string | null>(null); sim = signal<string | null>(null); err = signal<string | null>(null);
  async newKey() {
    try { const r = await firstValueFrom(this.http.post<{ apiKey: string }>('/api/integrations/clients', { name: this.name })); this.key.set(r.apiKey); this.name = ''; this.data.reload(); }
    catch (e) { this.err.set(errMsg(e)); }
  }
  async simulate() {
    try {
      const r = await firstValueFrom(this.http.post<{ statusCode: number; body: string }>(`/api/integrations/simulate-external/${this.projectId}`, {}));
      this.sim.set(`HTTP ${r.statusCode} — ${r.body}`); this.toast.show('Chamada externa executada via API pública.'); this.data.reload();
    } catch (e) { this.err.set(errMsg(e)); }
  }
}

/* ---------------- Auditoria e LGPD ---------------- */
interface Lgpd { roles: { controller: string; processor: string }; measures: string[]; categories: { category: string; legalBasis: string; operations: number }[] }
@Component({
  selector: 'hm-audit',
  imports: [DateTimePipePt, RolePipe],
  template: `
  <div class="top"><div><h1>Auditoria e LGPD</h1><p>Trilha de auditoria imutável e registro de operações de tratamento de dados (LGPD, art. 37).</p></div></div>
  <div class="grid g2">
    <div class="card stack"><h2>Integridade da trilha</h2>
      @if (verify.value(); as v) {
        <div class="row"><span class="chip" [class.ok]="v.ok" [class.bad]="!v.ok">{{ v.ok ? 'Cadeia íntegra' : 'Adulteração detectada no registro #' + v.brokenAt }}</span><span class="muted small">{{ v.entries }} registros</span></div>
        <div class="small muted">Cada registro contém o hash do anterior (SHA-256). Alterar ou apagar qualquer linha invalida toda a cadeia seguinte.</div>
        <div class="mono" style="word-break:break-all">head: {{ v.head }}</div>
      }
    </div>
    <div class="card stack"><h2>LGPD — papéis e medidas</h2>
      @if (lgpd.value(); as l) {
        <div class="small"><b>Controlador:</b> {{ l.roles.controller }} · <b>Operador:</b> {{ l.roles.processor }}</div>
        <div class="row">@for (m of l.measures; track m) { <span class="chip info">{{ m }}</span> }</div>
        <table class="tbl"><thead><tr><th>Categoria de dado</th><th>Base legal</th><th>Operações</th></tr></thead>
          <tbody>@for (c of l.categories; track $index) { <tr><td>{{ c.category }}</td><td class="small">{{ c.legalBasis }}</td><td>{{ c.operations }}</td></tr> }</tbody></table>
      } @else { <div class="muted small">Disponível para Gestor e agente financeiro.</div> }
    </div>
  </div>
  <div class="card scroll-x"><h2>Registros recentes</h2>
    <table class="tbl"><thead><tr><th>#</th><th>Quando</th><th>Quem</th><th>Ação</th><th>Entidade</th><th>Detalhe</th><th>Hash</th></tr></thead>
      <tbody>@for (a of rows.value() ?? []; track a.id) {
        <tr><td class="mono">{{ a.id }}</td><td class="small">{{ a.at | dtt }}</td><td class="small">{{ a.actor }}<div class="muted">{{ a.role | role }}</div></td>
          <td><span class="chip info">{{ a.action }}</span></td><td class="mono">{{ a.entity }}</td><td class="small">{{ a.detail }}</td><td class="mono">{{ a.hash.slice(0, 10) }}…</td></tr>
      }</tbody></table></div>`,
})
export class AuditPage {
  private auth = inject(AuthService);
  rows = httpResource<AuditEntry[]>(() => '/api/audit?take=120');
  verify = httpResource<{ ok: boolean; brokenAt?: number; entries: number; head: string }>(() => '/api/audit/verify');
  lgpd = httpResource<Lgpd>(() => this.auth.user()?.role === 'Analista' ? undefined : '/api/lgpd/records');
}

/* ---------------- Evidências e marcos ---------------- */
interface Evidence {
  note: string;
  indicators: { key: string; label: string; unit: string; baseline: number; measured: number; goal: number; direction: string }[];
  milestones: { n: number; months: string; name: string; deliverables: string; acceptance: string; pct: number; amount: number }[];
}
@Component({
  selector: 'hm-evidence',
  imports: [Progress, BrlPipe, NumPipe],
  template: `
  <div class="top"><div><h1>Evidências e marcos</h1><p>Indicadores para decidir a evolução do piloto: retrabalho, previsibilidade e visibilidade.</p></div></div>
  @if (data.value(); as d) {
    <div class="notice">{{ d.note }}</div>
    <div class="grid g3">
      @for (i of d.indicators; track i.key) {
        <div class="card sm stack">
          <div class="muted small">{{ i.label }}</div>
          <div class="row between"><div class="kpi"><span class="v">{{ i.measured | num }}{{ i.unit === '%' ? '%' : '' }}</span><span class="l">medido na PoC</span></div>
            <span class="chip" [class.ok]="good(i)" [class.warn]="!good(i)">{{ i.unit === '%' ? 'hipótese: ' + (i.baseline | num) + '%' : 'base: ' + (i.baseline | num) }}</span></div>
          @if (i.unit === '%') { <hm-progress [value]="i.measured" /><div class="small muted">Meta do piloto: {{ i.goal | num }}%</div> }
        </div>
      }
    </div>
    <div class="card scroll-x"><h2>Cronograma físico-financeiro (12 meses)</h2>
      <div class="sub">Pagamento por marco aceito, com possibilidade de encerramento antecipado. Total: {{ total() | brl }}.</div>
      <table class="tbl"><thead><tr><th>Marco</th><th>Período</th><th>Entregas</th><th>Critério de aceite</th><th>%</th><th>Valor</th></tr></thead>
        <tbody>@for (m of d.milestones; track m.n) {
          <tr><td><b>M{{ m.n }}</b> {{ m.name }}</td><td>{{ m.months }}</td><td class="small">{{ m.deliverables }}</td><td class="small">{{ m.acceptance }}</td><td>{{ m.pct }}%</td><td><b>{{ m.amount | brl }}</b></td></tr>
        }</tbody></table></div>
  }`,
})
export class EvidencePage {
  data = httpResource<Evidence>(() => '/api/evidence');
  total = computed(() => (this.data.value()?.milestones ?? []).reduce((a, m) => a + m.amount, 0));
  good(i: Evidence['indicators'][number]) { return i.direction === 'down' ? i.measured <= i.baseline : i.measured >= i.baseline; }
}

/* ---------------- Requisitos atendidos ---------------- */
const REQS: [string, string, string, string][] = [
  ['Fluxos, etapas, responsáveis, documentos, pendências, prazos, validade e indicadores', 'Motor de workflow e linha do tempo do processo', '/projetos', 'Resolução do problema'],
  ['Preservar a competência legal dos entes públicos', 'Decisão sempre humana; cada perfil decide só a própria etapa; IA apenas sugere', '/projetos', 'Resolução do problema'],
  ['MVP com recorte municipal controlado', 'Município-piloto com fluxos de licenciamento e de habite-se', '/workflows', 'Execução'],
  ['Workflow configurável por município', 'Editor de etapas, prazos, perfis e documentos, com versionamento', '/workflows', 'Viabilidade técnica'],
  ['Perfis de acesso distintos', '7 perfis com visibilidade por município e organização', '/fila', 'Resolução do problema'],
  ['Gestão documental com versão, validade e trilha', 'Versões com SHA-256, validade, pendências e histórico', '/projetos', 'Inovação'],
  ['IA, rule-checking, checklists, georreferenciamento e dashboards', 'Classificação assistiva, rule-checking, mapa e painel gerencial', '/', 'Inovação'],
  ['Evolução para BIM/CDE/IFC sem exigir BIM', 'Referência IFC/CDE opcional por empreendimento', '/projetos', 'Viabilidade técnica'],
  ['SaaS seguro: SSO, MFA, Anti-DDoS, auditoria e LGPD', 'SSO OIDC (PKCE), MFA TOTP, limites de taxa, trilha encadeada por hash, registro de tratamento', '/auditoria', 'Segurança e LGPD'],
  ['Controle de alteração de banco de dados', 'Migrações versionadas EF Core aplicadas no deploy', '/requisitos', 'Segurança e LGPD'],
  ['APIs para integrar outros módulos', 'API REST v1 (OpenAPI), chaves por escopo, webhooks assinados, módulo externo simulado', '/integracoes', 'Viabilidade técnica'],
  ['Evidências de retrabalho, visibilidade e previsibilidade', 'Painel de evidências e marcos com critérios de aceite', '/evidencias', 'Viabilidade econômica'],
];
@Component({
  selector: 'hm-requirements',
  imports: [RouterLink],
  template: `
  <div class="top"><div><h1>Requisitos atendidos</h1><p>PoC construída a partir dos requisitos públicos de um edital de inovação para licenciamento habitacional (2026). Projeto independente, sem vínculo com o órgão contratante.</p></div></div>
  <div class="card scroll-x"><table class="tbl"><thead><tr><th>Requisito</th><th>Como a PoC atende</th><th>Critério de avaliação</th><th></th></tr></thead>
    <tbody>@for (r of reqs; track $index) { <tr><td class="small">{{ r[0] }}</td><td class="small">{{ r[1] }}</td><td class="small"><span class="chip info">{{ r[3] }}</span></td><td><a class="btn ghost sm" [routerLink]="r[2]">Ver</a></td></tr> }</tbody></table></div>
  <div class="card stack"><h2>Stack e engenharia</h2>
    <div class="row">@for (t of stack; track t) { <span class="chip">{{ t }}</span> }</div>
    <div class="small muted">Limites declarados: OCR de PDF e conector BIM real são evolução; a IA é determinística e explicável, com ponto de extensão para LLM; dados 100% sintéticos.</div>
  </div>`,
})
export class RequirementsPage {
  reqs = REQS;
  stack = ['Angular 22 · Signals · httpResource', 'TypeScript', 'C# / .NET 10', 'ASP.NET Core', 'Clean Architecture', 'EF Core + migrações', 'PostgreSQL 16', 'OIDC / Keycloak', 'Docker · Nginx', 'xUnit · Testcontainers · Vitest · Playwright', 'GitHub Actions'];
}
