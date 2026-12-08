import { Component, Input } from '@angular/core';

@Component({
  selector: 'app-bar-chart',
  standalone: true,
  template: `
    <div class="chart">
      @for (b of data; track b.label) {
        <div class="col">
          <div class="value">{{ b.value }}</div>
          <div class="track"><div class="bar" [style.height.%]="pct(b.value)"></div></div>
          <div class="label">{{ b.label }}</div>
        </div>
      }
      @if (!data.length) {
        <div class="empty">No data for this period.</div>
      }
    </div>
  `,
  styles: `
    .chart { display: flex; align-items: flex-end; gap: 10px; height: 190px; padding: 8px 4px 0; }
    .col { flex: 1; display: flex; flex-direction: column; align-items: center; gap: 6px; height: 100%; min-width: 0; }
    .value { font-size: 10.5px; font-weight: 700; color: #123a63; }
    .track { flex: 1; width: 100%; max-width: 44px; background: #f1f5f9; border-radius: 5px; display: flex; align-items: flex-end; overflow: hidden; }
    .bar { width: 100%; background: linear-gradient(180deg, #1d4f7c, #0b2545); border-radius: 5px 5px 0 0; transition: height .4s ease; }
    .label { font-size: 10px; color: #64748b; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 100%; }
    .empty { color: #94a3b8; font-size: 12px; margin: auto; }
  `,
})
export class BarChart {
  @Input() data: { label: string; value: number }[] = [];
  max = 1;

  ngOnChanges(): void {
    this.max = Math.max(1, ...this.data.map((d) => d.value));
  }

  pct(value: number): number {
    return Math.max(4, Math.round((value / this.max) * 100));
  }
}
