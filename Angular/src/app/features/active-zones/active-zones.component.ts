// features/active-zones/active-zones.component.ts
//
// FIX: injects ChangeDetectorRef and calls markForCheck() after every
// state mutation inside a .subscribe() callback. Angular's automatic
// change detection wasn't picking up these async HTTP responses (data
// arrived correctly -- confirmed via Network tab -- but the view never
// re-rendered until an unrelated DOM event, like clicking the search
// box, forced a check). Rather than keep chasing the exact reason
// (zone.js patch gap, some subtle config interaction, etc.), this is
// the standard, robust fix: explicitly tell Angular "something changed,
// please check" right where the mutation happens. This pattern is also
// what zoneless Angular apps rely on by design, so it's forward-
// compatible regardless of what the root cause turns out to be.

import { Component, OnInit, OnDestroy, ChangeDetectorRef } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Subscription, skip } from 'rxjs';
import { ActiveZonesService } from '../../core/services/active-zones.service';
import { ChartsService } from '../../core/services/charts.service';
import { ScanService } from '../../core/services/scan.service';
import { AuthService } from '../../core/services/auth.service';
import { ActiveZone } from '../../core/models/active-zone.model';
import { SecureImageComponent } from '../../shared/secure-image/secure-image.component';

@Component({
  selector: 'app-active-zones',
  standalone: true,
  imports: [CommonModule, FormsModule, SecureImageComponent],
  templateUrl: './active-zones.component.html',
  styleUrl: './active-zones.component.scss',
})
export class ActiveZonesComponent implements OnInit, OnDestroy {
  zones: ActiveZone[] = [];
  loading = false;
  error: string | null = null;
  lastCandleEastern: string | null = null;

  searchText = '';
  // Editor-only toggle; checked by default. Viewers always get actionable-only from the API.
  actionableOnly = true;
  selectedPair: string | null = null;
  miniZoneH4Url = '';
  miniZoneM15Url = '';

  private scanCompletionSub: Subscription | null = null;

  constructor(
    private activeZonesService: ActiveZonesService,
    private chartsService: ChartsService,
    private scanService: ScanService,
    private authService: AuthService,
    private cdr: ChangeDetectorRef,
  ) {}

  ngOnInit(): void {
    this.loadZones();

    // Auto-refresh when a scan finishes WHILE this page is open --
    // skip(1) discards the immediate replay of whatever status$'s
    // BehaviorSubject already held at subscribe time (e.g. a scan that
    // completed before this page was even opened), so mounting the
    // page never double-fetches; only a genuinely NEW completion
    // pushed after this point triggers the reload.
    this.scanCompletionSub = this.scanService.status$.pipe(skip(1)).subscribe((status) => {
      if (status?.state === 'Completed') {
        this.loadZones();
      }
    });
  }

  ngOnDestroy(): void {
    this.scanCompletionSub?.unsubscribe();
  }

  get isEditor(): boolean {
    return this.authService.currentRole === 'Editor';
  }

  get filteredZones(): ActiveZone[] {
    let rows = this.zones;
    if (this.isEditor && this.actionableOnly) rows = rows.filter((z) => z.isActionable === true);
    if (!this.searchText.trim()) return rows;
    const term = this.searchText.trim().toUpperCase();
    return rows.filter((z) => z.pair.toUpperCase().includes(term));
  }

  get actionableCount(): number {
    return this.filteredZones.filter((z) => z.isActionable === true).length;
  }

  loadZones(): void {
    this.loading = true;
    this.error = null;

    this.activeZonesService.getLastCandleTime().subscribe({
      next: (r) => {
        this.lastCandleEastern = r.easternTime;
        this.cdr.markForCheck();
      },
      error: () => {
        this.lastCandleEastern = null;
        this.cdr.markForCheck();
      },
    });

    this.activeZonesService.getActiveZones().subscribe({
      next: (data) => {
        this.zones = data;
        this.loading = false;
        if (this.filteredZones.length > 0 && !this.selectedPair) {
          this.selectRow(this.filteredZones[0]);
        } else if (this.selectedPair) {
          // Refresh / scan completion: re-request the charts (new cache-buster)
          // so they show the latest candles instead of the earlier render.
          this.selectRow(this.zones.find((z) => z.pair === this.selectedPair) ?? { pair: this.selectedPair } as ActiveZone);
        }
        this.cdr.markForCheck();
      },
      error: (err) => {
        this.error = `Failed to load active zones: ${err.message ?? err.statusText ?? 'unknown error'}`;
        this.loading = false;
        this.cdr.markForCheck();
      },
    });
  }

  selectRow(zone: ActiveZone): void {
    this.selectedPair = zone.pair;
    this.miniZoneH4Url = this.chartsService.getMiniZoneH4ChartUrl(zone.pair);
    this.miniZoneM15Url = this.chartsService.getMiniZoneM15ChartUrl(zone.pair);
  }

  zoneTypeClass(zoneType: string): string {
    return zoneType?.toLowerCase() === 'demand' ? 'zone-demand' : 'zone-supply';
  }

  actionableClass(isActionable: boolean | null): string {
    if (isActionable === true) return 'actionable-yes';
    if (isActionable === false) return 'actionable-no';
    return 'actionable-unknown';
  }

  actionableLabel(isActionable: boolean | null): string {
    if (isActionable === true) return 'Actionable';
    if (isActionable === false) return 'Not actionable';
    return 'Unknown';
  }

  trendClass(trend: string | null): string {
    if (!trend) return '';
    const t = trend.toLowerCase();
    if (t === 'bullish') return 'trend-bullish';
    if (t === 'bearish') return 'trend-bearish';
    return 'trend-neutral';
  }
}
