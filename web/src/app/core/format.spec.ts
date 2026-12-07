import { describe, expect, it } from 'vitest';
import { brl, daysLeft, fmtDate, RolePipe, StatusPipe } from './format';

describe('format', () => {
  it('formata datas em pt-BR', () => {
    expect(fmtDate('2026-11-20T12:00:00Z')).toBe('20/11/2026');
    expect(fmtDate(null)).toBe('—');
  });
  it('calcula dias restantes', () => {
    expect(daysLeft(new Date(Date.now() + 3 * 86400000).toISOString())).toBe(3);
    expect(daysLeft(undefined)).toBeNull();
  });
  it('formata moeda', () => expect(brl(1480000).replace(/\s/g, ' ')).toContain('1.480.000'));
  it('traduz perfis e status', () => {
    expect(new RolePipe().transform('Analista')).toBe('Município (analista)');
    expect(new StatusPipe().transform('EmAnalise')).toBe('Em análise');
  });
});
