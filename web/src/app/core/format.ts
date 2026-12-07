import { Pipe, PipeTransform } from '@angular/core';
import { ROLE_LABEL, STATUS_LABEL } from './models';

export const fmtDate = (s?: string | null) => s ? new Date(s).toLocaleDateString('pt-BR') : '—';
export const fmtDateTime = (s?: string | null) => s ? new Date(s).toLocaleString('pt-BR') : '—';
export const daysLeft = (s?: string | null) => s ? Math.ceil((new Date(s).getTime() - Date.now()) / 86400000) : null;
export const brl = (n: number) => n.toLocaleString('pt-BR', { style: 'currency', currency: 'BRL', maximumFractionDigits: 0 });

@Pipe({ name: 'dt' }) export class DatePipePt implements PipeTransform { transform(v?: string | null) { return fmtDate(v); } }
@Pipe({ name: 'dtt' }) export class DateTimePipePt implements PipeTransform { transform(v?: string | null) { return fmtDateTime(v); } }
@Pipe({ name: 'role' }) export class RolePipe implements PipeTransform { transform(v?: string | null) { return v ? (ROLE_LABEL[v] ?? v) : ''; } }
@Pipe({ name: 'status' }) export class StatusPipe implements PipeTransform { transform(v?: string | null) { return v ? (STATUS_LABEL[v] ?? v) : ''; } }
@Pipe({ name: 'brl' }) export class BrlPipe implements PipeTransform { transform(v: number) { return brl(v); } }
@Pipe({ name: 'num' }) export class NumPipe implements PipeTransform { transform(v?: number | null) { return v == null ? '' : v.toLocaleString('pt-BR', { maximumFractionDigits: 1 }); } }

export const PIPES = [DatePipePt, DateTimePipePt, RolePipe, StatusPipe, BrlPipe, NumPipe];
