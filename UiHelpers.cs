using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace Win11Master;

public static class UiHelpers
{
    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static ConsoleColor AccentColor => AppConfig.Current.Theme switch
    {
        AppTheme.Emerald => ConsoleColor.Green,
        AppTheme.Amber => ConsoleColor.Yellow,
        AppTheme.Purple => ConsoleColor.Magenta,
        AppTheme.Crimson => ConsoleColor.Red,
        AppTheme.Monochrome => ConsoleColor.White,
        _ => ConsoleColor.Cyan
    };

    public static ConsoleColor AccentDimColor => AppConfig.Current.Theme switch
    {
        AppTheme.Emerald => ConsoleColor.DarkGreen,
        AppTheme.Amber => ConsoleColor.DarkYellow,
        AppTheme.Purple => ConsoleColor.DarkMagenta,
        AppTheme.Crimson => ConsoleColor.DarkRed,
        AppTheme.Monochrome => ConsoleColor.DarkGray,
        _ => ConsoleColor.DarkCyan
    };

    public static void DrawHeader(string appTitle, string subTitle, bool isAdmin, string? extraStatus = null)
    {
        try { Console.Clear(); } catch { }

        string freeSpace = GetSystemDriveFreeSpace();
        string adminText = isAdmin
            ? L.T("Администратор", "Administrator")
            : L.T("Обычный пользователь", "Standard User");

        Console.ForegroundColor = AccentColor;
        Console.WriteLine("  ==================================================================");
        Console.WriteLine($"    {appTitle}  |  {subTitle}");
        Console.WriteLine("  ==================================================================");
        Console.ResetColor();

        Console.Write(L.T("  Права: ", "  Rights: "));
        WriteColored(adminText, isAdmin ? ConsoleColor.Green : ConsoleColor.Yellow);
        if (!string.IsNullOrEmpty(extraStatus))
        {
            Console.Write("  |  ");
            WriteColored(extraStatus, AccentColor);
        }
        Console.WriteLine($"  |  {freeSpace}");
        Console.WriteLine("  ------------------------------------------------------------------\n");
    }

    public static string GetSystemDriveFreeSpace()
    {
        try
        {
            string sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var drive = new DriveInfo(sysRoot);
            return L.T(
                $"Диск {drive.Name.TrimEnd('\\')}: свободно {FormatBytes(drive.AvailableFreeSpace)}",
                $"Drive {drive.Name.TrimEnd('\\')}: {FormatBytes(drive.AvailableFreeSpace)} free");
        }
        catch
        {
            return L.T("Диск: н/д", "Drive: n/a");
        }
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = { "Б", "КБ", "МБ", "ГБ", "ТБ" };
        double val = bytes;
        int unit = 0;
        while (val >= 1024 && unit < units.Length - 1)
        {
            val /= 1024;
            unit++;
        }
        return unit == 0 ? $"{val:0} {units[unit]}" : $"{val:0.##} {units[unit]}";
    }

    public static void WriteMenuOption(string key, string text, ConsoleColor color = ConsoleColor.White)
    {
        Console.ForegroundColor = ConsoleColor.DarkCyan;
        Console.Write($"  [{key}] ");
        Console.ForegroundColor = color;
        Console.WriteLine(text);
        Console.ResetColor();
    }

    public static void WriteColored(string text, ConsoleColor color)
    {
        Console.ForegroundColor = color;
        Console.Write(text);
        Console.ResetColor();
    }

    public static void Pause()
    {
        Console.Write(L.T("\n  Нажмите любую клавишу для продолжения...", "\n  Press any key to continue..."));
        try { Console.ReadKey(intercept: true); } catch { Console.ReadLine(); }
    }

    public static bool Confirm(string prompt)
    {
        WriteColored($"\n  {prompt} (y/n): ", ConsoleColor.Yellow);
        string? ans = Console.ReadLine()?.Trim().ToLowerInvariant();
        return ans is "y" or "д" or "yes" or "да";
    }

