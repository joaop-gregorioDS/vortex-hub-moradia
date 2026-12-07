import { HttpClient, httpResource } from '@angular/common/http';
import { Component, computed, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthService, errMsg } from '../core/auth';
import { daysLeft, DatePipePt, DateTimePipePt, RolePipe, StatusPipe } from '../core/format';
import { AuditEntry, Catalog, ProjectDetail, Step } from '../core/models';
import { Icon, Ring, Toast } from '../shared/ui';

@Component({
  selector: 'hm-project-detail',
  imports: [FormsModule, RouterLink, Icon, Ring, DatePipePt, DateTimePipePt, RolePipe, StatusPipe],
  template: `
  @if (data.value(); as d) {
    @let p = d.project; @let cur = p.steps[p.currentStep];
    <div class="top">
      <div><h1>{{ p.name }}</h1><p>{{ p.code }} · {{ p.developer }} · {{ d.municipality.name }}/{{ d.municipality.uf }} · {{ p.units }} UH</p></div>
      <div class="row"><a class="btn ghost" routerLink="/projetos">← Voltar</a>
        @if (p.status === 'Concluido') { <span class="chip ok">Processo concluído</span> } @else { <span class="chip info">{{ d.workflow.name }} v{{ d.workflow.version }}</span> }</div>
    </div>

    <div class="grid g-main">
      <div class="card"><div class="row" style="gap:24px">
        <hm-ring [value]="p.summary.done * 100 / p.summary.total" [label]="p.summary.done + '/' + p.summary.total + ' etapas'" [size]="150" />
        <div class="stack" style="flex:1;min-width:220px">
          <div class="row"><hm-icon name="spark" /><h3>Resumo assistivo</h3><span class="chip info">IA assistiva</span></div>
          <div>{{ p.summary.narrative }}</div>
          <div class="row">
            @if (p.summary.openPendencies) { <span class="chip warn">{{ p.summary.openPendencies }} pendência(s)</span> }
            @if (p.summary.blocking) { <span class="chip bad">{{ p.summary.blocking }} impeditivo(s)</span> }
            @if (p.summary.overdue) { <span class="chip bad">{{ p.summary.overdue }} etapa(s) atrasada(s)</span> }
            @if (p.ifcRef) { <span class="chip solid">BIM/IFC vinculado</span> } @else { <span class="chip">Sem BIM — fluxo padrão</span> }
          </div>
        </div>
      </div></div>
      <div class="card stack">
        <h3>Dados do empreendimento</h3>
        <div class="small"><span class="muted">Endereço:</span> {{ p.address }}</div>
        <div class="small"><span class="muted">Terreno:</span> {{ p.landArea.toLocaleString('pt-BR') }} m² · <span class="muted">Construída:</span> {{ p.builtArea.toLocaleString('pt-BR') }} m²</div>
        <div class="small"><span class="muted">Coef. de aproveitamento:</span> <b>{{ num(p.builtArea / p.landArea) }}</b> (máx. município {{ num(d.municipality.maxFar) }})</div>
        <div class="small"><span class="muted">Criado em:</span> {{ p.createdAt | dt }} · <span class="muted">Devoluções:</span> {{ p.reworkCount }}</div>
      </div>
    </div>

    <div class="tabs" role="tablist">
      <button role="tab" [attr.aria-selected]="tab() === 'p'" [class.on]="tab() === 'p'" (click)="tab.set('p')">Processo</button>
      <button role="tab" [attr.aria-selected]="tab() === 'd'" [class.on]="tab() === 'd'" (click)="tab.set('d')">Documentos ({{ d.documents.length }})</button>
      <button role="tab" [attr.aria-selected]="tab() === 'x'" [class.on]="tab() === 'x'" (click)="tab.set('x')">Pendências ({{ openPend() }})</button>
      @if (auth.isStaff()) { <button role="tab" [attr.aria-selected]="tab() === 'a'" [class.on]="tab() === 'a'" (click)="tab.set('a')">Auditoria</button> }
    </div>
    @if (err()) { <div class="err" role="alert">{{ err() }}</div> }

    @switch (tab()) {
      @case ('p') {
        <div class="grid g-main">
          <div class="card"><h2>Linha do tempo</h2><div class="sub">Etapas, responsáveis, prazos e pareceres</div>
            <div class="timeline">
              @for (s of p.steps; track s.key) {
                <div class="tl">
                  <div class="dot" [class.done]="s.status === 'Concluida'" [class.ret]="s.status === 'Devolvida'" [class.cur]="s.index === p.currentStep && p.status !== 'Concluido' && s.status !== 'Devolvida'">
                    @if (s.status === 'Concluida') { <hm-icon name="check" /> } @else { {{ s.index + 1 }} }</div>
                  <div>
                    <div class="row between"><b>{{ s.name }}</b><div class="row">
                      <span class="chip">{{ s.role | role }}</span>
                      @switch (s.status) {
                        @case ('Concluida') { <span class="chip ok">Concluída {{ s.completedAt | dt }}</span> }
                        @case ('Pendente') { <span class="chip">Aguardando</span> }
                        @default { <span class="chip" [class.bad]="s.overdue" [class.warn]="!s.overdue && s.status === 'Devolvida'" [class.info]="!s.overdue && s.status !== 'Devolvida'">{{ s.status | status }} · prazo {{ s.dueAt | dt }} {{ left(s) }}</span> }
                      }
                    </div></div>
                    @if (s.opinion) { <div class="muted small" style="margin-top:4px">Parecer{{ s.decidedBy ? ' (' + s.decidedBy + ')' : '' }}: {{ s.opinion }}</div> }
                  </div>
                </div>
              }
            </div>
          </div>
          <div class="card stack"><h2>Parecer da etapa atual</h2>
            @if (p.status === 'Concluido') { <div class="muted">Processo concluído.</div> } @else {
              <div><b>{{ cur.name }}</b><div class="muted small">{{ curDef()?.description }}</div></div>
              @if (curDef()?.requiredDocs?.length) { <div class="small muted">Documentos exigidos: {{ docLabels(curDef()!.requiredDocs) }}</div> }
              @if (d.canDecide) {
                <div class="notice">A decisão é sua: o sistema apenas sugere. O parecer é obrigatório e fica registrado na trilha de auditoria.</div>
                <div class="field"><label for="op">Parecer</label><textarea id="op" class="input" [(ngModel)]="opinion"></textarea></div>
                <div class="field"><label for="pd">Exigência ao empreendedor (se devolver)</label><textarea id="pd" class="input" [(ngModel)]="pend"></textarea></div>
                <div class="row"><button class="btn" [disabled]="busy() || !opinion.trim()" (click)="decide(true)">Aprovar etapa</button>
                  <button class="btn danger" [disabled]="busy() || !opinion.trim()" (click)="decide(false)">Devolver com exigência</button></div>
              } @else {
                <div class="muted small">{{ cur.status === 'Devolvida' ? 'Etapa devolvida: aguardando o empreendedor resolver as pendências.' : 'Esta etapa é de competência de ' + (cur.role | role) + '.' }}</div>
              }
            }
          </div>
        </div>
      }
      @case ('d') {
        <div class="stack">
          @if (canUpload()) {
            <div class="card stack"><h2>Enviar documento</h2><div class="sub">O tipo pode ser identificado automaticamente (classificação assistiva). Uma nova versão preserva o histórico.</div>
              <div class="row">
                <select class="input" style="max-width:280px" aria-label="Tipo de documento" [(ngModel)]="docType">
                  <option value="">Identificar automaticamente</option>
                  @for (t of cat.value()?.docTypes ?? []; track t.key) { <option [value]="t.key">{{ t.label }}</option> }
                </select>
                <div class="field" style="flex-direction:row;align-items:center"><label for="v">Validade</label><input id="v" type="date" class="input" [(ngModel)]="valid" /></div>
                <label class="btn" style="cursor:pointer">Escolher arquivo<input type="file" hidden (change)="upload($event)" /></label>
              </div>
              <div class="muted small">Arquivos de texto têm verificação automática completa; PDFs/imagens são arquivados com hash e sinalizados para conferência manual.</div>
            </div>
          }
          @for (doc of d.documents; track doc.id) {
            <div class="card stack">
              <div class="row between"><div><h3>{{ doc.name }}</h3><div class="muted small">Versão atual v{{ doc.currentVersion }} · validade {{ doc.validUntil | dt }}</div></div>
                <span class="chip" [class.ok]="doc.status === 'Conforme'" [class.bad]="doc.status !== 'Conforme'">{{ doc.status | status }}</span></div>
              @for (f of doc.findings; track f.id) {
                <div class="finding">
                  <div><span class="chip" [class.bad]="f.severity === 'Impeditivo'" [class.warn]="f.severity === 'Alerta'" [class.info]="f.severity === 'Info'">{{ f.severity }}</span>
                    @if (f.source === 'ia-assistiva') { <span class="chip info">IA assistiva</span> } {{ f.message }}
                    @if (f.suggestion) { <div class="muted small">Sugestão: {{ f.suggestion }}</div> }</div>
                  <div class="row">
                    @if (f.humanDecision !== 'Pendente') { <span class="chip">{{ f.humanDecision }} por {{ f.decidedBy }}</span> }
                    @else if (canJudge() && f.severity !== 'Info') {
                      <button class="btn ghost sm" (click)="judge(f.id, 'Aceita')">Aceitar</button><button class="btn ghost sm" (click)="judge(f.id, 'Rejeitada')">Rejeitar</button>
                    }
                  </div>
                </div>
              }
              <details><summary class="small muted" style="cursor:pointer">Histórico de versões ({{ doc.versions.length }})</summary>
                <table class="tbl"><thead><tr><th>Versão</th><th>Arquivo</th><th>Enviado por</th><th>Quando</th><th>SHA-256</th><th></th></tr></thead>
                  <tbody>@for (v of doc.versions; track v.id) {
                    <tr><td>v{{ v.version }}</td><td>{{ v.fileName }}</td><td>{{ v.uploadedBy }}</td><td>{{ v.uploadedAt | dtt }}</td><td class="mono">{{ v.sha256.slice(0, 14) }}…</td>
                      <td><button class="btn ghost sm" (click)="download(v.id, v.fileName)"><hm-icon name="down" /> Baixar</button></td></tr>
                  }</tbody></table>
              </details>
            </div>
          } @empty { <div class="card muted">Nenhum documento enviado.</div> }
        </div>
      }
      @case ('x') {
        <div class="card stack"><h2>Pendências e exigências</h2>
          @for (x of d.pendencies; track x.id) {
            <div class="finding">
              <div><span class="chip" [class.warn]="x.status === 'Aberta'" [class.ok]="x.status !== 'Aberta'">{{ x.status }}</span> <b>{{ x.text }}</b>
                <div class="muted small">Para {{ x.toRole | role }} · criada por {{ x.createdBy }} em {{ x.createdAt | dt }} · prazo {{ x.dueAt | dt }}</div></div>
              @if (x.status === 'Aberta' && canResolve()) { <button class="btn sm" [disabled]="busy()" (click)="resolve(x.id)">Marcar como atendida</button> }
            </div>
          } @empty { <div class="muted">Sem pendências.</div> }
        </div>
      }
      @case ('a') {
        <div class="card scroll-x"><h2>Trilha de auditoria do empreendimento</h2><div class="sub">Registros encadeados por hash — qualquer adulteração é detectável.</div>
          <table class="tbl"><thead><tr><th>Quando</th><th>Quem</th><th>Ação</th><th>Detalhe</th></tr></thead>
            <tbody>@for (a of audit.value() ?? []; track a.id) {
              <tr><td class="small">{{ a.at | dtt }}</td><td class="small">{{ a.actor }}<div class="muted">{{ a.role | role }}</div></td><td><span class="chip info">{{ a.action }}</span></td><td class="small">{{ a.detail }}</td></tr>
            }</tbody></table></div>
      }
    }
  } @else if (data.error()) { <div class="err">Empreendimento não encontrado.</div> } @else { <div class="card muted">Carregando…</div> }`,
})
export class ProjectDetailPage {
  private http = inject(HttpClient);
  private toast = inject(Toast);
  auth = inject(AuthService);
  id = input.required<string>(); // vindo da rota (withComponentInputBinding)
  data = httpResource<ProjectDetail>(() => `/api/projects/${this.id()}`);
  cat = httpResource<Catalog>(() => '/api/catalog');
  tab = signal<'p' | 'd' | 'x' | 'a'>('p');
  audit = httpResource<AuditEntry[]>(() => this.tab() === 'a' && this.data.value() ? `/api/audit?entity=${this.data.value()!.project.code}&take=100` : undefined);
  err = signal<string | null>(null); busy = signal(false);
  opinion = ''; pend = ''; docType = ''; valid = '';

