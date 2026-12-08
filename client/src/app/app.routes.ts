import { Routes } from '@angular/router';
import { Shell } from './layout/shell';
import { Dashboard } from './pages/dashboard';
import { Queue } from './pages/queue';
import { Cases } from './pages/cases';
import { CaseDetail } from './pages/case-detail';
import { Emails } from './pages/emails';
import { Faqs } from './pages/faqs';
import { Automation } from './pages/automation';
import { Operations } from './pages/operations';

export const routes: Routes = [
  { path: 'login', redirectTo: 'dashboard', pathMatch: 'full' },
  {
    path: '',
    component: Shell,
    children: [
      { path: '', redirectTo: 'dashboard', pathMatch: 'full' },
      { path: 'dashboard', component: Dashboard, data: { title: 'Dashboard', icon: 'space_dashboard' } },
      { path: 'queue', component: Queue, data: { title: 'Human Review Queue', icon: 'support_agent' } },
      { path: 'cases', component: Cases, data: { title: 'Cases', icon: 'folder_shared' } },
      { path: 'cases/:reference', component: CaseDetail, data: { title: 'Case', icon: 'folder_shared' } },
      { path: 'emails', component: Emails, data: { title: 'All Emails', icon: 'mark_email_read' } },
      { path: 'faqs', component: Faqs, data: { title: 'Knowledge Base', icon: 'menu_book' } },
      { path: 'automation', component: Automation, data: { title: 'Automation Controls', icon: 'tune' } },
      { path: 'operations', component: Operations, data: { title: 'Operations', icon: 'monitor_heart' } },
    ],
  },
  { path: '**', redirectTo: 'dashboard' },
];
