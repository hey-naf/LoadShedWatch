using LoadShedWatch.Core;

namespace LoadShedWatch.App;

// Manual entry: when was power gone, when back. Type auto-picks from the gap.
public sealed class ManualEntryForm : Form
{
    private static readonly Color Navy = Color.FromArgb(0x1F, 0x3A, 0x5F);

    private readonly Storage _db;
    private readonly DateTimePicker _gone = new(), _back = new();
    private readonly Label _preview = new();

    public ManualEntryForm(Storage db)
    {
        _db = db;
        Text = "Add power cut";
        Size = new Size(400, 260);
        MinimumSize = new Size(400, 260);
        MaximumSize = new Size(400, 260);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 9);

        foreach (var p in new[] { _gone, _back })
        {
            p.Format = DateTimePickerFormat.Custom;
            p.CustomFormat = "yyyy-MM-dd hh:mm tt";
            p.Width = 200;
            p.ValueChanged += (s, e) => UpdatePreview();
        }
        _gone.Value = DateTime.Now.AddHours(-1);
        _back.Value = DateTime.Now;

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, BackColor = Color.White,
            Padding = new Padding(16),
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.Controls.Add(new Label { Text = "Power gone:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        grid.Controls.Add(_gone, 1, 0);
        grid.Controls.Add(new Label { Text = "Power back:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        grid.Controls.Add(_back, 1, 1);
        _preview.Dock = DockStyle.Fill;
        _preview.TextAlign = ContentAlignment.MiddleLeft;
        grid.Controls.Add(_preview, 0, 2);
        grid.SetColumnSpan(_preview, 2);

        var btns = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false, BackColor = Color.White,
        };
        var btnSave = new Button
        {
            Text = "Save", Width = 96, Height = 30, FlatStyle = FlatStyle.Flat,
            BackColor = Navy, ForeColor = Color.White, Cursor = Cursors.Hand,
            DialogResult = DialogResult.None,
        };
        btnSave.FlatAppearance.BorderSize = 0;
        btnSave.Click += Save;
        var btnCancel = new Button
        {
            Text = "Cancel", Width = 96, Height = 30, FlatStyle = FlatStyle.Flat,
            BackColor = Color.White, ForeColor = Navy, Cursor = Cursors.Hand,
            DialogResult = DialogResult.Cancel,
        };
        btns.Controls.AddRange([btnSave, btnCancel]);
        grid.Controls.Add(btns, 0, 3);
        grid.SetColumnSpan(btns, 2);
        Controls.Add(grid);

        AcceptButton = btnSave;
        CancelButton = btnCancel;
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        var gap = _back.Value - _gone.Value;
        if (gap.TotalMinutes <= 0)
        {
            _preview.Text = "Back must be after gone.";
            _preview.ForeColor = Color.FromArgb(0xB0, 0x3A, 0x2E);
            return;
        }
        var mins = (int)Math.Round(gap.TotalMinutes);
        var kind = OutageKinds.FromGap(gap);
        _preview.Text = $"Off {mins} min → {(kind == OutageKinds.Long ? "Long cut" : "Short blip")} (auto)";
        _preview.ForeColor = Color.Black;
    }

    private void Save(object? s, EventArgs e)
    {
        var gone = _gone.Value;
        var back = _back.Value;
        var gap = back - gone;
        if (gap.TotalMinutes <= 0)
        {
            MessageBox.Show(this, "Power-back must be after power-gone.", "LoadShedWatch",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        try
        {
            var goneUtc = gone.ToUniversalTime();
            _db.InsertPowerEvent(goneUtc, goneUtc, gap.TotalMinutes,
                OutageKinds.FromGap(gap), "manual", $"manual entry gone={gone:o} back={back:o}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Save failed: {ex.Message}", "LoadShedWatch",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        DialogResult = DialogResult.OK;
        Close();
    }
}
