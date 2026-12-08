import { Component, OnInit, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { RouterLink } from '@angular/router';
import { Api } from '../core/api';
import { Kpi } from '../shared/kpi';
import { BarChart } from '../shared/bar-chart';
import { formatDate as fmtDate, priorityClass as priorityCls, slaState as slaStateFn, statusClass as statusCls } from '../shared/status';

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [MatButtonModule, MatIconModule, MatProgressSpinnerModule, RouterLink, Kpi, BarChart],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Operations dashboard</h1>
        <p class="page-subtitle">Live view of inbound volume, automation outcomes and the human queue. All times are Sri Lanka time (UTC+5:30).</p>
      </div>
      <button class="btn btn-outline" (click)="load()"><mat-icon>refresh</mat-icon> Refresh</button>
    </div>

    @if (loading()) {
      <div class="card"><div class="empty"><mat-spinner diameter="22"></mat-spinner></div></div>
    } @else if (summary(); as s) {
      <div class="grid grid-4">
        <app-kpi label="Emails today" [value]="s.Today.Emails" [sub]="'Escalated today: ' + s.Today.Escalated" icon="mark_email_read" accent="navy" />
        <app-kpi label="Automated replies" [value]="s.Totals.AutoReplied" [sub]="'Automation rate ' + (s.AutomationRate * 100).toFixed(1) + '%'" icon="smart_toy" accent="green" />
        <app-kpi label="Awaiting human" [value]="s.Totals.PendingHuman" sub="Open in the review queue" icon="support_agent" accent="gold" />
        <app-kpi label="Urgent open" [value]="s.Totals.Urgent" [sub]="'SLA breached: ' + s.Totals.SlaBreached" icon="warning" accent="red" />
      </div>

      <div class="grid grid-2-1" style="margin-top:16px">
        <div class="card">
          <div class="card-header">
            <div class="card-title"><mat-icon style="font-size:18px;width:18px;height:18px">bar_chart</mat-icon> Email volume — last 7 days</div>
            <span class="chip chip-gray">{{ s.Last7Days.length }} days</span>
          </div>
          <div class="card-body">
            <app-bar-chart [data]="chartData" />
          </div>
        </div>

        <div class="card">
          <div class="card-header"><div class="card-title">Automation posture</div></div>
          <div class="card-body">
            <div class="row" style="justify-content:space-between;margin-bottom:12px">
              <span class="muted small">Mode</span>
              <span class="chip" [class]="paused() ? 'chip-red' : 'chip-blue'">{{ paused() ? 'Paused' : mode() }}</span>
            </div>
            <div class="metric-row"><span>Automation rate</span><div class="metric-track"><div class="metric-fill" [style.width.%]="s.AutomationRate * 100"></div></div><span class="metric-value">{{ (s.AutomationRate * 100).toFixed(1) }}%</span></div>
            <div class="metric-row"><span>Reopen rate</span><div class="metric-track"><div class="metric-fill gold" [style.width.%]="Math.min(100, s.ReopenRate * 100)"></div></div><span class="metric-value">{{ (s.ReopenRate * 100).toFixed(1) }}%</span></div>
            <div class="divider"></div>
            <div class="row" style="justify-content:space-between"><span class="muted small">AI cost today</span><strong>USD {{ s.Today.Cost.toFixed(2) }}</strong></div>
            <div class="row" style="justify-content:space-between;margin-top:8px"><span class="muted small">Reply safety</span><span class="chip chip-green">No loops</span></div>
            <a routerLink="/automation" class="link-button" style="margin-top:14px;display:inline-block">Open automation controls →</a>
          </div>
        </div>
      </div>

      <div class="grid grid-3" style="margin-top:16px">
        <div class="card">
          <div class="card-header"><div class="card-title">Cases by category</div></div>
          <div class="card-body">
            @for (c of s.ByCategory.slice(0, 6); track c.Category) {
              <div class="metric-row"><span class="truncate">{{ c.Category }}</span><div class="metric-track"><div class="metric-fill" [style.width.%]="barPct(c.Count, s.ByCategory[0]?.Count || 1)"></div></div><span class="metric-value">{{ c.Count }}</span></div>
            } @empty { <div class="empty">No classifications yet.</div> }
          </div>
        </div>

        <div class="card">
          <div class="card-header"><div class="card-title">Languages detected</div></div>
          <div class="card-body">
            @for (l of s.ByLanguage; track l.Language) {
              <div class="metric-row"><span>{{ languageLabel(l.Language) }}</span><div class="metric-track"><div class="metric-fill gold" [style.width.%]="barPct(l.Count, s.ByLanguage[0]?.Count || 1)"></div></div><span class="metric-value">{{ l.Count }}</span></div>
            } @empty { <div class="empty">No language data yet.</div> }
            <p class="muted small" style="margin-top:12px">Automatic replies require an approved answer in the customer's language.</p>
          </div>
        </div>

        <div class="card">
          <div class="card-header"><div class="card-title">Processing status</div></div>
          <div class="card-body">
            @for (st of s.ByStatus; track st.Status) {
              <div class="row" style="justify-content:space-between;padding:5px 0">
                <span class="chip" [class]="statusClass(st.Status)">{{ st.Status }}</span>
                <strong>{{ st.Count }}</strong>
              </div>
            } @empty { <div class="empty">No emails processed yet.</div> }
          </div>
        </div>
      </div>

      <div class="table-card" style="margin-top:16px">
        <div class="card-header">
          <div class="card-title">Awaiting human action</div>
          <a routerLink="/queue" class="link-button">Open full queue →</a>
        </div>
        <div class="table-wrap">
          <table class="plain">
            <thead><tr><th>Reference</th><th>Subject</th><th>Priority</th><th>Status</th><th>Reason</th><th>SLA due</th><th>Team</th></tr></thead>
            <tbody>
              @for (e of queue(); track e.Id) {
                <tr>
                  <td><a [routerLink]="['/cases', e.ReferenceNo]" class="mono">{{ e.ReferenceNo }}</a></td>
                  <td class="truncate" style="max-width:320px">{{ e.Subject || 'No subject' }}</td>
                  <td><span class="chip" [class]="priorityClass(e.Priority)">{{ e.Priority }}</span></td>
                  <td><span class="chip" [class]="statusClass(e.Status)">{{ e.Status }}</span></td>
                  <td class="muted small">{{ e.ReasonCode }}</td>
                  <td><span [class]="slaState(e.SlaDueAt) === 'late' ? 'danger-text' : ''">{{ formatDate(e.SlaDueAt) }}</span></td>
                  <td class="muted small">{{ e.Team }}</td>
                </tr>
              } @empty { <tr><td colspan="7" class="empty">The queue is clear.</td></tr> }
            </tbody>
          </table>
        </div>
      </div>
    }
  `,
  styles: `
    table.plain { width: 100%; border-collapse: collapse; }
    table.plain th { text-align: left; font-size: 10.5px; text-transform: uppercase; letter-spacing: .08em; color: #64748b; padding: 11px 14px; background: #f8fafc; border-bottom: 1px solid #e2e8f0; }
    table.plain td { padding: 11px 14px; border-bottom: 1px solid #eef2f7; font-size: 12.5px; }
    table.plain tr:hover td { background: #f8fafc; }
    .btn mat-icon { font-size: 17px; width: 17px; height: 17px; margin-right: 4px; vertical-align: -3px; }
  `,
})
export class Dashboard implements OnInit {
  readonly formatDate = fmtDate;
  readonly statusClass = statusCls;
  readonly priorityClass = priorityCls;
  readonly slaState = slaStateFn;
  readonly Math = Math;

  private api = inject(Api);
  readonly loading = signal(true);
  readonly summary = signal<any>(null);
  readonly queue = signal<any[]>([]);
  readonly mode = signal('Shadow');
  readonly paused = signal(false);
  chartData: { label: string; value: number }[] = [];

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading.set(true);
    this.api.get<any>('/analytics/summary').subscribe({
      next: (s) => {
        this.summary.set(s);
        this.chartData = (s.Last7Days ?? []).map((d: any) => ({ label: d.Date.slice(5), value: d.Count }));
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
    });
    this.api.get<any>('/escalations', { status: 'Open', pageSize: 6 }).subscribe({
      next: (p) => this.queue.set(p.Items ?? p.items ?? []),
    });
    this.api.get<any>('/admin/automation/rules').subscribe({
      next: (r) => { this.mode.set(r.mode ?? 'Shadow'); this.paused.set(!!r.paused); },
    });
  }

  barPct(value: number, max: number): number {
    return Math.max(3, Math.round((value / Math.max(1, max)) * 100));
  }

  languageLabel(code: string): string {
    const map: Record<string, string> = { en: 'English', si: 'Sinhala', ta: 'Tamil', 'si-Latn': 'Romanised Sinhala', 'ta-Latn': 'Romanised Tamil', mixed: 'Mixed', other: 'Other' };
    return map[code] ?? code;
  }
}
