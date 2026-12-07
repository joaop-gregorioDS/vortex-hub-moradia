import { Component, computed, effect, ElementRef, inject, Injectable, input, output, signal, viewChild } from '@angular/core';
import * as L from 'leaflet';
import { MapPoint } from '../core/models';

const ICONS: Record<string, string> = {
  home: 'M3 11.5 12 4l9 7.5M5 10v10h5v-6h4v6h5V10',
  building: 'M4 21V4h10v17M14 9h6v12M7 8h4M7 12h4M7 16h4',
  inbox: 'M4 13l2-8h12l2 8v6H4zM4 13h5l1 2h4l1-2h5',
  flow: 'M5 5h5v5H5zM14 14h5v5h-5zM10 7.5h4a3 3 0 0 1 3 3V14',
  plug: 'M9 3v5M15 3v5M6 8h12v3a6 6 0 0 1-12 0zM12 17v4',
  shield: 'M12 3l8 3v6c0 5-3.5 8-8 9-4.5-1-8-4-8-9V6z M9 12l2 2 4-4',
  chart: 'M4 20V10M10 20V4M16 20v-7M22 20H2',
  target: 'M12 12m-9 0a9 9 0 1 0 18 0a9 9 0 1 0-18 0M12 12m-4.5 0a4.5 4.5 0 1 0 9 0a4.5 4.5 0 1 0-9 0M12 12h.01',
  plus: 'M12 5v14M5 12h14',
  down: 'M12 4v12M7 12l5 5 5-5M5 20h14',
  check: 'M5 12l5 5 9-10',
  spark: 'M12 3l2.2 5.8L20 11l-5.8 2.2L12 19l-2.2-5.8L4 11l5.8-2.2z',
};

@Component({
  selector: 'hm-icon',
  template: `<svg width="1.15em" height="1.15em" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path [attr.d]="d()" /></svg>`,
  host: { style: 'display:inline-flex' },
})
export class Icon { name = input.required<string>(); d = computed(() => ICONS[this.name()] ?? ''); }

@Component({
  selector: 'hm-progress',
  template: `<div class="bar" role="progressbar" [attr.aria-valuenow]="v()" aria-valuemin="0" aria-valuemax="100"><i [style.width.%]="w()"></i></div>`,
})
export class Progress { value = input(0); v = computed(() => Math.round(this.value())); w = computed(() => Math.max(2, Math.min(100, this.value()))); }

let seq = 0;
/** Anel de progresso com gradiente (estilo neumórfico). */
@Component({
  selector: 'hm-ring',
  template: `
  <svg [attr.width]="size()" [attr.height]="size()" viewBox="0 0 140 140" role="img" [attr.aria-label]="(label() || 'Progresso') + ': ' + rounded() + '%'">
    <defs><linearGradient [attr.id]="id" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#ef5274"/><stop offset=".55" stop-color="#cc0033"/><stop offset="1" stop-color="#ae1269"/></linearGradient></defs>
    <circle cx="70" cy="70" r="54" fill="none" stroke="#e9e2e6" stroke-width="12"/>
    <circle cx="70" cy="70" r="54" fill="none" [attr.stroke]="'url(#' + id + ')'" stroke-width="12" stroke-linecap="round" [attr.stroke-dasharray]="c" [attr.stroke-dashoffset]="offset()" transform="rotate(-90 70 70)"/>
    <circle cx="70" cy="70" r="40" fill="#fff"/>
    <text x="70" y="68" text-anchor="middle" font-size="22" font-weight="700" fill="#29252a">{{ rounded() }}%</text>
    @if (label()) { <text x="70" y="86" text-anchor="middle" font-size="8.5" fill="#665e66">{{ label() }}</text> }
  </svg>`,
})
export class Ring {
  value = input(0); label = input(''); size = input(160);
  id = 'ring' + (++seq); c = 2 * Math.PI * 54;
  rounded = computed(() => Math.round(this.value()));
  offset = computed(() => this.c * (1 - Math.min(100, this.value()) / 100));
}

