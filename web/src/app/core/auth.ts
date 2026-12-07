import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, firstValueFrom, throwError } from 'rxjs';
import { User } from './models';

const KEY = 'hub.token';
const read = () => { try { return localStorage.getItem(KEY); } catch { return null; } };
const write = (t: string | null) => { try { t ? localStorage.setItem(KEY, t) : localStorage.removeItem(KEY); } catch { /* sem storage */ } };

/** Estado de autenticação com Signals. O token do Hub fica só no navegador do usuário. */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private http = inject(HttpClient);
  readonly token = signal<string | null>(read());
  readonly user = signal<User | null>(null);
  readonly isStaff = computed(() => ['Gestor', 'Caixa', 'Analista'].includes(this.user()?.role ?? ''));

  /** Restaura a sessão (chamado pelo guard). */
  async restore(): Promise<boolean> {
    if (this.user()) return true;
    if (!this.token()) return false;
    try { this.user.set(await firstValueFrom(this.http.get<User>('/api/me'))); return true; }
    catch { this.signOut(); return false; }
  }
  signIn(token: string, user: User) { write(token); this.token.set(token); this.user.set(user); }
  setToken(token: string) { write(token); this.token.set(token); }
  signOut() { write(null); this.token.set(null); this.user.set(null); }
}

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService), router = inject(Router);
  const t = auth.token();
  const r = t && req.url.startsWith('/api') ? req.clone({ setHeaders: { Authorization: `Bearer ${t}` } }) : req;
  return next(r).pipe(catchError((e: HttpErrorResponse) => {
    if (e.status === 401 && t && !req.url.startsWith('/api/auth')) { auth.signOut(); router.navigateByUrl('/login'); }
    return throwError(() => e);
  }));
};

export const authGuard: CanActivateFn = async () => {
  const auth = inject(AuthService), router = inject(Router);
  return (await auth.restore()) || router.parseUrl('/login');
};

/** Extrai a mensagem de erro da API ({ error: "..." }). */
export const errMsg = (e: unknown) => {
  const h = e as HttpErrorResponse;
  return (h?.error && typeof h.error === 'object' && 'error' in h.error) ? String(h.error.error) : (h?.message ?? 'Erro inesperado');
};
