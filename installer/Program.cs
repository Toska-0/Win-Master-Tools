using System.Diagnostics;
using System.Reflection;
using System.Text;
using Microsoft.Win32;

namespace Win11MasterTools.Setup;

internal static class Program
{
    private const string AppName = "Win Master Tools";
    private const string ExeName = "WinMasterTools.exe";
    private const string Version = "1.6.5";

    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.InputEncoding = Encoding.UTF8;
        Console.Title = $"Установка {AppName} v{Version}";

        bool silent = args.Any(a => a.Equals("/SILENT", StringComparison.OrdinalIgnoreCase) || a.Equals("/S", StringComparison.OrdinalIgnoreCase));
        bool launchAfter = args.Any(a => a.Equals("/LAUNCH", StringComparison.OrdinalIgnoreCase));
        string? customDir = args.FirstOrDefault(a => a.StartsWith("/DIR=", StringComparison.OrdinalIgnoreCase))?[5..].Trim('"');

        string defaultDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            AppName);

        string installDir = string.IsNullOrWhiteSpace(customDir) ? defaultDir : customDir;

        if (!silent)
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("  ==================================================================");
            Console.WriteLine($"    Установщик {AppName} v{Version}");
            Console.WriteLine("  ==================================================================");
            Console.ResetColor();
            Console.WriteLine();
            Console.WriteLine($"  Папка установки по умолчанию:\n  {installDir}\n");
            Console.Write("  Нажмите [Enter] для установки сюда (или введите другой путь): ");
            string? input = Console.ReadLine()?.Trim().Trim('"');
            if (!string.IsNullOrWhiteSpace(input))
                installDir = input;
        }
        else
        {
            Console.WriteLine($"Обновление {AppName} v{Version} в {installDir}...");
            // Ждём завершения старого процесса при автообновлении
            Thread.Sleep(1200);
        }

        try
        {
            Directory.CreateDirectory(installDir);
            string destExe = Path.Combine(installDir, ExeName);

            ExtractEmbeddedExe(destExe);

            // Удаляем старый exe и устаревший WinRing0.sys при обновлении
            foreach (string legacyFile in new[] { "Win11MasterTools.exe", "Win11MasterTools.sys", "WinMasterTools.sys" })
            {
                try
                {
                    string p = Path.Combine(installDir, legacyFile);
                    if (File.Exists(p)) File.Delete(p);
                }
                catch { }
            }

            CreateShortcuts(destExe, installDir);
            RegisterInWindowsApps(destExe, installDir);

            if (!silent)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"\n  {AppName} v{Version} успешно установлен!");
                Console.ResetColor();
                Console.WriteLine($"  Путь: {destExe}");
                Console.WriteLine("  Ярлыки созданы на Рабочем столе и в меню «Пуск».");
                Console.Write("\n  Запустить программу сейчас? (y/n): ");
                string? ans = Console.ReadLine()?.Trim().ToLowerInvariant();
                if (ans is "y" or "д" or "yes" or "да" or "")
                    launchAfter = true;
            }

            if (launchAfter && File.Exists(destExe))
            {
                Process.Start(new ProcessStartInfo(destExe) { UseShellExecute = true });
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"\n  Ошибка установки: {ex.Message}");
            Console.ResetColor();
            if (!silent) Console.ReadKey(true);
            return 1;
        }
    }

    private static void ExtractEmbeddedExe(string destPath)
    {
        var asm = Assembly.GetExecutingAssembly();
        using Stream? res = asm.GetManifestResourceStream(ExeName);
        if (res is null)
            throw new InvalidOperationException("Встроенный файл приложения не найден в установщике.");

        for (int attempt = 1; attempt <= 10; attempt++)
        {
            try
            {
                using var fs = File.Create(destPath);
                res.Position = 0;
                res.CopyTo(fs);
                return;
            }
            catch (IOException) when (attempt < 10)
            {
                Thread.Sleep(500);
            }
        }
    }

    private static void CreateShortcuts(string targetExe, string workingDir)
    {
        string desktopLnk = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            $"{AppName}.lnk");

        string startMenuDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            AppName);
        Directory.CreateDirectory(startMenuDir);
        string startMenuLnk = Path.Combine(startMenuDir, $"{AppName}.lnk");

        string script = $@"
$ws = New-Object -ComObject WScript.Shell
foreach ($p in @('{EscapePs(desktopLnk)}', '{EscapePs(startMenuLnk)}')) {{
    $s = $ws.CreateShortcut($p)
    $s.TargetPath = '{EscapePs(targetExe)}'
    $s.WorkingDirectory = '{EscapePs(workingDir)}'
    $s.Description = '{AppName}'
    $s.Save()
}}";
        try
        {
            var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -Command \"{script.Replace("\"", "\\\"")}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            p?.WaitForExit(5000);
        }
        catch { }
    }

    private static string EscapePs(string s) => s.Replace("'", "''");

    private static void RegisterInWindowsApps(string exePath, string installDir)
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Win11MasterTools", false);
            const string uninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\WinMasterTools";
            using var key = Registry.CurrentUser.CreateSubKey(uninstallKey);
            key.SetValue("DisplayName", AppName);
            key.SetValue("DisplayVersion", Version);
            key.SetValue("Publisher", "Toska-0");
            key.SetValue("DisplayIcon", exePath);
            key.SetValue("InstallLocation", installDir);
            key.SetValue("UninstallString", $"\"{exePath}\" --uninstall");
            key.SetValue("QuietUninstallString", $"\"{exePath}\" --uninstall /SILENT");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            long sizeKb = new FileInfo(exePath).Length / 1024;
            key.SetValue("EstimatedSize", (int)Math.Min(int.MaxValue, sizeKb), RegistryValueKind.DWord);
        }
        catch { }
    }
}
