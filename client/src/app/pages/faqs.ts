import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DatePipe } from '@angular/common';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Api, Toast } from '../core/api';
import { formatDate as fmtDate, statusClass as statusCls } from '../shared/status';

@Component({
  selector: 'app-faq-dialog',
  standalone: true,
  imports: [FormsModule, MatDialogModule, MatButtonModule, MatFormFieldModule, MatInputModule, MatSelectModule],
  template: `
    <h2 mat-dialog-title style="font-size:18px;color:#0b2545">{{ data.faq ? 'Edit draft FAQ' : 'New FAQ draft' }}</h2>
    <mat-dialog-content style="padding-top:14px;min-width:520px;max-width:640px">
      <div class="form-grid">
        <div class="field"><label>Category</label>
          <select class="select" [(ngModel)]="categoryId">
            @for (c of categories; track c.Id) { <option [value]="c.Id">{{ c.Name }}</option> }
          </select>
        </div>
        <div class="field"><label>Language</label>
          <select class="select" [(ngModel)]="languageCode">
            <option value="en">English (en)</option><option value="si">Sinhala (si)</option><option value="ta">Tamil (ta)</option>
          </select>
        </div>
        <div class="field full"><label>Intent</label><input class="input" [(ngModel)]="intent" placeholder="e.g. Baggage Allowance" /></div>
        <div class="field full"><label>Canonical question</label><input class="input" [(ngModel)]="canonicalQuestion" /></div>
        <div class="field full"><label>Approved answer</label><textarea class="textarea" [(ngModel)]="approvedAnswer" style="min-height:120px"></textarea></div>
        <div class="field full"><label>Example phrasings (one per line)</label><textarea class="textarea" [(ngModel)]="examples" style="min-height:70px"></textarea></div>
        <div class="field full"><label>Required information (JSON array, optional) — non-empty blocks automation</label><input class="input" [(ngModel)]="requiredInformation" placeholder='["route","cabin"]' /></div>
        <div class="field full"><label>Exclusion conditions (JSON array, optional)</label><input class="input" [(ngModel)]="exclusionConditions" placeholder='["group booking"]' /></div>
      </div>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancel</button>
      <button mat-flat-button class="btn-gold" (click)="save()" [disabled]="!canonicalQuestion || !approvedAnswer || !intent">Save draft</button>
    </mat-dialog-actions>
  `,
})
export class FaqDialog {
  readonly data = inject<{ faq: any; categories: any[] }>(MAT_DIALOG_DATA);
  readonly dialog = inject(MatDialogRef<FaqDialog>);
  categories = this.data.categories ?? [];
  categoryId = this.categories[0]?.Id ?? 0;
  languageCode = this.data.faq?.LanguageCode ?? 'en';
  intent = this.data.faq?.Intent ?? '';
  canonicalQuestion = this.data.faq?.CanonicalQuestion ?? '';
  approvedAnswer = this.data.faq?.ApprovedAnswer ?? '';
  examples = (this.data.faq?.Examples ?? []).join('\n');
  requiredInformation = this.data.faq?.RequiredInformation ?? '';
  exclusionConditions = this.data.faq?.ExclusionConditions ?? '';

  constructor() {
    if (this.data.faq) {
      const c = this.categories.find((x) => x.Name === this.data.faq.Category);
      if (c) this.categoryId = c.Id;
    }
  }

  save(): void {
    this.dialog.close({
      faqId: this.data.faq?.FaqId ?? null,
      categoryId: Number(this.categoryId),
      languageCode: this.languageCode,
      intent: this.intent,
      canonicalQuestion: this.canonicalQuestion,
      approvedAnswer: this.approvedAnswer,
      examples: this.examples.split('\n').map((x: string) => x.trim()).filter(Boolean),
      requiredInformation: this.requiredInformation || null,
      exclusionConditions: this.exclusionConditions || null,
    });
  }
}

