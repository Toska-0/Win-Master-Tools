using System.Text;

namespace Win11Master;

internal static class Program
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.InputEncoding = Encoding.UTF8;

        AppConfig.Load();
        Console.Title = $"{AppConfig.AppDisplayName} v{AppConfig.CurrentVersion}";

        if (args.Length > 0)
            return HandleCliArgs(args);

        RunMasterMenu();
        return 0;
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
                Console.WriteLine("  Win11MasterTools.exe                  Interactive menu / Интерактивное меню");
                Console.WriteLine("  Win11MasterTools.exe --analyze        Analyze junk files / Анализ мусора");
                Console.WriteLine("  Win11MasterTools.exe --clean          Clean junk files / Очистка мусора");
                Console.WriteLine("  Win11MasterTools.exe --health         PC Health Check / Диагностика ПК");
                Console.WriteLine("  Win11MasterTools.exe --sort-downloads Sort Downloads / Сортировка Загрузок");
                Console.WriteLine("  Win11MasterTools.exe --scan <path>    Scan file or folder / Проверить файл или папку");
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
                using (var hw = new HardwareSensorEngine())
                using (var fps = new EtwFpsCounter())
                {
                    fps.Start();
                    Thread.Sleep(800);
                    var s = hw.ReadSnapshot();
                    var f = fps.GetSnapshot();
                    Console.WriteLine($"CPU: {s.CpuName} | Load={s.CpuLoad:0}% | Temp={s.CpuTemp:0}°C | Clock={s.CpuClock:0} MHz");
                    Console.WriteLine($"GPU: {s.GpuName} | Load={s.GpuLoad:0}% | Temp={s.GpuTemp:0}°C | Clock={s.GpuClock:0} MHz | VRAM={s.GpuVramUsedMb:0}/{s.GpuVramTotalMb:0} MB");
                    Console.WriteLine($"RAM: Used={s.RamUsedGb:0.0} GB | Avail={s.RamAvailGb:0.0} GB | Load={s.RamLoad:0}%");
                    Console.WriteLine($"ETW Active={f.IsEtwActive} | ActiveApp={f.ActiveProcessName} | FPS={f.CurrentFps}");
                }
                return 0;

            default:
                Console.WriteLine($"Unknown argument: {args[0]}. Use --help.");
                return 1;
        }
    }

    private static void RunMasterMenu()
    {
        bool isAdmin = UiHelpers.IsAdministrator();
        AppUpdater.AutoCheckOnStartup(isAdmin);

        int selected = 0;

        while (true)
        {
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
                ("updates", L.T("Проверить обновления (приложение и базы)", "Check Updates (App & Virus DB)"), ConsoleColor.Cyan),
                ("language", L.T("Язык / Language: Русский (переключить на EN)", "Language / Язык: English (switch to RU)"), ConsoleColor.Magenta)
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
                extraStatus: L.T("Модулей: 9", "Modules: 9"),
                infoLine: L.T("Выберите утилиту для запуска:", "Select a tool to launch:"));

            if (choice == -1) return;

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
                case "updates":
                    AppUpdater.CheckAllUpdatesMenu(isAdmin);
                    break;
                case "language":
                    L.Toggle();
                    break;
                case "admin":
                    UiHelpers.TryRestartAsAdmin();
                    break;
                case "exit":
                    return;
            }
        }
    }
}
