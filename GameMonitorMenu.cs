using System.Windows.Forms;

namespace Win11Master;

public static class GameMonitorMenu
{
    private static Thread? _overlayThread;
    private static OsdOverlayForm? _overlayForm;
    private static readonly object _overlayLock = new();

    public static bool IsOverlayRunning
    {
        get
        {
            lock (_overlayLock)
                return _overlayThread is not null && _overlayThread.IsAlive;
        }
    }

    public static void StopOverlay()
    {
        OsdOverlayForm? form;
        Thread? thread;
        lock (_overlayLock)
        {
            form = _overlayForm;
            thread = _overlayThread;
        }

        if (form is not null)
        {
            try { form.BeginInvoke(() => form.Close()); } catch { }
        }
        if (thread is not null && thread.IsAlive)
        {
            thread.Join(1500);
        }
    }

    public static void Run(bool isAdmin)
    {
        MonitorConfig.Load();
        int selected = 0;

        while (true)
        {
            bool running = IsOverlayRunning;
            string info = isAdmin
                ? L.T("Драйвер датчиков и ETW FPS активны (режим Администратора).", "Hardware driver & ETW FPS ready (Admin mode).")
                : L.T("Запустите от Администратора для полного доступа к датчикам CPU и ETW FPS!", "Run as Administrator for full CPU temp & ETW FPS access!");

            string statusBadge = running
                ? L.T("OSD: ВКЛ (в фоне)", "OSD: ON (background)")
                : $"OSD: {MonitorConfig.Current.Position}";

            var items = new List<(string Label, ConsoleColor Color)>
            {
                (running
                    ? L.T("Остановить OSD-оверлей", "Stop OSD Overlay")
                    : L.T("Запустить OSD-оверлей поверх игр (работает в фоне)", "Launch In-Game OSD Overlay (runs in background)"),
                    running ? ConsoleColor.Red : ConsoleColor.Green),
                (L.T("Живой мониторинг датчиков в консоли (без оверлея)", "Live Console Telemetry (No overlay)"), ConsoleColor.Cyan),
                (L.T("Настроить отображаемые датчики (FPS, GPU, CPU, RAM)", "Configure OSD Sensors (FPS, GPU, CPU, RAM)"), ConsoleColor.White),
                (L.T("Внешний вид оверлея (позиция, шрифт, цвет, прозрачность)", "Overlay Appearance (Position, Font, Color, Opacity)"), ConsoleColor.White),
                (L.T("Назад в Мастер-меню", "Back to Master Menu"), ConsoleColor.DarkGray)
            };

            int choice = UiHelpers.ShowArrowMenu(
                L.T("ИГРОВОЙ МОНИТОРИНГ (OSD)", "GAME MONITOR (OSD)"),
                L.T("Датчики железа + ETW FPS", "Hardware Sensors + ETW FPS"),
                isAdmin,
                items,
                ref selected,
                extraStatus: statusBadge,
                infoLine: info);

            if (choice == -1 || choice == items.Count - 1) return;

            switch (choice)
            {
                case 0:
                    if (running) StopOverlay();
                    else StartOverlayBackground();
                    break;
                case 1: RunConsoleTelemetry(isAdmin); break;
                case 2: ConfigureSensors(isAdmin); break;
                case 3: ConfigureAppearance(isAdmin); break;
            }
        }
    }

    public static void StartOverlaySilent()
    {
        StartOverlayInternal(showConsoleNotice: false);
    }

    private static void StartOverlayBackground()
    {
        StartOverlayInternal(showConsoleNotice: true);
    }

    private static void StartOverlayInternal(bool showConsoleNotice)
    {
        lock (_overlayLock)
        {
            if (_overlayThread is not null && _overlayThread.IsAlive)
                return;

            using var ready = new ManualResetEventSlim(false);
            _overlayThread = new Thread(() =>
            {
                SharedTelemetryService.Acquire();
                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    var form = new OsdOverlayForm();
                    lock (_overlayLock) { _overlayForm = form; }
                    ready.Set();
                    Application.Run(form);
                }
                finally
                {
                    lock (_overlayLock)
                    {
                        _overlayForm = null;
                        _overlayThread = null;
                    }
                    SharedTelemetryService.Release();
                }
            });
            _overlayThread.SetApartmentState(ApartmentState.STA);
            _overlayThread.IsBackground = true;
            _overlayThread.Start();

            ready.Wait(3000);
        }

