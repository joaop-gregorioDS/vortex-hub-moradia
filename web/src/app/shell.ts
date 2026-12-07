import { Component, computed, inject } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from './core/auth';
import { RolePipe } from './core/format';
import { Icon, ToastHost } from './shared/ui';

@Component({
  selector: 'hm-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Icon, RolePipe, ToastHost],
  template: `
  <div class="shell">
    <aside class="side">
      <div class="brand"><div class="logo">H</div><div><b>Hub Moradia</b><span>B2G · Vortex</span></div></div>
      <nav class="nav" aria-label="Principal">
        @for (l of links(); track l.to) {
          <a [routerLink]="l.to" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: l.to === '/' }"><hm-icon [name]="l.icon" />{{ l.label }}</a>
        }
      </nav>
      @if (auth.user(); as u) {
        <div class="me">
          <b class="small">{{ u.name }}</b>
          <div class="muted small">{{ u.role | role }}</div>
          <button class="btn ghost sm" style="margin-top:10px" (click)="logout()">Sair</button>
        </div>
      }
    </aside>
    <main class="main"><hm-toast /><router-outlet /></main>
  </div>`,
})
export class Shell {
  auth = inject(AuthService);
  private router = inject(Router);
  links = computed(() => {
    const role = this.auth.user()?.role, staff = this.auth.isStaff();
    return [
      { to: '/', icon: 'home', label: 'Painel', show: true },
      { to: '/projetos', icon: 'building', label: 'Empreendimentos', show: true },
      { to: '/fila', icon: 'inbox', label: 'Minha fila', show: role !== 'Gestor' },
      { to: '/workflows', icon: 'flow', label: 'Workflows', show: true },
      { to: '/integracoes', icon: 'plug', label: 'Integrações e API', show: staff },
      { to: '/auditoria', icon: 'shield', label: 'Auditoria e LGPD', show: staff },
      { to: '/evidencias', icon: 'chart', label: 'Evidências e marcos', show: true },
      { to: '/requisitos', icon: 'target', label: 'Requisitos atendidos', show: true },
    ].filter(l => l.show);
  });
  logout() { this.auth.signOut(); this.router.navigateByUrl('/login'); }
}
