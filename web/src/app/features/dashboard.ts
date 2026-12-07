import { httpResource } from '@angular/common/http';
import { Component, computed, inject } from '@angular/core';
import { Router } from '@angular/router';
import { fmtDate } from '../core/format';
import { DatePipePt, NumPipe } from '../core/format';
import { Dashboard } from '../core/models';
import { AreaChart, BarList, MapView, Ring } from '../shared/ui';

@Component({
  selector: 'hm-dashboard',
  imports: [AreaChart, BarList, MapView, Ring, DatePipePt, NumPipe],
  template: `
  <div class="top"><div><h1>Painel gerencial</h1><p>Visão consolidada, em tempo real, de todos os empreendimentos e etapas do seu perfil.</p></div></div>
  @if (data.error()) { <div class="err">Não foi possível carregar o painel.</div> }
  @if (data.value(); as d) {
    <div class="grid g4">
      <div class="card sm kpi"><span class="l">Empreendimentos</span><span class="v">{{ d.total }}</span><span class="d good">{{ d.active }} em andamento · {{ d.concluded }} concluídos</span></div>
      <div class="card sm kpi"><span class="l">Unidades habitacionais</span><span class="v">{{ d.units.toLocaleString('pt-BR') }}</span></div>
      <div class="card sm kpi"><span class="l">Etapas com prazo excedido</span><span class="v">{{ d.overdue }}</span><span class="d" [class.good]="!d.overdue" [class.bad]="d.overdue">{{ d.overdue ? 'Requer atenção' : 'Tudo no prazo' }}</span></div>
      <div class="card sm kpi"><span class="l">Pendências abertas</span><span class="v">{{ d.openPendencies }}</span></div>
    </div>

    <div class="grid g-main">
      <div class="card"><h2>Etapas concluídas por semana</h2><div class="sub">Últimas 12 semanas — ritmo de tramitação</div><hm-area-chart [data]="weekly()" /></div>
      <div class="card">
        <h2>Cumprimento de prazos</h2><div class="sub">Etapas concluídas dentro do SLA do município</div>
        <div class="row" style="justify-content:space-around">
          <hm-ring [value]="d.onTimePct" label="no prazo" />
          <div class="stack">
            <div><div class="muted small">Tempo médio por etapa</div><b style="font-size:22px">{{ d.avgStepDays | num }} dias</b></div>
            <div><div class="muted small">Processos com retrabalho</div><b style="font-size:22px">{{ d.reworkRatePct }}%</b></div>
          </div>
        </div>
      </div>
    </div>

    <div class="grid g-main">
      <div class="card"><h2>Mapa dos empreendimentos</h2><div class="sub">Georreferenciamento · vermelho = prazo excedido · duplo clique abre o processo</div>
        <hm-map [points]="d.map" (open)="go($event)" /></div>
      <div class="card"><h2>Onde estão os processos</h2><div class="sub">Empreendimentos por etapa atual</div><hm-bar-list [items]="byStep()" /></div>
    </div>

    <div class="card">
      <h2>Em risco de prazo</h2><div class="sub">Etapas ativas já além do prazo previsto</div>
      @if (!d.risk.length) { <div class="muted">Nenhum empreendimento em atraso.</div> } @else {
        <div class="scroll-x"><table class="tbl">
          <thead><tr><th>Código</th><th>Empreendimento</th><th>Etapa atual</th><th>Prazo</th><th>Resumo assistivo</th></tr></thead>
          <tbody>
            @for (p of d.risk; track p.id) {
              <tr class="click" (click)="go(p.id)">
                <td class="mono">{{ p.code }}</td><td><b>{{ p.name }}</b></td><td>{{ p.steps[p.currentStep].name }}</td>
                <td><span class="chip bad">{{ p.steps[p.currentStep].dueAt | dt }}</span></td>
                <td class="muted small">{{ p.summary.narrative }}</td>
              </tr>
            }
          </tbody>
        </table></div>
      }
    </div>
  } @else if (data.isLoading()) { <div class="card muted">Carregando…</div> }`,
})
export class DashboardPage {
  private router = inject(Router);
  data = httpResource<Dashboard>(() => '/api/dashboard');
  weekly = computed(() => (this.data.value()?.weekly ?? []).map(w => ({ label: fmtDate(w.weekStart).slice(0, 5), value: w.completed })));
  byStep = computed(() => (this.data.value()?.byStep ?? []).map(b => ({ label: b.step, value: b.count })));
  go(id: number) { this.router.navigate(['/projetos', id]); }
}
