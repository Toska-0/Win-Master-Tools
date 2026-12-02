using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Win11Master;

public static class PowerTimer
{
    [DllImport("powrprof.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);

    public static void Run(bool isAdmin)
    {
        int selected = 0;

        while (true)
        {
            var items = new List<(string Label, ConsoleColor Color)>
            {
                (L.T("Выключить ПК через N минут (системный таймер Windows)", "Shut down PC in N minutes (Windows timer)"), ConsoleColor.Red),
                (L.T("Перезагрузить ПК через N минут (системный таймер Windows)", "Restart PC in N minutes (Windows timer)"), ConsoleColor.Yellow),
                (L.T("Перевести ПК в спящий режим (Sleep) через N минут", "Put PC to Sleep in N minutes"), ConsoleColor.Cyan),
                (L.T("Перевести ПК в гибернацию (Hibernate) через N минут", "Hibernate PC in N minutes"), ConsoleColor.White),
                (L.T("Отменить запланированное выключение / перезагрузку (shutdown /a)", "Cancel scheduled shutdown / restart (shutdown /a)"), ConsoleColor.Green),
                (L.T("Назад в Мастер-меню", "Back to Master Menu"), ConsoleColor.DarkGray)
            };

            int choice = UiHelpers.ShowArrowMenu(
                L.T("ТАЙМЕР ПИТАНИЯ ПК", "PC POWER TIMER"),
                L.T("Автовыключение и сон", "Auto-Shutdown & Sleep"),
                isAdmin,
                items,
                ref selected,
                infoLine: L.T("Выберите действие:", "Select action:"));

            if (choice == -1 || choice == items.Count - 1) return;

            switch (choice)
            {
                case 0: ScheduleShutdown(reboot: false, isAdmin); break;
                case 1: ScheduleShutdown(reboot: true, isAdmin); break;
                case 2: RunLiveCountdown(hibernate: false, isAdmin); break;
                case 3: RunLiveCountdown(hibernate: true, isAdmin); break;
                case 4: CancelSystemShutdown(); break;
            }
        }
    }

    private static int? PromptMinutes(string actionTitle, bool isAdmin)
    {
        UiHelpers.DrawHeader(L.T("ТАЙМЕР ПИТАНИЯ ПК", "PC POWER TIMER"), actionTitle, isAdmin);
        Console.WriteLine(L.T(
            "  Выберите готовый пункт (число 1-4) или введите своё время как «N min»:\n",
            "  Select a preset (1-4) or enter custom time as \"N min\":\n"));
        UiHelpers.WriteMenuOption("1", L.T("15 минут", "15 minutes"));
        UiHelpers.WriteMenuOption("2", L.T("30 минут", "30 minutes"));
        UiHelpers.WriteMenuOption("3", L.T("60 минут (1 час)", "60 minutes (1 hour)"));
        UiHelpers.WriteMenuOption("4", L.T("120 минут (2 часа)", "120 minutes (2 hours)"));
        UiHelpers.WriteMenuOption("0", L.T("Отмена", "Cancel"), ConsoleColor.DarkGray);

        Console.Write(L.T("\n  Ввод (пункт 1-4 или N min, например 5 min): ", "\n  Input (item 1-4 or N min, e.g. 5 min): "));
        string? raw = Console.ReadLine()?.Trim();
        if (string.IsNullOrEmpty(raw) || raw == "0") return null;

        int minutes = raw switch
        {
            "1" => 15,
            "2" => 30,
            "3" => 60,
            "4" => 120,
            _ => ParseMinutesWithSuffix(raw)
        };

        if (minutes <= 0 || minutes > 10080)
        {
            UiHelpers.WriteColored(L.T(
                "\n  Неверный формат. Введите пункт 1-4 или время в формате «N min» (от 1 до 10080).\n",
                "\n  Invalid format. Enter 1-4 or time as \"N min\" (1 to 10080).\n"), ConsoleColor.Red);
            UiHelpers.Pause();
            return null;
        }

        return minutes;
    }

    private static int ParseMinutesWithSuffix(string input)
    {
        string normalized = input.Trim().ToLowerInvariant();
        string? numberPart = null;

        if (normalized.EndsWith("min") || normalized.EndsWith("мин"))
            numberPart = normalized[..^3].Trim();
        else if (normalized.EndsWith("m") || normalized.EndsWith("м"))
            numberPart = normalized[..^1].Trim();

        if (numberPart is not null && int.TryParse(numberPart, out int m))
            return m;

        return -1;
    }

    private static void ScheduleShutdown(bool reboot, bool isAdmin)
    {
        string title = reboot ? L.T("Перезагрузка ПК", "Restart PC") : L.T("Выключение ПК", "Shut Down PC");
        int? minutes = PromptMinutes(title, isAdmin);
        if (minutes is null) return;

        int seconds = minutes.Value * 60;
        string flag = reboot ? "/r" : "/s";
        DateTime targetTime = DateTime.Now.AddMinutes(minutes.Value);

        if (!UiHelpers.Confirm(L.T(
            $"{title} будет выполнено в {targetTime:HH:mm:ss} (через {minutes.Value} мин.). Запустить таймер?",
            $"{title} will occur at {targetTime:HH:mm:ss} (in {minutes.Value} min). Start timer?")))
            return;

        try
        {
            var psi = new ProcessStartInfo("shutdown.exe", $"{flag} /t {seconds}")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            string err = proc?.StandardError.ReadToEnd() ?? "";
            proc?.WaitForExit(5000);

            if (proc?.ExitCode == 0)
            {
                UiHelpers.WriteColored(L.T(
                    $"\n  Таймер установлен! ПК {(reboot ? "перезагрузится" : "выключится")} в {targetTime:HH:mm:ss}.\n",
                    $"\n  Timer set! PC will {(reboot ? "restart" : "shut down")} at {targetTime:HH:mm:ss}.\n"), ConsoleColor.Green);
                Console.WriteLine(L.T("  Программу можно закрыть — системный таймер продолжит работу.", "  You may close this window — the system timer will continue."));
                Console.WriteLine(L.T("  Для отмены используйте пункт меню или команду: shutdown /a", "  To cancel, use the menu option or run: shutdown /a"));
            }
            else
            {
                UiHelpers.WriteColored(L.T(
                    $"\n  Не удалось установить таймер (возможно, уже есть активный таймер). {err.Trim()}\n",
                    $"\n  Failed to set timer (another timer may already be active). {err.Trim()}\n"), ConsoleColor.Yellow);
            }
        }
        catch (Exception ex)
        {
            UiHelpers.WriteColored($"\n  {ex.Message}\n", ConsoleColor.Red);
        }

        UiHelpers.Pause();
    }

    private static void CancelSystemShutdown()
    {
        try
        {
            var psi = new ProcessStartInfo("shutdown.exe", "/a")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(5000);

            if (proc?.ExitCode == 0)
                UiHelpers.WriteColored(L.T("\n  Запланированное выключение / перезагрузка отменены!\n", "\n  Scheduled shutdown / restart cancelled!\n"), ConsoleColor.Green);
            else
                UiHelpers.WriteColored(L.T("\n  Активный таймер выключения не найден.\n", "\n  No active shutdown timer found.\n"), ConsoleColor.Yellow);
        }
        catch (Exception ex)
        {
            UiHelpers.WriteColored($"\n  {ex.Message}\n", ConsoleColor.Red);
        }

        UiHelpers.Pause();
    }

    private static void RunLiveCountdown(bool hibernate, bool isAdmin)
    {
        string title = hibernate ? L.T("Режим гибернации", "Hibernate") : L.T("Спящий режим (Sleep)", "Sleep Mode");
        int? minutes = PromptMinutes(title, isAdmin);
        if (minutes is null) return;

        DateTime targetTime = DateTime.Now.AddMinutes(minutes.Value);

        UiHelpers.DrawHeader(L.T("ТАЙМЕР ПИТАНИЯ ПК", "PC POWER TIMER"), title, isAdmin);
        Console.WriteLine(L.T($"  Время срабатывания: {targetTime:HH:mm:ss}.", $"  Scheduled time: {targetTime:HH:mm:ss}."));
        Console.WriteLine(L.T("  Не закрывайте это окно, пока идёт отсчёт.", "  Keep this window open during the countdown."));
        UiHelpers.WriteColored(L.T("  [Esc] Отмена   [Enter] Перейти в сон прямо сейчас\n\n", "  [Esc] Cancel   [Enter] Sleep now\n\n"), ConsoleColor.DarkGray);

        while (true)
        {
            TimeSpan remaining = targetTime - DateTime.Now;
            if (remaining <= TimeSpan.Zero)
                break;

            if (!Console.IsOutputRedirected)
                Console.Write($"\r  {L.T("Осталось", "Remaining")}: {remaining:hh\\:mm\\:ss}   ");

            if (!Console.IsInputRedirected && Console.KeyAvailable)
            {
                var key = Console.ReadKey(intercept: true).Key;
                if (key == ConsoleKey.Escape)
                {
                    UiHelpers.WriteColored(L.T("\n\n  Таймер отменён.\n", "\n\n  Timer cancelled.\n"), ConsoleColor.Yellow);
                    UiHelpers.Pause();
                    return;
                }
                if (key == ConsoleKey.Enter)
                    break;
            }

            Thread.Sleep(250);
        }

        UiHelpers.WriteColored(L.T("\n\n  Перевод ПК в режим сна...\n", "\n\n  Entering power state...\n"), ConsoleColor.Cyan);
        bool ok = SetSuspendState(hibernate, forceCritical: false, disableWakeEvent: false);
        if (!ok)
        {
            UiHelpers.WriteColored(L.T("  Не удалось перевести ПК в режим сна.\n", "  Failed to enter sleep state.\n"), ConsoleColor.Red);
            UiHelpers.Pause();
        }
    }
}
