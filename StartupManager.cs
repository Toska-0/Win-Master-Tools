using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace Win11Master;

public sealed record StartupItem(string Source, string Name, string Command, bool IsMachineWide);

public sealed record ServiceEntry(string Name, string DisplayName, string State);

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(List<StartupItem>))]
internal partial class StartupJsonContext : JsonSerializerContext
{
}

public static class StartupManager
{
    private const string RunSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private static string BackupPath => Path.Combine(AppContext.BaseDirectory, "startup_backup.json");

    public static void Run(bool isAdmin)
    {
        int selected = 0;
        while (true)
        {
            var items = new List<(string Label, ConsoleColor Color)>
            {
                (L.T("Программы в автозагрузке (Реестр + Папка Startup)", "Startup Programs (Registry + Startup Folder)"), ConsoleColor.Cyan),
                (L.T("Восстановить отключённые из бэкапа (startup_backup.json)", "Restore disabled items from backup (startup_backup.json)"), ConsoleColor.Green),
                (L.T("Управление фоновыми службами Windows", "Manage Windows Background Services"), ConsoleColor.White),
                (L.T("Назад в Мастер-меню", "Back to Master Menu"), ConsoleColor.DarkGray)
            };

            int choice = UiHelpers.ShowArrowMenu(
                L.T("МЕНЕДЖЕР АВТОЗАГРУЗКИ И СЛУЖБ", "STARTUP & SERVICES MANAGER"),
                L.T("Главное меню модуля", "Module Menu"),
                isAdmin,
                items,
                ref selected);
            if (choice == -1 || choice == items.Count - 1) return;

            switch (choice)
            {
                case 0: ManageStartupItems(isAdmin); break;
                case 1: RestoreFromBackup(isAdmin); break;
                case 2: ManageServices(isAdmin); break;
            }
        }
    }

