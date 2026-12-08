import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Api, Toast } from '../core/api';
import { Auth } from '../core/auth';
import { formatDate as fmtDate, priorityClass as priorityCls, slaState as slaStateFn, statusClass as statusCls } from '../shared/status';

@Component({
  selector: 'app-assign-dialog',
  standalone: true,
  imports: [FormsModule, MatDialogModule, MatButtonModule, MatFormFieldModule, MatInputModule],
  template: `
    <h2 mat-dialog-title style="font-size:18px;color:#0b2545">Assign escalation</h2>
    <mat-dialog-content style="padding-top:14px;min-width:340px">
      <div class="field"><label>Agent</label><input class="input" [(ngModel)]="agent" placeholder="agent@srilankan.com" /></div>
      <div class="field" style="margin-top:12px"><label>Reason (optional)</label><input class="input" [(ngModel)]="reason" placeholder="Reassignment reason" /></div>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancel</button>
      <button mat-flat-button class="btn-gold" [disabled]="!agent" [mat-dialog-close]="{ agent, reason }">Assign</button>
    </mat-dialog-actions>
  `,
})
export class AssignDialog {
  agent = '';
  reason = '';
}

@Component({
  selector: 'app-queue',
  standalone: true,
  imports: [FormsModule, RouterLink, MatButtonModule, MatDialogModule, MatFormFieldModule, MatIconModule,
    MatInputModule, MatPaginatorModule, MatSelectModule, MatSlideToggleModule, MatTableModule, MatTooltipModule],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Human review queue</h1>
        <p class="page-subtitle">Escalated cases ordered by service-level target. Claim an item to work it, or assign it to a teammate.</p>
      </div>
      <div class="row">
        <span class="chip" [class]="mine() ? 'chip-blue' : 'chip-gray'">{{ mine() ? 'My queue' : 'All queues' }}</span>
        <button class="btn btn-outline" (click)="load()"><mat-icon>refresh</mat-icon> Refresh</button>
      </div>
    </div>

    <div class="table-card">
      <div class="table-toolbar">
        <div class="field" style="min-width:150px"><label>Priority</label>
          <select class="select" [(ngModel)]="priority" (change)="resetPage()">
            <option value="">All priorities</option><option value="Urgent">Urgent</option><option value="High">High</option><option value="Normal">Normal</option><option value="Low">Low</option>
          </select>
        </div>
        <div class="field" style="min-width:150px"><label>Status</label>
          <select class="select" [(ngModel)]="status" (change)="resetPage()">
            <option value="">All statuses</option><option value="Open">Open</option><option value="Assigned">Assigned</option><option value="InProgress">In progress</option><option value="Resolved">Resolved</option>
          </select>
        </div>
        <div class="field" style="min-width:170px"><label>Team</label><input class="input" [(ngModel)]="team" (ngModelChange)="resetPage()" placeholder="e.g. Refunds" /></div>
        <div class="field" style="justify-content:flex-end;padding-bottom:6px"><label class="checkbox"><input type="checkbox" [(ngModel)]="mineChecked" (change)="resetPage()" /> My assignments only</label></div>
      </div>

      <div class="table-wrap">
        <table mat-table [dataSource]="rows()">
          <ng-container matColumnDef="reference">
            <th mat-header-cell *matHeaderCellDef>Reference</th>
            <td mat-cell *matCellDef="let e"><a [routerLink]="['/cases', e.ReferenceNo]" class="mono">{{ e.ReferenceNo }}</a></td>
          </ng-container>
          <ng-container matColumnDef="subject">
            <th mat-header-cell *matHeaderCellDef>Subject</th>
            <td mat-cell *matCellDef="let e"><div class="truncate" style="max-width:300px" [matTooltip]="e.Subject">{{ e.Subject || 'No subject' }}</div><div class="muted small">{{ e.Category }}</div></td>
          </ng-container>
          <ng-container matColumnDef="priority">
            <th mat-header-cell *matHeaderCellDef>Priority</th>
            <td mat-cell *matCellDef="let e"><span class="chip" [class]="priorityClass(e.Priority)">{{ e.Priority }}</span></td>
          </ng-container>
          <ng-container matColumnDef="status">
            <th mat-header-cell *matHeaderCellDef>Status</th>
            <td mat-cell *matCellDef="let e"><span class="chip" [class]="statusClass(e.Status)">{{ e.Status }}</span></td>
          </ng-container>
          <ng-container matColumnDef="reason">
            <th mat-header-cell *matHeaderCellDef>Reason</th>
            <td mat-cell *matCellDef="let e"><span class="muted small" [matTooltip]="e.Reason">{{ e.ReasonCode }}</span></td>
          </ng-container>
          <ng-container matColumnDef="sla">
            <th mat-header-cell *matHeaderCellDef>SLA due</th>
            <td mat-cell *matCellDef="let e">
              <div [class]="slaState(e.SlaDueAt) === 'late' ? 'danger-text' : ''">{{ formatDate(e.SlaDueAt) }}</div>
              <div class="muted small">{{ slaState(e.SlaDueAt) === 'late' ? 'Breach' : 'Target' }}</div>
            </td>
          </ng-container>
          <ng-container matColumnDef="assignee">
            <th mat-header-cell *matHeaderCellDef>Assignee</th>
            <td mat-cell *matCellDef="let e">{{ e.Assignee || 'Unassigned' }}</td>
          </ng-container>
          <ng-container matColumnDef="actions">
            <th mat-header-cell *matHeaderCellDef>Actions</th>
            <td mat-cell *matCellDef="let e">
              <div class="row" style="gap:6px;flex-wrap:nowrap">
                <button mat-stroked-button (click)="claim(e.Id)" [disabled]="e.Status !== 'Open'">Claim</button>
                <button mat-icon-button matTooltip="Assign" (click)="assign(e)"><mat-icon>person_add</mat-icon></button>
              </div>
            </td>
          </ng-container>

          <tr mat-header-row *matHeaderRowDef="displayed"></tr>
          <tr mat-row *matRowDef="let row; columns: displayed"></tr>
          <tr class="mat-row no-hover" *matNoDataRow><td class="empty" [attr.colspan]="displayed.length">No escalations match these filters.</td></tr>
        </table>
      </div>
      <mat-paginator [length]="total()" [pageIndex]="page() - 1" [pageSize]="pageSize" [pageSizeOptions]="[10, 20, 50]" (page)="onPage($event)" />
    </div>
  `,
})
export class Queue implements OnInit {
  readonly formatDate = fmtDate;
  readonly statusClass = statusCls;
  readonly priorityClass = priorityCls;
  readonly slaState = slaStateFn;
  readonly Math = Math;

  private api = inject(Api);
  private toast = inject(Toast);
  private dialog = inject(MatDialog);
  private auth = inject(Auth);
  readonly rows = signal<any[]>([]);
  readonly total = signal(0);
  readonly page = signal(1);
  readonly pageSize = 20;
  readonly displayed = ['reference', 'subject', 'priority', 'status', 'reason', 'sla', 'assignee', 'actions'];
  priority = '';
  status = '';
  team = '';
  mineChecked = false;

  ngOnInit(): void { this.load(); }

  mine(): boolean { return this.mineChecked; }

  resetPage(): void { this.page.set(1); this.load(); }

  onPage(event: PageEvent): void { this.page.set(event.pageIndex + 1); this.load(); }

  load(): void {
    const params: Record<string, string | number | boolean> = { page: this.page(), pageSize: this.pageSize };
    if (this.priority) params['priority'] = this.priority;
    if (this.status) params['status'] = this.status;
    if (this.team) params['team'] = this.team;
    params['mine'] = this.mineChecked;
    this.api.get<any>('/escalations', params).subscribe({
      next: (p) => { this.rows.set(p.Items ?? p.items ?? []); this.total.set(p.Total ?? p.total ?? 0); },
      error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not load the queue.'),
    });
  }

  claim(id: number): void {
    this.api.post<any>(`/escalations/${id}/claim`).subscribe({
      next: () => { this.toast.success('Case claimed'); this.load(); },
      error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not claim this case.'),
    });
  }

  assign(item: any): void {
    const ref = this.dialog.open(AssignDialog, { width: '380px' });
    ref.afterClosed().subscribe((result) => {
      if (!result?.agent) return;
      this.api.post<any>(`/escalations/${item.Id}/assign`, { agentId: result.agent, reason: result.reason }).subscribe({
        next: () => { this.toast.success(`Assigned to ${result.agent}`); this.load(); },
        error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not assign the case.'),
      });
    });
  }
}
