// G8StrengthChartRenderer.cs: GDI+ line-chart renderer for the G8
// Currency Strength Index report (MainWindow.G8StrengthIndexReport.cs).
// Same "draw straight onto a Bitmap, no external charting library"
// approach as ChartRenderer.cs/RsiChartRenderer.cs, styled dark to match
// this app's other chart windows (and the mockup this report was asked
// to look like): black background, one line per currency, colored
// tickers at the right edge of each line instead of a separate legend
// box, and a dashed baseline at the index's own 100 starting point.
//
// Deliberately its own file rather than folded into RsiChartRenderer,
// a different shape (N comparable series sharing one scale, no
// candles/RSI panel split) that doesn't fit that renderer's layout.

using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;

namespace ForexZoneFinder.Rendering
{
    // Bundles one computed G8 Currency Strength Index result (dates,
    // the per-currency index values, the table/chart built from them,
    // and the legend text describing the run) so MainWindow's loader and
    // G8StrengthChartWindow's own Refresh button can share one shape:
    // the window hangs onto this type's reload Func and swaps all of it
    // in at once rather than updating the table, chart and legend as
    // three separate steps that could end up out of sync with each other.
    public sealed class G8StrengthReportData
    {
        public List<DateTime> Dates { get; init; }
        public Dictionary<string, double[]> Index { get; init; }
        public DataTable Table { get; init; }
        public Bitmap Chart { get; init; }
        public string Legend { get; init; }
    }

    public static class G8StrengthChartRenderer
    {
        // One fixed color + dash style per currency, in the same order
        // MainWindow.G8StrengthIndexReport.cs's G8StrengthCurrencyOrder
        // lists them, picked for contrast against black and against
        // each other, dash style varying too so two series are still
        // tellable apart without relying on color alone.
        private static readonly (string Ccy, string Hex, float[] Dash)[] Series =
        {
            ("USD", "#E0B84A", null),
            ("EUR", "#7E8CE0", new float[] { 5, 3 }),
            ("GBP", "#E08A5E", new float[] { 1, 3 }),
            ("JPY", "#6FCBB5", new float[] { 8, 4 }),
            ("AUD", "#B79BE0", new float[] { 6, 3, 1, 3 }),
            ("CAD", "#D9B06A", new float[] { 1, 4 }),
            ("CHF", "#7EC3D6", new float[] { 10, 3, 2, 3 }),
            ("NZD", "#D99A52", new float[] { 3, 2 }),
        };

