using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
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

    private const int ULW_ALPHA = 0x00000002;
    private const byte AC_SRC_OVER = 0x00;
    private const byte AC_SRC_ALPHA = 0x01;

    private const int VK_F10 = 0x79;
    private const int VK_F11 = 0x7A;
    private const int VK_F12 = 0x7B;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int Width, Height; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(
        IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private readonly System.Windows.Forms.Timer _refreshTimer;
    private readonly System.Windows.Forms.Timer _hotkeyTimer;

    private readonly List<(string Label, string Value, Color Color)> _lines = new();
    private bool _osdVisible = true;
    private bool _f10Down, _f11Down, _f12Down;
    private bool _dragging;
    private Point _dragStartMouse;
    private Point _dragStartForm;

    public Action<HardwareSnapshot, FpsSnapshot>? OnTelemetryUpdated;

    public OsdOverlayForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;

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

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        RenderLayeredBitmap();
    }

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
            SharedTelemetryService.ResetFpsStats();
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
        var hw = SharedTelemetryService.ReadHardware();
        var fps = SharedTelemetryService.ReadFps();
        OnTelemetryUpdated?.Invoke(hw, fps);

        if (_osdVisible)
            BringToFront();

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

        var cpuParts = new List<string>();
        if (cfg.ShowCpuTemp && hw.CpuTemp.HasValue) cpuParts.Add($"{hw.CpuTemp.Value:0}°C");
        if (cfg.ShowCpuLoad && hw.CpuLoad.HasValue) cpuParts.Add($"{hw.CpuLoad.Value:0}%");
        if (cfg.ShowCpuClock && hw.CpuClock.HasValue) cpuParts.Add($"{hw.CpuClock.Value:0} MHz");
        if (cpuParts.Count > 0)
            _lines.Add(("CPU", string.Join("  ", cpuParts), Color.FromArgb(100, 210, 255)));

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

        RenderLayeredBitmap();
    }

    private void RenderLayeredBitmap()
    {
        if (!IsHandleCreated) return;

        var cfg = MonitorConfig.Current;
        using var font = new Font("Consolas", cfg.FontSize, FontStyle.Bold);

        int w, h;
        float lineHeight;
        using (var tmp = new Bitmap(1, 1, PixelFormat.Format32bppPArgb))
        using (var gMeasure = Graphics.FromImage(tmp))
        {
            float maxWidth = 0;
            lineHeight = font.GetHeight(gMeasure) + 3;
            foreach (var (lbl, val, _) in _lines)
            {
                SizeF sz = gMeasure.MeasureString($"{lbl,-5} {val}", font);
                if (sz.Width > maxWidth) maxWidth = sz.Width;
            }
            w = Math.Max(40, (int)Math.Ceiling(maxWidth) + 24);
            h = Math.Max(24, (int)Math.Ceiling(lineHeight * _lines.Count) + 16);
        }

        Rectangle screen = cfg.Position == OsdPosition.Custom
            ? Screen.FromPoint(new Point(cfg.CustomX, cfg.CustomY)).Bounds
            : (Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080));
        int margin = 16;

        int x, y;
        if (_dragging)
        {
            x = Left;
            y = Top;
        }
        else if (cfg.Position == OsdPosition.Custom)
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

        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            // При 0% используем alpha=1 (невидимо глазу, но позволяет перетаскивать оверлей мышкой)
            int alpha = cfg.BackgroundOpacity > 0 ? Math.Clamp(cfg.BackgroundOpacity, 1, 255) : 1;
            using (var bgBrush = new SolidBrush(Color.FromArgb(alpha, 14, 16, 22)))
                g.FillRectangle(bgBrush, 0, 0, w, h);

            if (cfg.BackgroundOpacity > 0)
            {
                using var borderPen = new Pen(Color.FromArgb(Math.Min(255, alpha + 35), 70, 82, 105), 1);
                g.DrawRectangle(borderPen, 0, 0, w - 1, h - 1);
            }

            using var shadowBrush = new SolidBrush(Color.FromArgb(220, 0, 0, 0));
            float ty = 8;
            foreach (var (lbl, val, color) in _lines)
            {
                string line = $"{lbl,-5} {val}";
                g.DrawString(line, font, shadowBrush, 13, ty + 1);
                using var textBrush = new SolidBrush(color);
                g.DrawString(line, font, textBrush, 12, ty);
                ty += lineHeight;
            }
        }

        ApplyLayeredBitmap(bmp, x, y);
    }

    private void ApplyLayeredBitmap(Bitmap bmp, int x, int y)
    {
        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr oldBitmap = IntPtr.Zero;

        try
        {
            hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
            oldBitmap = SelectObject(memDc, hBitmap);

            var topPos = new POINT { X = x, Y = y };
            var size = new SIZE { Width = bmp.Width, Height = bmp.Height };
            var srcPos = new POINT { X = 0, Y = 0 };
            var blend = new BLENDFUNCTION
            {
                BlendOp = AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = AC_SRC_ALPHA
            };

            UpdateLayeredWindow(Handle, screenDc, ref topPos, ref size, memDc, ref srcPos, 0, ref blend, ULW_ALPHA);
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screenDc);
            if (hBitmap != IntPtr.Zero)
            {
                SelectObject(memDc, oldBitmap);
                DeleteObject(hBitmap);
            }
            DeleteDC(memDc);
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
