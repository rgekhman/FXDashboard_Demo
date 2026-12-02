// MainWindow.ZoneWatch.cs
//
// Click handler for the new "STEP 2 (C#, in-process): Run Zone Watch"
// menu item -- runs the ported ZoneWatchService.RunOnce against your
// existing candles-dir/DB, in-process, instead of launching the Python
// subprocess the way Step2_RunZoneWatch_Click does.
//
// Added ALONGSIDE the existing Step 2 button, not replacing it -- run
// both against the same DB and compare tblH4Zones/tblActiveZones output
// before trusting this over the Python version.
//
// Uses the SAME defaults Step 2's Python invocation uses
// (min_leg_pips=80, major_min_leg_pips=350, min_zone_width_pips=100,
// max_zone_width_pips=350) and the full majors+crosses pair universe.
// If you want the per-pair major_min_leg_pips values from the Leg Pips
// Estimate work applied here instead of the flat 350 default, that's a
// follow-up change to this handler, not something automatic yet.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Data.Sqlite;
using ForexZoneFinder.Src;

namespace ForexZoneFinder
{
    public partial class MainWindow
    {
        private async void Step2CSharp_RunZoneWatch_Click(object sender, RoutedEventArgs e)
        {
            if (!File.Exists(DbPath))
            {
                StatusTextBlock.Text = $"Database file not found: {DbPath}";
                return;
            }

            const string stepLabel = "STEP 2 (C#): Run Zone Watch (all pairs)";
            string dbPath = DbPath; // captured on the UI thread -- DbPath reads DbPathTextBox.Text,
                                     // which can't be touched from the Task.Run background thread below
            string candlesDir = Path.Combine(ProjectRoot, "data", "Candles", "csv");
            var pairs = ScanPairs.LoadAllPairs(dbPath); // tblPairs, falls back to the built-in list

            // Zone Watch can update zone status/actionability, which the
            // charts visually depend on -- clear so a stale chart isn't
            // shown next to freshly-updated grid data.
            ChartH4Image.Source = null;
            ChartM15Image.Source = null;

            ShowBusy(stepLabel);
            StatusTextBlock.Text = $"{stepLabel} running...";

            int hitCount = 0;
            string lastError = null;

            try
            {
                await Task.Run(() =>
                {
                    using var conn = new SqliteConnection($"Data Source={dbPath}");
                    conn.Open();
                    using (var pragma = conn.CreateCommand())
                    {
                        pragma.CommandText = "PRAGMA foreign_keys = ON";
                        pragma.ExecuteNonQuery();
                    }

                    var results = ZoneWatchService.RunOnce(
                        pairs, candlesDir,
                        minLegPips: 80.0,
                        majorMinLegPips: 350.0,
                        minZoneWidthPips: 100.0,
                        maxZoneWidthPips: 350.0,
                        conn: conn,
                        overrideTrend: null,
                        // Fired from the background thread -- marshal back
                        // to the UI thread before touching StatusTextBlock,
                        // same reasoning as RunCmdSequenceAsync's
                        // Dispatcher.Invoke calls elsewhere in this file.
                        log: msg => Dispatcher.Invoke(() => StatusTextBlock.Text = msg));

                    hitCount = results.Count;
                });
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
            }
            finally
            {
                HideBusy();
            }

            if (lastError != null)
            {
                StatusTextBlock.Text = $"{stepLabel} failed: {lastError}";
                return;
            }

            StatusTextBlock.Text = $"{stepLabel} finished — {hitCount} pair(s) had an active zone hit. Refreshing.";
            LoadAll();
        }
    }
}
