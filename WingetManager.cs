using System.Diagnostics;

namespace Win11Master;

public static class WingetManager
{
    private static readonly (string Name, string Id)[] PopularApps =
    [
        ("7-Zip", "7zip.7zip"),
        ("VLC Media Player", "VideoLAN.VLC"),
        ("Telegram Desktop", "Telegram.TelegramDesktop"),
        ("Discord", "Discord.Discord"),
        ("Google Chrome", "Google.Chrome"),
        ("Mozilla Firefox", "Mozilla.Firefox"),
        ("Notepad++", "Notepad++.Notepad++"),
        ("Visual Studio Code", "Microsoft.VisualStudioCode"),
        ("Steam", "Valve.Steam")
    ];

    public static void Run(bool isAdmin)
    {
        int sel = 0;
        while (true)
        {
            var items = new List<(string Label, ConsoleColor Color)>
            {
                (L.T("Показать доступные обновления программ (winget upgrade)", "Show available app updates (winget upgrade)"), ConsoleColor.Cyan),
                (L.T("Обновить ВСЕ программы в один клик (winget upgrade --all)", "Update ALL apps in one click (winget upgrade --all)"), ConsoleColor.Green),
                (L.T("Быстрая установка популярных программ", "Quick install popular apps"), ConsoleColor.White),
                (L.T("Поиск и установка программы по названию", "Search & install app by name"), ConsoleColor.White),
                (L.T("Назад в Мастер-меню", "Back to Master Menu"), ConsoleColor.DarkGray)
            };

            int choice = UiHelpers.ShowArrowMenu(
                L.T("ЦЕНТР ОБНОВЛЕНИЙ (WINGET)", "APP UPDATE CENTER (WINGET)"),
                L.T("Менеджер пакетов Windows", "Windows Package Manager"),
                isAdmin,
                items,
                ref sel);

            if (choice == -1 || choice == items.Count - 1) return;

            switch (choice)
            {
                case 0:
                    RunWingetInteractive("upgrade --include-unknown", isAdmin, L.T("Список обновлений", "Available Updates"));
                    break;
                case 1:
                    if (UiHelpers.Confirm(L.T("Обновить все найденные программы через winget?", "Upgrade all available apps via winget?")))
                        RunWingetInteractive("upgrade --all --include-unknown --accept-package-agreements --accept-source-agreements", isAdmin, L.T("Обновление всех программ", "Updating All Apps"));
                    break;
                case 2:
                    RunQuickInstall(isAdmin);
                    break;
                case 3:
                    RunSearchAndInstall(isAdmin);
                    break;
            }
        }
    }

    private static void RunQuickInstall(bool isAdmin)
    {
        int sel = 0;
        while (true)
        {
            var items = PopularApps.Select(a => ($"{a.Name} ({a.Id})", ConsoleColor.White)).ToList();
            items.Add((L.T("Назад", "Back"), ConsoleColor.DarkGray));

            int choice = UiHelpers.ShowArrowMenu(
                L.T("ЦЕНТР ОБНОВЛЕНИЙ (WINGET)", "APP UPDATE CENTER (WINGET)"),
                L.T("Быстрая установка программ", "Quick Install Popular Apps"),
                isAdmin,
                items,
                ref sel);

            if (choice == -1 || choice == items.Count - 1) return;

            var app = PopularApps[choice];
            RunWingetInteractive($"install --id {app.Id} -e --accept-package-agreements --accept-source-agreements", isAdmin, app.Name);
        }
    }

    private static void RunSearchAndInstall(bool isAdmin)
    {
        UiHelpers.DrawHeader(L.T("ЦЕНТР ОБНОВЛЕНИЙ (WINGET)", "APP UPDATE CENTER (WINGET)"), L.T("Поиск программы", "Search App"), isAdmin);
        Console.Write(L.T("  Введите название программы (например, OBS или Python): ", "  Enter app name (e.g. OBS or Python): "));
        string? query = Console.ReadLine()?.Trim();
        if (string.IsNullOrWhiteSpace(query)) return;

        RunWingetInteractive($"search \"{query}\"", isAdmin, $"winget search: {query}");

        Console.Write(L.T("\n  Введите точный ID или имя пакета для установки (Enter = отмена): ", "\n  Enter exact ID or name to install (Enter = cancel): "));
        string? pkg = Console.ReadLine()?.Trim();
        if (!string.IsNullOrWhiteSpace(pkg))
        {
            RunWingetInteractive($"install \"{pkg}\" --accept-package-agreements --accept-source-agreements", isAdmin, pkg);
        }
    }

    private static void RunWingetInteractive(string args, bool isAdmin, string title)
    {
        UiHelpers.DrawHeader(L.T("ЦЕНТР ОБНОВЛЕНИЙ (WINGET)", "APP UPDATE CENTER (WINGET)"), title, isAdmin);
        Console.WriteLine($"  > winget {args}\n");

        try
        {
            var psi = new ProcessStartInfo("winget.exe", args)
            {
                UseShellExecute = false
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit();
        }
        catch (Exception ex)
        {
            UiHelpers.WriteColored(L.T(
                $"\n  Не удалось запустить winget.exe: {ex.Message}\n  Убедитесь, что установлен App Installer из Microsoft Store.\n",
                $"\n  Failed to launch winget.exe: {ex.Message}\n  Ensure App Installer is installed from Microsoft Store.\n"), ConsoleColor.Red);
        }

        UiHelpers.Pause();
    }
}
