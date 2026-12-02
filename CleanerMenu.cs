using System.Diagnostics;
using System.Text;

namespace Win11Master;

public static class CleanerMenu
{
    public static void Run(bool isAdmin)
    {
        var categories = CleaningEngine.BuildCategories();
        var settings = CleaningEngine.LoadSettings(categories);
        int selectedIndex = 0;

        while (true)
        {
            int enabledCount = categories.Count(c => c.Enabled);
            int adminNeeded = categories.Count(c => c.Enabled && c.RequiresAdmin);
            long? knownTotal = categories.Where(c => c.Enabled && c.LastAnalyzedBytes.HasValue).Sum(c => c.LastAnalyzedBytes!.Value);
            bool hasAnalyzed = categories.Any(c => c.Enabled && c.LastAnalyzedBytes.HasValue);

            string info = L.T($"Выбрано категорий: {enabledCount} из {categories.Count}", $"Selected categories: {enabledCount} of {categories.Count}") +
                          (hasAnalyzed && knownTotal.HasValue ? L.T($" (оценка: {UiHelpers.FormatBytes(knownTotal.Value)})", $" (est: {UiHelpers.FormatBytes(knownTotal.Value)})") : "");
            if (!isAdmin && adminNeeded > 0)
                info += L.T($" | Внимание: {adminNeeded} требуют прав Админа", $" | Note: {adminNeeded} require Admin");

            string modeStatus = settings.DryRun
                ? L.T("Режим: Тест (Dry-Run)", "Mode: Dry-Run")
                : L.T("Режим: Очистка", "Mode: Clean");

            var items = new List<(string Label, ConsoleColor Color)>
            {
                (L.T("Анализ (подсчитать объём мусора без удаления)", "Analyze (calculate junk size without deleting)"), ConsoleColor.Cyan),
                (settings.DryRun
                    ? L.T("Запустить очистку [ТЕСТ / DRY-RUN]", "Run Cleanup [DRY-RUN]")
                    : L.T("Запустить очистку выбранных категорий", "Run Cleanup for selected categories"), ConsoleColor.Green),
                (L.T("Выбор категорий очистки и пресетов", "Select Categories & Presets"), ConsoleColor.White),
                (L.T("Поиск самых крупных файлов (Top-20)", "Find Largest Files (Top-20)"), ConsoleColor.White),
                (L.T("Настройки и белый список (исключения)", "Settings & Exclusions Whitelist"), ConsoleColor.White),
                (L.T("Планировщик автоочистки и инструменты Windows", "Scheduler & Windows Tools"), ConsoleColor.White),
                (L.T("Назад в Мастер-меню", "Back to Master Menu"), ConsoleColor.DarkGray)
            };

            int choice = UiHelpers.ShowArrowMenu(
                L.T("ОЧИСТКА СИСТЕМЫ", "SYSTEM CLEANER"),
                "Win11 Cleaner",
                isAdmin,
                items,
                ref selectedIndex,
                modeStatus,
                info);

            if (choice == -1 || choice == items.Count - 1)
            {
                CleaningEngine.SaveSettings(settings, categories);
                return;
            }

            switch (choice)
            {
                case 0: RunCleanup(categories, settings, isAdmin, analyzeOnly: true, pauseAfter: true); break;
                case 1: RunCleanup(categories, settings, isAdmin, analyzeOnly: false, pauseAfter: true); break;
                case 2: RunCategoriesMenu(categories, settings, isAdmin); break;
                case 3: RunLargeFilesMenu(isAdmin); break;
                case 4: RunSettingsMenu(categories, settings, isAdmin); break;
                case 5: RunToolsMenu(isAdmin); break;
            }
        }
    }

    public static void RunCliCleanup(bool analyzeOnly)
    {
        bool isAdmin = UiHelpers.IsAdministrator();
        var categories = CleaningEngine.BuildCategories();
        var settings = CleaningEngine.LoadSettings(categories);
        RunCleanup(categories, settings, isAdmin, analyzeOnly, pauseAfter: false);
    }

