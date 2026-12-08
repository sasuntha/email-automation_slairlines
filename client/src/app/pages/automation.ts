import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Api, Toast } from '../core/api';

@Component({
  selector: 'app-automation',
  standalone: true,
  imports: [FormsModule, MatButtonModule, MatIconModule, MatInputModule, MatSelectModule,
    MatSlideToggleModule, MatTableModule, MatTooltipModule],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Automation controls</h1>
        <p class="page-subtitle">The AI recommends; these settings decide. Start in shadow mode, prove accuracy on labelled mail, then expand category by category.</p>
      </div>
      <span class="chip" [class]="paused ? 'chip-red' : 'chip-green'">{{ paused ? 'Automation paused' : 'Automation active' }}</span>
    </div>

    <div class="grid grid-3">
      @for (m of modes; track m.value) {
        <div class="card" style="cursor:pointer" (click)="setMode(m.value)" [style.borderColor]="mode === m.value ? '#0b2545' : '#e2e8f0'">
          <div class="card-body">
            <div class="row" style="justify-content:space-between">
              <strong>{{ m.label }}</strong>
              @if (mode === m.value) { <span class="chip chip-blue">Active</span> }
            </div>
            <p class="muted small" style="margin-top:8px">{{ m.description }}</p>
          </div>
        </div>
      }
    </div>

    <div class="grid grid-2-1" style="margin-top:16px">
      <div class="card">
        <div class="card-header">
          <div class="card-title">Per-category rules</div>
          <button class="btn btn-gold" (click)="saveRules()"><mat-icon>save</mat-icon> Save rules</button>
        </div>
        <div class="table-wrap">
          <table mat-table [dataSource]="rules()">
            <ng-container matColumnDef="category"><th mat-header-cell *matHeaderCellDef>Category</th><td mat-cell *matCellDef="let r">
              <select class="select" [(ngModel)]="r.CategoryId">
                @for (c of categories; track c.Id) { <option [value]="c.Id">{{ c.Name }}</option> }
              </select>
            </td></ng-container>
            <ng-container matColumnDef="language"><th mat-header-cell *matHeaderCellDef>Language</th><td mat-cell *matCellDef="let r">
              <select class="select" [(ngModel)]="r.LanguageCode"><option value="en">en</option><option value="si">si</option><option value="ta">ta</option></select>
            </td></ng-container>
            <ng-container matColumnDef="enabled"><th mat-header-cell *matHeaderCellDef>Auto reply</th><td mat-cell *matCellDef="let r">
              <mat-slide-toggle [(ngModel)]="r.AutoReplyEnabled" color="primary"></mat-slide-toggle>
            </td></ng-container>
            <ng-container matColumnDef="conf"><th mat-header-cell *matHeaderCellDef>Min confidence</th><td mat-cell *matCellDef="let r">
              <input class="input" type="number" step="0.01" min="0" max="1" [(ngModel)]="r.MinClassificationConfidence" style="max-width:110px" />
            </td></ng-container>
            <ng-container matColumnDef="match"><th mat-header-cell *matHeaderCellDef>Min match score</th><td mat-cell *matCellDef="let r">
              <input class="input" type="number" step="0.01" min="0" max="1" [(ngModel)]="r.MinMatchScore" style="max-width:110px" />
            </td></ng-container>
            <ng-container matColumnDef="mode"><th mat-header-cell *matHeaderCellDef>Rule mode</th><td mat-cell *matCellDef="let r">
              <select class="select" [(ngModel)]="r.Mode"><option value="Shadow">Shadow</option><option value="HumanApprovedDrafts">Draft approval</option><option value="Automatic">Automatic</option></select>
            </td></ng-container>
            <tr mat-header-row *matHeaderRowDef="displayed"></tr>
            <tr mat-row *matRowDef="let row; columns: displayed"></tr>
          </table>
        </div>
        <div class="card-footer">
          <span class="muted small">Both thresholds must pass. Neither compensates for the other.</span>
          <button class="btn btn-outline" (click)="addRule()"><mat-icon>add</mat-icon> Add rule</button>
        </div>
      </div>

      <div>
        <div class="card">
          <div class="card-header"><div class="card-title">Kill switch</div></div>
          <div class="card-body">
            <p class="muted small" style="margin-bottom:14px">Pausing stops all automatic replies immediately, including replies already queued. Mail keeps flowing to the human queue.</p>
            @if (!paused) {
              <button class="btn" style="background:#b3261e;color:#fff;width:100%;padding:11px;border:0;border-radius:8px" (click)="pause()">
                <mat-icon style="vertical-align:-4px;font-size:18px">pause_circle</mat-icon> Pause automation
              </button>
            } @else {
              <button class="btn btn-gold" style="width:100%;padding:11px;border:0;border-radius:8px" (click)="resume()">
                <mat-icon style="vertical-align:-4px;font-size:18px">play_circle</mat-icon> Resume automation
              </button>
            }
          </div>
        </div>

        <div class="card" style="margin-top:16px">
          <div class="card-header"><div class="card-title">Guardrails</div></div>
          <div class="card-body">
            <div class="row" style="justify-content:space-between;padding:5px 0"><span class="small">Urgent messages</span><span class="chip chip-red">Never auto-answered</span></div>
            <div class="row" style="justify-content:space-between;padding:5px 0"><span class="small">Transactional requests</span><span class="chip chip-red">Always escalated</span></div>
            <div class="row" style="justify-content:space-between;padding:5px 0"><span class="small">Sensitive content</span><span class="chip chip-red">Always escalated</span></div>
            <div class="row" style="justify-content:space-between;padding:5px 0"><span class="small">Multi-intent</span><span class="chip chip-gold">Escalated</span></div>
            <div class="row" style="justify-content:space-between;padding:5px 0"><span class="small">Unsupported language</span><span class="chip chip-gold">Escalated</span></div>
            <div class="row" style="justify-content:space-between;padding:5px 0"><span class="small">Automatic mail</span><span class="chip chip-gray">Ignored</span></div>
          </div>
        </div>
      </div>
    </div>
  `,
})
export class Automation implements OnInit {
  private api = inject(Api);
  private toast = inject(Toast);
  mode = 'Shadow';
  paused = false;
  readonly rules = signal<any[]>([]);
  categories: any[] = [];
  readonly displayed = ['category', 'language', 'enabled', 'conf', 'match', 'mode'];
  readonly modes = [
    { value: 'Shadow', label: 'Shadow mode', description: 'Classify and record recommendations. No customer email is sent automatically. Use this to measure accuracy on live mail.' },
    { value: 'HumanApprovedDrafts', label: 'Human-approved drafts', description: 'A draft is prepared for an agent to review and send. Nothing goes out without a person approving the text.' },
    { value: 'Automatic', label: 'Automatic replies', description: 'Approved text is sent automatically when every policy check passes. Enable only for proven low-risk categories.' },
  ];

  ngOnInit(): void { this.load(); }

  load(): void {
    this.api.get<any>('/admin/automation/rules').subscribe({
      next: (r) => {
        this.mode = r.mode ?? 'Shadow';
        this.paused = !!r.paused;
        this.categories = r.categories ?? [];
        this.rules.set((r.rules ?? []).map((x: any) => ({ ...x })));
        if (this.rules().length === 0 && this.categories.length) this.addRule();
      },
    });
  }

  addRule(): void {
    this.rules.update((list) => [...list, {
      Id: null, CategoryId: this.categories[0]?.Id, LanguageCode: 'en', AutoReplyEnabled: false,
      MinClassificationConfidence: 0.9, MinMatchScore: 0.8, Mode: 'Shadow',
    }]);
  }

  setMode(mode: string): void {
    this.api.post<any>('/admin/automation/mode', { mode }).subscribe({
      next: () => { this.mode = mode; this.toast.success(`Mode set to ${mode}`); },
      error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not change mode.'),
    });
  }

  pause(): void {
    this.api.post<any>('/admin/automation/pause').subscribe({
      next: () => { this.paused = true; this.toast.success('Automation paused'); },
      error: () => this.toast.error('Could not pause automation.'),
    });
  }

  resume(): void {
    this.api.post<any>('/admin/automation/resume').subscribe({
      next: () => { this.paused = false; this.toast.success('Automation resumed'); },
      error: () => this.toast.error('Could not resume automation.'),
    });
  }

  saveRules(): void {
    const payload = this.rules().map((r) => ({
      categoryId: Number(r.CategoryId),
      languageCode: r.LanguageCode,
      autoReplyEnabled: !!r.AutoReplyEnabled,
      minClassificationConfidence: Number(r.MinClassificationConfidence),
      minMatchScore: Number(r.MinMatchScore),
      mode: r.Mode,
    }));
    this.api.put<any>('/admin/automation/rules', payload).subscribe({
      next: () => { this.toast.success('Rules saved'); this.load(); },
      error: (e) => this.toast.error(e.error?.error?.message ?? 'Could not save the rules.'),
    });
  }
}
