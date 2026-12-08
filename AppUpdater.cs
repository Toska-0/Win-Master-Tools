using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace Win11Master;

public static class AppUpdater
{
    public sealed record ReleaseInfo(
        string TagName,
        Version ParsedVersion,
        string? InstallerUrl,
        string? InstallerName,
        string? ChecksumsUrl,
        string? HtmlUrl,
        string? ReleaseNotes);

    private static string LatestReleaseApi =>
        $"https://api.github.com/repos/{AppConfig.GitHubOwner}/{AppConfig.GitHubRepo}/releases/latest";

    public static ReleaseInfo? PendingUpdate { get; private set; }

    public static void StartBackgroundUpdateCheck()
    {
        if (!AppConfig.Current.AutoCheckAppUpdates || Console.IsInputRedirected)
            return;

        Task.Run(() =>
        {
            try
            {
                var release = FetchLatestRelease(timeoutSec: 4);
                if (release is not null &&
                    Version.TryParse(AppConfig.CurrentVersion, out var current) &&
                    release.ParsedVersion > current)
                {
                    PendingUpdate = release;
                }
            }
            catch { }
        });
    }

    public static void CheckAllUpdatesMenu(bool isAdmin)
    {
        UiHelpers.DrawHeader(
            AppConfig.AppDisplayName,
            L.T("Проверка обновлений (приложение и базы)", "Check Updates (App & Virus DB)"),
            isAdmin);

        Console.WriteLine(L.T("  [1/2] Проверка новой версии приложения на GitHub...", "  [1/2] Checking GitHub for app updates..."));

        var release = FetchLatestRelease(timeoutSec: 10);
        if (release is null)
        {
            UiHelpers.WriteColored(L.T("  Не удалось связаться с GitHub (или релизов ещё нет).\n\n", "  Could not reach GitHub (or no releases found).\n\n"), ConsoleColor.Yellow);
        }
        else if (Version.TryParse(AppConfig.CurrentVersion, out var current) && release.ParsedVersion > current)
        {
            UiHelpers.WriteColored(
                L.T($"  Доступна новая версия: {release.TagName} (текущая: v{AppConfig.CurrentVersion})!\n",
                    $"  New version available: {release.TagName} (current: v{AppConfig.CurrentVersion})!\n"),
                ConsoleColor.Green);

            PrintReleaseNotes(release.ReleaseNotes);

            if (!string.IsNullOrEmpty(release.InstallerUrl))
            {
                if (UiHelpers.Confirm(L.T("Скачать и установить обновление прямо сейчас?", "Download and install update now?")))
                {
                    DownloadAndInstallUpdate(release);
                    return;
                }
            }
            else if (!string.IsNullOrEmpty(release.HtmlUrl))
            {
                Console.WriteLine($"  URL: {release.HtmlUrl}");
            }
        }
        else
        {
            UiHelpers.WriteColored(
                L.T($"  У вас установлена последняя версия (v{AppConfig.CurrentVersion}).\n",
                    $"  You are running the latest version (v{AppConfig.CurrentVersion}).\n"),
                ConsoleColor.Green);
            if (!string.IsNullOrWhiteSpace(release.ReleaseNotes))
            {
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.WriteLine(L.T("  Описание текущего релиза:", "  Current release notes:"));
                Console.ResetColor();
                PrintReleaseNotes(release.ReleaseNotes, maxLines: 8);
            }
            Console.WriteLine();
        }

        Console.WriteLine(L.T("  [2/2] Проверка обновлений антивирусных баз...", "  [2/2] Checking antivirus database updates..."));
        VirusScanner.CheckAndUpdateDatabases(isAdmin, pauseAfter: false);

        UiHelpers.Pause();
    }

    private static void PrintReleaseNotes(string? notes, int maxLines = 40)
    {
        if (string.IsNullOrWhiteSpace(notes)) return;

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine(L.T("\n  --- Что нового (Release Notes) ---", "\n  --- What's New (Release Notes) ---"));
        Console.ResetColor();

        string[] lines = notes.Replace("\r\n", "\n").Split('\n');
        int shown = 0;
        foreach (string raw in lines)
        {
            string line = raw.TrimEnd();
            if (string.IsNullOrWhiteSpace(line) && shown == 0) continue;
            Console.ForegroundColor = ConsoleColor.Gray;
            Console.WriteLine("  " + line);
            Console.ResetColor();
            shown++;
            if (shown >= maxLines)
            {
                if (lines.Length > maxLines)
                    Console.WriteLine("  ...");
                break;
            }
        }
        Console.WriteLine();
    }

