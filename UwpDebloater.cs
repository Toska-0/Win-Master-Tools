using System.Diagnostics;
using System.Text;

namespace Win11Master;

public static class UwpDebloater
{
    private sealed class AppxEntry
    {
        public required string Name { get; init; }
        public required string FullName { get; init; }
        public bool Selected { get; set; }
    }

    private static readonly string[] ProtectedPrefixes =
    [
        "Microsoft.WindowsStore",
        "Microsoft.DesktopAppInstaller",
        "Microsoft.StorePurchaseApp",
        "Microsoft.VCLibs",
        "Microsoft.UI.Xaml",
        "Microsoft.NET",
        "Microsoft.SecHealthUI",
        "MicrosoftWindows.Client",
        "Microsoft.Windows.ShellExperienceHost",
        "Microsoft.Windows.StartMenuExperienceHost",
        "Microsoft.WindowsTerminal",
        "Microsoft.HEIFImageExtension",
        "Microsoft.VP9VideoExtensions",
        "Microsoft.WebMediaExtensions"
    ];

    public static void Run(bool isAdmin)
    {
        UiHelpers.DrawHeader(
            L.T("УДАЛЕНИЕ ВСТРОЕННОГО СОФТА (APPX / UWP)", "APPX / UWP DEBLOATER"),
            L.T("Загрузка списка UWP-приложений...", "Loading UWP apps list..."),
            isAdmin);

        var apps = LoadRemovableApps();
        if (apps.Count == 0)
        {
            UiHelpers.WriteColored(L.T("  Подходящие UWP-приложения для удаления не найдены.\n", "  No removable UWP apps found.\n"), ConsoleColor.Yellow);
            UiHelpers.Pause();
            return;
        }

        int cursor = 0;
        const int pageSize = 16;

        while (true)
        {
            UiHelpers.DrawHeader(
                L.T("УДАЛЕНИЕ ВСТРОЕННОГО СОФТА (APPX / UWP)", "APPX / UWP DEBLOATER"),
                L.T($"Найдено приложений: {apps.Count}", $"Found apps: {apps.Count}"),
                isAdmin);

            int start = Math.Max(0, Math.Min(cursor - pageSize / 2, apps.Count - pageSize));
            int end = Math.Min(apps.Count, start + pageSize);

            for (int i = start; i < end; i++)
            {
                var app = apps[i];
                bool active = !Console.IsInputRedirected && i == cursor;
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

                Console.ForegroundColor = app.Selected ? ConsoleColor.Red : ConsoleColor.DarkGray;
                Console.Write($"{i + 1,2}. {(app.Selected ? "[x]" : "[ ]")} ");
                Console.ForegroundColor = ConsoleColor.White;
                Console.WriteLine(app.Name);
                Console.ResetColor();
            }

            if (Console.IsInputRedirected)
            {
                Console.Write("\n  0 = Back: ");
                string? raw = Console.ReadLine()?.Trim();
                if (raw is null || raw == "0") return;
                continue;
            }

            int selCount = apps.Count(a => a.Selected);
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine(L.T(
                $"\n  Выбрано: {selCount}  |  [↑/↓] Выбор  [Пробел] Отметить  [A] Все  [N] Снять  [Enter] Удалить  [Esc] Назад",
                $"\n  Selected: {selCount}  |  [↑/↓] Move   [Space] Mark      [A] All  [N] None   [Enter] Remove   [Esc] Back"));
            Console.ResetColor();

            var key = Console.ReadKey(intercept: true).Key;
            if (key == ConsoleKey.UpArrow) cursor = (cursor - 1 + apps.Count) % apps.Count;
            else if (key == ConsoleKey.DownArrow) cursor = (cursor + 1) % apps.Count;
            else if (key == ConsoleKey.Spacebar) apps[cursor].Selected = !apps[cursor].Selected;
            else if (key == ConsoleKey.A)
            {
                if (UiHelpers.Confirm(L.T(
                    "Отметить ВСЕ найденные UWP-приложения (кроме критичных системных)?",
                    "Mark ALL found UWP apps (except protected system packages)?")))
                {
                    foreach (var a in apps) a.Selected = true;
                }
            }
            else if (key == ConsoleKey.N) { foreach (var a in apps) a.Selected = false; }
            else if (key == ConsoleKey.Escape) return;
            else if (key == ConsoleKey.Enter)
            {
                var toRemove = apps.Where(a => a.Selected).ToList();
                if (toRemove.Count == 0) continue;

                Console.WriteLine(L.T("\n  Будут удалены:", "\n  Will be removed:"));
                foreach (var a in toRemove.Take(12))
                    Console.WriteLine($"    • {a.Name}");
                if (toRemove.Count > 12)
                    Console.WriteLine(L.T($"    ... и ещё {toRemove.Count - 12}", $"    ... and {toRemove.Count - 12} more"));

                if (!UiHelpers.Confirm(L.T(
                    $"Удалить выбранные приложения ({toRemove.Count} шт.)? Список сохранится в uwp_removed_log.txt",
                    $"Remove selected apps ({toRemove.Count})? List will be saved to uwp_removed_log.txt")))
                    continue;

                RemoveSelectedApps(toRemove);
                apps = LoadRemovableApps();
                cursor = 0;
                if (apps.Count == 0) return;
            }
        }
    }

