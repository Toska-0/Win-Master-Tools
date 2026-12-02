using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Win11Master;

public static class HealthCheck
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

    public static void Run(bool isAdmin, bool cliOnly = false)
    {
        if (!cliOnly)
            UiHelpers.DrawHeader(L.T("ЭКСПРЕСС-ДИАГНОСТИКА ПК", "PC EXPRESS HEALTH CHECK"), "Health Check", isAdmin);

        var report = new StringBuilder();
        report.AppendLine($"PC Health Report {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        report.AppendLine(new string('=', 66));

        TimeSpan uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
        string sysBlock = L.T(
            $"  ОС:         {Environment.OSVersion}\n  ПК / Юзер:  {Environment.MachineName} / {Environment.UserName}\n  Потоки CPU: {Environment.ProcessorCount}\n  Аптайм:     {(int)uptime.TotalDays} дн. {uptime.Hours} ч. {uptime.Minutes} мин.",
            $"  OS:         {Environment.OSVersion}\n  PC / User:  {Environment.MachineName} / {Environment.UserName}\n  CPU Threads:{Environment.ProcessorCount}\n  Uptime:     {(int)uptime.TotalDays}d {uptime.Hours}h {uptime.Minutes}m");
        Console.WriteLine(sysBlock);
        report.AppendLine(sysBlock);

        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (GlobalMemoryStatusEx(ref mem))
        {
            string ramLine = L.T(
                $"  ОЗУ (RAM):  Занято {mem.dwMemoryLoad}% — свободно {UiHelpers.FormatBytes((long)mem.ullAvailPhys)} из {UiHelpers.FormatBytes((long)mem.ullTotalPhys)}",
                $"  RAM:        Used {mem.dwMemoryLoad}% — {UiHelpers.FormatBytes((long)mem.ullAvailPhys)} free of {UiHelpers.FormatBytes((long)mem.ullTotalPhys)}");
            UiHelpers.WriteColored($"\n{ramLine}\n", mem.dwMemoryLoad > 85 ? ConsoleColor.Yellow : ConsoleColor.Green);
            report.AppendLine(ramLine);
        }

        if (GetSystemPowerStatus(out var pwr) && (pwr.BatteryFlag & 128) == 0)
        {
            string ac = pwr.ACLineStatus == 1 ? L.T("от сети", "AC power") : L.T("от батареи", "on battery");
            string pct = pwr.BatteryLifePercent <= 100 ? $"{pwr.BatteryLifePercent}%" : "n/a";
            string batLine = L.T($"  Батарея:    Заряд {pct} ({ac})", $"  Battery:    {pct} ({ac})");
            Console.WriteLine(batLine);
            report.AppendLine(batLine);
        }

        Console.WriteLine(L.T("\n  Диски:", "\n  Drives:"));
        report.AppendLine("\nDrives:");
        foreach (var d in DriveInfo.GetDrives())
        {
            if (!d.IsReady) continue;
            double freePct = d.TotalSize > 0 ? (double)d.AvailableFreeSpace / d.TotalSize * 100 : 0;
            string line = L.T(
                $"    {d.Name,-4} [{d.DriveFormat,-5}] свободно {UiHelpers.FormatBytes(d.AvailableFreeSpace),10} из {UiHelpers.FormatBytes(d.TotalSize),10} ({freePct:0.0}%)",
                $"    {d.Name,-4} [{d.DriveFormat,-5}] {UiHelpers.FormatBytes(d.AvailableFreeSpace),10} free of {UiHelpers.FormatBytes(d.TotalSize),10} ({freePct:0.0}%)");
            UiHelpers.WriteColored(line + "\n", freePct < 10 ? ConsoleColor.Red : ConsoleColor.White);
            report.AppendLine(line);
        }

        Console.WriteLine(L.T("\n  Состояние физических дисков (PowerShell Get-PhysicalDisk):", "\n  Physical Disks Health (PowerShell Get-PhysicalDisk):"));
        report.AppendLine("\nPhysical Disks:");
        string diskInfo = RunCapture("powershell.exe", "-NoProfile -Command \"Get-PhysicalDisk | ForEach-Object { '{0} | {1} | {2}' -f $_.FriendlyName, $_.MediaType, $_.HealthStatus }\"");
        if (string.IsNullOrWhiteSpace(diskInfo))
        {
            Console.WriteLine(L.T("    (не удалось получить статус дисков)", "    (unable to query physical disks)"));
        }
        else
        {
            foreach (string line in diskInfo.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                string trimmed = "    " + line.Trim();
                bool ok = line.Contains("Healthy", StringComparison.OrdinalIgnoreCase);
                UiHelpers.WriteColored(trimmed + "\n", ok ? ConsoleColor.Green : ConsoleColor.Yellow);
                report.AppendLine(trimmed);
            }
        }

        Console.WriteLine(L.T("\n  Последние ошибки журнала System (уровень Critical/Error):", "\n  Recent System Event Log Errors (Critical/Error):"));
        report.AppendLine("\nRecent System Errors:");
        string evtInfo = RunCapture("wevtutil.exe", "qe System /q:\"*[System[(Level=1 or Level=2)]]\" /c:5 /rd:true /f:text");
        if (string.IsNullOrWhiteSpace(evtInfo))
        {
            UiHelpers.WriteColored(L.T("    Критических ошибок не найдено (или нет доступа).\n", "    No critical errors found (or access denied).\n"), ConsoleColor.Green);
        }
        else
        {
            int printed = 0;
            foreach (string line in evtInfo.Split('\n'))
            {
                string t = line.Trim();
                if (t.StartsWith("Date:", StringComparison.OrdinalIgnoreCase) ||
                    t.StartsWith("Source:", StringComparison.OrdinalIgnoreCase) ||
                    t.StartsWith("Event ID:", StringComparison.OrdinalIgnoreCase))
                {
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.WriteLine($"    {t}");
                    Console.ResetColor();
                    report.AppendLine("    " + t);
                    printed++;
                    if (printed >= 15) break;
                }
            }
        }

        if (cliOnly) return;

        if (UiHelpers.Confirm(L.T("Сохранить отчёт диагностики в файл рядом с программой?", "Save health report to a file?")))
        {
            string fileName = $"health_report_{DateTime.Now:yyyy-MM-dd_HH-mm}.txt";
            string outPath = Path.Combine(AppContext.BaseDirectory, fileName);
            try
            {
                File.WriteAllText(outPath, report.ToString(), Encoding.UTF8);
                UiHelpers.WriteColored(L.T($"\n  Отчёт сохранён: {outPath}\n", $"\n  Report saved: {outPath}\n"), ConsoleColor.Green);
            }
            catch (Exception ex)
            {
                UiHelpers.WriteColored($"\n  {ex.Message}\n", ConsoleColor.Red);
            }
            UiHelpers.Pause();
        }
    }

    private static string RunCapture(string fileName, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(fileName, args)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            using var proc = Process.Start(psi);
            if (proc is null) return "";
            string outStr = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(8000);
            return outStr;
        }
        catch { return ""; }
    }
}