    public static void TryRestartAsAdmin()
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exePath)) return;

            Process.Start(new ProcessStartInfo(exePath)
            {
                UseShellExecute = true,
                Verb = "runas"
            });
            Environment.Exit(0);
        }
        catch
        {
            WriteColored("\n  Не удалось получить права Администратора (отменено пользователем).\n", ConsoleColor.Yellow);
            Pause();
        }
    }

    /// <summary>
    /// Универсальное меню со стрелками (и fallback на цифры при перенаправленном вводе).
    /// Возвращает выбранный индекс или -1 при выходе/Esc.
    /// </summary>
    public static int ShowArrowMenu(
        string appTitle,
        string subTitle,
        bool isAdmin,
        IReadOnlyList<(string Label, ConsoleColor Color)> items,
        ref int selectedIndex,
        string? extraStatus = null,
        string? infoLine = null)
    {
        if (selectedIndex >= items.Count) selectedIndex = items.Count - 1;
        if (selectedIndex < 0) selectedIndex = 0;

        while (true)
        {
            DrawHeader(appTitle, subTitle, isAdmin, extraStatus);
            if (!string.IsNullOrEmpty(infoLine))
            {
                Console.WriteLine($"  {infoLine}\n");
            }

            if (Console.IsInputRedirected || AppConfig.Current.Navigation == NavigationMode.Numbers)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    string key = i == items.Count - 1 ? "0" : (i + 1).ToString();
                    WriteMenuOption(key, items[i].Label, items[i].Color);
                }
                Console.Write(L.T("\n  Выберите действие: ", "\n  Select action: "));
                string? raw = Console.ReadLine();
                if (raw is null) return -1;
                string inp = raw.Trim();
                if (inp == "0") return -1;
                if (int.TryParse(inp, out int num) && num >= 1 && num <= items.Count)
                    return num - 1;
                continue;
            }

            for (int i = 0; i < items.Count; i++)
            {
                bool active = i == selectedIndex;
                Console.ForegroundColor = active ? ConsoleColor.Black : AccentDimColor;
                Console.BackgroundColor = active ? AccentColor : ConsoleColor.Black;
                Console.Write(active ? " > " : "   ");
                Console.ForegroundColor = active ? ConsoleColor.Black : items[i].Color;
                Console.WriteLine($" {items[i].Label} ".PadRight(64));
                Console.ResetColor();
            }

            if (AppConfig.Current.ShowKeyHints)
            {
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.WriteLine(L.T(
                    "\n  [↑/↓] Навигация   [Enter] Выбрать   [Esc] Назад / Выход",
                    "\n  [↑/↓] Navigate    [Enter] Select    [Esc] Back / Exit"));
                Console.ResetColor();
            }

            var keyInfo = Console.ReadKey(intercept: true);
            if (keyInfo.Key == ConsoleKey.UpArrow)
            {
                selectedIndex = (selectedIndex - 1 + items.Count) % items.Count;
            }
            else if (keyInfo.Key == ConsoleKey.DownArrow)
            {
                selectedIndex = (selectedIndex + 1) % items.Count;
            }
            else if (keyInfo.Key == ConsoleKey.Escape)
            {
                return -1;
            }
            else if (keyInfo.Key == ConsoleKey.Enter)
            {
                return selectedIndex;
            }
        }
    }

    public static string? PromptFolderSelection(string appTitle, string subTitle, bool isAdmin)
    {
        string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var items = new List<(string Label, ConsoleColor Color)>
        {
            (L.T($"Папка «Загрузки» ({downloads})", $"Downloads ({downloads})"), ConsoleColor.Cyan),
            (L.T($"Папка «Документы» ({docs})", $"Documents ({docs})"), ConsoleColor.White),
            (L.T($"Рабочий стол ({desktop})", $"Desktop ({desktop})"), ConsoleColor.White),
            (L.T($"Профиль пользователя ({profile})", $"User Profile ({profile})"), ConsoleColor.White),
            (L.T("Указать свой путь вручную", "Enter custom path"), ConsoleColor.Yellow),
            (L.T("Назад", "Back"), ConsoleColor.DarkGray)
        };

        int selected = 0;
        int choice = ShowArrowMenu(appTitle, subTitle, isAdmin, items, ref selected, infoLine: L.T("Выберите папку:", "Select folder:"));
        if (choice == -1 || choice == items.Count - 1) return null;

        string? path = choice switch
        {
            0 => downloads,
            1 => docs,
            2 => desktop,
            3 => profile,
            4 => PromptCustomPath(),
            _ => null
        };

        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            WriteColored(L.T("\n  Указанная папка не существует.\n", "\n  The specified folder does not exist.\n"), ConsoleColor.Red);
            Pause();
            return null;
        }

        return path;
    }

    private static string? PromptCustomPath()
    {
        Console.Write(L.T("  Введите путь к папке: ", "  Enter folder path: "));
        return Console.ReadLine()?.Trim().Trim('"');
    }

    #region Recycle Bin (SHFileOperation)

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT lpFileOp);

    private const uint FO_DELETE = 0x0003;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_SILENT = 0x0004;
    private const ushort FOF_NOERRORUI = 0x0400;

    public static bool MoveToRecycleBin(string path)
    {
        try
        {
            var op = new SHFILEOPSTRUCT
            {
                wFunc = FO_DELETE,
                pFrom = path + "\0\0",
                fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI
            };
            return SHFileOperation(ref op) == 0 && !op.fAnyOperationsAborted;
        }
        catch
        {
            return false;
        }
    }

    #endregion
}
