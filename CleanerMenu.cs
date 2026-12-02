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

            string info = $"Выбрано категорий: {enabledCount} из {categories.Count}" +
                          (hasAnalyzed && knownTotal.HasValue ? $" (оценка: {UiHelpers.FormatBytes(knownTotal.Value)})" : "");
            if (!isAdmin && adminNeeded > 0)
                info += $" | Внимание: {adminNeeded} требуют прав Админа";

            string modeStatus = settings.DryRun ? "Режим: Тест (Dry-Run)" : "Режим: Очистка";

            var items = new List<(string Label, ConsoleColor Color)>
            {
                ("Анализ (подсчитать объём мусора без удаления)", ConsoleColor.Cyan),
                (settings.DryRun ? "Запустить очистку [ТЕСТ / DRY-RUN]" : "Запустить очистку выбранных категорий", ConsoleColor.Green),
                ("Выбор категорий очистки и пресетов", ConsoleColor.White),
                ("Поиск самых крупных файлов (Top-20)", ConsoleColor.White),
                ("Настройки и белый список (исключения)", ConsoleColor.White),
                ("Планировщик автоочистки и инструменты Windows", ConsoleColor.White),
                ("Назад в Мастер-меню", ConsoleColor.DarkGray)
            };

            int choice = UiHelpers.ShowArrowMenu("ОЧИСТКА СИСТЕМЫ", "Win11 Cleaner", isAdmin, items, ref selectedIndex, modeStatus, info);
            if (choice == -1 || choice == items.Count - 1)
            {
                CleaningEngine.SaveSettings(settings, categories);
                return;
            }

            switch (choice)
            {
                case 0:
                    RunCleanup(categories, settings, isAdmin, analyzeOnly: true, pauseAfter: true);
                    break;
                case 1:
                    RunCleanup(categories, settings, isAdmin, analyzeOnly: false, pauseAfter: true);
                    break;
                case 2:
                    RunCategoriesMenu(categories, settings, isAdmin);
                    break;
                case 3:
                    RunLargeFilesMenu(isAdmin);
                    break;
                case 4:
                    RunSettingsMenu(categories, settings, isAdmin);
                    break;
                case 5:
                    RunToolsMenu(isAdmin);
                    break;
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
            UiHelpers.DrawHeader("ОЧИСТКА СИСТЕМЫ", "Выбор категорий и пресетов", isAdmin);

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
                    Console.Write(" [Админ]");
                }
                if (cat.IsHighRisk)
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.Write(" [Опасно]");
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
            Console.WriteLine($"\n  Описание: {categories[cursor].Description}");
            Console.ResetColor();

            if (Console.IsInputRedirected)
            {
                Console.WriteLine("\n  [A] Все  [N] Снять все  [D] По умолчанию  [P] Пресеты  [0] Назад");
                Console.Write("  Ваш выбор: ");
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
            Console.WriteLine("\n  [↑/↓] Выбор  [Пробел] Вкл/Выкл  [P] Пресеты  [A] Все  [N] Снять  [D] Сброс  [Enter/Esc] Назад");
            Console.ResetColor();

            var key = Console.ReadKey(intercept: true);
            switch (key.Key)
            {
                case ConsoleKey.UpArrow:
                    cursor = (cursor - 1 + categories.Count) % categories.Count;
                    break;
                case ConsoleKey.DownArrow:
                    cursor = (cursor + 1) % categories.Count;
                    break;
                case ConsoleKey.Spacebar:
                    categories[cursor].Enabled = !categories[cursor].Enabled;
                    CleaningEngine.SaveSettings(settings, categories);
                    break;
                case ConsoleKey.P:
                    RunPresetsMenu(categories, settings, isAdmin);
                    break;
                case ConsoleKey.A:
                    HandleCategoryShortcut("A", categories, settings, isAdmin);
                    break;
                case ConsoleKey.N:
                    HandleCategoryShortcut("N", categories, settings, isAdmin);
                    break;
                case ConsoleKey.D:
                    HandleCategoryShortcut("D", categories, settings, isAdmin);
                    break;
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
        UiHelpers.DrawHeader("ОЧИСТКА СИСТЕМЫ", "Готовые пресеты", isAdmin);

        for (int i = 0; i < presets.Count; i++)
        {
            UiHelpers.WriteMenuOption((i + 1).ToString(), presets[i].Name, ConsoleColor.Cyan);
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine($"      {presets[i].Description}");
            Console.ResetColor();
        }
        UiHelpers.WriteMenuOption("0", "Назад", ConsoleColor.DarkGray);

        Console.Write("\n  Выберите пресет: ");
        string? raw = Console.ReadLine();
        if (raw is null) return;
        if (int.TryParse(raw.Trim(), out int idx) && idx >= 1 && idx <= presets.Count)
        {
            var chosen = new HashSet<string>(presets[idx - 1].CategoryIds, StringComparer.OrdinalIgnoreCase);
            foreach (var c in categories) c.Enabled = chosen.Contains(c.Id);
            CleaningEngine.SaveSettings(settings, categories);
            UiHelpers.WriteColored($"\n  Применён пресет: {presets[idx - 1].Name}\n", ConsoleColor.Green);
            UiHelpers.Pause();
        }
    }

    private static void RunLargeFilesMenu(bool isAdmin)
    {
        string? targetDir = UiHelpers.PromptFolderSelection("ОЧИСТКА СИСТЕМЫ", "Поиск крупных файлов (Top-20)", isAdmin);
        if (targetDir is null) return;

        Console.WriteLine($"\n  Сканирование: {targetDir}...\n");
        using var cts = new CancellationTokenSource();
        var top = CleaningEngine.FindLargestFiles(targetDir, 20, count =>
        {
            if (!Console.IsOutputRedirected)
                Console.Write($"\r  Проверено файлов: {count}   ");
        }, cts.Token);

        Console.WriteLine("\r" + new string(' ', 45));
        if (top.Count == 0)
        {
            Console.WriteLine("  Файлы не найдены.");
        }
        else
        {
            Console.WriteLine("  №   Размер        Дата         Путь");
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
            UiHelpers.DrawHeader("ОЧИСТКА СИСТЕМЫ", "Настройки", isAdmin);

            UiHelpers.WriteMenuOption("1", $"Мин. возраст временных файлов: {settings.MinFileAgeHours} ч. (0 = удалять всё)");
            UiHelpers.WriteMenuOption("2", $"Тестовый режим (Dry-Run, без удаления): {OnOff(settings.DryRun)}");
            UiHelpers.WriteMenuOption("3", $"Запрашивать подтверждение перед очисткой: {OnOff(settings.ConfirmBeforeClean)}");
            UiHelpers.WriteMenuOption("4", $"Останавливать службы wuauserv/bits при очистке обновлений: {OnOff(settings.StopUpdateServices)}");
            UiHelpers.WriteMenuOption("5", $"Записывать лог в cleaner.log (ротация {settings.MaxLogSizeMb} МБ): {OnOff(settings.WriteLogFile)}");
            UiHelpers.WriteMenuOption("6", $"Белый список / исключения ({settings.ExcludedPatterns.Count} правил)");
            UiHelpers.WriteMenuOption("7", "Сбросить настройки по умолчанию", ConsoleColor.Yellow);
            UiHelpers.WriteMenuOption("0", "Назад", ConsoleColor.DarkGray);

            Console.Write("\n  Выберите пункт: ");
            string? input = Console.ReadLine()?.Trim();
            if (input is null) return;

            switch (input)
            {
                case "1":
                    Console.Write("  Введите минимальный возраст файла в часах (0 - 720): ");
                    if (int.TryParse(Console.ReadLine()?.Trim(), out int hours) && hours >= 0 && hours <= 720)
                    {
                        settings.MinFileAgeHours = hours;
                        CleaningEngine.SaveSettings(settings, categories);
                    }
                    break;
                case "2":
                    settings.DryRun = !settings.DryRun;
                    CleaningEngine.SaveSettings(settings, categories);
                    break;
                case "3":
                    settings.ConfirmBeforeClean = !settings.ConfirmBeforeClean;
                    CleaningEngine.SaveSettings(settings, categories);
                    break;
                case "4":
                    settings.StopUpdateServices = !settings.StopUpdateServices;
                    CleaningEngine.SaveSettings(settings, categories);
                    break;
                case "5":
                    settings.WriteLogFile = !settings.WriteLogFile;
                    CleaningEngine.SaveSettings(settings, categories);
                    break;
                case "6":
                    RunExclusionsMenu(categories, settings, isAdmin);
                    break;
                case "7":
                    settings = new CleanerSettings
                    {
                        EnabledCategoryIds = categories.Where(c => c.DefaultEnabled).Select(c => c.Id).ToList()
                    };
                    foreach (var c in categories) c.Enabled = c.DefaultEnabled;
                    CleaningEngine.SaveSettings(settings, categories);
                    break;
                case "0":
                    return;
            }
        }
    }

    private static void RunExclusionsMenu(List<CleanupCategory> categories, CleanerSettings settings, bool isAdmin)
    {
        while (true)
        {
            UiHelpers.DrawHeader("ОЧИСТКА СИСТЕМЫ", "Белый список (Исключения)", isAdmin);
            Console.WriteLine("  Файлы и папки, содержащие эти фрагменты или маски (*, ?), никогда не удаляются:\n");

            for (int i = 0; i < settings.ExcludedPatterns.Count; i++)
                Console.WriteLine($"  {i + 1,2}. {settings.ExcludedPatterns[i]}");

            if (settings.ExcludedPatterns.Count == 0)
                Console.WriteLine("  (список пуст)");

            Console.WriteLine();
            UiHelpers.WriteMenuOption("1", "Добавить исключение (путь, часть имени или маска *.ext)");
            UiHelpers.WriteMenuOption("2", "Удалить исключение по номеру");
            UiHelpers.WriteMenuOption("0", "Назад", ConsoleColor.DarkGray);

            Console.Write("\n  Выбор: ");
            string? input = Console.ReadLine()?.Trim();
            if (input is null || input == "0") return;

            if (input == "1")
            {
                Console.Write("  Введите шаблон/путь: ");
                string? pat = Console.ReadLine()?.Trim();
                if (!string.IsNullOrWhiteSpace(pat) && !settings.ExcludedPatterns.Contains(pat, StringComparer.OrdinalIgnoreCase))
                {
                    settings.ExcludedPatterns.Add(pat);
                    CleaningEngine.SaveSettings(settings, categories);
                }
            }
            else if (input == "2")
            {
                Console.Write("  Введите номер для удаления: ");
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
            UiHelpers.DrawHeader("ОЧИСТКА СИСТЕМЫ", "Планировщик и инструменты Windows", isAdmin);

            bool taskExists = SystemTools.IsScheduledTaskExists();
            Console.Write("  Автоочистка по расписанию: ");
            UiHelpers.WriteColored(taskExists ? "ВКЛЮЧЕНА (раз в неделю, Вс 12:00)\n\n" : "ВЫКЛЮЧЕНА\n\n",
                taskExists ? ConsoleColor.Green : ConsoleColor.DarkGray);

            UiHelpers.WriteMenuOption("1", taskExists
                ? "Удалить задачу автоочистки из Планировщика Windows"
                : "Создать еженедельную автоочистку в Планировщике Windows" + (isAdmin ? "" : " [Нужен Админ]"));
            UiHelpers.WriteMenuOption("2", "Очистка хранилища компонентов WinSxS (DISM /StartComponentCleanup)" + (isAdmin ? "" : " [Нужен Админ]"));
            UiHelpers.WriteMenuOption("3", "Сброс кэша DNS (ipconfig /flushdns)");
            UiHelpers.WriteMenuOption("4", "Открыть стандартную «Очистку диска» Windows (cleanmgr)");
            UiHelpers.WriteMenuOption("0", "Назад", ConsoleColor.DarkGray);

            Console.Write("\n  Выберите инструмент: ");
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
                        UiHelpers.WriteColored("\n  Для DISM требуются права Администратора!\n", ConsoleColor.Red);
                        UiHelpers.Pause();
                        break;
                    }
                    Console.WriteLine("\n  Запуск DISM... Это может занять несколько минут.\n");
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
                    catch (Exception ex) { UiHelpers.WriteColored($"\n  Ошибка: {ex.Message}\n", ConsoleColor.Red); UiHelpers.Pause(); }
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
            UiHelpers.WriteColored("\n  Не выбрано ни одной категории очистки!\n", ConsoleColor.Yellow);
            if (pauseAfter) UiHelpers.Pause();
            return;
        }

        bool isDry = analyzeOnly || settings.DryRun;

        if (!isDry && settings.ConfirmBeforeClean && pauseAfter)
        {
            if (selected.Any(c => c.IsHighRisk))
                UiHelpers.WriteColored("\n  ВНИМАНИЕ: выбраны категории повышенного риска (например, Windows.old)!\n", ConsoleColor.Red);

            if (!UiHelpers.Confirm($"Будет выполнена очистка {selected.Count} категорий. Продолжить?"))
                return;
        }

        UiHelpers.DrawHeader("ОЧИСТКА СИСТЕМЫ", isDry ? "Анализ (без удаления)" : "Очистка системы", isAdmin);

        var logBuilder = new StringBuilder();
        if (settings.WriteLogFile && !isDry)
            logBuilder.AppendLine($"=== Запуск очистки: {DateTime.Now:yyyy-MM-dd HH:mm:ss} (Admin={isAdmin}) ===");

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
                        Console.Write($"\r  • {cat.Name} ... [{files} файл., {UiHelpers.FormatBytes(bytes)}]   ");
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
                UiHelpers.WriteColored($"найдено {UiHelpers.FormatBytes(stats.BytesFound)} ({stats.FilesFound} файл.)        \n", ConsoleColor.Cyan);
            else
                UiHelpers.WriteColored($"освобождено {UiHelpers.FormatBytes(stats.BytesFreed)} (удалено {stats.FilesDeleted}, занято {stats.FilesSkippedLocked})   \n", ConsoleColor.Green);
        }

        Console.WriteLine("\n  " + new string('─', 64));
        if (isDry)
        {
            UiHelpers.WriteColored($"  ИТОГО К ОЧИСТКЕ: {UiHelpers.FormatBytes(totalFound)} ({totalFilesFound} файлов)\n", ConsoleColor.Cyan);
        }
        else
        {
            UiHelpers.WriteColored($"  ИТОГО ОСВОБОЖДЕНО: {UiHelpers.FormatBytes(totalFreed)} (удалено {totalFilesDeleted} файлов)\n", ConsoleColor.Green);
            if (settings.WriteLogFile)
            {
                logBuilder.AppendLine($"=== Итог: освобождено {UiHelpers.FormatBytes(totalFreed)}, файлов {totalFilesDeleted} ===\n");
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
            UiHelpers.WriteColored($"  Ошибка выполнения {fileName}: {ex.Message}\n", ConsoleColor.Red);
        }
    }

    private static string OnOff(bool value) => value ? "ВКЛ" : "ВЫКЛ";
}
