using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Win11Master;

internal static class Program
{
    private const int SW_HIDE = 0;
    private const int SW_SHOW = 5;

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    public static void SetConsoleVisible(bool visible)
    {
        try
        {
            IntPtr hwnd = GetConsoleWindow();
            if (hwnd != IntPtr.Zero)
                ShowWindow(hwnd, visible ? SW_SHOW : SW_HIDE);
        }
        catch { }
    }

    [STAThread]
    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.InputEncoding = Encoding.UTF8;

        AppConfig.Load();
        Console.Title = $"{AppConfig.AppDisplayName} v{AppConfig.CurrentVersion}";

        if (args.Length > 0)
            return HandleCliArgs(args);

        bool isAdmin = UiHelpers.IsAdministrator();
        AppUpdater.StartBackgroundUpdateCheck();

        while (true)
        {
            if (AppConfig.Current.UiDesign == UiDesignMode.Desktop && !Console.IsInputRedirected)
            {
                SetConsoleVisible(false);
                bool switchToConsole = false;
                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using var form = new DesktopForm(isAdmin);
                    Application.Run(form);
                    switchToConsole = form.SwitchToConsoleRequested;
                }
                finally
                {
                    SetConsoleVisible(true);
                }

                if (switchToConsole) continue;
                GameMonitorMenu.StopOverlay();
                return 0;
            }
            else
            {
                bool switchToDesktop = RunMasterMenu(isAdmin);
                if (switchToDesktop) continue;
                return 0;
            }
        }
    }

    private static int HandleCliArgs(string[] args)
    {
        string cmd = args[0].Trim().ToLowerInvariant();
        switch (cmd)
        {
            case "--help":
            case "-h":
            case "/?":
                Console.WriteLine($"{AppConfig.AppDisplayName} v{AppConfig.CurrentVersion}");
                Console.WriteLine("Usage / Использование:");
                Console.WriteLine("  WinMasterTools.exe                  Interactive menu / Интерактивное меню");
                Console.WriteLine("  WinMasterTools.exe --analyze        Analyze junk files / Анализ мусора");
                Console.WriteLine("  WinMasterTools.exe --clean          Clean junk files / Очистка мусора");
                Console.WriteLine("  WinMasterTools.exe --health         PC Health Check / Диагностика ПК");
                Console.WriteLine("  WinMasterTools.exe --sort-downloads Sort Downloads / Сортировка Загрузок");
                Console.WriteLine("  WinMasterTools.exe --scan <path>    Scan file or folder / Проверить файл или папку");
                Console.WriteLine("  WinMasterTools.exe --uninstall      Uninstall app / Удалить программу");
                return 0;

            case "--analyze":
                CleanerMenu.RunCliCleanup(analyzeOnly: true);
                return 0;

            case "--clean":
                CleanerMenu.RunCliCleanup(analyzeOnly: false);
                return 0;

            case "--health":
                HealthCheck.Run(UiHelpers.IsAdministrator(), cliOnly: true);
                return 0;

            case "--sort-downloads":
                SmartSorter.Run(UiHelpers.IsAdministrator(), cliDefaultDownloads: true);
                return 0;

            case "--scan":
                if (args.Length < 2)
                {
                    Console.WriteLine("Usage: Win11MasterTools.exe --scan <file_or_folder>");
                    return 1;
                }
                VirusScanner.ScanPathFromCli(args[1]);
                return 0;

            case "--monitor-test":
                SharedTelemetryService.Acquire();
                try
                {
                    Thread.Sleep(800);
                    var s = SharedTelemetryService.ReadHardware();
                    var f = SharedTelemetryService.ReadFps();
                    Console.WriteLine($"CPU: {s.CpuName} | Load={s.CpuLoad:0}% | Temp={s.CpuTemp:0}°C | Clock={s.CpuClock:0} MHz");
                    Console.WriteLine($"GPU: {s.GpuName} | Load={s.GpuLoad:0}% | Temp={s.GpuTemp:0}°C | Clock={s.GpuClock:0} MHz | VRAM={s.GpuVramUsedMb:0}/{s.GpuVramTotalMb:0} MB");
                    Console.WriteLine($"RAM: Used={s.RamUsedGb:0.0} GB | Avail={s.RamAvailGb:0.0} GB | Load={s.RamLoad:0}%");
                    Console.WriteLine($"ETW Active={f.IsEtwActive} | ActiveApp={f.ActiveProcessName} | FPS={f.CurrentFps}");
                }
                finally
                {
                    SharedTelemetryService.Release();
                }
                return 0;

            case "--dump-sensors":
                var comp = new LibreHardwareMonitor.Hardware.Computer
                {
                    IsCpuEnabled = true,
                    IsGpuEnabled = true,
                    IsMemoryEnabled = true
                };
                comp.Open();
                foreach (var hw in comp.Hardware)
                {
                    hw.Update();
                    Console.WriteLine($"=== {hw.HardwareType}: {hw.Name} ===");
                    foreach (var s in hw.Sensors)
                    {
                        if (s.SensorType is LibreHardwareMonitor.Hardware.SensorType.Temperature
                            or LibreHardwareMonitor.Hardware.SensorType.Load
                            or LibreHardwareMonitor.Hardware.SensorType.Clock
                            or LibreHardwareMonitor.Hardware.SensorType.Data
                            or LibreHardwareMonitor.Hardware.SensorType.SmallData)
                        {
                            Console.WriteLine($"  [{s.SensorType,-11}] {s.Name,-30} = {s.Value}");
                        }
                    }
                }
                comp.Close();
                return 0;

            case "--uninstall":
                bool silent = args.Any(a => a.Equals("/SILENT", StringComparison.OrdinalIgnoreCase) || a.Equals("/S", StringComparison.OrdinalIgnoreCase));
                RunUninstall(silent);
                return 0;

            default:
                Console.WriteLine($"Unknown argument: {args[0]}. Use --help.");
                return 1;
        }
    }

    private static bool RunMasterMenu(bool isAdmin)
    {
        int selected = 0;

        while (true)
        {
            if (AppConfig.Current.UiDesign == UiDesignMode.Desktop && !Console.IsInputRedirected)
                return true;
            var pending = AppUpdater.PendingUpdate;
            string updateBadge = pending is not null
                ? L.T($" [Доступна {pending.TagName}!]", $" [{pending.TagName} available!]")
                : "";

            var items = new List<(string Id, string Label, ConsoleColor Color)>
            {
                ("cleaner", L.T("Очистка системы и мусора (Win11 Cleaner)", "System & Junk Cleaner (Win11 Cleaner)"), ConsoleColor.Cyan),
                ("startup", L.T("Менеджер автозагрузки и фоновых служб", "Startup & Background Services Manager"), ConsoleColor.White),
                ("health", L.T("Экспресс-диагностика ПК (Health Check)", "PC Express Health Check"), ConsoleColor.Green),
                ("duplicates", L.T("Поиск и удаление дубликатов файлов", "Duplicate Files Finder"), ConsoleColor.White),
                ("sorter", L.T("Умный сортировщик папки «Загрузки»", "Smart Downloads Folder Sorter"), ConsoleColor.White),
                ("empty_dirs", L.T("Автоудаление пустых папок", "Empty Folders Auto-Cleaner"), ConsoleColor.White),
                ("power_timer", L.T("Таймер автовыключения и спящего режима ПК", "PC Auto-Shutdown & Sleep Timer"), ConsoleColor.Yellow),
                ("antivirus", L.T("Антивирусный сканер (онлайн-база SHA-256)", "Antivirus Scanner (Online SHA-256 DB)"), ConsoleColor.Red),
                ("monitor", L.T("Игровой мониторинг / OSD-оверлей", "Game Monitor / OSD Overlay"), ConsoleColor.Green),
                ("winget", L.T("Центр обновлений программ (winget Менеджер)", "App Update Center (winget Manager)"), ConsoleColor.Cyan),
                ("uwp", L.T("Удаление встроенного софта (Appx / UWP)", "Appx / UWP Debloater"), ConsoleColor.Yellow),
                ("win11_power", L.T("Игровой и энергетический профиль [Только для Windows 11]", "Gaming & Power Profile [Windows 11 Only]"), ConsoleColor.Green),
                ("sandbox_wsl", L.T("Песочница (Sandbox) и сжатие WSL2 [Только для Windows 11]", "Windows Sandbox & WSL2 Compact [Windows 11 Only]"), ConsoleColor.White),
                ("updates", L.T("Проверить обновления (приложение и базы)", "Check Updates (App & Virus DB)") + updateBadge, pending is not null ? ConsoleColor.Green : ConsoleColor.Cyan),
                ("settings", L.T("Настройки приложения (тема, навигация, язык)", "App Settings (Theme, Navigation, Language)"), UiHelpers.AccentColor)
            };

            if (!isAdmin)
                items.Add(("admin", L.T("Перезапустить с правами Администратора (UAC)", "Restart as Administrator (UAC)"), ConsoleColor.Yellow));

            items.Add(("exit", L.T("Выход", "Exit"), ConsoleColor.DarkGray));

            var displayItems = items.Select(x => (x.Label, x.Color)).ToList();
            int choice = UiHelpers.ShowArrowMenu(
                $"{AppConfig.AppDisplayName.ToUpperInvariant()} v{AppConfig.CurrentVersion}",
                L.T("Главное меню", "Main Menu"),
                isAdmin,
                displayItems,
                ref selected,
                extraStatus: L.T("Модулей: 13", "Modules: 13"),
                infoLine: L.T("Выберите утилиту для запуска:", "Select a tool to launch:"));

            if (choice == -1)
            {
                GameMonitorMenu.StopOverlay();
                return false;
            }

            switch (items[choice].Id)
            {
                case "cleaner":
                    CleanerMenu.Run(isAdmin);
                    break;
                case "startup":
                    StartupManager.Run(isAdmin);
                    break;
                case "health":
                    HealthCheck.Run(isAdmin);
                    break;
                case "duplicates":
                    DuplicateFinder.Run(isAdmin);
                    break;
                case "sorter":
                    SmartSorter.Run(isAdmin);
                    break;
                case "empty_dirs":
                    EmptyFolderCleaner.Run(isAdmin);
                    break;
                case "power_timer":
                    PowerTimer.Run(isAdmin);
                    break;
                case "antivirus":
                    VirusScanner.Run(isAdmin);
                    break;
                case "monitor":
                    GameMonitorMenu.Run(isAdmin);
                    break;
                case "winget":
                    WingetManager.Run(isAdmin);
                    break;
                case "uwp":
                    UwpDebloater.Run(isAdmin);
                    break;
                case "win11_power":
                    Win11GamingPower.Run(isAdmin);
                    break;
                case "sandbox_wsl":
                    SandboxWslManager.Run(isAdmin);
                    break;
                case "updates":
                    AppUpdater.CheckAllUpdatesMenu(isAdmin);
                    break;
                case "settings":
                    AppSettingsMenu.Run(isAdmin);
                    break;
                case "admin":
                    UiHelpers.TryRestartAsAdmin();
                    break;
                case "exit":
                    GameMonitorMenu.StopOverlay();
                    return false;
            }
        }
    }

    private static void RunUninstall(bool silent)
    {
        if (!silent && !UiHelpers.Confirm(L.T(
            $"Удалить {AppConfig.AppDisplayName} с компьютера?",
            $"Uninstall {AppConfig.AppDisplayName} from this PC?")))
            return;

        try
        {
            VirusScanner.UninstallContextMenu();
            SystemTools.DeleteScheduledTask();

            string desktopLnk = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                $"{AppConfig.AppDisplayName}.lnk");
            if (File.Exists(desktopLnk)) File.Delete(desktopLnk);

            string startMenuDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                AppConfig.AppDisplayName);
            if (Directory.Exists(startMenuDir)) Directory.Delete(startMenuDir, true);

            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall\WinMasterTools", false);
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Win11MasterTools", false);

            string installDir = AppContext.BaseDirectory.TrimEnd('\\');
            Console.WriteLine(L.T("\n  Удаление завершается...", "\n  Completing uninstallation..."));

            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",
                $"/c timeout /t 2 /nobreak >nul & rmdir /s /q \"{installDir}\"")
            {
                WorkingDirectory = Path.GetTempPath(),
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error: {ex.Message}");
            if (!silent) UiHelpers.Pause();
        }
    }
}
