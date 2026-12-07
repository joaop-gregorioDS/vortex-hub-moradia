import { Routes } from '@angular/router';
import { authGuard } from './core/auth';
import { Shell } from './shell';

export const routes: Routes = [
  { path: 'login', loadComponent: () => import('./features/login').then(m => m.Login), title: 'Entrar · Hub Moradia' },
  { path: 'sso-complete', loadComponent: () => import('./features/login').then(m => m.SsoComplete) },
  {
    path: '', component: Shell, canActivate: [authGuard],
    children: [
      { path: '', loadComponent: () => import('./features/dashboard').then(m => m.DashboardPage), title: 'Painel · Hub Moradia' },
      { path: 'projetos', loadComponent: () => import('./features/projects').then(m => m.ProjectsPage), title: 'Empreendimentos · Hub Moradia' },
      { path: 'projetos/:id', loadComponent: () => import('./features/project-detail').then(m => m.ProjectDetailPage), title: 'Empreendimento · Hub Moradia' },
      { path: 'fila', loadComponent: () => import('./features/pages').then(m => m.QueuePage), title: 'Minha fila · Hub Moradia' },
      { path: 'workflows', loadComponent: () => import('./features/pages').then(m => m.WorkflowsPage), title: 'Workflows · Hub Moradia' },
      { path: 'integracoes', loadComponent: () => import('./features/pages').then(m => m.IntegrationsPage), title: 'Integrações · Hub Moradia' },
      { path: 'auditoria', loadComponent: () => import('./features/pages').then(m => m.AuditPage), title: 'Auditoria · Hub Moradia' },
      { path: 'evidencias', loadComponent: () => import('./features/pages').then(m => m.EvidencePage), title: 'Evidências · Hub Moradia' },
      { path: 'requisitos', loadComponent: () => import('./features/pages').then(m => m.RequirementsPage), title: 'Requisitos · Hub Moradia' },
    ],
  },
  { path: '**', redirectTo: '' },
];