@Component({
  selector: 'app-faqs',
  standalone: true,
  imports: [FormsModule, MatButtonModule, MatDialogModule, MatFormFieldModule, MatIconModule,
    MatInputModule, MatSelectModule, MatTableModule, MatTooltipModule],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Knowledge base</h1>
        <p class="page-subtitle">Approved answers are immutable versions. Editors draft, approvers publish; automatic replies always record the exact version used.</p>
      </div>
      <button class="btn btn-gold" (click)="create()"><mat-icon>add</mat-icon> New FAQ</button>
    </div>

    <div class="table-card">
      <div class="table-toolbar">
        <div class="field" style="flex:1;min-width:220px"><label>Search</label><input class="input" [(ngModel)]="query" (ngModelChange)="load()" placeholder="Question, intent or answer" /></div>
        <div class="field" style="min-width:170px"><label>Status</label>
          <select class="select" [(ngModel)]="status" (change)="load()">
            <option value="">All statuses</option><option value="Draft">Draft</option><option value="Approved">Approved</option><option value="Retired">Retired</option>
          </select>
        </div>
      </div>

      <div class="table-wrap">
        <table mat-table [dataSource]="rows()">
          <ng-container matColumnDef="faq"><th mat-header-cell *matHeaderCellDef>FAQ</th><td mat-cell *matCellDef="let f"><span class="mono">#{{ f.FaqId }}</span><span class="muted small"> v{{ f.Version }}</span></td></ng-container>
          <ng-container matColumnDef="category"><th mat-header-cell *matHeaderCellDef>Category</th><td mat-cell *matCellDef="let f"><span class="chip chip-blue">{{ f.Category }}</span></td></ng-container>
          <ng-container matColumnDef="question"><th mat-header-cell *matHeaderCellDef>Question</th><td mat-cell *matCellDef="let f"><div class="truncate" style="max-width:320px" [matTooltip]="f.CanonicalQuestion">{{ f.CanonicalQuestion }}</div><div class="muted small">{{ f.Intent }} · {{ f.LanguageCode }}</div></td></ng-container>
          <ng-container matColumnDef="status"><th mat-header-cell *matHeaderCellDef>Status</th><td mat-cell *matCellDef="let f"><span class="chip" [class]="statusClass(f.ApprovalStatus)">{{ f.ApprovalStatus }}</span></td></ng-container>
          <ng-container matColumnDef="effective"><th mat-header-cell *matHeaderCellDef>Effective</th><td mat-cell *matCellDef="let f">{{ formatDate(f.EffectiveFrom, false) }}</td></ng-container>
          <ng-container matColumnDef="actions"><th mat-header-cell *matHeaderCellDef>Actions</th><td mat-cell *matCellDef="let f">
            <div class="row" style="gap:6px">
              @if (f.ApprovalStatus === 'Draft' || f.ApprovalStatus === 'PendingApproval') {
                <button mat-stroked-button (click)="edit(f)">Edit</button>
                <button mat-flat-button class="btn-gold" (click)="approve(f)">Approve</button>
              }
              @if (f.ApprovalStatus === 'Approved') {
                <button mat-stroked-button (click)="retire(f)">Retire</button>
                <button mat-stroked-button (click)="createVersion(f)">New version</button>
              }
            </div>
          </td></ng-container>

          <tr mat-header-row *matHeaderRowDef="displayed"></tr>
          <tr mat-row *matRowDef="let row; columns: displayed"></tr>
          <tr class="mat-row no-hover" *matNoDataRow><td class="empty" [attr.colspan]="displayed.length">No FAQ entries yet.</td></tr>
        </table>
      </div>
    </div>
  `,
})
export class Faqs implements OnInit {
  readonly formatDate = fmtDate;
  readonly statusClass = statusCls;

  private api = inject(Api);
  private toast = inject(Toast);
  private dialog = inject(MatDialog);
  readonly rows = signal<any[]>([]);
  readonly displayed = ['faq', 'category', 'question', 'status', 'effective', 'actions'];
  query = '';
  status = '';
  categories: any[] = [];

  ngOnInit(): void {
    this.api.get<any>('/categories').subscribe({ next: (r) => (this.categories = r.items ?? []) });
    this.load();
  }

  load(): void {
    const params: Record<string, string> = {};
    if (this.query) params['query'] = this.query;
    if (this.status) params['status'] = this.status;
    this.api.get<any>('/faqs', params).subscribe({ next: (r) => this.rows.set(r.items ?? []) });
  }

  create(): void { this.open({ faq: null }); }
  edit(faq: any): void { this.open({ faq }); }
  createVersion(faq: any): void { this.open({ faq: { ...faq, Id: null, Version: null } }); }

  open(payload: { faq: any }): void {
    const ref = this.dialog.open(FaqDialog, { data: { faq: payload.faq, categories: this.categories }, width: '720px' });
    ref.afterClosed().subscribe((result) => {
      if (!result) return;
      const request = { ...result };
      if (payload.faq?.Id) {
        this.api.put<any>(`/faqs/${payload.faq.Id}`, request).subscribe({
          next: () => { this.toast.success('Draft saved'); this.load(); },
          error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not save the draft.'),
        });
      } else {
        this.api.post<any>('/faqs', request).subscribe({
          next: () => { this.toast.success('Draft created'); this.load(); },
          error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not create the draft.'),
        });
      }
    });
  }

  approve(faq: any): void {
    this.api.post<any>(`/faqs/${faq.Id}/approve`).subscribe({
      next: (r) => {
        if (r.embeddingsIndexed > 0) this.toast.success(`FAQ ${faq.FaqId} v${faq.Version} approved`);
        else this.toast.error(`FAQ ${faq.FaqId} v${faq.Version} approved, but embeddings were not created. Check the API logs.`);
        this.load();
      },
      error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not approve the FAQ.'),
    });
  }

  retire(faq: any): void {
    this.api.post<any>(`/faqs/${faq.Id}/retire`).subscribe({
      next: () => { this.toast.success('FAQ retired'); this.load(); },
      error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not retire the FAQ.'),
    });
  }
}
