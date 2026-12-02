// core/models/active-zone.model.ts
//
// Mirrors ActiveZoneDto from DashboardWebAPI/WebAPIControllers/ActiveZonesController.cs
// exactly, field-for-field. One row per MERGED active zone (same as the
// WPF app's Active Zones Now grid), not per tblActiveZones row. ASP.NET Core's default JSON serializer
// camelCases property names, so C#'s ActiveZoneId becomes activeZoneId
// here, etc. Keep this in sync manually if ActiveZoneDto's shape
// changes -- there's no shared-types generation step in this project.

export interface ActiveZone {
  scanDateTime: string;       // ISO 8601 UTC string (e.g. "2026-08-20T14:30:00Z") -- parse with `new Date(...)` before display
  pair: string;
  livePrice: number | null;

  zoneIds: number[];          // empty for a manual zone
  zonesMerged: number;
  isManual: boolean;          // user-drawn zone from tblManualZones
  zoneStartDate: string;
  touchTime: string | null;
  zoneH4Start: number;
  zoneH4End: number;
  zoneType: string;           // "demand" | "supply"
  zoneStatus: string;         // comma-joined distinct statuses, e.g. "fresh, touched" (or "manual")

  isActionable: boolean | null;
  trendDirection: string | null;   // Daily; comma-joined distinct values across merged zones
  trendH4: string | null;
  trendM15: string | null;
  trendM5: string | null;
  actionabilityReason: string | null;

  miniZoneStatus: string | null;
  miniZoneStartTime: string | null;
  miniZoneTop: number | null;
  miniZoneBottom: number | null;

  entryStatus: string | null;
  entryPrice: number | null;
  stopLossPrice: number | null;
  takeProfitPrice: number | null;
  riskPips: number | null;
  rewardPips: number | null;
}
