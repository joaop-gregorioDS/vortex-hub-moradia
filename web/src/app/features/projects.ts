import { HttpClient, httpResource } from '@angular/common/http';
import { Component, computed, inject, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthService, errMsg } from '../core/auth';
import { RolePipe, StatusPipe } from '../core/format';
import { Municipality, Project, Workflow } from '../core/models';
import { Modal, Progress } from '../shared/ui';

interface Row { project: Project; municipality: string }

@Component({
  selector: 'hm-new-project',
  imports: [FormsModule, Modal],
  template: `
  <hm-modal title="Novo empreendimento" (closed)="closed.emit()">
    <form class="stack" (ngSubmit)="submit()">
      <div class="field"><label for="n">Nome</label><input id="n" name="n" class="input" required [(ngModel)]="f.name" /></div>
      <div class="field"><label for="a">Endereço / localização</label><input id="a" name="a" class="input" required [(ngModel)]="f.address" /></div>
      <div class="grid g2">
        <div class="field"><label for="m">Município</label>
          <select id="m" name="m" class="input" required [ngModel]="mun()" (ngModelChange)="mun.set(+$event); f.workflowId = 0">
            <option [value]="0">Selecione…</option>
            @for (m of munis.value() ?? []; track m.id) { <option [value]="m.id">{{ m.name }}/{{ m.uf }}</option> }
          </select></div>
        <div class="field"><label for="w">Fluxo do município</label>
          <select id="w" name="w" class="input" required [(ngModel)]="f.workflowId">
            <option [ngValue]="0">Selecione…</option>
            @for (w of options(); track w.id) { <option [ngValue]="w.id">{{ w.name }} (v{{ w.version }})</option> }
          </select></div>
      </div>
      <div class="grid g3">
        <div class="field"><label for="u">Unidades</label><input id="u" name="u" type="number" min="1" class="input" [(ngModel)]="f.units" /></div>
        <div class="field"><label for="l">Terreno (m²)</label><input id="l" name="l" type="number" min="1" class="input" [(ngModel)]="f.landArea" /></div>
        <div class="field"><label for="b">Área construída (m²)</label><input id="b" name="b" type="number" min="1" class="input" [(ngModel)]="f.builtArea" /></div>
      </div>
      <div class="field"><label for="i">Referência IFC/CDE (opcional — BIM não é obrigatório)</label><input id="i" name="i" class="input" placeholder="ifc://…" [(ngModel)]="f.ifcRef" /></div>
      @if (err()) { <div class="err">{{ err() }}</div> }
      <button class="btn" [disabled]="busy() || !f.workflowId">Criar e iniciar fluxo</button>
    </form>
  </hm-modal>`,
})
export class NewProject {
  private http = inject(HttpClient);
  closed = output<void>(); created = output<number>();
  munis = httpResource<Municipality[]>(() => '/api/municipalities');
  wfs = httpResource<Workflow[]>(() => '/api/workflows');
  mun = signal(0);
  options = computed(() => (this.wfs.value() ?? []).filter(w => w.municipalityId === this.mun()));
  f = { name: '', address: '', workflowId: 0, units: 100, landArea: 8000, builtArea: 16000, ifcRef: '' };
  err = signal<string | null>(null); busy = signal(false);

  async submit() {
    const m = this.munis.value()?.find(x => x.id === this.mun());
    this.busy.set(true); this.err.set(null);
    try {
      const r = await firstValueFrom(this.http.post<{ id: number }>('/api/projects', {
        ...this.f, municipalityId: this.mun(), developer: '', ifcRef: this.f.ifcRef || null,
        lat: (m?.lat ?? 0) + (Math.random() - .5) * .08, lng: (m?.lng ?? 0) + (Math.random() - .5) * .08,
      }));
      this.created.emit(r.id);
    } catch (e) { this.err.set(errMsg(e)); } finally { this.busy.set(false); }
  }
}

@Component({
  selector: 'hm-projects',
  imports: [FormsModule, Progress, RolePipe, StatusPipe, NewProject],
  template: `
  <div class="top">
    <div><h1>Empreendimentos</h1><p>Todos os processos de licenciamento e regularização acessíveis ao seu perfil.</p></div>
    @if (canCreate()) { <button class="btn" (click)="open.set(true)">+ Novo empreendimento</button> }
  </div>
  <div class="card row">
    <input class="input" style="max-width:320px" placeholder="Buscar por nome, código ou incorporadora" aria-label="Buscar" [ngModel]="q()" (ngModelChange)="q.set($event)" />
    <select class="input" style="max-width:200px" aria-label="Filtrar status" [ngModel]="status()" (ngModelChange)="status.set($event)">
      <option value="">Todos os status</option><option value="EmAndamento">Em andamento</option><option value="Concluido">Concluídos</option>
    </select>
  </div>
  @if (rows.error()) { <div class="err">Erro ao carregar.</div> }
  <div class="card scroll-x"><table class="tbl">
    <thead><tr><th>Código</th><th>Empreendimento</th><th>Município</th><th>UH</th><th>Etapa atual</th><th style="width:150px">Progresso</th><th>Situação</th></tr></thead>
    <tbody>
      @for (r of rows.value() ?? []; track r.project.id) {
        @let p = r.project; @let cur = p.steps[p.currentStep];
        <tr class="click" (click)="go(p.id)">
          <td class="mono">{{ p.code }}</td>
          <td><b>{{ p.name }}</b><div class="muted small">{{ p.developer }}</div></td>
          <td>{{ r.municipality }}</td><td>{{ p.units }}</td>
          <td>{{ p.status === 'Concluido' ? '—' : cur.name }}<div class="muted small">{{ p.status === 'Concluido' ? '' : (cur.role | role) }}</div></td>
          <td><hm-progress [value]="p.summary.done * 100 / p.summary.total" /><div class="small muted">{{ p.summary.done }}/{{ p.summary.total }}</div></td>
          <td>
            @if (p.status === 'Concluido') { <span class="chip ok">Concluído</span> }
            @else if (cur.overdue) { <span class="chip bad">Prazo excedido</span> }
            @else if (cur.status === 'Devolvida') { <span class="chip warn">Com exigência</span> }
            @else { <span class="chip info">{{ cur.status | status }}</span> }
          </td>
        </tr>
      } @empty { <tr><td colspan="7" class="muted">{{ rows.isLoading() ? 'Carregando…' : 'Nenhum empreendimento encontrado.' }}</td></tr> }
    </tbody>
  </table></div>
  @if (open()) { <hm-new-project (closed)="open.set(false)" (created)="open.set(false); go($event)" /> }`,
})
export class ProjectsPage {
  private router = inject(Router);
  private auth = inject(AuthService);
  q = signal(''); status = signal(''); open = signal(false);
  rows = httpResource<Row[]>(() => `/api/projects?q=${encodeURIComponent(this.q())}&status=${this.status()}`);
  canCreate = computed(() => ['Incorporadora', 'ResponsavelTecnico'].includes(this.auth.user()?.role ?? ''));
  go(id: number) { this.router.navigate(['/projetos', id]); }
}