    private static void RunCategoriesMenu(List<CleanupCategory> categories, CleanerSettings settings, bool isAdmin)
    {
        int cursor = 0;

        while (true)
        {
            UiHelpers.DrawHeader(L.T("ОЧИСТКА СИСТЕМЫ", "SYSTEM CLEANER"), L.T("Выбор категорий и пресетов", "Categories & Presets"), isAdmin);

            for (int i = 0; i < categories.Count; i++)
            {
                var cat = categories[i];
                bool active = !Console.IsInputRedirected && i == cursor;
                string check = cat.Enabled ? "[x]" : "[ ]";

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

                Console.ForegroundColor = cat.Enabled ? ConsoleColor.Green : ConsoleColor.DarkGray;
                Console.Write($"{i + 1,2}. {check} ");

                Console.ForegroundColor = active ? ConsoleColor.White : (cat.Enabled ? ConsoleColor.White : ConsoleColor.Gray);
                Console.Write(cat.Name);

                if (cat.RequiresAdmin)
                {
                    Console.ForegroundColor = isAdmin ? ConsoleColor.DarkCyan : ConsoleColor.Yellow;
                    Console.Write(L.T(" [Админ]", " [Admin]"));
                }
                if (cat.IsHighRisk)
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.Write(L.T(" [Опасно]", " [High Risk]"));
                }
                if (cat.LastAnalyzedBytes.HasValue)
                {
                    Console.ForegroundColor = ConsoleColor.Cyan;
                    Console.Write($" ({UiHelpers.FormatBytes(cat.LastAnalyzedBytes.Value)})");
                }

                Console.ResetColor();
                Console.WriteLine();
            }

            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine($"\n  {L.T("Описание", "Description")}: {categories[cursor].Description}");
            Console.ResetColor();

            if (Console.IsInputRedirected)
            {
                Console.WriteLine("\n  [A] All  [N] None  [D] Default  [P] Presets  [0] Back");
                Console.Write("  Choice: ");
                string? raw = Console.ReadLine();
                if (raw is null) return;
                string input = raw.Trim();
                if (input == "0") { CleaningEngine.SaveSettings(settings, categories); return; }
                if (HandleCategoryShortcut(input, categories, settings, isAdmin)) continue;
                foreach (string part in input.Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries))
                {
                    if (int.TryParse(part, out int idx) && idx >= 1 && idx <= categories.Count)
                        categories[idx - 1].Enabled = !categories[idx - 1].Enabled;
                }
                CleaningEngine.SaveSettings(settings, categories);
                continue;
            }

            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine(L.T(
                "\n  [↑/↓] Выбор  [Пробел] Вкл/Выкл  [P] Пресеты  [A] Все  [N] Снять  [D] Сброс  [Enter/Esc] Назад",
                "\n  [↑/↓] Move   [Space] Toggle     [P] Presets  [A] All  [N] None   [D] Reset  [Enter/Esc] Back"));
            Console.ResetColor();

