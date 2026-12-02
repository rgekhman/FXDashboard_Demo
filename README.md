# AI-Converted Code Base — Angular / REST API / WPF

Code samples (Angular, ASP.NET Core Web API, WPF) from
[FXDashboard](https://github.com/rgekhman/FXDashboard) — a forex trading
dashboard for zone-based OANDA trading.

Representative, AI-assisted code samples pulled from a real production project
(a forex zone-trading dashboard: Angular SPA + ASP.NET Core Web API + a WPF
desktop app, all sharing one Postgres/SQLite data layer).

## Angular/
A full vertical slice of one feature ("Active Zones"), from model to service
to component, plus the cross-cutting auth guards and HTTP interceptor used
across the app.

- `src/app/core/models/active-zone.model.ts` — TypeScript interface mirroring
  the API's DTO
- `src/app/core/services/active-zones.service.ts` — thin HTTP service, the
  pattern reused for every other controller
- `src/app/features/active-zones/active-zones.component.ts` (+ `.html`, `.scss`)
  — standalone Angular component, OnPush-style change detection
- `src/app/core/guards/auth.guard.ts`, `role.guard.ts` — route guards (login
  required / role-based access)
- `src/app/core/interceptors/auth.interceptor.ts` — attaches JWT bearer
  tokens to outgoing requests, handles 401s

## RestApi/
ASP.NET Core Web API (.NET 10), JWT-authenticated, backed by EF Core +
PostgreSQL.

- `WebAPIControllers/ActiveZonesController.cs` — the controller the Angular
  slice above talks to; role-based filtering enforced server-side
- `WebAPIControllers/AuthController.cs` — register/login/forgot-password/
  reset-password endpoints built on ASP.NET Core Identity
- `WebAPIServices/CandleSyncService.cs` — background service pattern

## WPF/
.NET WPF desktop app (same domain, different client — a trading dashboard
power users run locally).

- `MainWindow.ZoneWatch.cs` — partial-class MainWindow pattern (the app
  splits one window's code-behind across many files by feature), async
  background work marshaled back to the UI thread via `Dispatcher.Invoke`
- `Windows/G8StrengthIndexWindow.xaml` (+ `.xaml.cs`) — a small self-contained
  modal dialog (date-range picker with validation)
- `Rendering/G8StrengthChartRenderer.cs` — custom chart rendering straight
  onto a GDI+ `Bitmap`, no external charting library

### How the WPF dashboard works
The full app (not included here — see [FXDashboard](https://github.com/rgekhman/FXDashboard))
is a single-window desktop client for monitoring and analyzing forex "zones":

- **Data ingestion** — pulls candle data from the OANDA API and caches it
  locally as CSVs per instrument/timeframe (e.g. Daily candles for
  `EUR_USD`, `GBP_USD`, `USD_JPY`, etc.).
- **Zone detection** — scans that candle history to find supply/demand
  "zones" and classifies trend regime (bullish/bearish/neutral) across
  multiple timeframes (H4/M15/M5). `MainWindow.ZoneWatch.cs` is the
  background watcher that keeps the active-zones list current and pushes
  UI updates via `Dispatcher.Invoke` so the scan doesn't block the window.
- **Reports menu** — a shared `ReportBuilder` renders findings as
  printable/exportable `DataTable`-backed reports: Active Zones, Zone
  History, Trend Regime, OANDA account trade summaries, and a
  G8 Currency Strength Index (computed from the cached Daily candles for
  the eight majors). `Windows/G8StrengthIndexWindow.xaml(.cs)` is the
  date-range picker for that report, and
  `Rendering/G8StrengthChartRenderer.cs` draws its strength chart
  directly onto a GDI+ bitmap rather than pulling in a charting library.
- **Shared backend** — the WPF app, the Angular SPA, and the REST API in
  this repo all read/write the same Postgres/SQLite data, so a zone found
  by the desktop scanner shows up in the web dashboard too.

## Notes
All files are taken as-is from the source project; comments are the
original developer/AI-assistant notes, left intact to show real working
style rather than a polished-for-demo rewrite. Config files, connection
strings, and API credentials were intentionally excluded.
