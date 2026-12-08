import { Component, Input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';

@Component({
  selector: 'app-kpi',
  standalone: true,
  imports: [MatIconModule],
  template: `
    <div class="kpi" [class.gold]="accent === 'gold'" [class.green]="accent === 'green'" [class.red]="accent === 'red'">
      <div class="kpi-label">{{ label }}</div>
      <div class="kpi-value">{{ value }}</div>
      <div class="kpi-delta">{{ sub }}</div>
      <div class="kpi-icon"><mat-icon>{{ icon }}</mat-icon></div>
    </div>
  `,
})
export class Kpi {
  @Input({ required: true }) label = '';
  @Input({ required: true }) value: string | number = '—';
  @Input() sub = '';
  @Input() icon = 'bar_chart';
  @Input() accent: 'navy' | 'gold' | 'green' | 'red' = 'navy';
}