    private static ReleaseInfo? FetchLatestRelease(int timeoutSec)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSec));
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(timeoutSec) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd($"Win11MasterTools/{AppConfig.CurrentVersion}");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

            using var resp = http.GetAsync(LatestReleaseApi, cts.Token).GetAwaiter().GetResult();
            if (!resp.IsSuccessStatusCode) return null;

            string json = resp.Content.ReadAsStringAsync(cts.Token).GetAwaiter().GetResult();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tag = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? "" : "";
            string cleanVer = tag.TrimStart('v', 'V');
            if (!Version.TryParse(cleanVer, out var parsedVer))
                parsedVer = new Version(0, 0, 0);

            string? htmlUrl = root.TryGetProperty("html_url", out var htmlEl) ? htmlEl.GetString() : null;
            string? body = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() : null;
            string? installerUrl = null;
            string? installerName = null;
            string? checksumsUrl = null;

            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "" : "";
                    string dl = asset.TryGetProperty("browser_download_url", out var uEl) ? uEl.GetString() ?? "" : "";
                    if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                    {
                        checksumsUrl = dl;
                    }
                    else if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                        (name.Contains("Setup", StringComparison.OrdinalIgnoreCase) || installerUrl is null))
                    {
                        installerUrl = dl;
                        installerName = name;
                    }
                }
            }

            return new ReleaseInfo(tag, parsedVer, installerUrl, installerName, checksumsUrl, htmlUrl, body);
        }
        catch
        {
            return null;
        }
    }

    private static void DownloadAndInstallUpdate(ReleaseInfo release)
    {
        if (string.IsNullOrEmpty(release.InstallerUrl)) return;

        string tempSetup = Path.Combine(Path.GetTempPath(), release.InstallerName ?? "Win11MasterTools_Setup_update.exe");
        Console.WriteLine(L.T($"\n  Скачивание {release.InstallerName ?? "обновления"}...", $"\n  Downloading {release.InstallerName ?? "update"}..."));

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd($"Win11MasterTools/{AppConfig.CurrentVersion}");

            using var resp = http.GetAsync(release.InstallerUrl, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
            resp.EnsureSuccessStatusCode();

            long total = resp.Content.Headers.ContentLength ?? -1;
            using (var netStream = resp.Content.ReadAsStream())
            using (var fs = File.Create(tempSetup))
            {
                byte[] buffer = new byte[32768];
                long downloaded = 0;
                int read;
                long lastDraw = 0;

                while ((read = netStream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    fs.Write(buffer, 0, read);
                    downloaded += read;

                    if (!Console.IsOutputRedirected && (downloaded - lastDraw >= 65536 || downloaded == total))
                    {
                        lastDraw = downloaded;
                        const int barWidth = 34;
                        if (total > 0)
                        {
                            double pct = Math.Clamp((double)downloaded / total, 0, 1);
                            int filled = (int)(pct * barWidth);
                            string bar = new string('█', filled) + new string('░', barWidth - filled);
                            Console.Write($"\r  [{bar}] {(int)(pct * 100),3}% ({UiHelpers.FormatBytes(downloaded)} / {UiHelpers.FormatBytes(total)})   ");
                        }
                        else
                        {
                            Console.Write($"\r  {UiHelpers.FormatBytes(downloaded)}   ");
                        }
                    }
                }
            }

            // Проверяем SHA-256 контрольную сумму скачанного установщика
            string actualSha256;
            using (var fsRead = File.OpenRead(tempSetup))
                actualSha256 = Convert.ToHexString(SHA256.HashData(fsRead));

            if (!string.IsNullOrEmpty(release.ChecksumsUrl))
            {
                string? expectedSha = FetchExpectedSha256(http, release.ChecksumsUrl, release.InstallerName ?? "");
                if (string.IsNullOrEmpty(expectedSha))
                {
                    UiHelpers.WriteColored(L.T("\n\n  Не найден SHA-256 хэш для установщика в SHA256SUMS.txt!\n", "\n\n  SHA-256 entry not found in SHA256SUMS.txt!\n"), ConsoleColor.Yellow);
                    if (!UiHelpers.Confirm(L.T("Всё равно запустить установщик?", "Launch installer anyway?")))
                    {
                        try { File.Delete(tempSetup); } catch { }
                        return;
                    }
                }
                else if (!string.Equals(actualSha256, expectedSha, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(tempSetup); } catch { }
                    UiHelpers.WriteColored(L.T(
                        $"\n\n  ОШИБКА: Контрольная сумма SHA-256 не совпадает!\n  Ожидалось: {expectedSha}\n  Получено:  {actualSha256}\n  Файл удалён из соображений безопасности.\n",
                        $"\n\n  ERROR: SHA-256 checksum mismatch!\n  Expected: {expectedSha}\n  Actual:   {actualSha256}\n  File deleted for security.\n"), ConsoleColor.Red);
                    UiHelpers.Pause();
                    return;
                }
                else
                {
                    UiHelpers.WriteColored(L.T($"\n  [OK] SHA-256 проверен: {actualSha256}", $"\n  [OK] SHA-256 verified: {actualSha256}"), ConsoleColor.Green);
                }
            }
            else
            {
                UiHelpers.WriteColored(L.T($"\n  Файл SHA256SUMS.txt отсутствует в релизе. SHA-256 файла: {actualSha256}", $"\n  SHA256SUMS.txt not in release. File SHA-256: {actualSha256}"), ConsoleColor.Yellow);
                if (!UiHelpers.Confirm(L.T("Запустить скачанный файл без проверки контрольной суммы?", "Launch downloaded file without checksum verification?")))
                {
                    try { File.Delete(tempSetup); } catch { }
                    return;
                }
            }

            UiHelpers.WriteColored(L.T("\n\n  Запуск установщика обновления...\n", "\n\n  Launching update installer...\n"), ConsoleColor.Green);

            string installDir = AppContext.BaseDirectory.TrimEnd('\\');
            Process.Start(new ProcessStartInfo(tempSetup, $"/SILENT /LAUNCH /DIR=\"{installDir}\"")
            {
                UseShellExecute = true
            });
            Environment.Exit(0);
        }
        catch (Exception ex)
        {
            UiHelpers.WriteColored(L.T($"\n  Ошибка обновления: {ex.Message}\n", $"\n  Update failed: {ex.Message}\n"), ConsoleColor.Red);
            UiHelpers.Pause();
        }
    }

    private static string? FetchExpectedSha256(HttpClient http, string checksumsUrl, string targetFileName)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            string content = http.GetStringAsync(checksumsUrl, cts.Token).GetAwaiter().GetResult();
            foreach (string rawLine in content.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                string line = rawLine.Trim();
                string[] parts = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && parts[0].Length == 64 &&
                    parts[^1].TrimStart('*').Equals(targetFileName, StringComparison.OrdinalIgnoreCase))
                {
                    return parts[0];
                }
            }
        }
        catch { }
        return null;
    }
}