        public static Bitmap Render(IReadOnlyList<DateTime> dates, IReadOnlyDictionary<string, double[]> index,
            string title, int width = 1400, int height = 760)
        {
            var bmp = new Bitmap(width, height);
            var g = Graphics.FromImage(bmp);
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.Clear(Color.Black);

                const int marginTop = 56;
                const int marginBottom = 70;
                const int marginLeft = 60;
                const int marginRight = 70; // room for the end-of-line currency tickers
                var plot = new RectangleF(marginLeft, marginTop, width - marginLeft - marginRight, height - marginTop - marginBottom);

                using (var titleFont = new Font("Segoe UI", 14, FontStyle.Bold))
                using (var titleBrush = new SolidBrush(Color.FromArgb(0xEC, 0xEA, 0xE3)))
                    g.DrawString(title, titleFont, titleBrush, marginLeft, 16);

                if (dates.Count < 2)
                {
                    using var font = new Font("Segoe UI", 14);
                    using var brush = new SolidBrush(Color.White);
                    var msg = "Not enough overlapping daily data to draw a chart.";
                    var size = g.MeasureString(msg, font);
                    g.DrawString(msg, font, brush, width / 2f - size.Width / 2f, height / 2f - size.Height / 2f);
                    return bmp;
                }

                double minVal = index.Values.SelectMany(v => v).Min();
                double maxVal = index.Values.SelectMany(v => v).Max();
                // A little headroom so a line sitting exactly at the min/max
                // doesn't get clipped against the plot's own edge, and so
                // 100 (every series' own start) is never flush against an
                // edge either.
                double pad = Math.Max((maxVal - minVal) * 0.08, 0.02);
                minVal -= pad;
                maxVal += pad;
                if (maxVal - minVal < 1e-9) maxVal = minVal + 1.0;

                int n = dates.Count;
                float XAt(int i) => plot.Left + (float)i / (n - 1) * plot.Width;
                float YAt(double v) => plot.Bottom - (float)((v - minVal) / (maxVal - minVal)) * plot.Height;

                // Horizontal gridlines + value labels, 5 bands.
                using (var gridPen = new Pen(Color.FromArgb(0x26, 0x26, 0x28), 1))
                using (var axisFont = new Font("Segoe UI", 9))
                using (var axisBrush = new SolidBrush(Color.FromArgb(0x6B, 0x69, 0x63)))
                {
                    for (int i = 0; i <= 5; i++)
                    {
                        double v = minVal + (maxVal - minVal) * i / 5.0;
                        float y = YAt(v);
                        g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
                        g.DrawString(v.ToString("F2", CultureInfo.InvariantCulture), axisFont, axisBrush, plot.Left - 50, y - 7);
                    }
                }

                // Dashed baseline at 100, every series' own start, same
                // "baseline 100" annotation the original reference chart
                // had, since it's the one horizontal level that's
                // meaningful across every currency on this chart.
                if (100.0 >= minVal && 100.0 <= maxVal)
                {
                    using var basePen = new Pen(Color.FromArgb(0x5A, 0x5A, 0x5E), 1) { DashStyle = DashStyle.Dash };
                    float by = YAt(100.0);
                    g.DrawLine(basePen, plot.Left, by, plot.Right, by);
                    using var baseFont = new Font("Segoe UI", 9, FontStyle.Italic);
                    using var baseBrush = new SolidBrush(Color.FromArgb(0x8A, 0x88, 0x82));
                    g.DrawString("baseline 100", baseFont, baseBrush, plot.Left + 6, by - 16);
                }

                // X-axis date ticks, evenly spaced, rotated the same way
                // RsiChartRenderer's own date axis is, same visual
                // convention across every chart window in this app.
                // Bar-time format switches to include the hour whenever
                // more than one bar shares a calendar day (H4), a
                // date-only label would otherwise repeat several times
                // in a row and tell the viewer nothing.
                bool intradayBars = dates.Select(d => d.Date).Distinct().Count() < n;
                string tickFormat = intradayBars ? "MM-dd HH:mm" : "MM-dd";
                using (var tickPen = new Pen(Color.FromArgb(0x3A, 0x3A, 0x3D), 1))
                using (var axisFont = new Font("Segoe UI", 8))
                using (var axisBrush = new SolidBrush(Color.FromArgb(0x9A, 0x98, 0x8F)))
                {
                    int tickCount = Math.Min(n, 10);
                    for (int t = 0; t < tickCount; t++)
                    {
                        int idx = tickCount == 1 ? 0 : (int)((long)t * (n - 1) / (tickCount - 1));
                        float tx = XAt(idx);
                        g.DrawLine(tickPen, tx, plot.Bottom, tx, plot.Bottom + 4);

                        string label = dates[idx].ToString(tickFormat, CultureInfo.InvariantCulture);
                        var state = g.Save();
                        g.TranslateTransform(tx, plot.Bottom + 6);
                        g.DrawString(label, axisFont, axisBrush, intradayBars ? -22 : -10, 0);
                        g.Restore(state);
                    }
                }

                // The lines themselves, then the end-of-line tickers;
                // tickers drawn in a second pass, after every line, so no
                // line can be drawn on top of another series' label.
                var endLabels = new List<(string Ccy, Color Color, float Y)>();
                foreach (var (ccy, hex, dash) in Series)
                {
                    if (!index.TryGetValue(ccy, out var values)) continue;
                    var color = ColorTranslator.FromHtml(hex);
                    using (var pen = new Pen(color, 2f))
                    {
                        if (dash != null) { pen.DashStyle = DashStyle.Custom; pen.DashPattern = dash; }
                        PointF? prev = null;
                        for (int i = 0; i < n; i++)
                        {
                            var cur = new PointF(XAt(i), YAt(values[i]));
                            if (prev.HasValue) g.DrawLine(pen, prev.Value, cur);
                            prev = cur;
                        }
                    }
                    endLabels.Add((ccy, color, YAt(values[n - 1])));
                }

                // De-collide end labels top-to-bottom, same "push the next
                // one down if it's too close to the last" approach as the
                // HTML version of this chart, otherwise currencies that
                // end up nearly equal (e.g. CAD/NZD) print on top of each
                // other.
                endLabels.Sort((a, b) => a.Y.CompareTo(b.Y));
                const float minGap = 15f;
                for (int i = 1; i < endLabels.Count; i++)
                {
                    if (endLabels[i].Y - endLabels[i - 1].Y < minGap)
                        endLabels[i] = (endLabels[i].Ccy, endLabels[i].Color, endLabels[i - 1].Y + minGap);
                }
                if (endLabels.Count > 0 && endLabels[^1].Y > plot.Bottom)
                {
                    float overflow = endLabels[^1].Y - plot.Bottom;
                    for (int i = 0; i < endLabels.Count; i++)
                        endLabels[i] = (endLabels[i].Ccy, endLabels[i].Color, endLabels[i].Y - overflow);
                }
                using (var labelFont = new Font("Segoe UI", 9, FontStyle.Bold))
                {
                    foreach (var (ccy, color, y) in endLabels)
                    using (var brush = new SolidBrush(color))
                        g.DrawString(ccy, labelFont, brush, plot.Right + 6, y - 7);
                }

                return bmp;
            }
            finally
            {
                g.Dispose();
            }
        }
    }
}