    private static List<StartupItem> LoadStartupItems()
    {
        var list = new List<StartupItem>();
        ReadRegistryRun(Registry.CurrentUser, "HKCU\\Run", false, list);
        ReadRegistryRun(Registry.LocalMachine, "HKLM\\Run", true, list);
        ReadStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Startup (User)", false, list);
        ReadStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "Startup (All)", true, list);
        return list;
    }

    private static void ReadRegistryRun(RegistryKey root, string label, bool machineWide, List<StartupItem> list)
    {
        try
        {
            using var key = root.OpenSubKey(RunSubKey, false);
            if (key is null) return;
            foreach (string name in key.GetValueNames())
            {
                string val = key.GetValue(name)?.ToString() ?? "";
                list.Add(new StartupItem(label, name, val, machineWide));
            }
        }
        catch { }
    }

    private static void ReadStartupFolder(string folder, string label, bool machineWide, List<StartupItem> list)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
        try
        {
            foreach (string file in Directory.GetFiles(folder))
            {
                string name = Path.GetFileName(file);
                if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                list.Add(new StartupItem(label, name, file, machineWide));
            }
        }
        catch { }
    }

    private static void ManageStartupItems(bool isAdmin)
    {
        while (true)
        {
            var items = LoadStartupItems();
            UiHelpers.DrawHeader(L.T("МЕНЕДЖЕР АВТОЗАГРУЗКИ", "STARTUP MANAGER"), L.T("Активные элементы автозапуска", "Active Startup Items"), isAdmin);

            if (items.Count == 0)
            {
                Console.WriteLine(L.T("  Элементы автозагрузки не найдены.", "  No startup items found."));
                UiHelpers.Pause();
                return;
            }

            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                Console.ForegroundColor = ConsoleColor.DarkCyan;
                Console.Write($"  {i + 1,2}. ");
                Console.ForegroundColor = it.IsMachineWide ? ConsoleColor.Yellow : ConsoleColor.Green;
                Console.Write($"[{it.Source}] ");
                Console.ForegroundColor = ConsoleColor.White;
                Console.WriteLine(it.Name);
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.WriteLine($"      {it.Command}");
                Console.ResetColor();
            }

            Console.WriteLine(L.T(
                "\n  Введите номер элемента для отключения (сохранится в бэкап), или [0] Назад:",
                "\n  Enter item number to disable (saved to backup), or [0] Back:"));
            Console.Write(L.T("  Выбор: ", "  Choice: "));
            string? raw = Console.ReadLine()?.Trim();
            if (string.IsNullOrEmpty(raw) || raw == "0") return;

            if (int.TryParse(raw, out int idx) && idx >= 1 && idx <= items.Count)
            {
                var target = items[idx - 1];
                if (target.IsMachineWide && !isAdmin)
                {
                    UiHelpers.WriteColored(L.T("\n  Для изменения системной автозагрузки требуются права Администратора!\n", "\n  Administrator rights required for machine-wide startup!\n"), ConsoleColor.Red);
                    UiHelpers.Pause();
                    continue;
                }

                if (UiHelpers.Confirm(L.T($"Отключить «{target.Name}» из автозагрузки?", $"Disable \"{target.Name}\" from startup?")))
                    DisableStartupItem(target);
            }
        }
    }

    private static void DisableStartupItem(StartupItem item)
    {
        try
        {
            var backup = LoadBackup();
            if (!backup.Any(b => b.Source == item.Source && b.Name == item.Name))
            {
                backup.Add(item);
                File.WriteAllText(BackupPath, JsonSerializer.Serialize(backup, StartupJsonContext.Default.ListStartupItem), Encoding.UTF8);
            }

            if (item.Source.StartsWith("HKCU"))
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunSubKey, true);
                key?.DeleteValue(item.Name, false);
            }
            else if (item.Source.StartsWith("HKLM"))
            {
                using var key = Registry.LocalMachine.OpenSubKey(RunSubKey, true);
                key?.DeleteValue(item.Name, false);
            }
            else if (File.Exists(item.Command))
            {
                UiHelpers.MoveToRecycleBin(item.Command);
            }

            UiHelpers.WriteColored(L.T("\n  Элемент отключён и сохранён в startup_backup.json.\n", "\n  Item disabled and saved to startup_backup.json.\n"), ConsoleColor.Green);
        }
        catch (Exception ex)
        {
            UiHelpers.WriteColored($"\n  {ex.Message}\n", ConsoleColor.Red);
        }
        UiHelpers.Pause();
    }

    private static List<StartupItem> LoadBackup()
    {
        if (!File.Exists(BackupPath)) return new();
        try
        {
            string json = File.ReadAllText(BackupPath, Encoding.UTF8);
            return JsonSerializer.Deserialize(json, StartupJsonContext.Default.ListStartupItem) ?? new();
        }
        catch { return new(); }
    }

    private static void RestoreFromBackup(bool isAdmin)
    {
        while (true)
        {
            var backup = LoadBackup();
            UiHelpers.DrawHeader(L.T("МЕНЕДЖЕР АВТОЗАГРУЗКИ", "STARTUP MANAGER"), L.T("Восстановление из бэкапа", "Restore from Backup"), isAdmin);

            if (backup.Count == 0)
            {
                Console.WriteLine(L.T("  Бэкап пуст (startup_backup.json не содержит записей).", "  Backup is empty."));
                UiHelpers.Pause();
                return;
            }

            for (int i = 0; i < backup.Count; i++)
            {
                Console.WriteLine($"  {i + 1,2}. [{backup[i].Source}] {backup[i].Name}");
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.WriteLine($"      {backup[i].Command}");
                Console.ResetColor();
            }

            Console.Write(L.T("\n  Введите номер для восстановления в реестр (или [0] Назад): ", "\n  Enter number to restore (or [0] Back): "));
            string? raw = Console.ReadLine()?.Trim();
            if (string.IsNullOrEmpty(raw) || raw == "0") return;

            if (int.TryParse(raw, out int idx) && idx >= 1 && idx <= backup.Count)
            {
                var item = backup[idx - 1];
                if (item.Source.StartsWith("Startup"))
                {
                    UiHelpers.WriteColored(L.T("\n  Ярлыки из папки Startup восстанавливаются из Корзины Windows.\n", "\n  Startup folder shortcuts can be restored from Recycle Bin.\n"), ConsoleColor.Yellow);
                    UiHelpers.Pause();
                    continue;
                }
                if (item.IsMachineWide && !isAdmin)
                {
                    UiHelpers.WriteColored(L.T("\n  Требуются права Администратора!\n", "\n  Administrator rights required!\n"), ConsoleColor.Red);
                    UiHelpers.Pause();
                    continue;
                }

                try
                {
                    var root = item.Source.StartsWith("HKLM") ? Registry.LocalMachine : Registry.CurrentUser;
                    using var key = root.OpenSubKey(RunSubKey, true);
                    key?.SetValue(item.Name, item.Command);

                    backup.RemoveAt(idx - 1);
                    File.WriteAllText(BackupPath, JsonSerializer.Serialize(backup, StartupJsonContext.Default.ListStartupItem), Encoding.UTF8);
                    UiHelpers.WriteColored(L.T("\n  Восстановлено!\n", "\n  Restored!\n"), ConsoleColor.Green);
                }
                catch (Exception ex)
                {
                    UiHelpers.WriteColored($"\n  {ex.Message}\n", ConsoleColor.Red);
                }
                UiHelpers.Pause();
            }
        }
    }

    private static void ManageServices(bool isAdmin)
    {
        UiHelpers.DrawHeader(L.T("МЕНЕДЖЕР СЛУЖБ", "SERVICES MANAGER"), L.T("Поиск и управление службами", "Search & Manage Services"), isAdmin);
        Console.Write(L.T("  Введите часть имени службы (Enter = показать работающие): ", "  Filter by service name (Enter = running services): "));
        string filter = Console.ReadLine()?.Trim() ?? "";

        var services = QueryServices(filter);
        if (services.Count == 0)
        {
            UiHelpers.WriteColored(L.T("\n  Службы не найдены.\n", "\n  No services found.\n"), ConsoleColor.Yellow);
            UiHelpers.Pause();
            return;
        }

        int showCount = Math.Min(25, services.Count);
        Console.WriteLine(L.T($"\n  Найдено: {services.Count} (показано первые {showCount}):\n", $"\n  Found: {services.Count} (showing first {showCount}):\n"));
        for (int i = 0; i < showCount; i++)
        {
            var s = services[i];
            Console.ForegroundColor = s.State == "RUNNING" ? ConsoleColor.Green : ConsoleColor.DarkGray;
            Console.Write($"  {i + 1,2}. [{s.State,-7}] ");
            Console.ForegroundColor = ConsoleColor.White;
            Console.WriteLine($"{s.Name} — {s.DisplayName}");
            Console.ResetColor();
        }

        Console.Write(L.T("\n  Введите номер службы для управления (или [0] Назад): ", "\n  Enter service number (or [0] Back): "));
        if (!int.TryParse(Console.ReadLine()?.Trim(), out int idx) || idx < 1 || idx > showCount)
            return;

        var svc = services[idx - 1];
        if (!isAdmin)
        {
            UiHelpers.WriteColored(L.T("\n  Для управления службами требуются права Администратора!\n", "\n  Administrator rights required!\n"), ConsoleColor.Red);
            UiHelpers.Pause();
            return;
        }

        Console.WriteLine($"\n  {svc.Name} ({svc.State})");
        UiHelpers.WriteMenuOption("1", L.T("Запустить (net start)", "Start (net start)"));
        UiHelpers.WriteMenuOption("2", L.T("Остановить (net stop)", "Stop (net stop)"));
        UiHelpers.WriteMenuOption("3", L.T("Тип запуска: Авто (auto)", "Startup type: Auto"));
        UiHelpers.WriteMenuOption("4", L.T("Тип запуска: Вручную (demand)", "Startup type: Manual (demand)"));
        UiHelpers.WriteMenuOption("5", L.T("Тип запуска: Отключена (disabled)", "Startup type: Disabled"));
        UiHelpers.WriteMenuOption("0", L.T("Отмена", "Cancel"));

        Console.Write(L.T("\n  Действие: ", "\n  Action: "));
        string? act = Console.ReadLine()?.Trim();
        switch (act)
        {
            case "1": UiHelpers.WriteColored(SystemTools.StartService(svc.Name) ? L.T("\n  Запущена.\n", "\n  Started.\n") : L.T("\n  Не удалось запустить.\n", "\n  Failed to start.\n"), ConsoleColor.Cyan); break;
            case "2": UiHelpers.WriteColored(SystemTools.StopService(svc.Name) ? L.T("\n  Остановлена.\n", "\n  Stopped.\n") : L.T("\n  Не удалось остановить.\n", "\n  Failed to stop.\n"), ConsoleColor.Cyan); break;
            case "3": RunSc($"config \"{svc.Name}\" start= auto"); break;
            case "4": RunSc($"config \"{svc.Name}\" start= demand"); break;
            case "5": RunSc($"config \"{svc.Name}\" start= disabled"); break;
        }
        UiHelpers.Pause();
    }

    private static void RunSc(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("sc.exe", args) { UseShellExecute = false });
            p?.WaitForExit(5000);
        }
        catch { }
    }

    private static List<ServiceEntry> QueryServices(string filter)
    {
        var list = new List<ServiceEntry>();
        try
        {
            string queryArgs = string.IsNullOrEmpty(filter) ? "query state= active" : "query state= all";
            var psi = new ProcessStartInfo("sc.exe", queryArgs)
            {
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc is null) return list;

            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(8000);

            string? currentName = null;
            string? currentDisplay = null;
            string currentState = "UNKNOWN";

            foreach (string rawLine in output.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.StartsWith("SERVICE_NAME:", StringComparison.OrdinalIgnoreCase))
                {
                    if (currentName is not null)
                        AddIfMatches(list, currentName, currentDisplay ?? currentName, currentState, filter);
                    currentName = line.Split(':', 2)[1].Trim();
                    currentDisplay = null;
                    currentState = "UNKNOWN";
                }
                else if (line.StartsWith("DISPLAY_NAME:", StringComparison.OrdinalIgnoreCase))
                {
                    currentDisplay = line.Split(':', 2)[1].Trim();
                }
                else if (line.StartsWith("STATE", StringComparison.OrdinalIgnoreCase))
                {
                    if (line.Contains("RUNNING")) currentState = "RUNNING";
                    else if (line.Contains("STOPPED")) currentState = "STOPPED";
                    else if (line.Contains("PAUSED")) currentState = "PAUSED";
                }
            }
            if (currentName is not null)
                AddIfMatches(list, currentName, currentDisplay ?? currentName, currentState, filter);
        }
        catch { }

        return list;
    }

    private static void AddIfMatches(List<ServiceEntry> list, string name, string display, string state, string filter)
    {
        if (string.IsNullOrEmpty(filter) ||
            name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
            display.Contains(filter, StringComparison.OrdinalIgnoreCase))
        {
            list.Add(new ServiceEntry(name, display, state));
        }
    }
}
