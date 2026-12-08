import { Component, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { MatIconModule } from '@angular/material/icon';
import { filter } from 'rxjs';
import { Api } from '../core/api';
import { Auth } from '../core/auth';

interface Health {
  graphConfigured: boolean;
  aiProvider: string;
  queue: { queued: number; processing: number; pendingReplies: number };
}

@Component({
  selector: 'app-shell',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive, MatIconModule],
  template: `
    <div class="shell">
      <aside class="sidebar">
        <div class="brand">
          <div class="brand-mark">UL</div>
          <div>
            <div class="brand-name">SriLankan Airlines</div>
            <div class="brand-sub">Email Automation</div>
          </div>
        </div>
        <nav class="nav">
          <div class="nav-section">Operations</div>
          @for (item of navItems; track item.path) {
            <a class="nav-item" [routerLink]="item.path" routerLinkActive="active">
              <mat-icon>{{ item.icon }}</mat-icon>
              <span>{{ item.label }}</span>
            </a>
          }
        </nav>
        <div class="sidebar-foot">
          E-Commerce Department<br />Internal use only · v1.0
        </div>
      </aside>

      <div class="main">
        <header class="topbar">
          <div>
            <div class="topbar-title">{{ activeTitle() }}</div>
            <div class="topbar-sub">Microsoft Graph · AI-assisted triage · approved answers only</div>
          </div>
          <div class="spacer"></div>
          <span class="mode-pill" [class.warn]="mode() === 'Shadow' || paused()" [class.danger]="paused()">
            <span class="dot"></span>{{ paused() ? 'Paused' : mode() }}
          </span>
          <div class="user-chip">
            <div class="user-avatar">{{ initials() }}</div>
            <div>
              <div class="user-name">{{ auth.user() }}</div>
              <div class="user-role">{{ auth.role() }}</div>
            </div>
          </div>
        </header>

        <main class="content">
          @if (paused()) {
            <div class="banner banner-danger">
              <mat-icon>pause_circle</mat-icon>
              <div><strong>Automation is paused.</strong> Every inbound message is routed to the human queue; no automatic replies are sent. Resume from Automation Controls.</div>
            </div>
          }
          @if (health(); as h) {
            @if (!h.graphConfigured) {
              <div class="banner banner-info">
                <mat-icon>info</mat-icon>
                <div><strong>Microsoft Graph is not configured.</strong> This portal is running against local/dev ingestion. Add <span class="mono">Graph__TenantId</span>, <span class="mono">Graph__ClientId</span>, <span class="mono">Graph__ClientSecret</span> and <span class="mono">Graph__Mailbox</span> to <span class="mono">.env</span> to connect the mailbox.</div>
              </div>
            }
          }
          <router-outlet />
        </main>
      </div>
    </div>
  `,
})
export class Shell {
  private router = inject(Router);
  private api = inject(Api);
  readonly auth = inject(Auth);
  readonly health = signal<Health | null>(null);
  readonly mode = signal('Shadow');
  readonly paused = signal(false);

  readonly navItems = [
    { path: '/dashboard', label: 'Dashboard', icon: 'space_dashboard', title: 'Dashboard' },
    { path: '/queue', label: 'Human Review Queue', icon: 'support_agent', title: 'Human Review Queue' },
    { path: '/cases', label: 'Cases', icon: 'folder_shared', title: 'Cases' },
    { path: '/emails', label: 'All Emails', icon: 'mark_email_read', title: 'All Emails' },
    { path: '/faqs', label: 'Knowledge Base', icon: 'menu_book', title: 'Knowledge Base' },
    { path: '/automation', label: 'Automation Controls', icon: 'tune', title: 'Automation Controls' },
    { path: '/operations', label: 'Operations', icon: 'monitor_heart', title: 'Operations' },
  ];

  constructor() {
    this.router.events.pipe(filter((e) => e instanceof NavigationEnd)).subscribe(() => this.loadStatus());
    this.loadStatus();
  }

  activeTitle(): string {
    const url = this.router.url.split('?')[0];
    if (url.startsWith('/cases/')) return 'Case';
    return this.navItems.find((n) => url.startsWith(n.path))?.title ?? 'Dashboard';
  }

  loadStatus(): void {
    this.api.get<Health>('/health').subscribe({
      next: (h) => this.health.set(h),
      error: () => this.health.set(null),
    });
    this.api.get<{ mode: string; paused: boolean }>('/admin/automation/rules').subscribe({
      next: (r) => { this.mode.set(r.mode ?? 'Shadow'); this.paused.set(!!r.paused); },
      error: () => { this.mode.set('Shadow'); this.paused.set(false); },
    });
  }

  initials(): string {
    const raw = this.auth.user() || 'Dev User';
    return raw.split(/[@.\s]/).filter(Boolean).slice(0, 2).map((p) => p[0].toUpperCase()).join('');
  }
}
