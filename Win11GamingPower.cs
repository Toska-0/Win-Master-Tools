using System.Diagnostics;
using System.Text;
using Microsoft.Win32;

namespace Win11Master;

public static class Win11GamingPower
{
    private const string GameBarKey = @"Software\Microsoft\GameBar";
    private const string GraphicsDriversKey = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    private const string HvciKey = @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity";

    public static void Run(bool isAdmin)
    {
        int sel = 0;
        while (true)
        {
            bool gameMode = GetDword(Registry.CurrentUser, GameBarKey, "AutoGameModeEnabled", 1) == 1;
            bool hags = GetDword(Registry.LocalMachine, GraphicsDriversKey, "HwSchMode", 1) == 2;
            bool hvci = GetDword(Registry.LocalMachine, HvciKey, "Enabled", 0) == 1;
            string activeScheme = GetActivePowerScheme();

            var items = new List<(string Label, ConsoleColor Color)>
            {
                (L.T($"Игровой режим (Game Mode): {OnOff(gameMode)}", $"Game Mode: {OnOff(gameMode)}"), gameMode ? ConsoleColor.Green : ConsoleColor.White),
                (L.T($"Аппаратное планирование GPU (HAGS): {OnOff(hags)}", $"Hardware-Accelerated GPU Scheduling (HAGS): {OnOff(hags)}") + (isAdmin ? "" : L.T(" [Админ]", " [Admin]")), hags ? ConsoleColor.Green : ConsoleColor.White),
                (L.T($"Изоляция ядра (Memory Integrity / HVCI): {OnOff(hvci)}", $"Core Isolation (Memory Integrity / HVCI): {OnOff(hvci)}") + (isAdmin ? "" : L.T(" [Админ]", " [Admin]")), hvci ? ConsoleColor.Yellow : ConsoleColor.Cyan),
                (L.T("Включить схему питания «Максимальная производительность» (Ultimate Performance)", "Activate 'Ultimate Performance' Power Plan"), ConsoleColor.Green),
                (L.T("Вернуть схему питания «Сбалансированная» (Balanced)", "Restore 'Balanced' Power Plan"), ConsoleColor.White),
                (L.T("Назад в Мастер-меню", "Back to Master Menu"), ConsoleColor.DarkGray)
            };

            int choice = UiHelpers.ShowArrowMenu(
                L.T("ИГРОВОЙ И ЭНЕРГЕТИЧЕСКИЙ ПРОФИЛЬ [Только для Windows 11]", "GAMING & POWER PROFILE [Windows 11 Only]"),
                L.T("Настройки производительности", "Performance Settings"),
                isAdmin,
                items,
                ref sel,
                infoLine: L.T($"Текущая схема питания: {activeScheme}", $"Active power plan: {activeScheme}"));

            if (choice == -1 || choice == items.Count - 1) return;

            switch (choice)
            {
                case 0:
                    SetDword(Registry.CurrentUser, GameBarKey, "AutoGameModeEnabled", gameMode ? 0 : 1);
                    break;
                case 1:
                    if (!RequireAdmin(isAdmin)) break;
                    SetDword(Registry.LocalMachine, GraphicsDriversKey, "HwSchMode", hags ? 1 : 2);
                    UiHelpers.WriteColored(L.T("\n  Настройка HAGS изменена. Требуется перезагрузка ПК.\n", "\n  HAGS updated. PC restart required.\n"), ConsoleColor.Cyan);
                    UiHelpers.Pause();
                    break;
                case 2:
                    if (!RequireAdmin(isAdmin)) break;
                    if (hvci && !UiHelpers.Confirm(L.T(
                        "Отключение Изоляции ядра может повысить FPS в играх, но снижает защиту системы. Продолжить?",
                        "Disabling Memory Integrity may improve gaming FPS but reduces security. Continue?")))
                        break;
                    SetDword(Registry.LocalMachine, HvciKey, "Enabled", hvci ? 0 : 1);
                    UiHelpers.WriteColored(L.T("\n  Настройка HVCI изменена. Требуется перезагрузка ПК.\n", "\n  HVCI updated. PC restart required.\n"), ConsoleColor.Cyan);
                    UiHelpers.Pause();
                    break;
                case 3:
                    ActivateUltimatePerformance();
                    break;
                case 4:
                    RunPowerCfg("/setactive 381b4222-f694-41f0-9685-ff5bb260df2e");
                    UiHelpers.WriteColored(L.T("\n  Схема «Сбалансированная» активирована.\n", "\n  Balanced power plan activated.\n"), ConsoleColor.Green);
                    UiHelpers.Pause();
                    break;
            }
        }
    }