  private role = computed(() => this.auth.user()?.role ?? '');
  canUpload = computed(() => ['Incorporadora', 'ResponsavelTecnico', 'Concessionaria', 'OrgaoExterno'].includes(this.role()));
  canJudge = computed(() => ['Analista', 'Concessionaria', 'OrgaoExterno', 'Caixa'].includes(this.role()));
  canResolve = computed(() => ['Incorporadora', 'ResponsavelTecnico', 'Analista'].includes(this.role()));
  openPend = computed(() => this.data.value()?.pendencies.filter(x => x.status === 'Aberta').length ?? 0);
  curDef = computed(() => { const d = this.data.value(); return d?.workflow.steps.find(s => s.key === d.project.steps[d.project.currentStep]?.key); });

  num(v: number) { return v.toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 }); }
  left(s: Step) { const l = daysLeft(s.dueAt); return l === null ? '' : l >= 0 ? `(${l}d)` : `(${-l}d de atraso)`; }
  docLabels(keys: string[]) { return keys.map(k => this.cat.value()?.docTypes.find(t => t.key === k)?.label ?? k).join(' · '); }

  private async act(fn: () => Promise<unknown>, ok: string) {
    this.busy.set(true); this.err.set(null);
    try { await fn(); this.toast.show(ok); this.opinion = ''; this.pend = ''; this.data.reload(); }
    catch (e) { this.err.set(errMsg(e)); } finally { this.busy.set(false); }
  }
  decide(approve: boolean) {
    const id = this.data.value()!.project.id;
    return this.act(() => firstValueFrom(this.http.post(`/api/projects/${id}/decision`, { approve, opinion: this.opinion, pendencyText: approve ? null : this.pend })),
      approve ? 'Etapa aprovada e fluxo avançou.' : 'Etapa devolvida com exigência registrada.');
  }
  upload(ev: Event) {
    const file = (ev.target as HTMLInputElement).files?.[0]; if (!file) return;
    const fd = new FormData(); fd.append('file', file); if (this.docType) fd.append('type', this.docType); if (this.valid) fd.append('validUntil', this.valid);
    return this.act(() => firstValueFrom(this.http.post(`/api/projects/${this.data.value()!.project.id}/documents`, fd)), 'Documento enviado e analisado automaticamente.');
  }
  judge(fid: number, decision: string) { return this.act(() => firstValueFrom(this.http.post(`/api/findings/${fid}/decision`, { decision })), `Sugestão ${decision.toLowerCase()} — registrado na trilha.`); }
  resolve(pid: number) {
    return this.act(() => firstValueFrom(this.http.post(`/api/projects/${this.data.value()!.project.id}/pendencies/${pid}/resolve`, { note: 'Atendida pelo empreendedor.' })),
      'Pendência resolvida; etapa volta à análise.');
  }
  async download(vid: number, name: string) {
    const blob = await firstValueFrom(this.http.get(`/api/documents/versions/${vid}/download`, { responseType: 'blob' }));
    const url = URL.createObjectURL(blob); const a = document.createElement('a'); a.href = url; a.download = name; a.click(); URL.revokeObjectURL(url);
  }
}
