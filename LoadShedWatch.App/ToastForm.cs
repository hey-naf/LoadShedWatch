namespace LoadShedWatch.App;

// Small calm reminder, bottom-right. Slides up, no glow, closes itself.
public sealed class ToastForm : Form
{
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 25 };
    private int _step;
    private readonly int _targetY;

    public ToastForm(string title, string body)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(320, 96);
        BackColor = Color.White;

        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
        _targetY = area.Bottom - Height - 12;
        Location = new Point(area.Right - Width - 12, area.Bottom);

        var border = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(1) };
        border.Paint += (s, e) => e.Graphics.DrawRectangle(
            new Pen(Color.FromArgb(0x1F, 0x3A, 0x5F)), 0, 0, Width - 1, Height - 1);
        var lblT = new Label { Text = title, Dock = DockStyle.Top, Height = 26, TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 10, FontStyle.Bold), ForeColor = Color.FromArgb(0x1F, 0x3A, 0x5F), Padding = new Padding(10, 4, 0, 0) };
        var lblB = new Label { Text = body, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9),
            ForeColor = Color.FromArgb(0x33, 0x33, 0x33), Padding = new Padding(10, 0, 10, 0) };
        var btn = new Button { Text = "OK", Dock = DockStyle.Bottom, Height = 26, FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x1F, 0x3A, 0x5F), ForeColor = Color.White };
        btn.FlatAppearance.BorderSize = 0;
        btn.Click += (s, e) => Close();
        border.Controls.Add(lblB); border.Controls.Add(lblT); border.Controls.Add(btn);
        Controls.Add(border);

        _anim.Tick += (s, e) =>
        {
            _step++;
            Top = Math.Max(_targetY, Top - 18);
            if (_step > 14 && Top == _targetY) { _anim.Stop(); }
        };
        var auto = new System.Windows.Forms.Timer { Interval = 9000 };
        auto.Tick += (s, e) => Close();
        Shown += (s, e) => { _anim.Start(); auto.Start(); };
    }
}