    private static void ActivateUltimatePerformance()
    {
        // Дублируем встроенный скрытый GUID Ultimate Performance и находим его новый GUID
        string dupOut = RunPowerCfgCapture("-duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61");
        string? guid = ExtractGuid(dupOut);

        if (string.IsNullOrEmpty(guid))
        {
            // Пробуем найти среди уже существующих схем
            string listOut = RunPowerCfgCapture("/list");
            foreach (string line in listOut.Split('\n'))
            {
                if (line.Contains("Ultimate", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("Максимальная", StringComparison.OrdinalIgnoreCase))
                {
                    guid = ExtractGuid(line);
                    if (!string.IsNullOrEmpty(guid)) break;
                }
            }
        }

        if (!string.IsNullOrEmpty(guid))
        {
            RunPowerCfg($"/setactive {guid}");
            UiHelpers.WriteColored(L.T($"\n  Схема «Максимальная производительность» ({guid}) активирована!\n", $"\n  Ultimate Performance ({guid}) activated!\n"), ConsoleColor.Green);
        }
        else
        {
            UiHelpers.WriteColored(L.T("\n  Не удалось активировать схему (возможно, на ноутбуке включён Modern Standby).\n", "\n  Failed to activate plan (Modern Standby may restrict custom schemes).\n"), ConsoleColor.Yellow);
        }
        UiHelpers.Pause();
    }

    private static string? ExtractGuid(string text)
    {
        var m = System.Text.RegularExpressions.Regex.Match(text, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
        return m.Success ? m.Value : null;
    }

    private static string GetActivePowerScheme()
    {
        string outStr = RunPowerCfgCapture("/getactivescheme");
        int idx1 = outStr.IndexOf('(');
        int idx2 = outStr.LastIndexOf(')');
        if (idx1 >= 0 && idx2 > idx1)
            return outStr[(idx1 + 1)..idx2].Trim();
        return outStr.Trim();
    }

    private static void RunPowerCfg(string args) => RunPowerCfgCapture(args);

    private static string RunPowerCfgCapture(string args)
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            int oemCp = System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage;
            var psi = new ProcessStartInfo("powercfg.exe", args)
            {
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.GetEncoding(oemCp),
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return "";
            string res = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(5000);
            return res;
        }
        catch { return ""; }
    }

    private static bool RequireAdmin(bool isAdmin)
    {
        if (isAdmin) return true;
        UiHelpers.WriteColored(L.T("\n  Для этой настройки требуются права Администратора!\n", "\n  Administrator rights required for this setting!\n"), ConsoleColor.Red);
        UiHelpers.Pause();
        return false;
    }

    private static int GetDword(RegistryKey root, string subKey, string name, int defaultVal)
    {
        try
        {
            using var k = root.OpenSubKey(subKey, false);
            return k?.GetValue(name) is int i ? i : defaultVal;
        }
        catch { return defaultVal; }
    }

    private static void SetDword(RegistryKey root, string subKey, string name, int value)
    {
        using var k = root.CreateSubKey(subKey);
        k.SetValue(name, value, RegistryValueKind.DWord);
    }

    private static string OnOff(bool v) => v ? L.T("ВКЛ", "ON") : L.T("ВЫКЛ", "OFF");
}
