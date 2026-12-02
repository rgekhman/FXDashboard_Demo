using DashboardWebAPI.WebAPIData;
using DashboardWebAPI.WebAPIPipeline;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DashboardWebAPI.WebAPIControllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize] // any authenticated role -- Active Zones Now is the one
                // page Viewers can see, so its data endpoint must be
                // reachable by both Viewer and Editor.
    public class ActiveZonesController : ControllerBase
    {
        private readonly ForexDashboardContext _context;

        public ActiveZonesController(ForexDashboardContext context)
        {
            _context = context;
        }

        // GET: api/activezones
        // Returns what the WPF app's "Active Zones Now" grid shows: the
        // MERGED active zones -- latest scan per pair only, violated and
        // consumed zones dropped, overlapping zones combined per pair +
        // zone type -- plus active manual zones (tblManualZones) that
        // current price is inside. NOT the raw tblActiveZones rows (that
        // is why this used to return far more rows than WPF shows).
        [HttpGet]
        public async Task<ActionResult<IEnumerable<ActiveZoneDto>>> GetActiveZones()
        {
            var rows = await ActiveZonesMerging.GetMergedWithManualAsync(_context);
            return Ok(ToDtos(rows));
        }

        // GET: api/activezones/last-candle-time
        // Must be declared BEFORE {pair} or "last-candle-time" is treated as a pair.
        [HttpGet("last-candle-time")]
        public async Task<IActionResult> GetLastCandleTime()
        {
            var easternTime = await ZoneWatchService.GetLastCandleEasternTimeAsync(_context);
            return Ok(new { easternTime });
        }

        // GET: api/activezones/EUR_USD
        // Same as above, filtered to a single pair.
        [HttpGet("{pair}")]
        public async Task<ActionResult<IEnumerable<ActiveZoneDto>>> GetActiveZonesForPair(string pair)
        {
            var rows = await ActiveZonesMerging.GetMergedWithManualAsync(_context);
            var results = ToDtos(rows.Where(r => r.Pair == pair)).ToList();

            if (results.Count == 0)
                return NotFound($"No active zones found for pair '{pair}'.");

            return Ok(results);
        }

        // Viewers only ever see actionable zones -- Editors see everything
        // (they need full visibility for calibration/scan work). Enforced
        // HERE, server-side, not just hidden in the Angular UI -- a Viewer
        // calling this endpoint directly gets the same filtered result.
        private IEnumerable<ActiveZoneDto> ToDtos(IEnumerable<MergedActiveZoneRow> rows)
        {
            bool viewerOnly = User.IsInRole("Viewer");
            return rows
                .Where(r => !viewerOnly || r.Actionable == true)
                .Select(r => new ActiveZoneDto
                {
                    Pair = r.Pair,
                    ZoneType = r.ZoneType,
                    ZoneStatus = string.Join(", ", r.ZoneStatuses),
                    ZoneH4Start = r.H4ZoneStart,
                    ZoneH4End = r.H4ZoneEnd,
                    ZonesMerged = r.ZonesMerged,
                    ZoneIds = r.ZoneIds,
                    IsManual = r.IsManual,
                    ZoneStartDate = r.ZoneStartDate,
                    TouchTime = r.TouchTime,
                    ScanDateTime = r.ScanTime,
                    LivePrice = r.LivePrice,
                    IsActionable = r.Actionable,
                    ActionabilityReason = r.ActionabilityReason,
                    TrendDirection = JoinOrNull(r.Trends),
                    TrendH4 = JoinOrNull(r.H4Trends),
                    TrendM15 = JoinOrNull(r.M15Trends),
                    TrendM5 = JoinOrNull(r.M5Trends),
                    MiniZoneStatus = JoinOrNull(r.MiniZoneStatuses),
                    MiniZoneStartTime = r.MiniZoneStartTime,
                    MiniZoneTop = r.MiniZoneTop,
                    MiniZoneBottom = r.MiniZoneBottom,
                    EntryStatus = JoinOrNull(r.EntryStatuses),
                    EntryPrice = r.AvgEntry,
                    StopLossPrice = r.Sl,
                    TakeProfitPrice = r.Tp,
                    RiskPips = r.RiskPips,
                    RewardPips = r.RewardPips,
                });
        }

        private static string? JoinOrNull(List<string> values) =>
            values.Count == 0 ? null : string.Join(", ", values);
    }

    // Flattened, readable shape returned to the client -- one row per
    // MERGED active zone (see GetActiveZones), not per tblActiveZones row.
    // Trend/status fields are the distinct values across the merged
    // zones, comma-joined.
    public class ActiveZoneDto
    {
        public string Pair { get; set; } = string.Empty;
        public string ZoneType { get; set; } = string.Empty;
        public string ZoneStatus { get; set; } = string.Empty;
        public double ZoneH4Start { get; set; }
        public double ZoneH4End { get; set; }
        public int ZonesMerged { get; set; }
        public List<int> ZoneIds { get; set; } = new();
        public bool IsManual { get; set; }
        public DateTime ZoneStartDate { get; set; }
        public DateTime? TouchTime { get; set; }
        public DateTime ScanDateTime { get; set; }
        public double? LivePrice { get; set; }

        public bool? IsActionable { get; set; }
        public string? ActionabilityReason { get; set; }
        public string? TrendDirection { get; set; }
        public string? TrendH4 { get; set; }
        public string? TrendM15 { get; set; }
        public string? TrendM5 { get; set; }

        public string? MiniZoneStatus { get; set; }
        public DateTime? MiniZoneStartTime { get; set; }
        public double? MiniZoneTop { get; set; }
        public double? MiniZoneBottom { get; set; }

        public string? EntryStatus { get; set; }
        public double? EntryPrice { get; set; }
        public double? StopLossPrice { get; set; }
        public double? TakeProfitPrice { get; set; }
        public double? RiskPips { get; set; }
        public double? RewardPips { get; set; }
    }
}
