import { provideHttpClient, withInterceptors, HttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { beforeEach, describe, expect, it } from 'vitest';
import { AuthService, authInterceptor, errMsg } from './auth';

describe('AuthService + interceptor', () => {
  let http: HttpClient; let ctrl: HttpTestingController; let auth: AuthService;
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideRouter([{ path: 'login', children: [] }]), provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpClient); ctrl = TestBed.inject(HttpTestingController); auth = TestBed.inject(AuthService);
  });

  it('envia o Bearer token apenas para /api', () => {
    auth.signIn('tok', { id: 1, name: 'A', email: 'a@a', role: 'Gestor' });
    http.get('/api/me').subscribe(); http.get('https://tile.openstreetmap.org/x').subscribe();
    expect(ctrl.expectOne('/api/me').request.headers.get('Authorization')).toBe('Bearer tok');
    expect(ctrl.expectOne('https://tile.openstreetmap.org/x').request.headers.has('Authorization')).toBe(false);
  });

  it('sai da sessão ao receber 401', () => {
    auth.signIn('tok', { id: 1, name: 'A', email: 'a@a', role: 'Gestor' });
    http.get('/api/dashboard').subscribe({ error: () => {} });
    ctrl.expectOne('/api/dashboard').flush({ error: 'x' }, { status: 401, statusText: 'Unauthorized' });
    expect(auth.token()).toBeNull();
  });

  it('identifica perfis internos (staff)', () => {
    auth.signIn('t', { id: 1, name: 'A', email: 'a@a', role: 'Analista' }); expect(auth.isStaff()).toBe(true);
    auth.signIn('t', { id: 1, name: 'A', email: 'a@a', role: 'Incorporadora' }); expect(auth.isStaff()).toBe(false);
  });

  it('extrai a mensagem de erro da API', () => {
    expect(errMsg({ error: { error: 'Seu perfil não tem permissão' }, message: 'x' })).toBe('Seu perfil não tem permissão');
  });
});
