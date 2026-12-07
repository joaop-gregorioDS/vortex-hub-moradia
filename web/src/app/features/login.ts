import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthService, errMsg } from '../core/auth';
import { RolePipe } from '../core/format';
import { User } from '../core/models';

interface Demo { email: string; name: string; role: string }

@Component({
  selector: 'hm-login',
  imports: [FormsModule, RolePipe],
  template: `
  <div class="login-wrap">
    <div class="login">
      <section class="hero">
        <div class="brand"><div class="logo" style="background:rgba(255,255,255,.22)">H</div><div><b>Hub Moradia B2G</b><span style="color:rgba(255,255,255,.8)">PoC · Vortex Software</span></div></div>
        <div>
          <h1>A espinha dorsal aberta do licenciamento habitacional.</h1>
          <p style="margin-top:12px">Plataforma modular que reúne incorporadoras, municípios, concessionárias, órgãos e agente financeiro em um único fluxo rastreável.</p>
        </div>
        <ul>
          <li>Workflows configuráveis por município</li>
          <li>IA assistiva e rule-checking — a decisão é sempre humana</li>
          <li>APIs e webhooks para módulos externos</li>
          <li>Trilha de auditoria à prova de adulteração e LGPD</li>
        </ul>
        <p class="small" style="opacity:.85">Angular 22 · C# / .NET 10 · PostgreSQL</p>
      </section>

      <section class="card stack" style="align-self:center">
        <h1>Entrar</h1>
        @if (!mfaToken()) {
          @if (sso()?.enabled) {
            <a class="btn" style="text-align:center" href="/api/auth/sso/login">Entrar com {{ sso()!.name }}</a>
            <div class="muted small" style="text-align:center">ou use e-mail, senha e MFA do Hub</div>
          }
          <form class="stack" (ngSubmit)="step1()">
            @if (demo().length) {
              <div class="field">
                <label for="demo">Perfil de demonstração</label>
                <select id="demo" class="input" name="demo" [ngModel]="email()" (ngModelChange)="pick($event)">
                  <option value="">Selecione um perfil…</option>
                  @for (d of demo(); track d.email) { <option [value]="d.email">{{ d.role | role }} — {{ d.name }}</option> }
                </select>
              </div>
            }
            <div class="field"><label for="email">E-mail</label><input id="email" name="email" class="input" type="email" autocomplete="username" [ngModel]="email()" (ngModelChange)="email.set($event)" required /></div>
            <div class="field"><label for="pw">Senha</label><input id="pw" name="pw" class="input" type="password" autocomplete="current-password" [ngModel]="password()" (ngModelChange)="password.set($event)" required /></div>
            @if (err()) { <div class="err" role="alert">{{ err() }}</div> }
            <button class="btn" [disabled]="busy()">Continuar</button>
          </form>
        } @else {
          <form class="stack" (ngSubmit)="step2()">
            <p class="muted" style="margin:0">Informe o código de 6 dígitos do seu aplicativo autenticador (MFA).</p>
            <div class="field"><label for="code">Código MFA</label><input id="code" name="code" class="input" inputmode="numeric" maxlength="6" [ngModel]="code()" (ngModelChange)="code.set($event)" required /></div>
            @if (hint()) {
              <div class="notice">Modo demonstração — código atual: <b class="mono">{{ hint() }}</b>
                <button type="button" class="btn ghost sm" (click)="code.set(hint()!)">Preencher</button></div>
            }
            @if (err()) { <div class="err" role="alert">{{ err() }}</div> }
            <button class="btn" [disabled]="busy()">Entrar</button>
          </form>
        }
        <p class="muted small" style="margin:0">Ambiente de demonstração com dados 100% sintéticos.</p>
      </section>
    </div>
  </div>`,
})
export class Login implements OnInit {
  private http = inject(HttpClient);
  private auth = inject(AuthService);
  private router = inject(Router);
  private route = inject(ActivatedRoute);
  // Signals: com Angular zoneless, mudanças assíncronas precisam ser reativas para renderizar.
  email = signal(''); password = signal(''); code = signal('');
  demo = signal<Demo[]>([]);
  sso = signal<{ enabled: boolean; name: string } | null>(null);
  mfaToken = signal<string | null>(null);
  hint = signal<string | null>(null);
  err = signal<string | null>(null);
  busy = signal(false);

  ngOnInit() {
    if (this.auth.user()) { this.router.navigateByUrl('/'); return; }
    this.http.get<Demo[]>('/api/auth/demo-users').subscribe({ next: d => this.demo.set(d), error: () => this.demo.set([]) });
    this.http.get<{ enabled: boolean; name: string }>('/api/auth/sso/config').subscribe({ next: s => this.sso.set(s), error: () => {} });
    const e = this.route.snapshot.queryParamMap.get('sso_error'); if (e) this.err.set(e);
  }

  async pick(email: string) {
    this.email.set(email); this.err.set(null);
    if (!email) return;
    try { this.password.set((await firstValueFrom(this.http.get<{ password: string }>(`/api/auth/demo-code?email=${encodeURIComponent(email)}`))).password); } catch { /* noop */ }
  }

  async step1() {
    this.busy.set(true); this.err.set(null);
    try {
      const r = await firstValueFrom(this.http.post<{ mfaToken: string }>('/api/auth/login', { email: this.email(), password: this.password() }));
      this.mfaToken.set(r.mfaToken);
      if (this.demo().length) this.hint.set((await firstValueFrom(this.http.get<{ code: string }>(`/api/auth/demo-code?email=${encodeURIComponent(this.email())}`))).code);
    } catch (e) { this.err.set(errMsg(e)); } finally { this.busy.set(false); }
  }

  async step2() {
    this.busy.set(true); this.err.set(null);
    try {
      const r = await firstValueFrom(this.http.post<{ token: string; user: User }>('/api/auth/mfa', { mfaToken: this.mfaToken(), code: this.code() }));
      this.auth.signIn(r.token, r.user); this.router.navigateByUrl('/');
    } catch (e) { this.err.set(errMsg(e)); } finally { this.busy.set(false); }
  }
}

/** Recebe o token após o SSO (no fragmento da URL, que não vai ao servidor nem a logs). */
@Component({ selector: 'hm-sso-complete', template: `<div class="login-wrap"><div class="card">Concluindo login…</div></div>` })
export class SsoComplete implements OnInit {
  private auth = inject(AuthService);
  private router = inject(Router);
  async ngOnInit() {
    const t = new URLSearchParams(location.hash.slice(1)).get('token');
    history.replaceState(null, '', location.pathname);
    if (t) { this.auth.setToken(t); if (await this.auth.restore()) { this.router.navigateByUrl('/'); return; } }
    this.router.navigateByUrl('/login?sso_error=' + encodeURIComponent('Falha ao concluir o login SSO'));
  }
}