            var key = Console.ReadKey(intercept: true);
            switch (key.Key)
            {
                case ConsoleKey.UpArrow: cursor = (cursor - 1 + categories.Count) % categories.Count; break;
                case ConsoleKey.DownArrow: cursor = (cursor + 1) % categories.Count; break;
                case ConsoleKey.Spacebar:
                    categories[cursor].Enabled = !categories[cursor].Enabled;
                    CleaningEngine.SaveSettings(settings, categories);
                    break;
                case ConsoleKey.P: RunPresetsMenu(categories, settings, isAdmin); break;
                case ConsoleKey.A: HandleCategoryShortcut("A", categories, settings, isAdmin); break;
                case ConsoleKey.N: HandleCategoryShortcut("N", categories, settings, isAdmin); break;
                case ConsoleKey.D: HandleCategoryShortcut("D", categories, settings, isAdmin); break;
                case ConsoleKey.Enter:
                case ConsoleKey.Escape:
                    CleaningEngine.SaveSettings(settings, categories);
                    return;
            }
        }
    }

    private static bool HandleCategoryShortcut(string input, List<CleanupCategory> categories, CleanerSettings settings, bool isAdmin)
    {
        if (input.Equals("A", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var c in categories) c.Enabled = true;
            CleaningEngine.SaveSettings(settings, categories);
            return true;
        }
        if (input.Equals("N", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var c in categories) c.Enabled = false;
            CleaningEngine.SaveSettings(settings, categories);
            return true;
        }
        if (input.Equals("D", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var c in categories) c.Enabled = c.DefaultEnabled;
            CleaningEngine.SaveSettings(settings, categories);
            return true;
        }
        if (input.Equals("P", StringComparison.OrdinalIgnoreCase))
        {
            RunPresetsMenu(categories, settings, isAdmin);
            return true;
        }
        return false;
    }

    private static void RunPresetsMenu(List<CleanupCategory> categories, CleanerSettings settings, bool isAdmin)
    {
        var presets = CleaningEngine.GetPresets();
        UiHelpers.DrawHeader(L.T("ОЧИСТКА СИСТЕМЫ", "SYSTEM CLEANER"), L.T("Готовые пресеты", "Cleanup Presets"), isAdmin);

        for (int i = 0; i < presets.Count; i++)
        {
            UiHelpers.WriteMenuOption((i + 1).ToString(), presets[i].Name, ConsoleColor.Cyan);
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine($"      {presets[i].Description}");
            Console.ResetColor();
        }
        UiHelpers.WriteMenuOption("0", L.T("Назад", "Back"), ConsoleColor.DarkGray);

        Console.Write(L.T("\n  Выберите пресет: ", "\n  Select preset: "));
        string? raw = Console.ReadLine();
        if (raw is null) return;
        if (int.TryParse(raw.Trim(), out int idx) && idx >= 1 && idx <= presets.Count)
        {
            var chosen = new HashSet<string>(presets[idx - 1].CategoryIds, StringComparer.OrdinalIgnoreCase);
            foreach (var c in categories) c.Enabled = chosen.Contains(c.Id);
            CleaningEngine.SaveSettings(settings, categories);
            UiHelpers.WriteColored(L.T($"\n  Применён пресет: {presets[idx - 1].Name}\n", $"\n  Preset applied: {presets[idx - 1].Name}\n"), ConsoleColor.Green);
            UiHelpers.Pause();
        }
    }

    private static void RunLargeFilesMenu(bool isAdmin)
    {
        string? targetDir = UiHelpers.PromptFolderSelection(
            L.T("ОЧИСТКА СИСТЕМЫ", "SYSTEM CLEANER"),
            L.T("Поиск крупных файлов (Top-20)", "Largest Files Finder (Top-20)"),
            isAdmin);
        if (targetDir is null) return;

        Console.WriteLine(L.T($"\n  Сканирование: {targetDir}...\n", $"\n  Scanning: {targetDir}...\n"));
        using var cts = new CancellationTokenSource();
        var top = CleaningEngine.FindLargestFiles(targetDir, 20, count =>
        {
            if (!Console.IsOutputRedirected)
                Console.Write($"\r  {L.T("Проверено файлов", "Files checked")}: {count}   ");
        }, cts.Token);

        Console.WriteLine("\r" + new string(' ', 45));
        if (top.Count == 0)
        {
            Console.WriteLine(L.T("  Файлы не найдены.", "  No files found."));
        }
        else
        {
            Console.WriteLine(L.T("  №   Размер        Дата         Путь", "  #   Size          Date         Path"));
            Console.WriteLine("  " + new string('─', 74));
            for (int i = 0; i < top.Count; i++)
            {
                var f = top[i];
                Console.ForegroundColor = i < 3 ? ConsoleColor.Yellow : ConsoleColor.White;
                Console.WriteLine($"  {i + 1,2}. {UiHelpers.FormatBytes(f.SizeBytes),-12} {f.LastModified:yyyy-MM-dd}   {f.FullPath}");
                Console.ResetColor();
            }
        }
        UiHelpers.Pause();
    }

    private static void RunSettingsMenu(List<CleanupCategory> categories, CleanerSettings settings, bool isAdmin)
    {
        while (true)
        {
            UiHelpers.DrawHeader(L.T("ОЧИСТКА СИСТЕМЫ", "SYSTEM CLEANER"), L.T("Настройки", "Settings"), isAdmin);

            UiHelpers.WriteMenuOption("1", L.T($"Мин. возраст временных файлов: {settings.MinFileAgeHours} ч. (0 = всё)", $"Min temp file age: {settings.MinFileAgeHours}h (0 = all)"));
            UiHelpers.WriteMenuOption("2", L.T($"Тестовый режим (Dry-Run, без удаления): {OnOff(settings.DryRun)}", $"Dry-Run mode (no deletion): {OnOff(settings.DryRun)}"));
            UiHelpers.WriteMenuOption("3", L.T($"Запрашивать подтверждение перед очисткой: {OnOff(settings.ConfirmBeforeClean)}", $"Confirm before cleaning: {OnOff(settings.ConfirmBeforeClean)}"));
            UiHelpers.WriteMenuOption("4", L.T($"Останавливать wuauserv/bits при очистке обновлений: {OnOff(settings.StopUpdateServices)}", $"Stop wuauserv/bits for Windows Update cache: {OnOff(settings.StopUpdateServices)}"));
            UiHelpers.WriteMenuOption("5", L.T($"Записывать лог в cleaner.log (ротация {settings.MaxLogSizeMb} МБ): {OnOff(settings.WriteLogFile)}", $"Write cleaner.log (max {settings.MaxLogSizeMb} MB): {OnOff(settings.WriteLogFile)}"));
            UiHelpers.WriteMenuOption("6", L.T($"Белый список / исключения ({settings.ExcludedPatterns.Count} правил)", $"Exclusions whitelist ({settings.ExcludedPatterns.Count} rules)"));
            UiHelpers.WriteMenuOption("7", L.T("Сбросить настройки по умолчанию", "Reset to defaults"), ConsoleColor.Yellow);
            UiHelpers.WriteMenuOption("0", L.T("Назад", "Back"), ConsoleColor.DarkGray);

            Console.Write(L.T("\n  Выберите пункт: ", "\n  Select option: "));
            string? input = Console.ReadLine()?.Trim();
            if (input is null) return;

            switch (input)
            {
                case "1":
                    Console.Write(L.T("  Введите мин. возраст в часах (0 - 720): ", "  Enter min age in hours (0 - 720): "));
                    if (int.TryParse(Console.ReadLine()?.Trim(), out int hours) && hours >= 0 && hours <= 720)
                    {
                        settings.MinFileAgeHours = hours;
                        CleaningEngine.SaveSettings(settings, categories);
                    }
                    break;
                case "2": settings.DryRun = !settings.DryRun; CleaningEngine.SaveSettings(settings, categories); break;
                case "3": settings.ConfirmBeforeClean = !settings.ConfirmBeforeClean; CleaningEngine.SaveSettings(settings, categories); break;
                case "4": settings.StopUpdateServices = !settings.StopUpdateServices; CleaningEngine.SaveSettings(settings, categories); break;
                case "5": settings.WriteLogFile = !settings.WriteLogFile; CleaningEngine.SaveSettings(settings, categories); break;
                case "6": RunExclusionsMenu(categories, settings, isAdmin); break;
                case "7":
                    settings = new CleanerSettings
                    {
                        EnabledCategoryIds = categories.Where(c => c.DefaultEnabled).Select(c => c.Id).ToList()
                    };
                    foreach (var c in categories) c.Enabled = c.DefaultEnabled;
                    CleaningEngine.SaveSettings(settings, categories);
                    break;
                case "0": return;
            }
        }
    }

    private static void RunExclusionsMenu(List<CleanupCategory> categories, CleanerSettings settings, bool isAdmin)
    {
        while (true)
        {
            UiHelpers.DrawHeader(L.T("ОЧИСТКА СИСТЕМЫ", "SYSTEM CLEANER"), L.T("Белый список (Исключения)", "Exclusions Whitelist"), isAdmin);
            Console.WriteLine(L.T("  Файлы и папки, содержащие эти фрагменты или маски (*, ?), не удаляются:\n", "  Files/folders matching these patterns (*, ?) are never deleted:\n"));

            for (int i = 0; i < settings.ExcludedPatterns.Count; i++)
                Console.WriteLine($"  {i + 1,2}. {settings.ExcludedPatterns[i]}");

            if (settings.ExcludedPatterns.Count == 0)
                Console.WriteLine(L.T("  (список пуст)", "  (empty)"));

            Console.WriteLine();
            UiHelpers.WriteMenuOption("1", L.T("Добавить исключение (путь, часть имени или маска *.ext)", "Add exclusion (path, substring, or *.ext)"));
            UiHelpers.WriteMenuOption("2", L.T("Удалить исключение по номеру", "Remove exclusion by number"));
            UiHelpers.WriteMenuOption("0", L.T("Назад", "Back"), ConsoleColor.DarkGray);

            Console.Write(L.T("\n  Выбор: ", "\n  Choice: "));
            string? input = Console.ReadLine()?.Trim();
            if (input is null || input == "0") return;

            if (input == "1")
            {
                Console.Write(L.T("  Введите шаблон/путь: ", "  Enter pattern/path: "));
                string? pat = Console.ReadLine()?.Trim();
                if (!string.IsNullOrWhiteSpace(pat) && !settings.ExcludedPatterns.Contains(pat, StringComparer.OrdinalIgnoreCase))
                {
                    settings.ExcludedPatterns.Add(pat);
                    CleaningEngine.SaveSettings(settings, categories);
                }
            }
            else if (input == "2")
            {
                Console.Write(L.T("  Введите номер для удаления: ", "  Enter number to remove: "));
                if (int.TryParse(Console.ReadLine()?.Trim(), out int idx) && idx >= 1 && idx <= settings.ExcludedPatterns.Count)
                {
                    settings.ExcludedPatterns.RemoveAt(idx - 1);
                    CleaningEngine.SaveSettings(settings, categories);
                }
            }
        }
    }

    private static void RunToolsMenu(bool isAdmin)
    {
        while (true)
        {
            UiHelpers.DrawHeader(L.T("ОЧИСТКА СИСТЕМЫ", "SYSTEM CLEANER"), L.T("Планировщик и инструменты Windows", "Scheduler & Windows Tools"), isAdmin);

            bool taskExists = SystemTools.IsScheduledTaskExists();
            Console.Write(L.T("  Автоочистка по расписанию: ", "  Scheduled auto-clean: "));
            UiHelpers.WriteColored(
                taskExists ? L.T("ВКЛЮЧЕНА (раз в неделю, Вс 12:00)\n\n", "ENABLED (weekly, Sun 12:00)\n\n") : L.T("ВЫКЛЮЧЕНА\n\n", "DISABLED\n\n"),
                taskExists ? ConsoleColor.Green : ConsoleColor.DarkGray);

            UiHelpers.WriteMenuOption("1", taskExists
                ? L.T("Удалить задачу автоочистки из Планировщика Windows", "Remove auto-clean task from Task Scheduler")
                : L.T("Создать еженедельную автоочистку в Планировщике Windows", "Create weekly auto-clean task in Task Scheduler") + (isAdmin ? "" : L.T(" [Нужен Админ]", " [Admin]")));
            UiHelpers.WriteMenuOption("2", L.T("Очистка хранилища компонентов WinSxS (DISM)", "Clean WinSxS component store (DISM)") + (isAdmin ? "" : L.T(" [Нужен Админ]", " [Admin]")));
            UiHelpers.WriteMenuOption("3", L.T("Сброс кэша DNS (ipconfig /flushdns)", "Flush DNS cache (ipconfig /flushdns)"));
            UiHelpers.WriteMenuOption("4", L.T("Открыть стандартную «Очистку диска» Windows (cleanmgr)", "Open Windows Disk Cleanup (cleanmgr)"));
            UiHelpers.WriteMenuOption("0", L.T("Назад", "Back"), ConsoleColor.DarkGray);

            Console.Write(L.T("\n  Выберите инструмент: ", "\n  Select tool: "));
            string? input = Console.ReadLine()?.Trim();
            if (input is null) return;

            switch (input)
            {
                case "1":
                    if (taskExists)
                    {
                        var res = SystemTools.DeleteScheduledTask();
                        UiHelpers.WriteColored($"\n  {res.Message}\n", res.Success ? ConsoleColor.Green : ConsoleColor.Red);
                    }
                    else
                    {
                        string? exePath = Environment.ProcessPath;
                        if (string.IsNullOrEmpty(exePath)) break;
                        var res = SystemTools.CreateWeeklyTask(exePath);
                        UiHelpers.WriteColored($"\n  {res.Message}\n", res.Success ? ConsoleColor.Green : ConsoleColor.Red);
                    }
                    UiHelpers.Pause();
                    break;
                case "2":
                    if (!isAdmin)
                    {
                        UiHelpers.WriteColored(L.T("\n  Для DISM требуются права Администратора!\n", "\n  Administrator rights required for DISM!\n"), ConsoleColor.Red);
                        UiHelpers.Pause();
                        break;
                    }
                    Console.WriteLine(L.T("\n  Запуск DISM... Это может занять несколько минут.\n", "\n  Running DISM... This may take a few minutes.\n"));
                    RunShellTool("dism.exe", "/Online /Cleanup-Image /StartComponentCleanup");
                    UiHelpers.Pause();
                    break;
                case "3":
                    Console.WriteLine();
                    RunShellTool("ipconfig.exe", "/flushdns");
                    UiHelpers.Pause();
                    break;
                case "4":
                    try { Process.Start(new ProcessStartInfo("cleanmgr.exe") { UseShellExecute = true }); }
                    catch (Exception ex) { UiHelpers.WriteColored($"\n  {ex.Message}\n", ConsoleColor.Red); UiHelpers.Pause(); }
                    break;
                case "0":
                    return;
            }
        }
    }

    private static void RunCleanup(List<CleanupCategory> categories, CleanerSettings settings, bool isAdmin, bool analyzeOnly, bool pauseAfter)
    {
        var selected = categories.Where(c => c.Enabled).ToList();
        if (selected.Count == 0)
        {
            UiHelpers.WriteColored(L.T("\n  Не выбрано ни одной категории очистки!\n", "\n  No categories selected!\n"), ConsoleColor.Yellow);
            if (pauseAfter) UiHelpers.Pause();
            return;
        }

        bool isDry = analyzeOnly || settings.DryRun;

        if (!isDry && settings.ConfirmBeforeClean && pauseAfter)
        {
            if (selected.Any(c => c.IsHighRisk))
                UiHelpers.WriteColored(L.T("\n  ВНИМАНИЕ: выбраны категории повышенного риска (например, Windows.old)!\n", "\n  WARNING: High-risk categories selected (e.g. Windows.old)!\n"), ConsoleColor.Red);

            if (!UiHelpers.Confirm(L.T($"Будет выполнена очистка {selected.Count} категорий. Продолжить?", $"Clean {selected.Count} selected categories?")))
                return;
        }

        UiHelpers.DrawHeader(L.T("ОЧИСТКА СИСТЕМЫ", "SYSTEM CLEANER"), isDry ? L.T("Анализ (без удаления)", "Analysis (Dry-Run)") : L.T("Очистка системы", "Cleaning System"), isAdmin);

        var logBuilder = new StringBuilder();
        if (settings.WriteLogFile && !isDry)
            logBuilder.AppendLine($"=== Cleanup started: {DateTime.Now:yyyy-MM-dd HH:mm:ss} (Admin={isAdmin}) ===");

        long totalFound = 0, totalFreed = 0;
        int totalFilesFound = 0, totalFilesDeleted = 0;

        foreach (var cat in selected)
        {
            Console.Write($"  • {cat.Name} ... ");
            var stats = CleaningEngine.ProcessCategory(
                cat, settings, analyzeOnly, isAdmin,
                onProgress: (files, bytes) =>
                {
                    if (!Console.IsOutputRedirected)
                        Console.Write($"\r  • {cat.Name} ... [{files}, {UiHelpers.FormatBytes(bytes)}]   ");
                },
                logLine: line =>
                {
                    if (settings.WriteLogFile && !isDry)
                        logBuilder.AppendLine(line);
                });

            if (!Console.IsOutputRedirected)
                Console.Write($"\r  • {cat.Name} ... ");

            totalFound += stats.BytesFound;
            totalFreed += stats.BytesFreed;
            totalFilesFound += stats.FilesFound;
            totalFilesDeleted += stats.FilesDeleted;

            if (!string.IsNullOrEmpty(stats.Note))
                UiHelpers.WriteColored($"{stats.Note}\n", ConsoleColor.Yellow);
            else if (isDry)
                UiHelpers.WriteColored(L.T($"найдено {UiHelpers.FormatBytes(stats.BytesFound)} ({stats.FilesFound} файл.)        \n", $"found {UiHelpers.FormatBytes(stats.BytesFound)} ({stats.FilesFound} files)        \n"), ConsoleColor.Cyan);
            else
                UiHelpers.WriteColored(L.T($"освобождено {UiHelpers.FormatBytes(stats.BytesFreed)} (удалено {stats.FilesDeleted}, занято {stats.FilesSkippedLocked})   \n", $"freed {UiHelpers.FormatBytes(stats.BytesFreed)} (deleted {stats.FilesDeleted}, locked {stats.FilesSkippedLocked})   \n"), ConsoleColor.Green);
        }

        Console.WriteLine("\n  " + new string('─', 64));
        if (isDry)
        {
            UiHelpers.WriteColored(L.T($"  ИТОГО К ОЧИСТКЕ: {UiHelpers.FormatBytes(totalFound)} ({totalFilesFound} файлов)\n", $"  TOTAL TO CLEAN: {UiHelpers.FormatBytes(totalFound)} ({totalFilesFound} files)\n"), ConsoleColor.Cyan);
        }
        else
        {
            UiHelpers.WriteColored(L.T($"  ИТОГО ОСВОБОЖДЕНО: {UiHelpers.FormatBytes(totalFreed)} (удалено {totalFilesDeleted} файлов)\n", $"  TOTAL FREED: {UiHelpers.FormatBytes(totalFreed)} ({totalFilesDeleted} files deleted)\n"), ConsoleColor.Green);
            if (settings.WriteLogFile)
            {
                logBuilder.AppendLine($"=== Total freed: {UiHelpers.FormatBytes(totalFreed)}, files: {totalFilesDeleted} ===\n");
                CleaningEngine.WriteLogWithRotation(logBuilder.ToString(), settings.MaxLogSizeMb);
            }
        }

        if (pauseAfter) UiHelpers.Pause();
    }

    private static void RunShellTool(string fileName, string arguments)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo(fileName, arguments) { UseShellExecute = false });
            proc?.WaitForExit();
        }
        catch (Exception ex)
        {
            UiHelpers.WriteColored($"  {ex.Message}\n", ConsoleColor.Red);
        }
    }

    private static string OnOff(bool value) => value ? L.T("ВКЛ", "ON") : L.T("ВЫКЛ", "OFF");
}
