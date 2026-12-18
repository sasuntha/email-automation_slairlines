import { Component, OnInit, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Api, Toast } from '../core/api';
import { Kpi } from '../shared/kpi';
import { BarChart } from '../shared/bar-chart';
import { formatDate as fmtDate, priorityClass as priorityCls, slaState as slaStateFn, statusClass as statusCls } from '../shared/status';

@Component({
  selector: 'app-operations',
  standalone: true,
  imports: [RouterLink, FormsModule, MatButtonModule, MatIconModule, MatTableModule, MatTooltipModule, Kpi, BarChart],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Operations</h1>
        <p class="page-subtitle">System health, subscription lifecycle, dead letters, Outlook synchronisation and AI spend.</p>
      </div>
      <button class="btn btn-outline" (click)="load()"><mat-icon>refresh</mat-icon> Refresh</button>
    </div>

    <div class="grid grid-4">
      <app-kpi label="Database" [value]="health()?.database ?? '—'" [sub]="health()?.status === 'ok' ? 'All checks passing' : 'Degraded'" icon="storage" [accent]="health()?.database === 'up' ? 'green' : 'red'" />
      <app-kpi label="AI calls (30d)" [value]="usage()?.TotalCalls ?? 0" [sub]="'Errors: ' + (usage()?.Errors ?? 0)" icon="psychology" accent="navy" />
      <app-kpi label="Dead letters" [value]="deadLetters().length" sub="Failed or manually handled" icon="error" accent="red" />
      <app-kpi label="AI spend (30d)" [value]="'USD ' + (usage()?.TotalCost ?? 0).toFixed(2)" [sub]="'Avg latency ' + (usage()?.AvgLatencyMs ?? 0) + ' ms'" icon="payments" accent="gold" />
    </div>

    @if (syncFailures().length > 0) {
      <div class="card" role="alert" style="margin-top:16px;border:1px solid #b42318">
        <div class="card-header"><div class="card-title">Action required: Outlook folder moves failed</div><span class="chip chip-red">{{ syncFailures().length }}</span></div>
        <div class="card-body">After five attempts, these messages may not be in their intended folders. Review the failed moves below and handle the messages manually.</div>
      </div>
    }

    <div class="grid grid-2" style="margin-top:16px">
      <div class="card">
        <div class="card-header"><div class="card-title">System health</div><span class="chip" [class]="health()?.status === 'ok' ? 'chip-green' : 'chip-red'">{{ health()?.status }}</span></div>
        <div class="card-body">
          <div class="row" style="justify-content:space-between;padding:6px 0"><span class="muted small">Database</span><strong>{{ health()?.database }}</strong></div>
          <div class="row" style="justify-content:space-between;padding:6px 0"><span class="muted small">Microsoft Graph</span><span class="chip" [class]="health()?.graphConfigured ? 'chip-green' : 'chip-gold'">{{ health()?.graphConfigured ? 'Configured' : 'Not configured' }}</span></div>
          <div class="row" style="justify-content:space-between;padding:6px 0"><span class="muted small">AI provider</span><strong>{{ health()?.aiProvider }}</strong></div>
          <div class="row" style="justify-content:space-between;padding:6px 0"><span class="muted small">Auth mode</span><strong>{{ health()?.authMode }}</strong></div>
          <div class="row" style="justify-content:space-between;padding:6px 0"><span class="muted small">Queue</span><span class="small">{{ health()?.queue?.queued }} queued · {{ health()?.queue?.processing }} processing · {{ health()?.queue?.pendingReplies }} replies</span></div>
          <div class="divider"></div>
          <div class="section-title">Graph subscriptions</div>
          @for (s of subscriptions(); track s.Id) {
            <div class="row" style="justify-content:space-between;padding:6px 0">
              <div><div class="small">{{ s.Resource }}</div><div class="muted small mono">{{ s.GraphSubscriptionId || 'No subscription' }}</div></div>
              <div style="text-align:right"><span class="chip" [class]="s.Status === 'Active' ? 'chip-green' : 'chip-red'">{{ s.Status }}</span><div class="muted small">expires {{ formatDate(s.ExpiresAt) }}</div></div>
            </div>
          } @empty { <p class="muted small">No Graph subscription. Reconciliation and webhook ingestion are inactive until Graph is configured.</p> }
        </div>
      </div>

      <div class="card">
        <div class="card-header"><div class="card-title">AI usage — last 30 days</div><span class="chip chip-gray">{{ usage()?.TotalTokens ?? 0 }} tokens</span></div>
        <div class="card-body">
          <app-bar-chart [data]="costChart" />
          <div class="divider"></div>
          <div class="row wrap" style="gap:8px">
            @for (o of usage()?.ByOutcome ?? []; track o.Outcome) {
              <span class="chip chip-gray">{{ o.Outcome }}: {{ o.Count }}</span>
            }
          </div>
        </div>
      </div>
    </div>

    <div class="grid grid-2" style="margin-top:16px">
      <div class="card">
        <div class="card-header"><div class="card-title">Dead-letter queue</div><span class="chip chip-red">{{ deadLetters().length }}</span></div>
        <div class="table-wrap">
          <table mat-table [dataSource]="deadLetters()">
            <ng-container matColumnDef="subject"><th mat-header-cell *matHeaderCellDef>Message</th><td mat-cell *matCellDef="let e"><div class="truncate" style="max-width:260px">{{ e.Subject || 'No subject' }}</div><div class="muted small">{{ e.SenderAddress }}</div></td></ng-container>
            <ng-container matColumnDef="status"><th mat-header-cell *matHeaderCellDef>Status</th><td mat-cell *matCellDef="let e"><span class="chip" [class]="statusClass(e.Status)">{{ e.Status }}</span></td></ng-container>
            <ng-container matColumnDef="attempts"><th mat-header-cell *matHeaderCellDef>Attempts</th><td mat-cell *matCellDef="let e">{{ e.Attempts }}</td></ng-container>
            <ng-container matColumnDef="action"><th mat-header-cell *matHeaderCellDef></th><td mat-cell *matCellDef="let e"><button mat-stroked-button (click)="replay(e.Id)">Replay</button></td></ng-container>
            <tr mat-header-row *matHeaderRowDef="['subject','status','attempts','action']"></tr>
            <tr mat-row *matRowDef="let row; columns: ['subject','status','attempts','action']"></tr>
            <tr class="mat-row no-hover" *matNoDataRow><td class="empty" colspan="4">No dead-lettered messages.</td></tr>
          </table>
        </div>
      </div>

      <div class="card">
        <div class="card-header"><div class="card-title">Outlook sync failures</div><span class="chip chip-gold">{{ syncFailures().length }}</span></div>
        <div class="table-wrap">
          <table mat-table [dataSource]="syncFailures()">
            <ng-container matColumnDef="email"><th mat-header-cell *matHeaderCellDef>Email</th><td mat-cell *matCellDef="let s"><a [routerLink]="['/cases']" class="mono">#{{ s.EmailId }}</a></td></ng-container>
            <ng-container matColumnDef="action"><th mat-header-cell *matHeaderCellDef>Action</th><td mat-cell *matCellDef="let s">{{ s.Action }} {{ s.FolderName }}</td></ng-container>
            <ng-container matColumnDef="error"><th mat-header-cell *matHeaderCellDef>Error</th><td mat-cell *matCellDef="let s"><span class="truncate" style="display:block;max-width:260px" [matTooltip]="s.LastError">{{ s.LastError }}</span></td></ng-container>
            <tr mat-header-row *matHeaderRowDef="['email','action','error']"></tr>
            <tr mat-row *matRowDef="let row; columns: ['email','action','error']"></tr>
            <tr class="mat-row no-hover" *matNoDataRow><td class="empty" colspan="3">No failed folder moves.</td></tr>
          </table>
        </div>
      </div>
    </div>

    <div class="card" style="margin-top:16px">
      <div class="card-header"><div class="card-title">Reply email template</div><span class="chip chip-navy">reply.htmlTemplate</span></div>
      <div class="card-body">
        <p class="muted small" style="margin:0 0 8px">Corporate HTML wrapper applied to automatic replies. Use <span class="mono">{{ bodyPlaceholder }}</span> for the answer content and <span class="mono">{{ refPlaceholder }}</span> for the reference number. Leave empty to use the built-in plain wrapper.</p>
        <textarea class="textarea" [(ngModel)]="replyTemplate" rows="8" placeholder="<div style='font-family:Segoe UI,Arial,sans-serif'>{{ bodyPlaceholder }}<br/>Ref: {{ refPlaceholder }}</div>" style="font-family:monospace;font-size:12px"></textarea>
        <div class="row" style="margin-top:8px;justify-content:flex-end">
          <button class="btn btn-gold" (click)="saveTemplate()"><mat-icon>save</mat-icon> Save template</button>
        </div>
      </div>
    </div>

    <div class="card" style="margin-top:16px">
      <div class="card-header"><div class="card-title">Runtime settings</div><a routerLink="/automation" class="link-button">Edit automation →</a></div>
      <div class="table-wrap">
        <table mat-table [dataSource]="settings()">
          <ng-container matColumnDef="key"><th mat-header-cell *matHeaderCellDef>Key</th><td mat-cell *matCellDef="let s"><span class="mono">{{ s.Key }}</span></td></ng-container>
          <ng-container matColumnDef="value"><th mat-header-cell *matHeaderCellDef>Value</th><td mat-cell *matCellDef="let s">{{ s.Value }}</td></ng-container>
          <ng-container matColumnDef="updated"><th mat-header-cell *matHeaderCellDef>Updated</th><td mat-cell *matCellDef="let s">{{ formatDate(s.UpdatedAt) }} · {{ s.UpdatedBy }}</td></ng-container>
          <tr mat-header-row *matHeaderRowDef="['key','value','updated']"></tr>
          <tr mat-row *matRowDef="let row; columns: ['key','value','updated']"></tr>
        </table>
      </div>
    </div>
  `,
})
export class Operations implements OnInit {
  readonly formatDate = fmtDate;
  readonly statusClass = statusCls;
  readonly priorityClass = priorityCls;
  readonly slaState = slaStateFn;
  readonly Math = Math;

  private api = inject(Api);
  private toast = inject(Toast);
  readonly health = signal<any>(null);
  readonly usage = signal<any>(null);
  readonly deadLetters = signal<any[]>([]);
  readonly syncFailures = signal<any[]>([]);
  readonly subscriptions = signal<any[]>([]);
  readonly settings = signal<any[]>([]);
  replyTemplate = '';
  readonly bodyPlaceholder = '{{body}}';
  readonly refPlaceholder = '{{reference}}';
  costChart: { label: string; value: number }[] = [];

  ngOnInit(): void { this.load(); }

  load(): void {
    this.api.get<any>('/health').subscribe({ next: (h) => this.health.set(h) });
    this.api.get<any>('/ai/usage', { days: 30 }).subscribe({
      next: (u) => {
        this.usage.set(u);
        this.costChart = (u.ByDay ?? []).slice(-14).map((d: any) => ({ label: d.Date.slice(5), value: d.Calls }));
      },
    });
    this.api.get<any>('/queue/dead-letter').subscribe({ next: (r) => this.deadLetters.set(r.items ?? []) });
    this.api.get<any>('/operations/sync-failures').subscribe({ next: (r) => this.syncFailures.set(r.items ?? []) });
    this.api.get<any>('/operations/subscriptions').subscribe({ next: (r) => this.subscriptions.set(r.items ?? []) });
    this.api.get<any>('/settings').subscribe({
      next: (r) => {
        this.settings.set(r.items ?? []);
        this.replyTemplate = (r.items ?? []).find((s: any) => s.Key === 'reply.htmlTemplate')?.Value ?? '';
      },
    });
  }

  saveTemplate(): void {
    this.api.put<any>('/settings/reply.htmlTemplate', { value: this.replyTemplate }).subscribe({
      next: () => this.toast.success('Reply template saved'),
      error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not save the template.'),
    });
  }

  replay(id: number): void {
    this.api.post<any>(`/emails/${id}/reprocess`).subscribe({
      next: () => { this.toast.success('Replay queued'); this.load(); },
      error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not replay this message.'),
    });
  }
}
