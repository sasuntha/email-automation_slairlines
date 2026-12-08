import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DatePipe } from '@angular/common';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { AssignDialog } from './queue';
import { Api, Toast } from '../core/api';
import { formatDate as fmtDate, priorityClass as priorityCls, slaState as slaStateFn, statusClass as statusCls } from '../shared/status';

@Component({
  selector: 'app-case-detail',
  standalone: true,
  imports: [FormsModule, RouterLink, MatButtonModule, MatDialogModule, MatIconModule,
    MatProgressSpinnerModule, MatTooltipModule],
  template: `
    @if (loading()) {
      <div class="card"><div class="empty"><mat-spinner diameter="24"></mat-spinner></div></div>
    } @else if (case(); as c) {
      <div class="page-header">
        <div>
          <a routerLink="/cases" class="link-button">← All cases</a>
          <h1 class="page-title" style="margin-top:6px">
            <span class="mono">{{ c.ReferenceNo }}</span>
            <span class="chip" [class]="statusClass(c.Status)" style="vertical-align:middle;margin-left:8px">{{ c.Status }}</span>
            <span class="chip" [class]="priorityClass(c.Priority)" style="vertical-align:middle;margin-left:6px">{{ c.Priority }}</span>
          </h1>
          <p class="page-subtitle">{{ c.Category || 'Uncategorised' }} · {{ c.Language }} · opened {{ formatDate(c.OpenedAt) }} · {{ c.Assignee ? 'assigned to ' + c.Assignee : 'unassigned' }}</p>
        </div>
        <div class="row wrap">
          <button class="btn btn-outline" (click)="claim()"><mat-icon>pan_tool</mat-icon> Claim</button>
          <button class="btn btn-outline" (click)="assign()"><mat-icon>person_add</mat-icon> Assign</button>
          <button class="btn btn-outline" (click)="reopen()" [disabled]="c.Status !== 'Resolved' && c.Status !== 'Answered'"><mat-icon>replay</mat-icon> Reopen</button>
          <button class="btn btn-gold" (click)="resolve()" [disabled]="c.Status === 'Resolved' || c.Status === 'Closed'"><mat-icon>task_alt</mat-icon> Resolve</button>
        </div>
      </div>

      @if (c.Escalation; as esc) {
        <div class="banner banner-warn">
          <mat-icon>support_agent</mat-icon>
          <div>
            <strong>{{ esc.Team }} queue · {{ esc.Priority }} priority.</strong>
            {{ esc.EscalationReason }}
            <span class="muted">SLA due {{ formatDate(esc.SlaDueAt) }} · status {{ esc.Status }}</span>
          </div>
        </div>
      }

      <div class="card" style="margin-bottom:16px">
        <div class="row wrap" style="padding:10px 16px;border-bottom:1px solid #e2e8f0">
          @for (t of tabs; track t.id) {
            <button class="btn" [class.btn-gold]="tab() === t.id" [class.btn-outline]="tab() !== t.id" (click)="tab.set(t.id)">{{ t.label }}</button>
          }
        </div>

        @switch (tab()) {
          @case ('overview') {
            <div class="card-body grid grid-2-1">
              <div>
                <div class="section-title">Email thread ({{ c.Emails.length }})</div>
                @for (e of c.Emails; track e.Id) {
                  <div class="card" style="box-shadow:none;margin-bottom:10px;cursor:pointer" (click)="openEmail(e.Id)">
                    <div class="card-body" style="padding:12px 14px">
                      <div class="row" style="justify-content:space-between">
                        <strong class="truncate" style="max-width:420px">{{ e.Subject || 'No subject' }}</strong>
                        <span class="chip" [class]="statusClass(e.Status)">{{ e.Status }}</span>
                      </div>
                      <div class="muted small" style="margin-top:4px">{{ e.Direction === 'In' ? 'From' : 'To' }} {{ e.SenderAddress || e.Recipients }} · {{ formatDate(e.ReceivedAt) }}</div>
                    </div>
                  </div>
                } @empty { <div class="empty">No emails on this case.</div> }

                @if (emailBody(); as eb) {
                  <div class="card" style="box-shadow:none;margin-top:14px">
                    <div class="card-header"><div class="card-title">Message content</div><button class="icon-btn" (click)="emailBody.set(null)"><mat-icon>close</mat-icon></button></div>
                    <div class="card-body"><pre style="white-space:pre-wrap;font-family:inherit;font-size:12.5px;margin:0">{{ eb }}</pre></div>
                  </div>
                }
              </div>

              <div>
                <div class="section-title">AI classification</div>
                @if (c.Classification; as cls) {
                  <div class="card" style="box-shadow:none;margin-bottom:12px"><div class="card-body">
                    <div class="row" style="justify-content:space-between"><span class="muted small">Category</span><strong>{{ cls.Category || 'Uncategorised' }}</strong></div>
                    <div style="font-weight:700;margin:4px 0 2px">{{ cls.Intent }}</div>
                    <div class="row" style="gap:8px"><span class="chip chip-blue">{{ cls.Language }}</span><span class="chip" [class]="priorityClass(cls.Urgency)">{{ cls.Urgency }}</span></div>
                    <div class="divider"></div>
                    <div class="metric-row"><span>Confidence</span><div class="metric-track"><div class="metric-fill" [style.width.%]="cls.ConfidenceScore * 100"></div></div><span class="metric-value">{{ (cls.ConfidenceScore * 100).toFixed(0) }}%</span></div>
                    <p class="muted small" style="margin-top:8px">Confidence is a model signal, not a calibrated probability. Policy, not the model, decides the send.</p>
                  </div></div>
                } @else { <div class="empty">No classification recorded.</div> }

                @if (c.Decision; as d) {
                  <div class="section-title" style="margin-top:14px">Policy decision</div>
                  <div class="card" style="box-shadow:none;margin-bottom:12px"><div class="card-body">
                    <div class="row" style="justify-content:space-between"><span class="chip" [class]="d.Decision === 'AutoReply' ? 'chip-green' : 'chip-gold'">{{ d.Decision }}</span><span class="mono muted">{{ d.ReasonCode }}</span></div>
                    <div class="code-block" style="margin-top:10px">{{ pretty(d.ChecksJson) }}</div>
                  </div></div>
                }

                @if (c.FaqMatch; as fm) {
                  <div class="section-title">Approved answer match</div>
                  <div class="card" style="box-shadow:none;margin-bottom:12px"><div class="card-body">
                    <div class="row" style="justify-content:space-between"><strong>FAQ {{ fm.FaqId }} · v{{ fm.FaqVersion }}</strong><span class="chip" [class]="fm.Accepted ? 'chip-green' : 'chip-red'">{{ fm.Accepted ? 'Matched' : 'Not eligible' }}</span></div>
                    <div class="metric-row" style="margin-top:8px"><span>Match score</span><div class="metric-track"><div class="metric-fill gold" [style.width.%]="fm.MatchScore * 100"></div></div><span class="metric-value">{{ (fm.MatchScore * 100).toFixed(0) }}%</span></div>
                    @if (fm.FailedStep) { <p class="muted small" style="margin-top:6px">Failed step: {{ fm.FailedStep }}</p> }
                  </div></div>
                }

                <div class="section-title">Participants</div>
                @for (p of c.Participants; track p.Id) {
                  <div class="row" style="justify-content:space-between;padding:5px 0;border-bottom:1px solid #eef2f7">
                    <div><div style="font-size:12.5px;font-weight:600">{{ p.EmailAddress }}</div><div class="muted small">{{ p.Role }}</div></div>
                    <span class="chip" [class]="p.Authorisation === 'Authorised' ? 'chip-green' : 'chip-gray'">{{ p.Authorisation }}</span>
                  </div>
                }
              </div>
            </div>
          }

          @case ('timeline') {
            <div class="card-body">
              <div class="timeline">
                @for (h of c.History; track h.Id) {
                  <div class="timeline-item">
                    <div class="timeline-dot" [class.gold]="h.EventType === 'Escalated' || h.EventType === 'StatusChanged'" [class.red]="h.EventType === 'ProcessingFailed'"></div>
                    <div>
                      <div class="timeline-title">{{ h.EventType }} @if (h.PreviousStatus || h.NewStatus) { <span class="muted">· {{ h.PreviousStatus }} → {{ h.NewStatus }}</span> }</div>
                      <div class="timeline-meta">{{ h.ActorType }}@if (h.ActorId) { · {{ h.ActorId }} } · {{ formatDate(h.Timestamp) }} @if (h.Reason) { · {{ h.Reason }} }</div>
                    </div>
                  </div>
                } @empty { <div class="empty">No history yet.</div> }
              </div>
            </div>
          }

          @case ('reply') {
            <div class="card-body grid grid-2-1">
              <div>
                <div class="section-title">Reply to the customer</div>
                <div class="field"><label>To (authorised participants only)</label><input class="input" [(ngModel)]="to" placeholder="Default: latest sender, if authorised" /></div>
                <div class="field" style="margin-top:8px"><label>Cc (authorised participants only, separated by ;)</label><input class="input" [(ngModel)]="cc" /></div>
                <div class="field" style="margin-top:8px"><label>Bcc (authorised participants only, separated by ;)</label><input class="input" [(ngModel)]="bcc" /></div>
                <div class="field" style="margin-top:12px"><label>Message</label><textarea class="textarea" [(ngModel)]="replyBody" placeholder="Write the reply. The reference number and threading are added automatically."></textarea></div>
                <label class="checkbox" style="margin-top:12px"><input type="checkbox" [(ngModel)]="resolveAfter" /> Resolve the case after sending</label>
                <div class="row" style="margin-top:14px">
                  <button class="btn btn-gold" (click)="sendReply()" [disabled]="!replyBody.trim()"><mat-icon>send</mat-icon> Send reply</button>
                  <span class="muted small">Idempotency key protects against double submission.</span>
                </div>

                <div class="section-title" style="margin-top:22px">Previous replies</div>
                @for (r of c.Replies; track r.Id) {
                  <div class="card" style="box-shadow:none;margin-bottom:8px"><div class="card-body" style="padding:10px 12px">
                    <div class="row" style="justify-content:space-between"><span class="chip" [class]="statusClass(r.Status)">{{ r.Type }} · {{ r.Status }}</span><span class="muted small">{{ formatDate(r.CreatedAt) }}</span></div>
                    <div class="small" style="white-space:pre-wrap;margin-top:6px;color:#334155">{{ r.Body }}</div>
                  </div></div>
                } @empty { <p class="muted small">No reply has been sent.</p> }
              </div>
              <div>
                <div class="section-title">Internal notes</div>
                <textarea class="textarea" [(ngModel)]="noteBody" placeholder="Internal note — never emailed" style="min-height:80px"></textarea>
                <button class="btn btn-outline" style="margin-top:8px" (click)="addNote()" [disabled]="!noteBody.trim()">Add note</button>
                @for (n of c.Notes; track n.Id) {
                  <div class="card" style="box-shadow:none;margin-top:8px"><div class="card-body" style="padding:10px 12px">
                    <div class="muted small">{{ n.AuthorId }} · {{ formatDate(n.CreatedAt) }}</div>
                    <div class="small" style="margin-top:4px">{{ n.Body }}</div>
                  </div></div>
                }
              </div>
            </div>
          }
        }
      </div>
    } @else {
      <div class="card"><div class="empty">Case not found.</div></div>
    }
  `,
})
export class CaseDetail implements OnInit {
  readonly formatDate = fmtDate;
  readonly statusClass = statusCls;
  readonly priorityClass = priorityCls;
  readonly slaState = slaStateFn;