/** Gráfico de área com gradiente. */
@Component({
  selector: 'hm-area-chart',
  template: `
  <svg [attr.viewBox]="'0 0 560 ' + height()" width="100%" role="img" aria-label="Etapas concluídas por semana">
    <defs>
      <linearGradient [attr.id]="id" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#ef5274" stop-opacity=".55"/><stop offset="1" stop-color="#ae1269" stop-opacity=".04"/></linearGradient>
      <linearGradient [attr.id]="id + 'l'" x1="0" y1="0" x2="1" y2="0"><stop offset="0" stop-color="#ef5274"/><stop offset=".5" stop-color="#cc0033"/><stop offset="1" stop-color="#ae1269"/></linearGradient>
    </defs>
    <path [attr.d]="geo().area" [attr.fill]="'url(#' + id + ')'"/>
    <path [attr.d]="geo().line" fill="none" [attr.stroke]="'url(#' + id + 'l)'" stroke-width="3.5" stroke-linecap="round" stroke-linejoin="round"/>
    @for (p of geo().pts; track $index) {
      <circle [attr.cx]="p.x" [attr.cy]="p.y" r="4" fill="#fff" stroke="#cc0033" stroke-width="2"><title>{{ p.label }}: {{ p.value }}</title></circle>
      @if ($index % 2 === 0) { <text [attr.x]="p.x" [attr.y]="height() - 6" text-anchor="middle" font-size="10" fill="#665e66">{{ p.label }}</text> }
    }
  </svg>`,
})
export class AreaChart {
  data = input<{ label: string; value: number }[]>([]); height = input(150); id = 'area' + (++seq);
  geo = computed(() => {
    const d = this.data(), w = 560, pad = 18, h = this.height(), max = Math.max(1, ...d.map(x => x.value));
    const pts = d.map((x, i) => ({ ...x, x: pad + (i * (w - 2 * pad)) / Math.max(1, d.length - 1), y: h - 24 - (x.value / max) * (h - 44) }));
    const line = pts.map((p, i) => `${i ? 'L' : 'M'}${p.x},${p.y}`).join(' ');
    const area = pts.length ? `${line} L${pts[pts.length - 1].x},${h - 24} L${pts[0].x},${h - 24} Z` : '';
    return { pts, line, area };
  });
}

@Component({
  selector: 'hm-bar-list',
  imports: [Progress],
  template: `<div class="stack">@for (i of items(); track i.label) {
    <div><div class="row between small"><span>{{ i.label }}</span><b>{{ i.value }}</b></div><hm-progress [value]="i.value / max() * 100" /></div>
  }</div>`,
})
export class BarList { items = input<{ label: string; value: number }[]>([]); max = computed(() => Math.max(1, ...this.items().map(i => i.value))); }

/** Mapa Leaflet com os empreendimentos (georreferenciamento). */
@Component({
  selector: 'hm-map',
  template: `<div #el class="map" role="region" aria-label="Mapa dos empreendimentos"></div>`,
})
export class MapView {
  points = input<MapPoint[]>([]);
  open = output<number>();
  el = viewChild.required<ElementRef<HTMLDivElement>>('el');
  private map?: L.Map;
  constructor() {
    effect(onCleanup => {
      const pts = this.points();
      if (!pts.length) return;
      const map = this.map = L.map(this.el().nativeElement, { scrollWheelZoom: false });
      L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', { attribution: '© OpenStreetMap', maxZoom: 18 }).addTo(map);
      const markers = pts.map(p => {
        const color = p.status === 'Concluido' ? '#1f8a5b' : p.late ? '#ad002b' : '#ae1269';
        const m = L.circleMarker([p.lat, p.lng], { radius: 9, color: '#fff', weight: 3, fillColor: color, fillOpacity: 1 }).addTo(map);
        const div = document.createElement('div');
        div.innerHTML = '<b></b><br/><span></span>';
        (div.querySelector('b') as HTMLElement).textContent = p.name;
        (div.querySelector('span') as HTMLElement).textContent = `${p.code} · ${p.municipality} · ${p.stepName}${p.late ? ' · prazo excedido' : ''}`;
        m.bindPopup(div);
        m.on('dblclick', () => this.open.emit(p.id));
        return m;
      });
      map.fitBounds(L.featureGroup(markers).getBounds().pad(0.3), { maxZoom: 9 });
      onCleanup(() => map.remove());
    });
  }
}

@Component({
  selector: 'hm-modal',
  template: `
  <div class="modal-bg" (mousedown)="$event.target === $event.currentTarget && closed.emit()" (keydown.escape)="closed.emit()">
    <div class="card modal stack" role="dialog" aria-modal="true" [attr.aria-label]="title()">
      <div class="row between"><h2>{{ title() }}</h2><button class="btn ghost sm" (click)="closed.emit()">Fechar</button></div>
      <ng-content />
    </div>
  </div>`,
})
export class Modal { title = input(''); closed = output<void>(); }

@Injectable({ providedIn: 'root' })
export class Toast {
  readonly msg = signal<string | null>(null);
  private t?: ReturnType<typeof setTimeout>;
  show(m: string) { this.msg.set(m); clearTimeout(this.t); this.t = setTimeout(() => this.msg.set(null), 4000); }
}

@Component({
  selector: 'hm-toast',
  template: `@if (toast.msg(); as m) { <div class="notice toast" role="status">{{ m }}</div> }`,
})
export class ToastHost { toast = inject(Toast); }
