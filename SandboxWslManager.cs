using System.Diagnostics;
using System.Text;

namespace Win11Master;

public static class SandboxWslManager
{
    public static void Run(bool isAdmin)
    {
        int sel = 0;
        while (true)
        {
            string sandboxState = CheckSandboxState();
            var items = new List<(string Label, ConsoleColor Color)>
            {
                (L.T("Запустить Windows Sandbox (песочница)", "Launch Windows Sandbox"), ConsoleColor.Cyan),
                (L.T("Включить компонент Windows Sandbox", "Enable Windows Sandbox feature") + (isAdmin ? "" : L.T(" [Админ]", " [Admin]")), ConsoleColor.Green),
                (L.T("Отключить компонент Windows Sandbox", "Disable Windows Sandbox feature") + (isAdmin ? "" : L.T(" [Админ]", " [Admin]")), ConsoleColor.Yellow),
                (L.T("Найти и сжать виртуальные диски WSL2 (ext4.vhdx)", "Find & compact WSL2 virtual disks (ext4.vhdx)") + (isAdmin ? "" : L.T(" [Админ]", " [Admin]")), ConsoleColor.White),
                (L.T("Назад в Мастер-меню", "Back to Master Menu"), ConsoleColor.DarkGray)
            };

            int choice = UiHelpers.ShowArrowMenu(
                L.T("ПЕСОЧНИЦА И WSL2 [Только для Windows 11]", "SANDBOX & WSL2 [Windows 11 Only]"),
                L.T("Windows Sandbox и сжатие дисков", "Windows Sandbox & VHDX Compact"),
                isAdmin,
                items,
                ref sel,
                infoLine: L.T($"Статус Windows Sandbox: {sandboxState}", $"Windows Sandbox status: {sandboxState}"));

            if (choice == -1 || choice == items.Count - 1) return;

            switch (choice)
            {
                case 0: LaunchSandbox(); break;
                case 1: ToggleSandbox(enable: true, isAdmin); break;
                case 2: ToggleSandbox(enable: false, isAdmin); break;
                case 3: CompactWslDisks(isAdmin); break;
            }
        }
    }

    private static string CheckSandboxState()
    {
        string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsSandbox.exe");
        if (File.Exists(exe))
            return L.T("Установлена и готова", "Installed & Ready");
        return L.T("Не установлена (или Home-редакция)", "Not installed (or Windows Home)");
    }

    private static void LaunchSandbox()
    {
        string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsSandbox.exe");
        if (!File.Exists(exe))
        {
            UiHelpers.WriteColored(L.T(
                "\n  WindowsSandbox.exe не найден. Включите компонент (требуется Windows 11 Pro/Enterprise).\n",
                "\n  WindowsSandbox.exe not found. Enable the feature first (requires Windows 11 Pro/Enterprise).\n"), ConsoleColor.Yellow);
            UiHelpers.Pause();
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
            UiHelpers.WriteColored(L.T("\n  Песочница запускается...\n", "\n  Launching Windows Sandbox...\n"), ConsoleColor.Green);
        }
        catch (Exception ex)
        {
            UiHelpers.WriteColored($"\n  {ex.Message}\n", ConsoleColor.Red);
        }
        UiHelpers.Pause();
    }

    private static void ToggleSandbox(bool enable, bool isAdmin)
    {
        if (!isAdmin)
        {
            UiHelpers.WriteColored(L.T("\n  Для изменения компонентов Windows требуются права Администратора!\n", "\n  Administrator rights required!\n"), ConsoleColor.Red);
            UiHelpers.Pause();
            return;
        }

        string action = enable ? "/Enable-Feature" : "/Disable-Feature";
        Console.WriteLine(L.T("\n  Выполнение DISM... Подождите.\n", "\n  Running DISM... Please wait.\n"));
        try
        {
            var psi = new ProcessStartInfo("dism.exe", $"/Online {action} /FeatureName:Containers-DisposableClientVM /All /NoRestart")
            {
                UseShellExecute = false
            };
            using var p = Process.Start(psi);
            p?.WaitForExit();
            if (p?.ExitCode == 0 || p?.ExitCode == 3010)
            {
                UiHelpers.WriteColored(L.T("\n  Готово! Может потребоваться перезагрузка ПК.\n", "\n  Done! A PC restart may be required.\n"), ConsoleColor.Green);
            }
        }
        catch (Exception ex)
        {
            UiHelpers.WriteColored($"\n  {ex.Message}\n", ConsoleColor.Red);
        }
        UiHelpers.Pause();
    }

