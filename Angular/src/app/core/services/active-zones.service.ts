// core/services/active-zones.service.ts
//
// Calls DashboardWebAPI's ActiveZonesController. This is the pattern to
// copy for every other controller (PairsService, ZonesService,
// ScanService, ChartsService) -- one thin service per controller,
// providedIn: 'root' so it's a singleton shared across every component
// that injects it.

import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { ActiveZone } from '../models/active-zone.model';
import { environment } from '../../../environments/environment';

@Injectable({ providedIn: 'root' })
export class ActiveZonesService {
  private readonly baseUrl = environment.apiBaseUrl;

  constructor(private http: HttpClient) {}

  /** GET /api/activezones -- every row currently in tblActiveZones. */
  getActiveZones(): Observable<ActiveZone[]> {
    return this.http.get<ActiveZone[]>(`${this.baseUrl}/activezones`);
  }

  /** GET /api/activezones/{pair} -- filtered to one pair. */
  getActiveZonesForPair(pair: string): Observable<ActiveZone[]> {
    return this.http.get<ActiveZone[]>(`${this.baseUrl}/activezones/${pair}`);
  }

  /** GET /api/activezones/last-candle-time -- latest tblCandles.Time as Eastern. */
  getLastCandleTime(): Observable<{ easternTime: string | null }> {
    return this.http.get<{ easternTime: string | null }>(`${this.baseUrl}/activezones/last-candle-time`);
  }
}