    private static List<AppxEntry> LoadRemovableApps()
    {
        var result = new List<AppxEntry>();
        try
        {
            const string ps = "Get-AppxPackage | Where-Object { -not $_.NonRemovable -and -not $_.IsFramework } | Sort-Object Name | ForEach-Object { '{0}|{1}' -f $_.Name, $_.PackageFullName }";
            var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -Command \"{ps}\"")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            using var proc = Process.Start(psi);
            if (proc is null) return result;
            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(12000);

            foreach (string line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = line.Trim().Split('|', 2);
                if (parts.Length != 2) continue;
                string name = parts[0].Trim();
                string fullName = parts[1].Trim();

                if (ProtectedPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
                    continue;

                if (!result.Any(r => r.FullName.Equals(fullName, StringComparison.OrdinalIgnoreCase)))
                    result.Add(new AppxEntry { Name = name, FullName = fullName });
            }
        }
        catch { }

        return result;
    }

    private static void RemoveSelectedApps(List<AppxEntry> list)
    {
        Console.WriteLine();
        var logLines = new List<string> { $"=== UWP Removed {DateTime.Now:yyyy-MM-dd HH:mm:ss} ===" };

        foreach (var app in list)
        {
            Console.Write($"  • {app.Name} ... ");
            try
            {
                string safeFull = app.FullName.Replace("'", "''");
                var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -Command \"Remove-AppxPackage -Package '{safeFull}'\"")
                {
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                string err = proc?.StandardError.ReadToEnd() ?? "";
                proc?.WaitForExit(15000);
                if (proc?.ExitCode == 0)
                {
                    UiHelpers.WriteColored(L.T("Удалено\n", "Removed\n"), ConsoleColor.Green);
                    logLines.Add($"{app.Name} | {app.FullName}");
                }
                else
                {
                    string shortErr = err.Split('\n').FirstOrDefault(l => !string.IsNullOrWhiteSpace(l))?.Trim() ?? "";
                    UiHelpers.WriteColored(L.T($"Не удалось {(shortErr.Length > 0 ? $"({shortErr})" : "")}\n", $"Failed {(shortErr.Length > 0 ? $"({shortErr})" : "")}\n"), ConsoleColor.Yellow);
                }
            }
            catch
            {
                UiHelpers.WriteColored(L.T("Ошибка\n", "Error\n"), ConsoleColor.Red);
            }
        }

        try
        {
            if (logLines.Count > 1)
            {
                string logPath = Path.Combine(AppContext.BaseDirectory, "uwp_removed_log.txt");
                File.AppendAllLines(logPath, logLines, Encoding.UTF8);
            }
        }
        catch { }

        UiHelpers.Pause();
    }
}
