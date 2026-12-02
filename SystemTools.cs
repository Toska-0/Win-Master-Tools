using System.Diagnostics;

namespace Win11Master;

public static class SystemTools
{
    public const string TaskName = "Win11Cleaner_AutoClean";

    public static bool IsServiceRunning(string serviceName)
    {
        try
        {
            var psi = new ProcessStartInfo("sc.exe", $"query \"{serviceName}\"")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return false;
            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(5000);
            return output.Contains("RUNNING", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool StopService(string serviceName, int timeoutMs = 15000)
    {
        return RunNetCommand($"stop \"{serviceName}\"", timeoutMs);
    }

    public static bool StartService(string serviceName, int timeoutMs = 15000)
    {
        return RunNetCommand($"start \"{serviceName}\"", timeoutMs);
    }

    private static bool RunNetCommand(string args, int timeoutMs)
    {
        try
        {
            var psi = new ProcessStartInfo("net.exe", args)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return false;
            if (!proc.WaitForExit(timeoutMs))
            {
                try { proc.Kill(); } catch { }
                return false;
            }
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsScheduledTaskExists()
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", $"/Query /TN \"{TaskName}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return false;
            proc.WaitForExit(5000);
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public static (bool Success, string Message) CreateWeeklyTask(string exePath, string dayOfWeek = "SUN", string time = "12:00")
    {
        try
        {
            string args = $"/Create /F /TN \"{TaskName}\" /TR \"\\\"{exePath}\\\" --clean\" /SC WEEKLY /D {dayOfWeek} /ST {time} /RL HIGHEST";
            var psi = new ProcessStartInfo("schtasks.exe", args)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return (false, "Не удалось запустить schtasks.exe");
            string stdout = proc.StandardOutput.ReadToEnd();
            string stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit(8000);

            if (proc.ExitCode == 0)
                return (true, $"Задача '{TaskName}' создана (еженедельно: {dayOfWeek} в {time}).");

            string err = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
            return (false, $"Ошибка schtasks (код {proc.ExitCode}): {err.Trim()}");
        }
        catch (Exception ex)
        {
            return (false, $"Исключение: {ex.Message}");
        }
    }

    public static (bool Success, string Message) DeleteScheduledTask()
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", $"/Delete /F /TN \"{TaskName}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return (false, "Не удалось запустить schtasks.exe");
            string stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit(8000);

            return proc.ExitCode == 0
                ? (true, $"Задача '{TaskName}' удалена.")
                : (false, $"Ошибка удаления: {stderr.Trim()}");
        }
        catch (Exception ex)
        {
            return (false, $"Исключение: {ex.Message}");
        }
    }
}

