using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Win11Master;

public sealed class OsdOverlayForm : Form
{
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private const int VK_F10 = 0x79;
    private const int VK_F11 = 0x7A;
    private const int VK_F12 = 0x7B;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private readonly HardwareSensorEngine _sensors;
    private readonly EtwFpsCounter _fpsCounter;
    private readonly System.Windows.Forms.Timer _refreshTimer;
    private readonly System.Windows.Forms.Timer _hotkeyTimer;

    private readonly List<(string Label, string Value, Color Color)> _lines = new();
    private bool _osdVisible = true;
    private bool _f10Down, _f11Down, _f12Down;
    private bool _dragging;
    private Point _dragStartMouse;
    private Point _dragStartForm;

    public Action<HardwareSnapshot, FpsSnapshot>? OnTelemetryUpdated;

    public OsdOverlayForm(HardwareSensorEngine sensors, EtwFpsCounter fpsCounter)
    {
        _sensors = sensors;
        _fpsCounter = fpsCounter;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;

        // Ключ прозрачности для чистого оверлея
        BackColor = Color.FromArgb(1, 1, 1);
        TransparencyKey = Color.FromArgb(1, 1, 1);

        _refreshTimer = new System.Windows.Forms.Timer
        {
            Interval = Math.Clamp(MonitorConfig.Current.RefreshMs, 200, 3000)
        };
        _refreshTimer.Tick += (_, _) => RefreshData();
        _refreshTimer.Start();

        _hotkeyTimer = new System.Windows.Forms.Timer { Interval = 60 };
        _hotkeyTimer.Tick += (_, _) => CheckHotkeys();
        _hotkeyTimer.Start();

        RefreshData();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override bool ShowWithoutActivation => true;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            _dragging = true;
            _dragStartMouse = Cursor.Position;
            _dragStartForm = Location;
            Capture = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            Point cur = Cursor.Position;
            int nx = _dragStartForm.X + (cur.X - _dragStartMouse.X);
            int ny = _dragStartForm.Y + (cur.Y - _dragStartMouse.Y);
            Location = new Point(nx, ny);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_dragging && e.Button == MouseButtons.Left)
        {
            _dragging = false;
            Capture = false;
            MonitorConfig.Current.Position = OsdPosition.Custom;
            MonitorConfig.Current.CustomX = Left;
            MonitorConfig.Current.CustomY = Top;
            MonitorConfig.Save();
        }
    }

    private void CheckHotkeys()
    {
        bool f10 = (GetAsyncKeyState(VK_F10) & 0x8000) != 0;
        if (f10 && !_f10Down)
        {
            _osdVisible = !_osdVisible;
            Visible = _osdVisible;
        }
        _f10Down = f10;

        bool f11 = (GetAsyncKeyState(VK_F11) & 0x8000) != 0;
        if (f11 && !_f11Down)
        {
            _fpsCounter.ResetStats();
        }
        _f11Down = f11;

        bool f12 = (GetAsyncKeyState(VK_F12) & 0x8000) != 0;
        if (f12 && !_f12Down)
        {
            Close();
        }
        _f12Down = f12;
    }

    private void RefreshData()
    {
        var hw = _sensors.ReadSnapshot();
        var fps = _fpsCounter.GetSnapshot();
        OnTelemetryUpdated?.Invoke(hw, fps);

        var cfg = MonitorConfig.Current;
        Color baseColor = ParseTextColor(cfg.TextColorName);

        _lines.Clear();

        if (cfg.ShowFps)
        {
            string fpsVal = fps.IsEtwActive
                ? (fps.CurrentFps > 0 ? $"{fps.CurrentFps}" : "--")
                : L.T("Админ", "Admin");

            if (cfg.ShowFrametime && fps.CurrentFps > 0)
                fpsVal += $" ({fps.FrametimeMs:0.0} ms)";
            if (fps.OnePercentLowFps > 0)
                fpsVal += $"  1%:{fps.OnePercentLowFps}";

            _lines.Add(("FPS", fpsVal, Color.FromArgb(255, 220, 80)));
        }

        // GPU
        var gpuParts = new List<string>();
        if (cfg.ShowGpuTemp && hw.GpuTemp.HasValue) gpuParts.Add($"{hw.GpuTemp.Value:0}°C");
        if (cfg.ShowGpuLoad && hw.GpuLoad.HasValue) gpuParts.Add($"{hw.GpuLoad.Value:0}%");
        if (cfg.ShowGpuClock && hw.GpuClock.HasValue) gpuParts.Add($"{hw.GpuClock.Value:0} MHz");
        if (gpuParts.Count > 0)
            _lines.Add(("GPU", string.Join("  ", gpuParts), baseColor));

        if (cfg.ShowGpuVram && hw.GpuVramUsedMb.HasValue)
        {
            string vram = hw.GpuVramTotalMb.HasValue
                ? $"{hw.GpuVramUsedMb.Value:0}/{hw.GpuVramTotalMb.Value:0} MB"
                : $"{hw.GpuVramUsedMb.Value:0} MB";
            _lines.Add(("VRAM", vram, baseColor));
        }

        // CPU
        var cpuParts = new List<string>();
        if (cfg.ShowCpuTemp && hw.CpuTemp.HasValue) cpuParts.Add($"{hw.CpuTemp.Value:0}°C");
        if (cfg.ShowCpuLoad && hw.CpuLoad.HasValue) cpuParts.Add($"{hw.CpuLoad.Value:0}%");
        if (cfg.ShowCpuClock && hw.CpuClock.HasValue) cpuParts.Add($"{hw.CpuClock.Value:0} MHz");
        if (cpuParts.Count > 0)
            _lines.Add(("CPU", string.Join("  ", cpuParts), Color.FromArgb(100, 210, 255)));

        // RAM
        if (cfg.ShowRam && hw.RamUsedGb.HasValue)
        {
            string ram = hw.RamAvailGb.HasValue
                ? $"{hw.RamUsedGb.Value:0.0}/{(hw.RamUsedGb.Value + hw.RamAvailGb.Value):0.0} GB"
                : $"{hw.RamUsedGb.Value:0.0} GB";
            _lines.Add(("RAM", ram, Color.FromArgb(190, 170, 255)));
        }

        if (cfg.ShowTime)
            _lines.Add(("TIME", DateTime.Now.ToString("HH:mm:ss"), Color.White));

        if (_lines.Count == 0)
            _lines.Add(("OSD", L.T("Нет выбранных датчиков", "No sensors enabled"), Color.Gray));

        UpdateBoundsAndRepaint();
    }

    private void UpdateBoundsAndRepaint()
    {
        var cfg = MonitorConfig.Current;
        using var font = new Font("Consolas", cfg.FontSize, FontStyle.Bold);
        using var g = CreateGraphics();

        float maxWidth = 0;
        float lineHeight = font.GetHeight(g) + 3;
        foreach (var (lbl, val, _) in _lines)
        {
            string full = $"{lbl,-5} {val}";
            SizeF sz = g.MeasureString(full, font);
            if (sz.Width > maxWidth) maxWidth = sz.Width;
        }

        int padX = 12;
        int padY = 8;
        int w = (int)Math.Ceiling(maxWidth) + padX * 2;
        int h = (int)Math.Ceiling(lineHeight * _lines.Count) + padY * 2;

        Rectangle screen = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        int margin = 16;

        int x, y;
        if (cfg.Position == OsdPosition.Custom)
        {
            x = Math.Clamp(cfg.CustomX, screen.Left, Math.Max(screen.Left, screen.Right - w));
            y = Math.Clamp(cfg.CustomY, screen.Top, Math.Max(screen.Top, screen.Bottom - h));
        }
        else
        {
            x = cfg.Position is OsdPosition.TopRight or OsdPosition.BottomRight
                ? screen.Right - w - margin
                : screen.Left + margin;

            y = cfg.Position is OsdPosition.BottomLeft or OsdPosition.BottomRight
                ? screen.Bottom - h - margin
                : screen.Top + margin;
        }

        if (!_dragging && (Width != w || Height != h || Left != x || Top != y))
        {
            SetBounds(x, y, w, h);
        }

        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var cfg = MonitorConfig.Current;

        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        if (cfg.BackgroundOpacity > 0)
        {
            int alpha = Math.Clamp(cfg.BackgroundOpacity, 10, 255);
            using var bgBrush = new SolidBrush(Color.FromArgb(alpha, 16, 18, 24));
            e.Graphics.FillRectangle(bgBrush, 0, 0, Width, Height);
            using var borderPen = new Pen(Color.FromArgb(Math.Min(255, alpha + 30), 60, 70, 90), 1);
            e.Graphics.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
        }

        using var font = new Font("Consolas", cfg.FontSize, FontStyle.Bold);
        using var shadowBrush = new SolidBrush(Color.FromArgb(220, 0, 0, 0));
        float lineHeight = font.GetHeight(e.Graphics) + 3;
        float y = 8;

        foreach (var (lbl, val, color) in _lines)
        {
            string line = $"{lbl,-5} {val}";
            e.Graphics.DrawString(line, font, shadowBrush, 13, y + 1);
            using var textBrush = new SolidBrush(color);
            e.Graphics.DrawString(line, font, textBrush, 12, y);
            y += lineHeight;
        }
    }

    private static Color ParseTextColor(string name) => name switch
    {
        "Cyan" => Color.FromArgb(0, 235, 255),
        "Orange" => Color.FromArgb(255, 165, 40),
        "Yellow" => Color.FromArgb(255, 235, 70),
        "White" => Color.White,
        _ => Color.FromArgb(100, 255, 110)
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _refreshTimer.Dispose();
            _hotkeyTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
