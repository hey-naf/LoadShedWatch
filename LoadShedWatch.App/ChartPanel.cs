using LoadShedWatch.Core;

namespace LoadShedWatch.App;

// Plain chart, no 3rd-party lib. Professional flat colors only.
public enum ChartMode { Bars, Line }

public sealed class ChartPanel : Panel
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public List<HourStat> Stats { get; set; } = [];
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public ChartMode Mode { get; set; } = ChartMode.Bars;
    // Exact local cut times (same filter as Stats) for the hover box. Set alongside Stats.
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public List<DateTime> EventTimes { get; set; } = [];
    private static readonly Color Navy = Color.FromArgb(0x1F, 0x3A, 0x5F);
    private static readonly Color Bar = Color.FromArgb(0x2F, 0x55, 0x97);
    private static readonly Color BarHigh = Color.FromArgb(0xB0, 0x3A, 0x2E);

    private const int PadL = 44, PadB = 26, PadT = 10, PadR = 10;
    private int _hover = -1;

    public ChartPanel()
    {
        DoubleBuffered = true;
        BackColor = Color.White;
        MouseMove += (s, e) =>
        {
            var bw = PlotBw();
            if (bw <= 0) return;
            var h = Math.Clamp((int)((e.X - PadL) / bw), 0, 23);
            if (h != _hover) { _hover = h; Invalidate(); }
        };
        MouseLeave += (s, e) => { _hover = -1; Invalidate(); };
    }

    private float PlotBw() => (Width - PadL - PadR) / 24f;

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.Clear(Color.White);
        if (Stats.Count == 0)
        {
            TextRenderer.DrawText(g, "Not enough data yet — leave the PC on, cuts will appear here.",
                Font, ClientRectangle, Color.Gray,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }
        var w = Width - PadL - PadR; var h = Height - PadT - PadB;
        if (w <= 0 || h <= 0) return;
        var max = Math.Max(0.05, Stats.Max(s => s.RatePerHour));
        var bw = w / 24.0;
        var grid = Color.FromArgb(0xE5, 0xE7, 0xEB);
        var txt = Color.FromArgb(0x6B, 0x72, 0x80);
        using var gridPen = new Pen(grid);
        using var txtBrush = new SolidBrush(txt);
        var sf = new StringFormat { Alignment = StringAlignment.Center };
        var sfR = new StringFormat { Alignment = StringAlignment.Far };
        // Light % gridlines behind bars.
        for (int gi = 0; gi <= 4; gi++)
        {
            var v = max * gi / 4;
            var y = PadT + h - (float)(gi / 4.0 * (h - 4));
            g.DrawLine(gridPen, PadL, y, Width - PadR, y);
            g.DrawString($"{v:P0}", Font, txtBrush, new RectangleF(0, y - 9, PadL - 4, 18), sfR);
        }
        var nowH = DateTime.Now.Hour;
        var pts = new PointF[24];
        for (int i = 0; i < 24; i++)
        {
            var s = Stats[i];
            var bh = (float)(s.RatePerHour / max * (h - 4));
            var x = (float)(PadL + i * bw + 3);
            var y = PadT + h - bh;
            pts[i] = new PointF(x + (float)(bw - 6) / 2, y);
            if (i == nowH)
                using (var hl = new SolidBrush(Color.FromArgb(0xEF, 0xF6, 0xFF)))
                    g.FillRectangle(hl, (float)(PadL + i * bw), PadT, (float)bw, h);
            if (Mode == ChartMode.Bars)
                using (var b = new SolidBrush(s.RatePerHour >= 0.35 ? BarHigh : Bar))
                {
                    if (bh > 2)
                        g.FillRectangle(b, x, y, (float)bw - 6, bh);
                    else
                        g.FillRectangle(new SolidBrush(Color.FromArgb(0xE5, 0xE7, 0xEB)), x, PadT + h - 3, (float)bw - 6, 3);
                }
            // Every 3h to avoid crowding; current hour always labeled.
            if (i % 3 == 0 || i == nowH)
                g.DrawString(Fmt.Hour(i), Font, txtBrush, x + (float)(bw - 6) / 2, PadT + h + 4, sf);
        }
        using var axis = new Pen(Color.FromArgb(0xCC, 0xCC, 0xCC));
        g.DrawLine(axis, PadL, PadT + h, Width - PadR, PadT + h);

        // Line mode: clean connected line + chunky dots, no bars.
        if (Mode == ChartMode.Line)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var linePen = new Pen(Navy, 3f);
            g.DrawCurve(linePen, pts, 0.4f);
            using var dotFill = new SolidBrush(Navy);
            foreach (var p in pts)
                g.FillEllipse(dotFill, p.X - 5, p.Y - 5, 10, 10);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
        }

        // Hover: dashed guide + detail box (hour, chance, cuts, hours watched).
        if (_hover is >= 0 and < 24)
        {
            var s = Stats[_hover];
            var cx = pts[_hover].X;
            using var dash = new Pen(Color.FromArgb(0x9C, 0xA3, 0xAF))
            {
                DashStyle = System.Drawing.Drawing2D.DashStyle.Dash,
            };
            g.DrawLine(dash, cx, PadT, cx, PadT + h);
            using var bigDot = new SolidBrush(Navy);
            g.FillEllipse(bigDot, cx - 5, pts[_hover].Y - 5, 10, 10);

            var title = $"{Fmt.HourRange(s.Hour)}  •  {s.RatePerHour:P0}";
            var sub = $"{s.Events} cut{(s.Events == 1 ? "" : "s")}  •  {s.ObservedHours:F1} hrs watched";
            // Exact times behind this bucket (hours aggregate all days, so dates join when mixed).
            var times = EventTimes.Where(t => t.Hour == s.Hour).OrderBy(t => t).ToList();
            string? third = null;
            if (times.Count > 0)
            {
                var multiDay = times.Select(t => t.Date).Distinct().Count() > 1;
                var shown = times.Take(3).Select(t => multiDay ? t.ToString("M/d h:mm tt") : Fmt.ShortTime(t));
                third = "at " + string.Join(", ", shown) + (times.Count > 3 ? $" +{times.Count - 3} more" : "");
            }
            using var titleFont = new Font(Font, FontStyle.Bold);
            var lines = third == null ? new[] { title, sub } : new[] { title, sub, third };
            var fonts = third == null
                ? new Font[] { titleFont, Font }
                : new Font[] { titleFont, Font, Font };
            var tw = lines.Select((l, i) => TextRenderer.MeasureText(l, fonts[i]).Width).Max() + 20;
            var th = 12 + 20 * lines.Length;
            var bx = Math.Clamp(cx + 14, PadL, Width - PadR - tw);
            var by = Math.Clamp(pts[_hover].Y - th - 10, PadT, PadT + h - th);
            using var boxFill = new SolidBrush(Color.White);
            using var boxEdge = new Pen(Navy);
            g.FillRectangle(boxFill, bx, by, tw, th);
            g.DrawRectangle(boxEdge, bx, by, tw, th);
            for (var li = 0; li < lines.Length; li++)
                TextRenderer.DrawText(g, lines[li], fonts[li],
                    new Rectangle((int)bx + 10, (int)by + 6 + li * 20, tw - 20, 20),
                    li == 0 ? Navy : Color.FromArgb(0x55, 0x55, 0x55),
                    TextFormatFlags.Left | TextFormatFlags.SingleLine);
        }
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
    }
}
