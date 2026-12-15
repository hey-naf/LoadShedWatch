using System.Diagnostics;
using System.Media;
using System.Text;
using LoadShedWatch.Core;

namespace LoadShedWatch.App;

public sealed class MainForm : Form
{
    private static readonly Color Navy = Color.FromArgb(0x1F, 0x3A, 0x5F);
    private static readonly Color Bg = Color.FromArgb(0xF3, 0xF3, 0xF3);
    private static readonly Color CardBorder = Color.FromArgb(0xE5, 0xE7, 0xEB);
    private static readonly Color Subtext = Color.FromArgb(0x6B, 0x72, 0x80);

    private readonly Storage _db = new();
    private readonly NotifyIcon _tray = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 60_000 };
    private readonly HashSet<string> _warned = [];
    private readonly ComboBox _filter = new();
    private readonly Label _risk = new(), _next = new(), _counts = new();
    private readonly Label _riskCap = new(), _histInfo = new();
    private readonly ToolStripStatusLabel _dbLabel = new();
    private bool _hideHintShown;
    private readonly ChartPanel _chart = new() { Dock = DockStyle.Fill };
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
        AllowUserToDeleteRows = false, RowHeadersVisible = false,
        BackgroundColor = Color.White, BorderStyle = BorderStyle.None,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
        GridColor = CardBorder, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        ShowCellToolTips = false, // cells size to content; stray floating timestamps help nobody
    };

    public MainForm()
    {
        Text = "LoadShedWatch";
        Size = new Size(920, 640);
        MinimumSize = new Size(800, 560);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Bg;
        Font = new Font("Segoe UI", 9);

        try { _db.EnsureDb(); } catch { /* service owns schema; reads retry on next tick */ }

        // ---- Header (white, Win11 Settings style). Fixed positions: no FlowLayout clipping. ----
        var head = new Panel { Dock = DockStyle.Top, Height = 76, BackColor = Color.White };
        var tools = new Panel { Dock = DockStyle.Right, Width = 330, BackColor = Color.White };
        var btnRefresh = new Button
        {
            Text = "Refresh", FlatStyle = FlatStyle.Flat, BackColor = Navy, ForeColor = Color.White,
            Size = new Size(96, 32), Location = new Point(224, 22), Cursor = Cursors.Hand, Anchor = AnchorStyles.Top | AnchorStyles.Right,
        };
        btnRefresh.FlatAppearance.BorderSize = 0;
        btnRefresh.Click += (s, e) => RefreshAll();
        _filter.DropDownStyle = ComboBoxStyle.DropDownList;
        _filter.Location = new Point(10, 23);
        _filter.Width = 204;
        _filter.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _filter.Items.AddRange(["All outages", "Long cuts (~1 hr)", "Short blips (2-10 min)"]);
        _filter.SelectedIndex = 0;
        _filter.SelectedIndexChanged += (s, e) => RefreshAll();
        tools.Controls.AddRange([_filter, btnRefresh]);
        var titleBox = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(20, 10, 0, 8) };
        titleBox.Controls.Add(new Label
        {
            Text = "Power-cut forecast  •  1-min heartbeat", Dock = DockStyle.Fill, BackColor = Color.White,
            Font = new Font("Segoe UI", 9), ForeColor = Subtext, TextAlign = ContentAlignment.TopLeft,
        });
        titleBox.Controls.Add(new Label
        {
            Text = "LoadShedWatch", Dock = DockStyle.Top, Height = 28, BackColor = Color.White,
            Font = new Font("Segoe UI Semibold", 14), ForeColor = Color.Black, TextAlign = ContentAlignment.BottomLeft,
        });
        head.Controls.Add(titleBox);
        head.Controls.Add(tools);
        head.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = CardBorder });

        // ---- Tabs (Fill first, header second so tab strip stays visible) ----
        var tabs = new TabControl { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9) };
        var pgDash = new TabPage("Dashboard") { BackColor = Bg, Padding = new Padding(12) };
        var pgHist = new TabPage("History") { BackColor = Bg, Padding = new Padding(12) };
        tabs.TabPages.AddRange([pgDash, pgHist]);
        Controls.Add(tabs);
        Controls.Add(head);

        // Status bar: answers "where is my data?" without asking anyone.
        var status = new StatusStrip { BackColor = Color.White, SizingGrip = false };
        _dbLabel.ForeColor = Subtext;
        _dbLabel.Spring = true;
        _dbLabel.TextAlign = ContentAlignment.MiddleLeft;
        status.Items.Add(_dbLabel);
        Controls.Add(status);

        // ---- Dashboard: status cards on top, chart fills the rest ----
        var dash = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Bg,
        };
        dash.RowStyles.Add(new RowStyle(SizeType.Absolute, 118));
        dash.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        pgDash.Controls.Add(dash);

        var statusRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = Bg,
        };
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
        statusRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));

        var cardRisk = MakeCard();
        cardRisk.Controls.Add(MakeValue(_risk, new Font("Segoe UI", 16, FontStyle.Bold)));
        cardRisk.Controls.Add(MakeCaption(_riskCap, "CURRENT RISK"));
        var cardNext = MakeCard();
        cardNext.Controls.Add(MakeValue(_next, new Font("Segoe UI", 11, FontStyle.Bold)));
        cardNext.Controls.Add(MakeCaption("NEXT WATCH"));
        var cardTotals = MakeCard();
        cardTotals.Controls.Add(MakeValue(_counts, new Font("Segoe UI", 11, FontStyle.Bold)));
        cardTotals.Controls.Add(MakeCaption("RECORDED"));
        // NOTE: value added before caption so caption docks on top.
        statusRow.Controls.Add(cardRisk, 0, 0);
        statusRow.Controls.Add(cardNext, 1, 0);
        statusRow.Controls.Add(cardTotals, 2, 0);
        dash.Controls.Add(statusRow, 0, 0);

        var chartCard = MakeCard();
        chartCard.Padding = new Padding(16, 12, 16, 12);
        var chartTitle = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = Color.White };
        chartTitle.Controls.Add(new Label
        {
            Text = "Only counts hours this PC was actually on. Needs a few days of data.",
            Dock = DockStyle.Fill, ForeColor = Subtext, Font = new Font("Segoe UI", 9),
            TextAlign = ContentAlignment.TopLeft,
        });
        chartTitle.Controls.Add(new Label
        {
            Text = "Chance of cut per hour", Dock = DockStyle.Top, Height = 22,
            Font = new Font("Segoe UI Semibold", 11), ForeColor = Color.Black,
            TextAlign = ContentAlignment.BottomLeft,
        });
        var viewPicker = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Right, Width = 110,
            Margin = new Padding(0, 10, 0, 0),
        };
        viewPicker.Items.AddRange(["Bars", "Line"]);
        viewPicker.SelectedIndex = 0;
        viewPicker.SelectedIndexChanged += (s, e) =>
        {
            _chart.Mode = viewPicker.SelectedIndex == 1 ? ChartMode.Line : ChartMode.Bars;
            _chart.Invalidate();
        };
        chartTitle.Controls.Add(viewPicker);
        chartCard.Controls.Add(_chart);
        chartCard.Controls.Add(chartTitle);
        dash.Controls.Add(chartCard, 0, 1);

        // ---- History: toolbar + styled grid ----
        var histCard = MakeCard();
        histCard.Padding = new Padding(16, 12, 16, 12);
        var histBar = new Panel { Dock = DockStyle.Top, Height = 32, BackColor = Color.White };
        _histInfo.Dock = DockStyle.Fill;
        _histInfo.ForeColor = Subtext;
        _histInfo.TextAlign = ContentAlignment.MiddleLeft;
        var btnExport = new Button
        {
            Text = "Export CSV", Dock = DockStyle.Right, Width = 110, Height = 28,
            FlatStyle = FlatStyle.Flat, BackColor = Navy, ForeColor = Color.White, Cursor = Cursors.Hand,
        };
        btnExport.FlatAppearance.BorderSize = 0;
        btnExport.Click += (s, e) => ExportCsv();
        var btnManual = new Button
        {
            Text = "Add…", Dock = DockStyle.Right, Width = 80, Height = 28,
            FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = Navy, Cursor = Cursors.Hand,
        };
        btnManual.Click += (s, e) =>
        {
            try
            {
                using var f = new ManualEntryForm(_db);
                if (f.ShowDialog(this) == DialogResult.OK) RefreshAll();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Couldn't open manual entry: {ex.Message}", "LoadShedWatch",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };
        histBar.Controls.Add(_histInfo);
        histBar.Controls.Add(btnExport);
        histBar.Controls.Add(btnManual);
        var btnDelete = new Button
        {
            Text = "Delete", Dock = DockStyle.Right, Width = 80, Height = 28,
            FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = Color.FromArgb(0xB0, 0x3A, 0x2E),
            Cursor = Cursors.Hand,
        };
        btnDelete.Click += (s, e) => DeleteSelected();
        histBar.Controls.Add(btnDelete);
        histBar.Controls.Add(new Label
        {
            Text = "Outage history", Dock = DockStyle.Top, Height = 0, Visible = false,
        });
        StyleGrid();
        histCard.Controls.Add(_grid);
        histCard.Controls.Add(histBar);
        var histTitle = new Label
        {
            Text = "Outage history", Dock = DockStyle.Top, Height = 26, BackColor = Bg,
            Font = new Font("Segoe UI Semibold", 11), Padding = new Padding(4, 0, 0, 0),
        };
        pgHist.Controls.Add(histCard);
        pgHist.Controls.Add(histTitle);

        // Tray: lives near the clock. Click = open, right-click = menu.
        // Tray + window share the exe's lightning icon (no separate resource plumbing).
        var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Shield;
        Icon = icon;
        _tray.Icon = icon;
        _tray.Text = "LoadShedWatch";
        _tray.Visible = true;
        _tray.BalloonTipTitle = "LoadShedWatch still running";
        _tray.BalloonTipText = "Closed to the tray near the clock — double-click the shield to reopen.";
        _tray.DoubleClick += (s, e) => ShowWindow();
        _tray.ContextMenuStrip = new ContextMenuStrip();
        _tray.ContextMenuStrip.Items.Add("Open", null, (s, e) => ShowWindow());
        _tray.ContextMenuStrip.Items.Add("Exit", null, (s, e) => { _tray.Visible = false; Application.Exit(); });

        _timer.Tick += (s, e) => { RefreshAll(); CheckAlert(); };
        Shown += (s, e) => { RefreshAll(); _timer.Start(); };
        FormClosing += (s, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                // ponytail: one balloon only; the tray icon is generic so users miss it.
                if (!_hideHintShown) { _hideHintShown = true; _tray.ShowBalloonTip(4000); }
            }
        };
    }

    private static Panel MakeCard()
    {
        var p = new Panel
        {
            Dock = DockStyle.Fill, BackColor = Color.White,
            Padding = new Padding(14, 10, 14, 10), Margin = new Padding(6),
        };
        p.Paint += (s, e) =>
        {
            using var pen = new Pen(CardBorder);
            e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
        };
        return p;
    }

    private static Label MakeCaption(string text) => new()
    {
        Text = text, Dock = DockStyle.Top, Height = 20, BackColor = Color.White,
        Font = new Font("Segoe UI", 8, FontStyle.Bold), ForeColor = Subtext,
        TextAlign = ContentAlignment.BottomLeft, AutoSize = false,
    };

    private static Label MakeCaption(Label l, string text)
    {
        l.Text = text; l.Dock = DockStyle.Top; l.Height = 20; l.BackColor = Color.White;
        l.Font = new Font("Segoe UI", 8, FontStyle.Bold); l.ForeColor = Subtext;
        l.TextAlign = ContentAlignment.BottomLeft; l.AutoSize = false;
        return l;
    }

    private static Label MakeValue(Label l, Font f)
    {
        l.Dock = DockStyle.Fill; l.BackColor = Color.White; l.Font = f;
        l.ForeColor = Color.Black; l.TextAlign = ContentAlignment.TopLeft;
        l.AutoSize = false;
        return l;
    }

    private void StyleGrid()
    {
        _grid.EnableHeadersVisualStyles = false;
        _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(0xF9, 0xFA, 0xFB);
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.Black;
        _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9, FontStyle.Bold);
        _grid.ColumnHeadersHeight = 32;
        _grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        _grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(0xF9, 0xFA, 0xFB);
        _grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(0xDB, 0xEA, 0xFE);
        _grid.DefaultCellStyle.SelectionForeColor = Color.Black;
        _grid.RowTemplate.Height = 28;
    }

    private string? KindFilter() => _filter.SelectedIndex switch
    {
        1 => OutageKinds.Long,
        2 => OutageKinds.Short,
        _ => null,
    };

    private void RefreshAll()
    {
        try
        {
            var kind = KindFilter();
            var stats = Analyzer.BuildHourStats(_db, kind);
            _chart.Stats = stats;
            _chart.Invalidate();

            var events = _db.ListEvents(500);
            var f = kind == null ? events : events.Where(x => x.OutageKind == kind).ToList();
            _chart.EventTimes = f.Select(x => x.EstLossUtc.ToLocalTime()).ToList();
            var longs = events.Count(x => x.OutageKind == OutageKinds.Long);
            var shorts = events.Count(x => x.OutageKind == OutageKinds.Short);
            _counts.Text = $"{events.Count} total  •  {longs} long  •  {shorts} short";
            _histInfo.Text = $"{f.Count} shown  •  {longs} long cuts  •  {shorts} short blips";

            var nowH = DateTime.Now.Hour;
            var cur = stats[nowH];
            _riskCap.Text = $"CURRENT RISK  •  {Fmt.Hour(nowH)}";
            _risk.Text = $"{Analyzer.Level(cur.RatePerHour)}  •  {cur.RatePerHour:P0}";
            _risk.ForeColor = cur.RatePerHour >= 0.35 ? Color.FromArgb(0xB0, 0x3A, 0x2E)
                : cur.RatePerHour >= 0.15 ? Color.FromArgb(0x7D, 0x66, 0x00) : Color.FromArgb(0x1E, 0x7E, 0x34);

            var next = Analyzer.FindNextAlert(_db, kind);
            _next.Text = next == null
                ? "No high-risk hour left today."
                : $"{Fmt.Hour(next.Hour)}  •  {next.Probability:P0} ({next.Confidence})";

            _grid.DataSource = f.Select(x => new
            {
                Id = x.Id,
                Time = Fmt.Time(x.EstLossUtc.ToLocalTime()),
                Off_minutes = Math.Round(x.GapMinutes, 0),
                Type = x.OutageKind,
                Confidence = x.Confidence,
            }).ToList();
            var idCol = _grid.Columns["Id"];
            if (idCol != null) idCol.Visible = false;

            try
            {
                var bk = Path.Combine(Path.GetDirectoryName(_db.DbPath)!, "backups");
                var n = Directory.Exists(bk) ? Directory.GetFiles(bk, "*.db").Length : 0;
                _dbLabel.Text = $"Data: {_db.DbPath}   •   {n} backups";
            }
            catch { _dbLabel.Text = $"Data: {_db.DbPath}"; }
        }
        catch { /* DB locked by service mid-write — next tick retries */ }
    }

    // 10 minutes before the risky hour: small popup + minimal sound, once per hour.
    private void CheckAlert()
    {
        try
        {
            var next = Analyzer.FindNextAlert(_db, KindFilter());
            if (next == null) return;
            var target = DateTime.Today.AddHours(next.Hour);
            var mins = (target - DateTime.Now).TotalMinutes;
            var key = DateTime.Today.ToString("yyyyMMdd") + "-" + next.Hour + "-" + next.OutageKind;
            if (mins is >= 0 and <= 10 && !_warned.Contains(key))
            {
                _warned.Add(key);
                SystemSounds.Asterisk.Play();
                new ToastForm("Possible power cut soon",
                    $"{Fmt.Hour(next.Hour)} looks {next.Probability:P0} risky ({next.OutageKind}). Save your work.").Show();
            }
        }
        catch { }
    }

    private void ShowWindow() { Show(); WindowState = FormWindowState.Normal; Activate(); RefreshAll(); }

    // Select rows (full-row select) → confirm → gone. For false entries like bad detections.
    private void DeleteSelected()
    {
        try
        {
            var ids = _grid.SelectedRows.Cast<DataGridViewRow>()
                .Select(r => r.Cells["Id"]?.Value).OfType<long>().ToList();
            if (ids.Count == 0)
            {
                MessageBox.Show(this, "Select a row first (click the row, then Delete).", "LoadShedWatch",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (MessageBox.Show(this, $"Delete {ids.Count} entr{(ids.Count == 1 ? "y" : "ies")}? This can't be undone.",
                    "LoadShedWatch", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            foreach (var id in ids) _db.DeletePowerEvent(id);
            RefreshAll();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Delete failed: {ex.Message}", "LoadShedWatch",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // One click → two CSVs (open in Excel): every outage with date/time, plus per-hour frequency.
    private void ExportCsv()
    {
        try
        {
            using var dlg = new FolderBrowserDialog { Description = "Choose where to save the CSV export" };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmm");
            var kind = KindFilter();

            var events = _db.ListEvents(10_000);
            var f = kind == null ? events : events.Where(x => x.OutageKind == kind).ToList();
            var evPath = Path.Combine(dlg.SelectedPath, $"loadshedwatch-events-{stamp}.csv");
            using (var w = new StreamWriter(evPath, false, Encoding.UTF8))
            {
                w.WriteLine("Time,OffMinutes,Type,Confidence,Evidence");
                foreach (var e in f)
                    w.WriteLine($"{Csv(Fmt.Time(e.EstLossUtc.ToLocalTime()))}," +
                        $"{e.GapMinutes:F0},{Csv(e.OutageKind)},{Csv(e.Confidence)},{Csv(e.Evidence)}");
            }

            var hPath = Path.Combine(dlg.SelectedPath, $"loadshedwatch-hourly-{stamp}.csv");
            using (var w = new StreamWriter(hPath, false, Encoding.UTF8))
            {
                w.WriteLine("Hour,Events,ObservedHours,ChancePercent");
                foreach (var s in Analyzer.BuildHourStats(_db, kind))
                    w.WriteLine($"{Fmt.Hour(s.Hour)},{s.Events},{s.ObservedHours:F1},{s.RatePerHour * 100:F1}");
            }

            MessageBox.Show(this, $"Saved:\n{evPath}\n{hPath}", "LoadShedWatch export",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            try { Process.Start("explorer.exe", $"\"{dlg.SelectedPath}\""); } catch { }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Export failed: {ex.Message}", "LoadShedWatch",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static string Csv(string v) =>
        v.Contains(',') || v.Contains('"') || v.Contains('\n') ? $"\"{v.Replace("\"", "\"\"")}\"" : v;

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _tray.Dispose(); _timer.Dispose(); _db.Dispose(); }
        base.Dispose(disposing);
    }
}