        if (showConsoleNotice)
        {
            UiHelpers.WriteColored(L.T(
                "\n  OSD-оверлей запущен в фоне! Можете выходить в главное меню или запускать игру.\n  Горячие клавиши: [F10] Скрыть/Показать | [F11] Сброс FPS | [F12] Закрыть\n",
                "\n  OSD Overlay started in background! You can return to the main menu or launch a game.\n  Hotkeys: [F10] Toggle | [F11] Reset FPS | [F12] Close\n"), ConsoleColor.Green);
            UiHelpers.Pause();
        }
    }

    private static void RunConsoleTelemetry(bool isAdmin)
    {
        UiHelpers.DrawHeader(L.T("ИГРОВОЙ МОНИТОРИНГ (OSD)", "GAME MONITOR (OSD)"), L.T("Консольная телеметрия", "Console Telemetry"), isAdmin);
        Console.WriteLine(L.T("  Инициализация датчиков...\n", "  Initializing sensors...\n"));

        SharedTelemetryService.Acquire();

        if (!Console.IsOutputRedirected)
            try { Console.Clear(); Console.CursorVisible = false; } catch { }

        try
        {
            while (true)
            {
                if (!Console.IsInputRedirected && Console.KeyAvailable)
                {
                    var k = Console.ReadKey(intercept: true).Key;
                    if (k == ConsoleKey.Escape || k == ConsoleKey.Q) break;
                    if (k == ConsoleKey.R) SharedTelemetryService.ResetFpsStats();
                }

                var hw = SharedTelemetryService.ReadHardware();
                var fp = SharedTelemetryService.ReadFps();

                if (!Console.IsOutputRedirected)
                {
                    try { Console.SetCursorPosition(0, 0); } catch { }
                    Console.ForegroundColor = ConsoleColor.Cyan;
                    Console.WriteLine("  ==================================================================");
                    Console.WriteLine($"    {L.T("ЖИВОЙ МОНИТОРИНГ ЖЕЛЕЗА И FPS", "LIVE HARDWARE & FPS TELEMETRY")}".PadRight(66));
                    Console.WriteLine("  ==================================================================");
                    Console.ResetColor();

                    Console.WriteLine($"  CPU:  {hw.CpuName}".PadRight(66));
                    Console.WriteLine($"        Load: {Fmt(hw.CpuLoad, "%")}  |  Temp: {Fmt(hw.CpuTemp, "°C")}  |  Clock: {Fmt(hw.CpuClock, " MHz")}".PadRight(66));
                    Console.WriteLine();
                    Console.WriteLine($"  GPU:  {hw.GpuName}".PadRight(66));
                    Console.WriteLine($"        Load: {Fmt(hw.GpuLoad, "%")}  |  Temp: {Fmt(hw.GpuTemp, "°C")}  |  Clock: {Fmt(hw.GpuClock, " MHz")}".PadRight(66));
                    Console.WriteLine($"        VRAM: {Fmt(hw.GpuVramUsedMb, " MB")} / {Fmt(hw.GpuVramTotalMb, " MB")}".PadRight(66));
                    Console.WriteLine();
                    Console.WriteLine($"  RAM:  {Fmt(hw.RamUsedGb, " GB", "0.0")} used / {Fmt(hw.RamAvailGb, " GB", "0.0")} free ({Fmt(hw.RamLoad, "%")})".PadRight(66));
                    Console.WriteLine();
                    string fpsLine = fp.IsEtwActive
                        ? $"  FPS:  {fp.CurrentFps} ({fp.FrametimeMs:0.0} ms)  |  Avg: {fp.AvgFps}  |  1% Low: {fp.OnePercentLowFps}  |  {fp.ActiveProcessName}"
                        : L.T("  FPS:  Требуются права Администратора для ETW-трассировки", "  FPS:  Administrator rights required for ETW tracing");
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.WriteLine(fpsLine.PadRight(66));
                    Console.ResetColor();
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.WriteLine(L.T("\n  [R] Сброс FPS   [Esc / Q] Назад", "\n  [R] Reset FPS   [Esc / Q] Back").PadRight(66));
                    Console.ResetColor();
                }

                Thread.Sleep(500);
            }
        }
        finally
        {
            SharedTelemetryService.Release();
            if (!Console.IsOutputRedirected)
                try { Console.CursorVisible = true; } catch { }
        }
    }

    private static void ConfigureSensors(bool isAdmin)
    {
        var cfg = MonitorConfig.Current;
        int cursor = 0;

        while (true)
        {
            var toggles = new (string Name, bool Value, Action Toggle)[]
            {
                (L.T("FPS (текущий и 1% Low)", "FPS (Current & 1% Low)"), cfg.ShowFps, () => cfg.ShowFps = !cfg.ShowFps),
                (L.T("Время кадра (Frametime ms)", "Frametime (ms)"), cfg.ShowFrametime, () => cfg.ShowFrametime = !cfg.ShowFrametime),
                (L.T("Температура GPU (°C)", "GPU Temperature (°C)"), cfg.ShowGpuTemp, () => cfg.ShowGpuTemp = !cfg.ShowGpuTemp),
                (L.T("Загрузка GPU (%)", "GPU Usage (%)"), cfg.ShowGpuLoad, () => cfg.ShowGpuLoad = !cfg.ShowGpuLoad),
                (L.T("Частота GPU (MHz)", "GPU Core Clock (MHz)"), cfg.ShowGpuClock, () => cfg.ShowGpuClock = !cfg.ShowGpuClock),
                (L.T("Видеопамять GPU (VRAM MB)", "GPU Memory (VRAM MB)"), cfg.ShowGpuVram, () => cfg.ShowGpuVram = !cfg.ShowGpuVram),
                (L.T("Температура CPU (°C)", "CPU Temperature (°C)"), cfg.ShowCpuTemp, () => cfg.ShowCpuTemp = !cfg.ShowCpuTemp),
                (L.T("Загрузка CPU (%)", "CPU Usage (%)"), cfg.ShowCpuLoad, () => cfg.ShowCpuLoad = !cfg.ShowCpuLoad),
                (L.T("Частота CPU (MHz)", "CPU Clock (MHz)"), cfg.ShowCpuClock, () => cfg.ShowCpuClock = !cfg.ShowCpuClock),
                (L.T("Оперативная память (RAM GB)", "System RAM (GB)"), cfg.ShowRam, () => cfg.ShowRam = !cfg.ShowRam),
                (L.T("Системное время", "System Clock"), cfg.ShowTime, () => cfg.ShowTime = !cfg.ShowTime)
            };

            UiHelpers.DrawHeader(L.T("ИГРОВОЙ МОНИТОРИНГ (OSD)", "GAME MONITOR (OSD)"), L.T("Выбор датчиков", "Configure Sensors"), isAdmin);

            for (int i = 0; i < toggles.Length; i++)
            {
                bool active = !Console.IsInputRedirected && i == cursor;
                if (active)
                {
                    Console.BackgroundColor = ConsoleColor.DarkGray;
                    Console.Write(" > ");
                }
                else
                {
                    Console.Write("   ");
                }

                Console.ForegroundColor = toggles[i].Value ? ConsoleColor.Green : ConsoleColor.DarkGray;
                Console.Write($"{i + 1,2}. {(toggles[i].Value ? "[x]" : "[ ]")} ");
                Console.ForegroundColor = ConsoleColor.White;
                Console.WriteLine(toggles[i].Name);
                Console.ResetColor();
            }

            if (Console.IsInputRedirected)
            {
                Console.Write("\n  0 = Back: ");
                string? raw = Console.ReadLine()?.Trim();
                if (raw is null || raw == "0") { MonitorConfig.Save(); return; }
                if (int.TryParse(raw, out int idx) && idx >= 1 && idx <= toggles.Length)
                {
                    toggles[idx - 1].Toggle();
                    MonitorConfig.Save();
                }
                continue;
            }

            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine(L.T("\n  [↑/↓] Выбор   [Пробел] Вкл/Выкл   [Enter/Esc] Назад", "\n  [↑/↓] Move    [Space] Toggle      [Enter/Esc] Back"));
            Console.ResetColor();

            var key = Console.ReadKey(intercept: true).Key;
            if (key == ConsoleKey.UpArrow) cursor = (cursor - 1 + toggles.Length) % toggles.Length;
            else if (key == ConsoleKey.DownArrow) cursor = (cursor + 1) % toggles.Length;
            else if (key == ConsoleKey.Spacebar) { toggles[cursor].Toggle(); MonitorConfig.Save(); }
            else if (key is ConsoleKey.Enter or ConsoleKey.Escape) { MonitorConfig.Save(); return; }
        }
    }

    private static void ConfigureAppearance(bool isAdmin)
    {
        var cfg = MonitorConfig.Current;
        string[] colors = ["Lime", "Cyan", "Orange", "Yellow", "White"];
        int row = 0;
        const int totalRows = 5;

        while (true)
        {
            UiHelpers.DrawHeader(L.T("ИГРОВОЙ МОНИТОРИНГ (OSD)", "GAME MONITOR (OSD)"), L.T("Внешний вид оверлея", "OSD Appearance"), isAdmin);

            int opacityPct = (int)Math.Round(cfg.BackgroundOpacity / 255.0 * 100.0);

            DrawSliderRow(0, row, L.T("Позиция на экране", "Screen Position"), $"< {cfg.Position} >");
            DrawSliderRow(1, row, L.T("Размер шрифта", "Font Size"), $"{MakeBar(cfg.FontSize, 8, 24)} {cfg.FontSize,2} pt");
            DrawSliderRow(2, row, L.T("Цвет текста", "Text Color"), $"< {cfg.TextColorName} >");
            DrawSliderRow(3, row, L.T("Непрозрачность фона", "Background Opacity"), $"{MakeBar(opacityPct, 0, 100)} {opacityPct,3}%");
            DrawSliderRow(4, row, L.T("Интервал обновления", "Refresh Interval"), $"{MakeBar(cfg.RefreshMs, 200, 2000)} {cfg.RefreshMs,4} ms");

            if (Console.IsInputRedirected)
            {
                Console.Write("\n  Enter 0 to return: ");
                string? raw = Console.ReadLine()?.Trim();
                if (raw is null || raw == "0") { MonitorConfig.Save(); return; }
                continue;
            }

            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine(L.T(
                "\n  [↑/↓] Выбор параметра   [←/→] Изменить значение   [Enter/Esc] Сохранить и назад",
                "\n  [↑/↓] Select setting    [←/→] Adjust value        [Enter/Esc] Save & Back"));
            Console.ResetColor();

            var key = Console.ReadKey(intercept: true).Key;
            if (key == ConsoleKey.UpArrow) row = (row - 1 + totalRows) % totalRows;
            else if (key == ConsoleKey.DownArrow) row = (row + 1) % totalRows;
            else if (key is ConsoleKey.Enter or ConsoleKey.Escape)
            {
                MonitorConfig.Save();
                return;
            }
            else if (key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow)
            {
                int dir = key == ConsoleKey.RightArrow ? 1 : -1;
                switch (row)
                {
                    case 0:
                        int posCount = Enum.GetValues<OsdPosition>().Length;
                        cfg.Position = (OsdPosition)(((int)cfg.Position + dir + posCount) % posCount);
                        break;
                    case 1:
                        cfg.FontSize = Math.Clamp(cfg.FontSize + dir, 8, 24);
                        break;
                    case 2:
                        int cIdx = Array.IndexOf(colors, cfg.TextColorName);
                        if (cIdx < 0) cIdx = 0;
                        cfg.TextColorName = colors[(cIdx + dir + colors.Length) % colors.Length];
                        break;
                    case 3:
                        int nextPct = Math.Clamp(opacityPct + dir * 5, 0, 100);
                        cfg.BackgroundOpacity = (int)Math.Round(nextPct / 100.0 * 255.0);
                        break;
                    case 4:
                        cfg.RefreshMs = Math.Clamp(cfg.RefreshMs + dir * 100, 200, 2000);
                        break;
                }
                MonitorConfig.Save();
            }
        }
    }

    private static void DrawSliderRow(int index, int selectedRow, string label, string valueText)
    {
        bool active = !Console.IsInputRedirected && index == selectedRow;
        if (active)
        {
            Console.BackgroundColor = ConsoleColor.DarkGray;
            Console.ForegroundColor = ConsoleColor.White;
            Console.Write(" > ");
        }
        else
        {
            Console.Write("   ");
        }

        Console.ForegroundColor = active ? ConsoleColor.Cyan : ConsoleColor.White;
        Console.Write($"{label,-24} ");
        Console.ForegroundColor = active ? ConsoleColor.Yellow : ConsoleColor.Gray;
        Console.WriteLine(valueText.PadRight(32));
        Console.ResetColor();
    }

    private static string MakeBar(int value, int min, int max, int width = 14)
    {
        double ratio = max > min ? Math.Clamp((double)(value - min) / (max - min), 0, 1) : 0;
        int filled = (int)Math.Round(ratio * width);
        return "[" + new string('█', filled) + new string('░', width - filled) + "]";
    }

    private static string Fmt(float? val, string unit, string format = "0")
        => val.HasValue ? val.Value.ToString(format) + unit : "--" + unit;
}