  private route = inject(ActivatedRoute);
  private api = inject(Api);
  private toast = inject(Toast);
  private dialog = inject(MatDialog);
  readonly loading = signal(true);
  readonly case = signal<any>(null);
  readonly tab = signal<'overview' | 'timeline' | 'reply'>('overview');
  readonly tabs = [
    { id: 'overview' as const, label: 'Overview' },
    { id: 'timeline' as const, label: 'Timeline' },
    { id: 'reply' as const, label: 'Reply & notes' },
  ];
  readonly emailBody = signal<string | null>(null);
  replyBody = '';
  cc = '';
  bcc = '';
  to = '';
  resolveAfter = false;
  noteBody = '';

  ngOnInit(): void { this.load(); }

  load(): void {
    const reference = this.route.snapshot.paramMap.get('reference') ?? '';
    this.loading.set(true);
    this.api.get<any>(`/cases/${reference}`).subscribe({
      next: (c) => {
        this.case.set(c);
        const latest = (c.Emails ?? []).filter((e: any) => e.Direction === 'In').sort((a: any, b: any) => new Date(b.ReceivedAt).getTime() - new Date(a.ReceivedAt).getTime())[0];
        this.to = latest?.SenderAddress ?? '';
        this.loading.set(false);
      },
      error: () => { this.loading.set(false); this.toast.error('Case not found.'); },
    });
  }

