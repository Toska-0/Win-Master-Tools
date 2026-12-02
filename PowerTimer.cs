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
                ("Выключить ПК через N минут (системный таймер Windows)", ConsoleColor.Red),
                ("Перезагрузить ПК через N минут (системный таймер Windows)", ConsoleColor.Yellow),
                ("Перевести ПК в спящий режим (Sleep) через N минут", ConsoleColor.Cyan),
                ("Перевести ПК в гибернацию (Hibernate) через N минут", ConsoleColor.White),
                ("Отменить запланированное выключение / перезагрузку (shutdown /a)", ConsoleColor.Green),
                ("Назад в Мастер-меню", ConsoleColor.DarkGray)
            };

            int choice = UiHelpers.ShowArrowMenu(
                "ТАЙМЕР ПИТАНИЯ ПК",
                "Автовыключение и сон",
                isAdmin,
                items,
                ref selected,
                infoLine: "Выберите действие:");

            if (choice == -1 || choice == items.Count - 1) return;

            switch (choice)
            {
                case 0:
                    ScheduleShutdown(reboot: false, isAdmin);
                    break;
                case 1:
                    ScheduleShutdown(reboot: true, isAdmin);
                    break;
                case 2:
                    RunLiveCountdown(hibernate: false, isAdmin);
                    break;
                case 3:
                    RunLiveCountdown(hibernate: true, isAdmin);
                    break;
                case 4:
                    CancelSystemShutdown();
                    break;
            }
        }
    }

    private static int? PromptMinutes(string actionTitle, bool isAdmin)
    {
        UiHelpers.DrawHeader("ТАЙМЕР ПИТАНИЯ ПК", actionTitle, isAdmin);
        Console.WriteLine("  Выберите готовый пункт (число 1-4) или введите своё время как «N min»:\n");
        UiHelpers.WriteMenuOption("1", "15 минут");
        UiHelpers.WriteMenuOption("2", "30 минут");
        UiHelpers.WriteMenuOption("3", "60 минут (1 час)");
        UiHelpers.WriteMenuOption("4", "120 минут (2 часа)");
        UiHelpers.WriteMenuOption("0", "Отмена", ConsoleColor.DarkGray);

        Console.Write("\n  Ввод (пункт 1-4 или N min, например 5 min): ");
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
            UiHelpers.WriteColored("\n  Неверный формат. Введите пункт 1-4 или время в формате «N min» (от 1 до 10080).\n", ConsoleColor.Red);
            UiHelpers.Pause();
            return null;
        }

        return minutes;
    }

    private static int ParseMinutesWithSuffix(string input)
    {
        string normalized = input.Trim().ToLowerInvariant();
        string? numberPart = null;

        if (normalized.EndsWith("min"))
            numberPart = normalized[..^3].Trim();
        else if (normalized.EndsWith("мин"))
            numberPart = normalized[..^3].Trim();
        else if (normalized.EndsWith("m"))
            numberPart = normalized[..^1].Trim();
        else if (normalized.EndsWith("м"))
            numberPart = normalized[..^1].Trim();

        if (numberPart is not null && int.TryParse(numberPart, out int m))
            return m;

        return -1;
    }

    private static void ScheduleShutdown(bool reboot, bool isAdmin)
    {
        string title = reboot ? "Перезагрузка ПК" : "Выключение ПК";
        int? minutes = PromptMinutes(title, isAdmin);
        if (minutes is null) return;

        int seconds = minutes.Value * 60;
        string flag = reboot ? "/r" : "/s";
        DateTime targetTime = DateTime.Now.AddMinutes(minutes.Value);

        if (!UiHelpers.Confirm($"{title} будет выполнено в {targetTime:HH:mm:ss} (через {minutes.Value} мин.). Запустить таймер?"))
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
                UiHelpers.WriteColored($"\n  Таймер установлен! ПК {(reboot ? "перезагрузится" : "выключится")} в {targetTime:HH:mm:ss}.\n", ConsoleColor.Green);
                Console.WriteLine("  Программу можно закрыть — системный таймер продолжит работу.");
                Console.WriteLine("  Для отмены используйте пункт меню «Отменить запланированное выключение» или команду: shutdown /a");
            }
            else
            {
                UiHelpers.WriteColored($"\n  Не удалось установить таймер (возможно, уже есть активный таймер). {err.Trim()}\n", ConsoleColor.Yellow);
            }
        }
        catch (Exception ex)
        {
            UiHelpers.WriteColored($"\n  Ошибка: {ex.Message}\n", ConsoleColor.Red);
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
                UiHelpers.WriteColored("\n  Запланированное выключение / перезагрузка отменены!\n", ConsoleColor.Green);
            else
                UiHelpers.WriteColored("\n  Активный таймер выключения не найден.\n", ConsoleColor.Yellow);
        }
        catch (Exception ex)
        {
            UiHelpers.WriteColored($"\n  Ошибка: {ex.Message}\n", ConsoleColor.Red);
        }

        UiHelpers.Pause();
    }

    private static void RunLiveCountdown(bool hibernate, bool isAdmin)
    {
        string title = hibernate ? "Режим гибернации" : "Спящий режим (Sleep)";
        int? minutes = PromptMinutes(title, isAdmin);
        if (minutes is null) return;

        DateTime targetTime = DateTime.Now.AddMinutes(minutes.Value);

        UiHelpers.DrawHeader("ТАЙМЕР ПИТАНИЯ ПК", $"Ожидание: {title}", isAdmin);
        Console.WriteLine($"  ПК перейдёт в {(hibernate ? "гибернацию" : "спящий режим")} в {targetTime:HH:mm:ss}.");
        Console.WriteLine("  Не закрывайте это окно, пока идёт отсчёт.");
        UiHelpers.WriteColored("  [Esc] Отмена   [Enter] Перейти в сон прямо сейчас\n\n", ConsoleColor.DarkGray);

        while (true)
        {
            TimeSpan remaining = targetTime - DateTime.Now;
            if (remaining <= TimeSpan.Zero)
                break;

            if (!Console.IsOutputRedirected)
                Console.Write($"\r  Осталось: {remaining:hh\\:mm\\:ss}   ");

            if (!Console.IsInputRedirected && Console.KeyAvailable)
            {
                var key = Console.ReadKey(intercept: true).Key;
                if (key == ConsoleKey.Escape)
                {
                    UiHelpers.WriteColored("\n\n  Таймер отменён.\n", ConsoleColor.Yellow);
                    UiHelpers.Pause();
                    return;
                }
                if (key == ConsoleKey.Enter)
                {
                    break;
                }
            }

            Thread.Sleep(250);
        }

        UiHelpers.WriteColored($"\n\n  Перевод ПК в {(hibernate ? "гибернацию" : "спящий режим")}...\n", ConsoleColor.Cyan);
        bool ok = SetSuspendState(hibernate, forceCritical: false, disableWakeEvent: false);
        if (!ok)
        {
            UiHelpers.WriteColored("  Не удалось перевести ПК в режим сна (проверьте настройки питания Windows).\n", ConsoleColor.Red);
            UiHelpers.Pause();
        }
    }
}
