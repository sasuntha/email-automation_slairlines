import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DatePipe, NgIf } from '@angular/common';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink } from '@angular/router';
import { Api, Toast } from '../core/api';
import { formatDate as fmtDate, priorityClass as priorityCls, slaState as slaStateFn, statusClass as statusCls } from '../shared/status';

@Component({
  selector: 'app-email-dialog',
  standalone: true,
  imports: [FormsModule, DatePipe, MatDialogModule, MatButtonModule, MatIconModule, NgIf],
  template: `
    <h2 mat-dialog-title style="font-size:17px;color:#0b2545;max-width:640px">{{ data.Subject || 'No subject' }}</h2>
    <mat-dialog-content style="max-width:720px;min-width:520px;padding-top:12px">
      <div class="row wrap" style="gap:8px;margin-bottom:10px">
        <span class="chip" [class]="statusClass(data.Status)">{{ data.Status }}</span>
        <span class="chip chip-gray" *ngIf="data.ReferenceNo">{{ data.ReferenceNo }}</span>
        <span class="chip" [class]="priorityClass(data.Classification?.Urgency)" *ngIf="data.Classification">{{ data.Classification?.Urgency }}</span>
      </div>
      <div class="muted small">From {{ data.Sender }} · {{ data.ReceivedAt | date: 'medium' }}</div>
      <div class="divider"></div>
      <pre style="white-space:pre-wrap;font-family:inherit;font-size:12.5px;max-height:260px;overflow:auto;margin:0">{{ data.BodyText }}</pre>
      @if (data.Classification) {
        <div class="divider"></div>
        <div class="section-title">Classification</div>
        <div class="row wrap" style="gap:8px">
          <span class="chip chip-blue">{{ data.Classification.Category }}</span>
          <span class="chip chip-gray">{{ data.Classification.Intent }}</span>
          <span class="chip chip-gray">confidence {{ (data.Classification.ConfidenceScore * 100).toFixed(0) }}%</span>
        </div>
      }
      @if (data.Decision) {
        <div class="divider"></div>
        <div class="section-title">Policy decision</div>
        <div class="code-block">{{ pretty(data.Decision.ChecksJson) }}</div>
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end"><button mat-button mat-dialog-close>Close</button></mat-dialog-actions>
  `,
})
export class EmailDialog {
  data: any = inject(MAT_DIALOG_DATA);
  readonly statusClass = statusCls;
  readonly priorityClass = priorityCls;
  pretty(json: string): string {
    try { return JSON.stringify(JSON.parse(json), null, 2); } catch { return json; }
  }
}