    private static void CompactWslDisks(bool isAdmin)
    {
        if (!isAdmin)
        {
            UiHelpers.WriteColored(L.T("\n  Для сжатия VHDX через diskpart требуются права Администратора!\n", "\n  Administrator rights required to compact VHDX!\n"), ConsoleColor.Red);
            UiHelpers.Pause();
            return;
        }

        var disks = FindWslVhdxFiles();
        if (disks.Count == 0)
        {
            UiHelpers.DrawHeader(L.T("СЖАТИЕ WSL2", "WSL2 COMPACT"), L.T("Поиск дисков", "Search Disks"), isAdmin);
            UiHelpers.WriteColored(L.T("  Виртуальные диски WSL2 (ext4.vhdx) не найдены.\n", "  No WSL2 virtual disks (ext4.vhdx) found.\n"), ConsoleColor.Yellow);
            UiHelpers.Pause();
            return;
        }

        var menu = disks.Select(d =>
        {
            long len = new FileInfo(d).Length;
            return ($"{UiHelpers.FormatBytes(len),-10} | {d}", ConsoleColor.Cyan);
        }).ToList();
        menu.Add((L.T("Назад", "Back"), ConsoleColor.DarkGray));

        int sel = 0;
        int choice = UiHelpers.ShowArrowMenu(
            L.T("СЖАТИЕ WSL2 [Только для Windows 11]", "WSL2 COMPACT [Windows 11 Only]"),
            L.T("Выберите ext4.vhdx для сжатия", "Select ext4.vhdx to compact"),
            isAdmin,
            menu,
            ref sel);

        if (choice == -1 || choice == menu.Count - 1) return;

        string targetVhdx = disks[choice];
        long beforeBytes = new FileInfo(targetVhdx).Length;

        if (!UiHelpers.Confirm(L.T(
            "WSL2 будет остановлен (wsl --shutdown) и диск будет сжат. Продолжить?",
            "WSL2 will be shut down (wsl --shutdown) and disk compacted. Continue?")))
            return;

        Console.WriteLine(L.T("\n  Остановка WSL2...", "  Shutting down WSL2..."));
        try
        {
            using var wslProc = Process.Start(new ProcessStartInfo("wsl.exe", "--shutdown") { UseShellExecute = false, CreateNoWindow = true });
            wslProc?.WaitForExit(10000);
        }
        catch { }

        string scriptPath = Path.Combine(Path.GetTempPath(), $"compact_wsl_{Guid.NewGuid():N}.txt");
        try
        {
            string script = $"select vdisk file=\"{targetVhdx}\"\r\nattach vdisk readonly\r\ncompact vdisk\r\ndetach vdisk\r\nexit\r\n";
            File.WriteAllText(scriptPath, script, Encoding.Unicode);

            Console.WriteLine(L.T("  Сжатие через diskpart (это может занять 1-2 минуты)...", "  Compacting via diskpart (may take 1-2 minutes)..."));
            using var dp = Process.Start(new ProcessStartInfo("diskpart.exe", $"/s \"{scriptPath}\"") { UseShellExecute = false });
            dp?.WaitForExit();

            long afterBytes = new FileInfo(targetVhdx).Length;
            long saved = Math.Max(0, beforeBytes - afterBytes);
            UiHelpers.WriteColored(L.T(
                $"\n  Готово! Было: {UiHelpers.FormatBytes(beforeBytes)} → Стало: {UiHelpers.FormatBytes(afterBytes)} (освобождено {UiHelpers.FormatBytes(saved)}).\n",
                $"\n  Done! Before: {UiHelpers.FormatBytes(beforeBytes)} -> After: {UiHelpers.FormatBytes(afterBytes)} (freed {UiHelpers.FormatBytes(saved)}).\n"), ConsoleColor.Green);
        }
        catch (Exception ex)
        {
            UiHelpers.WriteColored($"\n  {ex.Message}\n", ConsoleColor.Red);
        }
        finally
        {
            try { if (File.Exists(scriptPath)) File.Delete(scriptPath); } catch { }
        }

        UiHelpers.Pause();
    }

    private static List<string> FindWslVhdxFiles()
    {
        var found = new List<string>();
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string packagesDir = Path.Combine(localAppData, "Packages");

        if (Directory.Exists(packagesDir))
        {
            try
            {
                foreach (string pkg in Directory.GetDirectories(packagesDir))
                {
                    string vhdx = Path.Combine(pkg, "LocalState", "ext4.vhdx");
                    if (File.Exists(vhdx)) found.Add(vhdx);
                }
            }
            catch { }
        }

        string wslRoot = Path.Combine(localAppData, "wsl");
        if (Directory.Exists(wslRoot))
        {
            try
            {
                foreach (string f in Directory.EnumerateFiles(wslRoot, "ext4.vhdx", SearchOption.AllDirectories))
                    found.Add(f);
            }
            catch { }
        }

        return found.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