  openEmail(id: number): void {
    this.api.get<any>(`/emails/${id}`).subscribe({
      next: (e) => this.emailBody.set(e.BodyText ?? ''),
      error: () => this.toast.error('Could not open the message.'),
    });
  }

  claim(): void {
    const c = this.case();
    this.api.post<any>(`/cases/${c.Id}/claim`).subscribe({
      next: () => { this.toast.success('Case claimed'); this.load(); },
      error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not claim this case.'),
    });
  }

  assign(): void {
    const c = this.case();
    const ref = this.dialog.open(AssignDialog, { width: '380px' });
    ref.afterClosed().subscribe((result) => {
      if (!result?.agent) return;
      this.api.post<any>(`/cases/${c.Id}/assign`, { agentId: result.agent, reason: result.reason }).subscribe({
        next: () => { this.toast.success(`Assigned to ${result.agent}`); this.load(); },
        error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not assign the case.'),
      });
    });
  }

  sendReply(): void {
    const c = this.case();
    if (!this.replyBody.trim()) return;
    this.api.post<any>(`/cases/${c.Id}/reply`, {
      bodyText: this.replyBody,
      to: this.to || null,
      cc: this.cc || null,
      bcc: this.bcc || null,
      resolveAfterSend: this.resolveAfter,
      idempotencyKey: `ui-${crypto.randomUUID()}`,
    }, { 'If-Match': String(c.Version) }).subscribe({
      next: () => { this.toast.success('Reply queued'); this.replyBody = ''; this.cc = ''; this.bcc = ''; this.load(); },
      error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not send the reply.'),
    });
  }

  addNote(): void {
    const c = this.case();
    this.api.post<any>(`/cases/${c.Id}/notes`, { body: this.noteBody, isInternal: true }).subscribe({
      next: () => { this.toast.success('Note added'); this.noteBody = ''; this.load(); },
      error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not add the note.'),
    });
  }

  resolve(): void {
    const c = this.case();
    this.api.post<any>(`/cases/${c.Id}/resolve`, { resolutionReason: 'Answered by agent' }).subscribe({
      next: () => { this.toast.success('Case resolved'); this.load(); },
      error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not resolve the case.'),
    });
  }

  reopen(): void {
    const c = this.case();
    this.api.post<any>(`/cases/${c.Id}/reopen`).subscribe({
      next: () => { this.toast.success('Case reopened'); this.load(); },
      error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not reopen the case.'),
    });
  }

  pretty(json: string): string {
    try { return JSON.stringify(JSON.parse(json), null, 2); } catch { return json; }
  }
}