@Component({
  selector: 'app-emails',
  standalone: true,
  imports: [FormsModule, NgIf, RouterLink, MatButtonModule, MatDialogModule, MatFormFieldModule, MatIconModule,
    MatInputModule, MatPaginatorModule, MatSelectModule, MatTableModule, MatTooltipModule],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">All emails</h1>
        <p class="page-subtitle">Search the processing record. Original HTML is never rendered in the portal; plain text is shown only.</p>
      </div>
      <span class="chip chip-blue">{{ total() }} messages</span>
    </div>

    <div class="table-card">
      <div class="table-toolbar">
        <div class="field" style="flex:1;min-width:220px"><label>Search</label><input class="input" [(ngModel)]="query" (ngModelChange)="resetPage()" placeholder="Subject, sender or body text" /></div>
        <div class="field" style="min-width:160px"><label>Status</label>
          <select class="select" [(ngModel)]="status" (change)="resetPage()">
            <option value="">All statuses</option>
            @for (s of statuses; track s) { <option [value]="s">{{ s }}</option> }
          </select>
        </div>
        <div class="field" style="min-width:160px"><label>Sender</label><input class="input" [(ngModel)]="sender" (ngModelChange)="resetPage()" placeholder="domain or address" /></div>
      </div>

      <div class="table-wrap">
        <table mat-table [dataSource]="rows()">
          <ng-container matColumnDef="received"><th mat-header-cell *matHeaderCellDef>Received</th><td mat-cell *matCellDef="let e">{{ formatDate(e.ReceivedAt) }}</td></ng-container>
          <ng-container matColumnDef="subject"><th mat-header-cell *matHeaderCellDef>Subject</th><td mat-cell *matCellDef="let e"><div class="truncate" style="max-width:360px" [matTooltip]="e.Subject">{{ e.Subject || 'No subject' }}</div><div class="muted small">{{ e.Sender }}</div></td></ng-container>
          <ng-container matColumnDef="reference"><th mat-header-cell *matHeaderCellDef>Case</th><td mat-cell *matCellDef="let e"><a class="mono" [routerLink]="['/cases', e.ReferenceNo]" *ngIf="e.ReferenceNo">{{ e.ReferenceNo }}</a><span class="muted" *ngIf="!e.ReferenceNo">—</span></td></ng-container>
          <ng-container matColumnDef="category"><th mat-header-cell *matHeaderCellDef>Category</th><td mat-cell *matCellDef="let e">{{ e.Category || '—' }}</td></ng-container>
          <ng-container matColumnDef="status"><th mat-header-cell *matHeaderCellDef>Status</th><td mat-cell *matCellDef="let e"><span class="chip" [class]="statusClass(e.Status)">{{ e.Status }}</span></td></ng-container>
          <ng-container matColumnDef="flags"><th mat-header-cell *matHeaderCellDef>Flags</th><td mat-cell *matCellDef="let e">@if (e.IsAutoGenerated) { <span class="chip chip-gray">Auto</span> } @if (e.Category === 'Other') { <span class="chip chip-purple">Other</span> }</td></ng-container>

          <tr mat-header-row *matHeaderRowDef="displayed"></tr>
          <tr mat-row *matRowDef="let row; columns: displayed" (click)="openEmail(row.Id)" style="cursor:pointer"></tr>
          <tr class="mat-row no-hover" *matNoDataRow><td class="empty" [attr.colspan]="displayed.length">No emails match these filters.</td></tr>
        </table>
      </div>
      <mat-paginator [length]="total()" [pageIndex]="page() - 1" [pageSize]="pageSize" [pageSizeOptions]="[10, 20, 50]" (page)="onPage($event)" />
    </div>
  `,
})
export class Emails implements OnInit {
  readonly formatDate = fmtDate;
  readonly statusClass = statusCls;
  readonly priorityClass = priorityCls;
  readonly slaState = slaStateFn;
  readonly Math = Math;

  private api = inject(Api);
  private toast = inject(Toast);
  private dialog = inject(MatDialog);
  readonly rows = signal<any[]>([]);
  readonly total = signal(0);
  readonly page = signal(1);
  readonly pageSize = 20;
  readonly displayed = ['received', 'subject', 'reference', 'category', 'status', 'flags'];
  readonly statuses = ['Received', 'Queued', 'Processing', 'Classified', 'AutoReplyPending', 'AutoReplied', 'PendingHuman', 'Held', 'Failed', 'Ignored', 'ManuallyHandled'];
  query = '';
  status = '';
  sender = '';

  ngOnInit(): void { this.load(); }

  resetPage(): void { this.page.set(1); this.load(); }
  onPage(event: PageEvent): void { this.page.set(event.pageIndex + 1); this.load(); }

  load(): void {
    const params: Record<string, string | number> = { page: this.page(), pageSize: this.pageSize };
    if (this.query) params['query'] = this.query;
    if (this.status) params['status'] = this.status;
    if (this.sender) params['sender'] = this.sender;
    this.api.get<any>('/emails', params).subscribe({
      next: (p) => { this.rows.set(p.Items ?? p.items ?? []); this.total.set(p.Total ?? p.total ?? 0); },
      error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not load emails.'),
    });
  }

  openEmail(id: number): void {
    this.api.get<any>(`/emails/${id}`).subscribe({
      next: (e) => this.dialog.open(EmailDialog, { data: e, width: '760px' }),
      error: () => this.toast.error('Could not open the email.'),
    });
  }
}
