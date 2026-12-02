// CandleSyncService.cs -- pulls new candles (D, H4, M15, M5) for every pair in
// tblPairs from OANDA and upserts them into tblCandles. Incremental: only
// candles newer than each series' latest stored bar are requested.
//
// Credentials: the first engine (registry order) with a readable OandaConfig
// row. Candle data is market data, so either account's key works. The key is
// decrypted only for the duration of a sync.

using DashboardWebAPI.WebAPIData;
using DashboardWebAPI.WebAPIPipeline;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace DashboardWebAPI.WebAPIServices
{
    public sealed class CandleSyncResult
    {
        public string? CredentialSource { get; set; }
        public int PairsProcessed { get; set; }
        public int CandlesWritten { get; set; }
        public Dictionary<string, int> ByGranularity { get; set; } = new();
        public List<string> Errors { get; set; } = new();
        public double Seconds { get; set; }
    }

    public sealed class CandleSyncService
    {
        // granularity -> candles to fetch when a series is empty (max 5000).
        private static readonly (string Gran, int Initial)[] Timeframes =
            { ("D", 2000), ("H4", 4000), ("M15", 5000), ("M5", 5000) };

        private const int MaxParallel = 4;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly EngineRegistry _engines;
        private readonly OandaConfigStore _store;
        private readonly ILogger<CandleSyncService> _logger;
        private readonly SemaphoreSlim _gate = new(1, 1); // one sync at a time (timer vs. scan vs. manual)

        public CandleSyncService(IServiceScopeFactory scopeFactory, EngineRegistry engines,
            OandaConfigStore store, ILogger<CandleSyncService> logger)
        {
            _scopeFactory = scopeFactory; _engines = engines; _store = store; _logger = logger;
        }

        public async Task<CandleSyncResult> SyncAsync(Action<string>? log, CancellationToken ct)
        {
            await _gate.WaitAsync(ct);
            var started = DateTime.UtcNow;
            var result = new CandleSyncResult();
            void Log(string m) { _logger.LogInformation("CandleSync: {Message}", m); log?.Invoke(m); }

            try
            {
                OandaCredentials? creds = null;
                foreach (var e in _engines.All)
                {
                    try
                    {
                        creds = await _store.GetCredentialsAsync(e, ct);
                        if (creds != null) { result.CredentialSource = e.DisplayName; break; }
                    }
                    catch (Exception ex) { Log($"{e.DisplayName}: credentials unusable ({ex.Message})"); }
                }
                if (creds == null)
                {
                    result.Errors.Add("No OANDA credentials available (OandaConfig empty or undecryptable).");
                    Log(result.Errors[0]);
                    return result;
                }

                List<(int Id, string Symbol)> pairs;
                Dictionary<(int, string), DateTime> lastByKey;
                using (var scope = _scopeFactory.CreateScope())
                {
                    var ctx = scope.ServiceProvider.GetRequiredService<ForexDashboardContext>();
                    // Only the pairs the scan actually uses (the same 28-pair universe).
                    // tblPairs can hold extra/invalid symbols (e.g. JPY_USD) that
                    // OANDA rejects with a 400.
                    var scanSymbols = ScanPairs.PairUniverses["all"].ToHashSet(StringComparer.Ordinal);
                    pairs = (await ctx.TblPairs.AsNoTracking().OrderBy(p => p.Symbol)
                        .Select(p => new { p.PairId, p.Symbol }).ToListAsync(ct))
                        .Where(p => scanSymbols.Contains(p.Symbol))
                        .Select(p => (p.PairId, p.Symbol)).ToList();
                    lastByKey = (await ctx.TblCandles.AsNoTracking()
                        .GroupBy(c => new { c.PairId, c.Granularity })
                        .Select(g => new { g.Key.PairId, g.Key.Granularity, Last = g.Max(c => c.Time) })
                        .ToListAsync(ct))
                        .ToDictionary(r => (r.PairId, r.Granularity), r => r.Last);
                }

                Log($"Syncing candles for {pairs.Count} pairs using {result.CredentialSource} ({creds.Environment})...");
                using var http = OandaCandleFetcher.CreateClient(creds);
                var limiter = new SemaphoreSlim(MaxParallel);
                var byGran = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();
                var errors = new System.Collections.Concurrent.ConcurrentBag<string>();
                int written = 0;

                var tasks = pairs.SelectMany(p => Timeframes.Select(tf => (p, tf))).Select(async item =>
                {
                    await limiter.WaitAsync(ct);
                    try
                    {
                        var (p, tf) = item;
                        DateTime? last = lastByKey.TryGetValue((p.Id, tf.Gran), out var l) ? l : null;
                        var candles = await OandaCandleFetcher.FetchSinceAsync(http, p.Symbol, tf.Gran, last, tf.Initial, ct);
                        if (candles.Count == 0) return;
                        await UpsertAsync(p.Id, tf.Gran, candles, ct);
                        Interlocked.Add(ref written, candles.Count);
                        byGran.AddOrUpdate(tf.Gran, candles.Count, (_, v) => v + candles.Count);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { errors.Add($"{item.p.Symbol} {item.tf.Gran}: {ex.Message}"); }
                    finally { limiter.Release(); }
                }).ToList();
                await Task.WhenAll(tasks);

                result.PairsProcessed = pairs.Count;
                result.CandlesWritten = written;
                result.ByGranularity = byGran.ToDictionary(k => k.Key, k => k.Value);
                result.Errors.AddRange(errors.Take(20));
                if (errors.Count > 20) result.Errors.Add($"...and {errors.Count - 20} more errors");

                Log($"Candle sync done: {written} new candles ("
                    + string.Join(", ", result.ByGranularity.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}"))
                    + $"), {errors.Count} error(s).");
                foreach (var e in result.Errors) Log("  " + e);
                return result;
            }
            finally
            {
                result.Seconds = Math.Round((DateTime.UtcNow - started).TotalSeconds, 1);
                _gate.Release();
            }
        }

        private async Task UpsertAsync(int pairId, string gran, List<FetchedCandle> candles, CancellationToken ct)
        {
            using var scope = _scopeFactory.CreateScope();
            var ctx = scope.ServiceProvider.GetRequiredService<ForexDashboardContext>();
            var conn = (NpgsqlConnection)ctx.Database.GetDbConnection();
            if (conn.State != System.Data.ConnectionState.Open) await conn.OpenAsync(ct);

            const string sql = @"
INSERT INTO ""tblCandles"" (""PairID"", ""Granularity"", ""Time"", ""Open"", ""High"", ""Low"", ""Close"", ""Volume"")
SELECT @p::int, @g::text, x.t, x.o, x.h, x.l, x.c, x.v
FROM unnest(@t, @o, @h, @l, @c, @v) AS x(t, o, h, l, c, v)
ON CONFLICT (""PairID"", ""Granularity"", ""Time"") DO UPDATE SET
    ""Open"" = EXCLUDED.""Open"", ""High"" = EXCLUDED.""High"", ""Low"" = EXCLUDED.""Low"",
    ""Close"" = EXCLUDED.""Close"", ""Volume"" = EXCLUDED.""Volume"";";

            await using var cmd = new NpgsqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("p", pairId);
            cmd.Parameters.AddWithValue("g", gran);
            cmd.Parameters.Add(new NpgsqlParameter("t", NpgsqlDbType.Array | NpgsqlDbType.Timestamp) { Value = candles.Select(c => c.Time).ToArray() });
            cmd.Parameters.Add(new NpgsqlParameter("o", NpgsqlDbType.Array | NpgsqlDbType.Double) { Value = candles.Select(c => c.Open).ToArray() });
            cmd.Parameters.Add(new NpgsqlParameter("h", NpgsqlDbType.Array | NpgsqlDbType.Double) { Value = candles.Select(c => c.High).ToArray() });
            cmd.Parameters.Add(new NpgsqlParameter("l", NpgsqlDbType.Array | NpgsqlDbType.Double) { Value = candles.Select(c => c.Low).ToArray() });
            cmd.Parameters.Add(new NpgsqlParameter("c", NpgsqlDbType.Array | NpgsqlDbType.Double) { Value = candles.Select(c => c.Close).ToArray() });
            cmd.Parameters.Add(new NpgsqlParameter("v", NpgsqlDbType.Array | NpgsqlDbType.Double) { Value = candles.Select(c => c.Volume).ToArray() });
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    // Keeps tblCandles fresh on a timer, independent of scans.
    // appsettings: "CandleSync": { "Enabled": "true", "IntervalMinutes": "15" }
    public sealed class CandleSyncHostedService : BackgroundService
    {
        private readonly CandleSyncService _sync;
        private readonly IConfiguration _config;
        private readonly ILogger<CandleSyncHostedService> _logger;

        public CandleSyncHostedService(CandleSyncService sync, IConfiguration config, ILogger<CandleSyncHostedService> logger)
        { _sync = sync; _config = config; _logger = logger; }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!bool.TryParse(_config["CandleSync:Enabled"], out var enabled)) enabled = true;
            if (!enabled) { _logger.LogInformation("CandleSync timer disabled."); return; }
            int minutes = int.TryParse(_config["CandleSync:IntervalMinutes"], out var m) && m > 0 ? m : 15;

            try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); } catch (OperationCanceledException) { return; }
            while (!stoppingToken.IsCancellationRequested)
            {
                try { await _sync.SyncAsync(null, stoppingToken); }
                catch (OperationCanceledException) { break; }
                catch (Exception ex) { _logger.LogError(ex, "Scheduled candle sync failed."); }
                try { await Task.Delay(TimeSpan.FromMinutes(minutes), stoppingToken); } catch (OperationCanceledException) { break; }
            }
        }
    }
}
