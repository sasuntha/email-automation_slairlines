import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DatePipe } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Api, Toast } from '../core/api';
import { formatDate as fmtDate, priorityClass as priorityCls, slaState as slaStateFn, statusClass as statusCls } from '../shared/status';

@Component({
  selector: 'app-cases',
  standalone: true,
  imports: [FormsModule, RouterLink, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule,
    MatPaginatorModule, MatSelectModule, MatTableModule, MatTooltipModule],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Cases</h1>
        <p class="page-subtitle">Every customer issue has one reference number. Search by reference, subject, sender or status.</p>
      </div>
      <span class="chip chip-blue">{{ total() }} cases</span>
    </div>

    <div class="table-card">
      <div class="table-toolbar">
        <div class="field" style="flex:1;min-width:220px"><label>Search</label>
          <input class="input" [(ngModel)]="query" (ngModelChange)="resetPage()" placeholder="Reference, subject or email address" />
        </div>
        <div class="field" style="min-width:160px"><label>Status</label>
          <select class="select" [(ngModel)]="status" (change)="resetPage()">
            <option value="">All statuses</option>
            @for (s of statuses; track s) { <option [value]="s">{{ s }}</option> }
          </select>
        </div>
        <div class="field" style="min-width:150px"><label>Priority</label>
          <select class="select" [(ngModel)]="priority" (change)="resetPage()">
            <option value="">All priorities</option><option value="Urgent">Urgent</option><option value="High">High</option><option value="Normal">Normal</option><option value="Low">Low</option>
          </select>
        </div>
        <button class="btn btn-outline" (click)="resetPage()">Apply</button>
      </div>

      <div class="table-wrap">
        <table mat-table [dataSource]="rows()">
          <ng-container matColumnDef="reference"><th mat-header-cell *matHeaderCellDef>Reference</th><td mat-cell *matCellDef="let c"><a [routerLink]="['/cases', c.ReferenceNo]" class="mono">{{ c.ReferenceNo }}</a></td></ng-container>
          <ng-container matColumnDef="subject"><th mat-header-cell *matHeaderCellDef>Last subject</th><td mat-cell *matCellDef="let c"><div class="truncate" style="max-width:340px">{{ c.LastSubject || 'No subject' }}</div><div class="muted small">{{ c.EmailCount }} email(s)</div></td></ng-container>
          <ng-container matColumnDef="category"><th mat-header-cell *matHeaderCellDef>Category</th><td mat-cell *matCellDef="let c">{{ c.Category || '—' }}</td></ng-container>
          <ng-container matColumnDef="status"><th mat-header-cell *matHeaderCellDef>Status</th><td mat-cell *matCellDef="let c"><span class="chip" [class]="statusClass(c.Status)">{{ c.Status }}</span></td></ng-container>
          <ng-container matColumnDef="priority"><th mat-header-cell *matHeaderCellDef>Priority</th><td mat-cell *matCellDef="let c"><span class="chip" [class]="priorityClass(c.Priority)">{{ c.Priority }}</span></td></ng-container>
          <ng-container matColumnDef="sla"><th mat-header-cell *matHeaderCellDef>SLA due</th><td mat-cell *matCellDef="let c"><span [class]="slaState(c.SlaDueAt) === 'late' ? 'danger-text' : ''">{{ formatDate(c.SlaDueAt) }}</span></td></ng-container>
          <ng-container matColumnDef="assignee"><th mat-header-cell *matHeaderCellDef>Assignee</th><td mat-cell *matCellDef="let c">{{ c.Assignee || 'Unassigned' }}</td></ng-container>
          <ng-container matColumnDef="opened"><th mat-header-cell *matHeaderCellDef>Opened</th><td mat-cell *matCellDef="let c">{{ formatDate(c.OpenedAt) }}</td></ng-container>

          <tr mat-header-row *matHeaderRowDef="displayed"></tr>
          <tr mat-row *matRowDef="let row; columns: displayed" (click)="open(row.ReferenceNo)" style="cursor:pointer"></tr>
          <tr class="mat-row no-hover" *matNoDataRow><td class="empty" [attr.colspan]="displayed.length">No cases match these filters.</td></tr>
        </table>
      </div>
      <mat-paginator [length]="total()" [pageIndex]="page() - 1" [pageSize]="pageSize" [pageSizeOptions]="[10, 20, 50]" (page)="onPage($event)" />
    </div>
  `,
})
export class Cases implements OnInit {
  readonly formatDate = fmtDate;
  readonly statusClass = statusCls;
  readonly priorityClass = priorityCls;
  readonly slaState = slaStateFn;
  readonly Math = Math;

  private api = inject(Api);
  private router = inject(Router);
  private toast = inject(Toast);
  readonly rows = signal<any[]>([]);
  readonly total = signal(0);
  readonly page = signal(1);
  readonly pageSize = 20;
  readonly displayed = ['reference', 'subject', 'category', 'status', 'priority', 'sla', 'assignee', 'opened'];
  readonly statuses = ['New', 'Answered', 'PendingHuman', 'InProgress', 'AwaitingCustomer', 'Resolved', 'Closed', 'Reopened', 'OnHold'];
  query = '';
  status = '';
  priority = '';

  ngOnInit(): void { this.load(); }

  resetPage(): void { this.page.set(1); this.load(); }

  onPage(event: PageEvent): void { this.page.set(event.pageIndex + 1); this.load(); }

  open(reference: string): void { this.router.navigate(['/cases', reference]); }

  load(): void {
    const params: Record<string, string | number> = { page: this.page(), pageSize: this.pageSize };
    if (this.query) params['query'] = this.query;
    if (this.status) params['status'] = this.status;
    if (this.priority) params['priority'] = this.priority;
    this.api.get<any>('/cases', params).subscribe({
      next: (p) => { this.rows.set(p.Items ?? p.items ?? []); this.total.set(p.Total ?? p.total ?? 0); },
      error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not load cases.'),
    });
  }
}
