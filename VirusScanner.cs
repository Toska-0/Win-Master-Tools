using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace Win11Master;

public sealed record QuarantineEntry(
    string Id,
    string OriginalPath,
    string QuarantineFileName,
    string Sha256,
    long SizeBytes,
    DateTime QuarantinedUtc);

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(List<QuarantineEntry>))]
internal partial class QuarantineJsonContext : JsonSerializerContext
{
}

public static class VirusScanner
{
    private static readonly (string Name, string Url)[] MalwareFeeds =
    [
        ("Malicious-Hash Part 1 (aa)", "https://raw.githubusercontent.com/romainmarcoux/malicious-hash/main/full-hash-sha256-aa.txt"),
        ("Malicious-Hash Part 2 (ab)", "https://raw.githubusercontent.com/romainmarcoux/malicious-hash/main/full-hash-sha256-ab.txt")
    ];

    private const string EicarSha256 = "275A021BBFB6489E54D471899F7DB9D1663FC695EC2FE2A2C4538AABF651FD0F";

    private static string DbPath => Path.Combine(AppContext.BaseDirectory, "virus_db_sha256.txt");
    private static string QuarantineDir => Path.Combine(AppContext.BaseDirectory, "quarantine");
    private static string QuarantineIndexPath => Path.Combine(QuarantineDir, "quarantine_index.json");

    private sealed record ThreatMatch(string FilePath, string Sha256, long SizeBytes);

    public static void Run(bool isAdmin)
    {
        // Скачиваем базу только если её ещё нет локально (один раз при первом заходе)
        bool needInitialDownload = !File.Exists(DbPath) || new FileInfo(DbPath).Length == 0;
        var signatures = LoadOrDownloadDatabase(isAdmin, forceDownload: needInitialDownload);

        int selected = 0;
        while (true)
        {
            bool ctxEnabled = IsContextMenuInstalled();
            string dbInfo = L.T($"База: {signatures.Count:N0} сигнатур", $"DB: {signatures.Count:N0} signatures");
            var items = new List<(string Label, ConsoleColor Color)>
            {
                (L.T("Быстрая проверка (Temp, Загрузки, Рабочий стол, Автозагрузка)", "Quick Scan (Temp, Downloads, Desktop, Startup)"), ConsoleColor.Cyan),
                (L.T("Полная проверка (весь системный диск C:\\)", "Full Scan (System drive C:\\)"), ConsoleColor.Yellow),
                (L.T("Выборочная проверка (указать папку)", "Custom Scan (Choose folder)"), ConsoleColor.White),
                (L.T("Карантин (просмотр, восстановление, удаление)", "Quarantine (View, Restore, Delete)"), ConsoleColor.Magenta),
                (L.T("Проверить и обновить базы вирусов", "Check & Update Virus Databases"), ConsoleColor.Green),
                (L.T(
                    $"Контекстное меню Windows (ПКМ на файл/папку): {(ctxEnabled ? "ВКЛ" : "ВЫКЛ")}",
                    $"Windows Context Menu (Right-click file/folder): {(ctxEnabled ? "ON" : "OFF")}"), ConsoleColor.White),
                (L.T("Назад в Мастер-меню", "Back to Master Menu"), ConsoleColor.DarkGray)
            };

            int choice = UiHelpers.ShowArrowMenu(
                L.T("АНТИВИРУСНЫЙ СКАНЕР", "ANTIVIRUS SCANNER"),
                L.T("Сигнатурная проверка SHA-256 (до 250 МБ, без архивов)", "SHA-256 Signature Scanner (up to 250 MB, no archives)"),
                isAdmin,
                items,
                ref selected,
                extraStatus: dbInfo,
                infoLine: L.T("Выберите режим сканирования:", "Select scan mode:"));

            if (choice == -1 || choice == items.Count - 1) return;

            switch (choice)
            {
                case 0:
                    RunScan(GetQuickScanPaths(), L.T("Быстрая проверка", "Quick Scan"), signatures, isAdmin);
                    break;
                case 1:
                    string sysDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
                    RunScan([sysDrive], L.T($"Полная проверка ({sysDrive})", $"Full Scan ({sysDrive})"), signatures, isAdmin);
                    break;
                case 2:
                    string? folder = UiHelpers.PromptFolderSelection(
                        L.T("АНТИВИРУСНЫЙ СКАНЕР", "ANTIVIRUS SCANNER"),
                        L.T("Выборочная проверка", "Custom Scan"),
                        isAdmin);
                    if (folder is not null)
                        RunScan([folder], L.T($"Выборочная: {folder}", $"Custom: {folder}"), signatures, isAdmin);
                    break;
                case 3:
                    ManageQuarantineMenu(isAdmin);
                    break;
                case 4:
                    CheckAndUpdateDatabases(isAdmin, pauseAfter: true);
                    signatures = LoadDatabaseFromDisk();
                    break;
                case 5:
                    ToggleContextMenu();
                    break;
            }
        }
    }

    public static void ScanPathFromCli(string targetPath)
    {
        bool isAdmin = UiHelpers.IsAdministrator();
        bool needInitial = !File.Exists(DbPath) || new FileInfo(DbPath).Length == 0;
        var signatures = LoadOrDownloadDatabase(isAdmin, forceDownload: needInitial);

        string clean = targetPath.Trim().Trim('"');
        if (Directory.Exists(clean))
        {
            RunScan([clean], L.T($"Проверка: {clean}", $"Scan: {clean}"), signatures, isAdmin);
            return;
        }

        if (File.Exists(clean))
        {
            UiHelpers.DrawHeader(
                L.T("АНТИВИРУСНЫЙ СКАНЕР", "ANTIVIRUS SCANNER"),
                L.T("Проверка файла", "File Scan"),
                isAdmin);

            Console.WriteLine(L.T($"  Файл: {clean}", $"  File: {clean}"));
            try
            {
                var fi = new FileInfo(clean);
                string hash = ComputeSha256(clean);
                Console.WriteLine($"  SHA-256: {hash}\n");

                if (signatures.Contains(hash))
                {
                    var match = new ThreatMatch(clean, hash, fi.Length);
                    ShowScanResults(clean, false, 1, 0, fi.Length, [match], isAdmin);
                }
                else
                {
                    UiHelpers.WriteColored(L.T("  [OK] Угроз не обнаружено!\n", "  [OK] No threats detected!\n"), ConsoleColor.Green);
                    UiHelpers.Pause();
                }
            }
            catch (Exception ex)
            {
                UiHelpers.WriteColored($"\n  {ex.Message}\n", ConsoleColor.Red);
                UiHelpers.Pause();
            }
            return;
        }

        UiHelpers.DrawHeader(L.T("АНТИВИРУСНЫЙ СКАНЕР", "ANTIVIRUS SCANNER"), "Error", isAdmin);
        UiHelpers.WriteColored(L.T($"  Путь не найден: {clean}\n", $"  Path not found: {clean}\n"), ConsoleColor.Red);
        UiHelpers.Pause();
    }

    private const string FileShellKey = @"Software\Classes\*\shell\Win11MasterScan";
    private const string DirShellKey = @"Software\Classes\Directory\shell\Win11MasterScan";

    public static bool IsContextMenuInstalled()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(FileShellKey, false);
            return k is not null;
        }
        catch { return false; }
    }

    public static void InstallContextMenu(string exePath)
    {
        string label = L.T("Проверить в Win Master Tools", "Scan with Win Master Tools");
        string command = $"\"{exePath}\" --scan \"%1\"";

        foreach (string sub in new[] { FileShellKey, DirShellKey })
        {
            using var key = Registry.CurrentUser.CreateSubKey(sub);
            key.SetValue("", label);
            key.SetValue("Icon", exePath);
            using var cmdKey = key.CreateSubKey("command");
            cmdKey.SetValue("", command);
        }
    }

    public static void UninstallContextMenu()
    {
        foreach (string sub in new[] { FileShellKey, DirShellKey })
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(sub, false); } catch { }
        }
    }

    private static void ToggleContextMenu()
    {
        if (IsContextMenuInstalled())
        {
            UninstallContextMenu();
            UiHelpers.WriteColored(L.T("\n  Пункт удалён из контекстного меню Windows.\n", "\n  Removed from Windows context menu.\n"), ConsoleColor.Yellow);
        }
        else
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath))
            {
                InstallContextMenu(exePath);
                UiHelpers.WriteColored(L.T("\n  Пункт добавлен в контекстное меню Windows (ПКМ по файлу или папке).\n", "\n  Added to Windows context menu (right-click file or folder).\n"), ConsoleColor.Green);
            }
        }
        UiHelpers.Pause();
    }

    public static bool CheckAndUpdateDatabases(bool isAdmin, bool pauseAfter)
    {
        if (pauseAfter)
        {
            UiHelpers.DrawHeader(
                L.T("АНТИВИРУСНЫЙ СКАНЕР", "ANTIVIRUS SCANNER"),
                L.T("Проверка обновлений баз вирусов", "Checking Virus DB Updates"),
                isAdmin);
        }

        Console.WriteLine(L.T("  Проверка актуальности онлайн-баз...", "  Checking online virus feeds..."));

        bool dbExists = File.Exists(DbPath) && new FileInfo(DbPath).Length > 0;
        bool hasUpdates = !dbExists;
        string? remoteCommitSha = null;
        string? apiError = null;

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(7));
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(7) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd($"Win11MasterTools/{AppConfig.CurrentVersion}");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

            const string commitsApi = "https://api.github.com/repos/romainmarcoux/malicious-hash/commits/main?per_page=1";
            using var resp = http.GetAsync(commitsApi, cts.Token).GetAwaiter().GetResult();
            if (resp.IsSuccessStatusCode)
            {
                string json = resp.Content.ReadAsStringAsync(cts.Token).GetAwaiter().GetResult();
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("sha", out var shaEl))
                    remoteCommitSha = shaEl.GetString();
            }
            else
            {
                apiError = $"HTTP {(int)resp.StatusCode}";
            }

            if (!string.IsNullOrEmpty(remoteCommitSha))
            {
                if (!AppConfig.Current.VirusFeedEtags.TryGetValue("commit_sha", out string? localSha) ||
                    !string.Equals(localSha, remoteCommitSha, StringComparison.OrdinalIgnoreCase))
                {
                    hasUpdates = true;
                }
            }
        }
        catch (Exception ex)
        {
            apiError = ex.Message;
        }

        if (!string.IsNullOrEmpty(apiError) && dbExists && !hasUpdates)
        {
            UiHelpers.WriteColored(L.T(
                $"\n  Не удалось проверить обновления баз ({apiError}). Используется локальная база.\n",
                $"\n  Could not check DB updates ({apiError}). Using local database.\n"), ConsoleColor.Yellow);
            if (pauseAfter) UiHelpers.Pause();
            return false;
        }

        if (!hasUpdates)
        {
            UiHelpers.WriteColored(L.T("\n  Базы вирусов уже актуальны! Обновление не требуется.\n", "\n  Virus databases are already up to date!\n"), ConsoleColor.Green);
            if (pauseAfter) UiHelpers.Pause();
            return false;
        }

        UiHelpers.WriteColored(L.T("\n  Найдено обновление баз! Начинаю скачивание...\n\n", "\n  Database update available! Downloading...\n\n"), ConsoleColor.Cyan);
        bool ok = TryDownloadAllDatabases(remoteCommitSha);
        if (ok)
        {
            UiHelpers.WriteColored(L.T("\n  Все базы вирусов успешно обновлены!\n", "\n  All virus databases updated successfully!\n"), ConsoleColor.Green);
        }
        else
        {
            UiHelpers.WriteColored(L.T("\n  Не удалось скачать базы из интернета.\n", "\n  Failed to download virus databases.\n"), ConsoleColor.Red);
        }

        if (pauseAfter) UiHelpers.Pause();
        return ok;
    }

    private static HashSet<string> LoadOrDownloadDatabase(bool isAdmin, bool forceDownload)
    {
        if (forceDownload)
        {
            UiHelpers.DrawHeader(
                L.T("АНТИВИРУСНЫЙ СКАНЕР", "ANTIVIRUS SCANNER"),
                L.T("Первичная загрузка баз вирусов", "Initial Virus DB Download"),
                isAdmin);

            Console.WriteLine(L.T(
                "  База ещё не загружена. Скачивание сигнатур из интернета (выполняется 1 раз)...\n",
                "  Database not found locally. Downloading signatures (one-time setup)...\n"));

            bool ok = TryDownloadAllDatabases(null);
            if (ok)
            {
                UiHelpers.WriteColored(L.T("\n  Базы вирусов успешно скачаны!\n", "\n  Virus databases downloaded!\n"), ConsoleColor.Green);
                Thread.Sleep(600);
            }
            else
            {
                UiHelpers.WriteColored(L.T("\n  Не удалось скачать базы. Будет использован базовый набор.\n", "\n  Download failed. Using built-in minimal set.\n"), ConsoleColor.Yellow);
                Thread.Sleep(900);
            }
        }

        return LoadDatabaseFromDisk();
    }

    private static HashSet<string> LoadDatabaseFromDisk()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { EicarSha256 };
        if (File.Exists(DbPath))
        {
            try
            {
                foreach (string line in File.ReadLines(DbPath))
                {
                    string t = line.Trim();
                    if (t.Length == 64 && !t.StartsWith('#'))
                        set.Add(t);
                }
            }
            catch { }
        }
        return set;
    }

    private static string? GetRemoteFeedTag(HttpClient http, string url)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Head, url);
            using var resp = http.Send(req);
            if (!resp.IsSuccessStatusCode) return null;

            string? etag = resp.Headers.ETag?.Tag;
            long? len = resp.Content.Headers.ContentLength;
            return $"{etag ?? "none"}|{len ?? -1}";
        }
        catch
        {
            return null;
        }
    }

    private static bool TryDownloadAllDatabases(string? commitSha)
    {
        string tempCombined = DbPath + ".tmp";
        var newTags = new Dictionary<string, string>();
        int successCount = 0;

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd($"Win11MasterTools/{AppConfig.CurrentVersion}");

            if (string.IsNullOrEmpty(commitSha))
            {
                try
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                    using var cResp = http.GetAsync("https://api.github.com/repos/romainmarcoux/malicious-hash/commits/main?per_page=1", cts.Token).GetAwaiter().GetResult();
                    if (cResp.IsSuccessStatusCode)
                    {
                        string cJson = cResp.Content.ReadAsStringAsync(cts.Token).GetAwaiter().GetResult();
                        using var doc = System.Text.Json.JsonDocument.Parse(cJson);
                        if (doc.RootElement.TryGetProperty("sha", out var shaEl))
                            commitSha = shaEl.GetString();
                    }
                }
                catch { }
            }

            using (var outStream = File.Create(tempCombined))
            {
                for (int idx = 0; idx < MalwareFeeds.Length; idx++)
                {
                    var feed = MalwareFeeds[idx];
                    Console.WriteLine($"  [{idx + 1}/{MalwareFeeds.Length}] {feed.Name}");

                    try
                    {
                        using var resp = http.GetAsync(feed.Url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
                        if (!resp.IsSuccessStatusCode)
                        {
                            Console.WriteLine($"    HTTP {(int)resp.StatusCode} — пропущено");
                            continue;
                        }

                        long totalBytes = resp.Content.Headers.ContentLength ?? -1;
                        string tag = $"{resp.Headers.ETag?.Tag ?? "none"}|{totalBytes}";
                        newTags[feed.Url] = tag;

                        using var netStream = resp.Content.ReadAsStream();
                        byte[] buffer = new byte[32768];
                        long totalRead = 0;
                        int read;
                        long lastDraw = 0;

                        while ((read = netStream.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            outStream.Write(buffer, 0, read);
                            totalRead += read;

                            if (!Console.IsOutputRedirected && (totalRead - lastDraw >= 65536 || totalRead == totalBytes))
                            {
                                lastDraw = totalRead;
                                DrawDownloadProgress(totalRead, totalBytes);
                            }
                        }

                        outStream.WriteByte((byte)'\n');
                        Console.WriteLine();
                        successCount++;
                    }
                    catch
                    {
                        Console.WriteLine(L.T("    Ошибка загрузки части базы.", "    Error downloading feed part."));
                    }
                }
            }

            if (successCount < MalwareFeeds.Length)
            {
                if (File.Exists(tempCombined)) File.Delete(tempCombined);
                Console.WriteLine(L.T(
                    $"  Скачано только {successCount} из {MalwareFeeds.Length} частей. Существующая база сохранена без изменений.",
                    $"  Downloaded only {successCount} of {MalwareFeeds.Length} feeds. Existing database kept intact."));
                return false;
            }

            string backupPath = DbPath + ".bak";
            if (File.Exists(DbPath))
            {
                File.Replace(tempCombined, DbPath, backupPath);
                try { if (File.Exists(backupPath)) File.Delete(backupPath); } catch { }
            }
            else
            {
                File.Move(tempCombined, DbPath);
            }

            foreach (var kv in newTags)
                AppConfig.Current.VirusFeedEtags[kv.Key] = kv.Value;
            if (!string.IsNullOrEmpty(commitSha))
                AppConfig.Current.VirusFeedEtags["commit_sha"] = commitSha;
            AppConfig.Current.LastVirusDbUpdateUtc = DateTime.UtcNow;
            AppConfig.Save();

            return true;
        }
        catch
        {
            if (File.Exists(tempCombined)) File.Delete(tempCombined);
            return false;
        }
    }

    private static void DrawDownloadProgress(long downloaded, long total)
    {
        const int barWidth = 34;
        if (total > 0)
        {
            double pct = Math.Clamp((double)downloaded / total, 0, 1);
            int filled = (int)(pct * barWidth);
            string bar = new string('█', filled) + new string('░', barWidth - filled);
            Console.Write($"\r    [{bar}] {(int)(pct * 100),3}% ({UiHelpers.FormatBytes(downloaded)} / {UiHelpers.FormatBytes(total)})   ");
        }
        else
        {
            Console.Write($"\r    {L.T("Загружено", "Downloaded")}: {UiHelpers.FormatBytes(downloaded)}   ");
        }
    }

    private static List<string> GetQuickScanPaths()
    {
        var paths = new List<string>
        {
            Path.GetTempPath(),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.Startup),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp")
        };

        return paths.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void RunScan(List<string> roots, string scanTitle, HashSet<string> signatures, bool isAdmin)
    {
        UiHelpers.DrawHeader(L.T("АНТИВИРУСНЫЙ СКАНЕР", "ANTIVIRUS SCANNER"), scanTitle, isAdmin);
        Console.WriteLine(L.T(
            "  Подготовка списка файлов... ([Esc] или [Q] — отмена)\n",
            "  Preparing file list... ([Esc] or [Q] — cancel)\n"));

        var filesToScan = new List<string>();
        bool cancelled = false;

        foreach (string root in roots)
        {
            if (cancelled) break;
            CollectFiles(root, filesToScan, ref cancelled);
        }

        if (cancelled)
        {
            UiHelpers.WriteColored(L.T("\n\n  Сканирование отменено пользователем.\n", "\n\n  Scan cancelled by user.\n"), ConsoleColor.Yellow);
            UiHelpers.Pause();
            return;
        }

        if (filesToScan.Count == 0)
        {
            UiHelpers.WriteColored(L.T("\n  Файлы для проверки не найдены.\n", "\n  No files found to scan.\n"), ConsoleColor.Yellow);
            UiHelpers.Pause();
            return;
        }

        var threats = new List<ThreatMatch>();
        var recentLog = new Queue<(string Text, bool IsThreat)>();
        const int maxRecentLines = 10;

        int checkedCount = 0;
        int skippedCount = 0;
        long bytesScanned = 0;
        long lastUiTick = 0;

        if (!Console.IsOutputRedirected)
        {
            try { Console.Clear(); Console.CursorVisible = false; } catch { }
        }

        try
        {
            for (int i = 0; i < filesToScan.Count; i++)
            {
                if (!Console.IsInputRedirected && Console.KeyAvailable)
                {
                    var k = Console.ReadKey(intercept: true).Key;
                    if (k == ConsoleKey.Escape || k == ConsoleKey.Q)
                    {
                        cancelled = true;
                        break;
                    }
                }

                string file = filesToScan[i];
                bool isThreat = false;

                try
                {
                    var fi = new FileInfo(file);
                    if (fi.Exists && fi.Length > 0 && fi.Length <= 250L * 1024 * 1024)
                    {
                        string hash = ComputeSha256(file);
                        bytesScanned += fi.Length;
                        if (signatures.Contains(hash))
                        {
                            isThreat = true;
                            threats.Add(new ThreatMatch(file, hash, fi.Length));
                        }
                        checkedCount++;
                    }
                    else
                    {
                        skippedCount++;
                    }
                }
                catch
                {
                    skippedCount++;
                }

                string tag = isThreat ? L.T("[УГРОЗА] ", "[THREAT] ") : "[OK] ";
                string shortLine = tag + TruncatePath(file, 66);
                recentLog.Enqueue((shortLine, isThreat));
                while (recentLog.Count > maxRecentLines)
                    recentLog.Dequeue();

                long now = Environment.TickCount64;
                if (!Console.IsOutputRedirected && (isThreat || now - lastUiTick >= 60 || i == filesToScan.Count - 1))
                {
                    lastUiTick = now;
                    RenderScanScreen(scanTitle, recentLog, file, i + 1, filesToScan.Count, checkedCount, threats.Count);
                }
            }
        }
        finally
        {
            if (!Console.IsOutputRedirected)
            {
                try { Console.CursorVisible = true; } catch { }
            }
        }

        ShowScanResults(scanTitle, cancelled, checkedCount, skippedCount, bytesScanned, threats, isAdmin);
    }

    private static void RenderScanScreen(
        string scanTitle,
        Queue<(string Text, bool IsThreat)> recentLog,
        string currentFile,
        int processed,
        int total,
        int checkedCount,
        int threatCount)
    {
        try { Console.SetCursorPosition(0, 0); } catch { return; }

        int width = 76;
        try { width = Math.Max(60, Math.Min(100, Console.WindowWidth - 2)); } catch { }

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine((L.T("  === АНТИВИРУСНЫЙ СКАНЕР | ", "  === ANTIVIRUS SCANNER | ") + scanTitle + " ===").PadRight(width));
        Console.ResetColor();
        Console.WriteLine(L.T("  Последние проверенные файлы:", "  Recently scanned files:").PadRight(width));

        var lines = recentLog.ToArray();
        for (int row = 0; row < 10; row++)
        {
            if (row < lines.Length)
            {
                Console.ForegroundColor = lines[row].IsThreat ? ConsoleColor.Red : ConsoleColor.DarkGray;
                Console.WriteLine(("    " + lines[row].Text).PadRight(width));
                Console.ResetColor();
            }
            else
            {
                Console.WriteLine(new string(' ', width));
            }
        }

        Console.WriteLine(new string(' ', width));
        Console.ForegroundColor = ConsoleColor.White;
        Console.WriteLine((L.T("  Проверяется: ", "  Scanning: ") + TruncatePath(currentFile, width - 16)).PadRight(width));
        Console.ResetColor();

        Console.WriteLine(("  " + new string('─', Math.Max(40, width - 4))).PadRight(width));

        const int barWidth = 36;
        double pct = total > 0 ? Math.Clamp((double)processed / total, 0, 1) : 1;
        int filled = (int)(pct * barWidth);
        string bar = new string('█', filled) + new string('░', barWidth - filled);

        Console.ForegroundColor = ConsoleColor.Green;
        Console.Write($"  [{bar}] ");
        Console.ForegroundColor = ConsoleColor.White;
        Console.WriteLine($"{(int)(pct * 100),3}% ({processed}/{total})".PadRight(Math.Max(10, width - barWidth - 6)));

        Console.Write(L.T($"  Проверено: {checkedCount}   |   Найдено угроз: ", $"  Checked: {checkedCount}   |   Threats found: "));
        Console.ForegroundColor = threatCount > 0 ? ConsoleColor.Red : ConsoleColor.Green;
        Console.Write(threatCount.ToString());
        Console.ResetColor();
        Console.WriteLine(new string(' ', 20));

        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine(L.T("  [Esc] или [Q] — Завершить сканирование", "  [Esc] or [Q] — Stop scanning").PadRight(width));
        Console.ResetColor();
    }

    private static void ShowScanResults(
        string scanTitle,
        bool cancelled,
        int checkedCount,
        int skippedCount,
        long bytesScanned,
        List<ThreatMatch> threats,
        bool isAdmin)
    {
        UiHelpers.DrawHeader(
            L.T("АНТИВИРУСНЫЙ СКАНЕР", "ANTIVIRUS SCANNER"),
            cancelled ? L.T("Сканирование прервано", "Scan stopped") : L.T("Сканирование завершено", "Scan complete"),
            isAdmin);

        Console.WriteLine(L.T($"  Режим:           {scanTitle}", $"  Mode:            {scanTitle}"));
        Console.WriteLine(L.T($"  Проверено:       {checkedCount} файл. ({UiHelpers.FormatBytes(bytesScanned)})", $"  Scanned:         {checkedCount} files ({UiHelpers.FormatBytes(bytesScanned)})"));
        Console.WriteLine(L.T($"  Пропущено/занято:{skippedCount}", $"  Skipped/locked:  {skippedCount}"));
        Console.Write(L.T("  Найдено угроз:   ", "  Threats found:   "));
        UiHelpers.WriteColored($"{threats.Count}\n\n", threats.Count > 0 ? ConsoleColor.Red : ConsoleColor.Green);

        if (threats.Count == 0)
        {
            UiHelpers.WriteColored(L.T("  Угроз не обнаружено!\n", "  No threats detected!\n"), ConsoleColor.Green);
            UiHelpers.Pause();
            return;
        }

        Console.WriteLine(L.T("  Обнаруженные угрозы:", "  Detected threats:"));
        for (int i = 0; i < threats.Count; i++)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"  {i + 1,2}. {threats[i].FilePath} ({UiHelpers.FormatBytes(threats[i].SizeBytes)})");
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine($"      SHA-256: {threats[i].Sha256}");
            Console.ResetColor();
        }

        var actItems = new List<(string Label, ConsoleColor Color)>
        {
            (L.T("Поместить все найденные угрозы в Карантин (quarantine\\)", "Move all threats to Quarantine (quarantine\\)"), ConsoleColor.Yellow),
            (L.T("Удалить все найденные угрозы в Корзину Windows", "Move all threats to Recycle Bin"), ConsoleColor.Red),
            (L.T("Сохранить отчёт в файл", "Save report to file"), ConsoleColor.Cyan),
            (L.T("Ничего не делать / Назад", "Do nothing / Back"), ConsoleColor.DarkGray)
        };
        int actSel = 0;
        int act = UiHelpers.ShowArrowMenu(
            L.T("АНТИВИРУСНЫЙ СКАНЕР", "ANTIVIRUS SCANNER"),
            L.T($"Обнаружено угроз: {threats.Count}", $"Threats detected: {threats.Count}"),
            isAdmin,
            actItems,
            ref actSel);

        switch (act)
        {
            case 0:
                MoveToQuarantine(threats);
                break;
            case 1:
                if (UiHelpers.Confirm(L.T("Переместить все обнаруженные файлы в Корзину?", "Move all detected files to Recycle Bin?")))
                {
                    int del = threats.Count(t => UiHelpers.MoveToRecycleBin(t.FilePath));
                    UiHelpers.WriteColored(L.T($"\n  Перемещено в Корзину: {del} из {threats.Count}.\n", $"\n  Moved to Recycle Bin: {del} of {threats.Count}.\n"), ConsoleColor.Green);
                    UiHelpers.Pause();
                }
                break;
            case 2:
                SaveScanReport(threats);
                break;
        }
    }

    private static void MoveToQuarantine(List<ThreatMatch> threats)
    {
        Directory.CreateDirectory(QuarantineDir);
        var index = LoadQuarantineIndex();
        int moved = 0;

        foreach (var t in threats)
        {
            try
            {
                if (!File.Exists(t.FilePath)) continue;
                string id = Guid.NewGuid().ToString("N");
                string qName = $"{Path.GetFileName(t.FilePath)}_{id}.quarantine";
                string dest = Path.Combine(QuarantineDir, qName);
                File.Move(t.FilePath, dest);
                index.Add(new QuarantineEntry(id, t.FilePath, qName, t.Sha256, t.SizeBytes, DateTime.UtcNow));
                moved++;
            }
            catch { }
        }

        SaveQuarantineIndex(index);
        UiHelpers.WriteColored(L.T($"\n  Помещено в карантин ({QuarantineDir}): {moved} из {threats.Count}.\n", $"\n  Quarantined ({QuarantineDir}): {moved} of {threats.Count}.\n"), ConsoleColor.Green);
        UiHelpers.Pause();
    }

    private static List<QuarantineEntry> LoadQuarantineIndex()
    {
        if (!File.Exists(QuarantineIndexPath)) return new();
        try
        {
            string json = File.ReadAllText(QuarantineIndexPath, Encoding.UTF8);
            return JsonSerializer.Deserialize(json, QuarantineJsonContext.Default.ListQuarantineEntry) ?? new();
        }
        catch { return new(); }
    }

    private static void SaveQuarantineIndex(List<QuarantineEntry> list)
    {
        try
        {
            Directory.CreateDirectory(QuarantineDir);
            string json = JsonSerializer.Serialize(list, QuarantineJsonContext.Default.ListQuarantineEntry);
            File.WriteAllText(QuarantineIndexPath, json, Encoding.UTF8);
        }
        catch { }
    }

    private static void ManageQuarantineMenu(bool isAdmin)
    {
        int sel = 0;
        while (true)
        {
            var index = LoadQuarantineIndex();
            // Очищаем записи, файлов которых уже нет на диске
            index.RemoveAll(e => !File.Exists(Path.Combine(QuarantineDir, e.QuarantineFileName)));
            SaveQuarantineIndex(index);

            if (index.Count == 0)
            {
                UiHelpers.DrawHeader(L.T("КАРАНТИН", "QUARANTINE"), L.T("Пусто", "Empty"), isAdmin);
                Console.WriteLine(L.T("  В карантине нет файлов.", "  Quarantine is empty."));
                UiHelpers.Pause();
                return;
            }

            var menu = index.Select(e =>
                ($"{Path.GetFileName(e.OriginalPath)} ({UiHelpers.FormatBytes(e.SizeBytes)}) — {e.OriginalPath}", ConsoleColor.Yellow)).ToList();
            menu.Add((L.T("Назад", "Back"), ConsoleColor.DarkGray));

            int choice = UiHelpers.ShowArrowMenu(
                L.T("КАРАНТИН АНТИВИРУСА", "ANTIVIRUS QUARANTINE"),
                L.T($"Файлов в карантине: {index.Count}", $"Quarantined files: {index.Count}"),
                isAdmin,
                menu,
                ref sel);

            if (choice == -1 || choice == menu.Count - 1) return;

            var entry = index[choice];
            var actions = new List<(string Label, ConsoleColor Color)>
            {
                (L.T("Восстановить в исходную папку", "Restore to original path"), ConsoleColor.Green),
                (L.T("Удалить навсегда", "Delete permanently"), ConsoleColor.Red),
                (L.T("Назад", "Back"), ConsoleColor.DarkGray)
            };

            int actSel = 0;
            int act = UiHelpers.ShowArrowMenu(
                L.T("КАРАНТИН", "QUARANTINE"),
                entry.OriginalPath,
                isAdmin,
                actions,
                ref actSel);

            string qPath = Path.Combine(QuarantineDir, entry.QuarantineFileName);
            if (act == 0)
            {
                try
                {
                    string? origDir = Path.GetDirectoryName(entry.OriginalPath);
                    if (!string.IsNullOrEmpty(origDir)) Directory.CreateDirectory(origDir);
                    if (File.Exists(entry.OriginalPath))
                    {
                        UiHelpers.WriteColored(L.T("\n  Файл по исходному пути уже существует.\n", "\n  A file already exists at the original path.\n"), ConsoleColor.Yellow);
                        UiHelpers.Pause();
                        continue;
                    }
                    File.Move(qPath, entry.OriginalPath);
                    index.RemoveAt(choice);
                    SaveQuarantineIndex(index);
                    UiHelpers.WriteColored(L.T($"\n  Восстановлено: {entry.OriginalPath}\n", $"\n  Restored: {entry.OriginalPath}\n"), ConsoleColor.Green);
                }
                catch (Exception ex)
                {
                    UiHelpers.WriteColored($"\n  {ex.Message}\n", ConsoleColor.Red);
                }
                UiHelpers.Pause();
            }
            else if (act == 1 && UiHelpers.Confirm(L.T("Удалить файл из карантина навсегда?", "Delete file from quarantine permanently?")))
            {
                try { if (File.Exists(qPath)) File.Delete(qPath); } catch { }
                index.RemoveAt(choice);
                SaveQuarantineIndex(index);
            }
        }
    }

    private static void SaveScanReport(List<ThreatMatch> threats)
    {
        string path = Path.Combine(AppContext.BaseDirectory, $"scan_report_{DateTime.Now:yyyy-MM-dd_HH-mm}.txt");
        var sb = new StringBuilder();
        sb.AppendLine($"Scan report {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine(new string('=', 66));
        foreach (var t in threats)
            sb.AppendLine($"{t.FilePath} | {UiHelpers.FormatBytes(t.SizeBytes)} | SHA256: {t.Sha256}");

        try
        {
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            UiHelpers.WriteColored(L.T($"\n  Отчёт сохранён: {path}\n", $"\n  Report saved: {path}\n"), ConsoleColor.Green);
        }
        catch (Exception ex)
        {
            UiHelpers.WriteColored($"\n  {ex.Message}\n", ConsoleColor.Red);
        }
        UiHelpers.Pause();
    }

    private static bool IsSelfExcludedPath(string path)
    {
        string appDir = AppContext.BaseDirectory.TrimEnd('\\');
        if (path.StartsWith(appDir, StringComparison.OrdinalIgnoreCase))
            return true;

        string name = Path.GetFileName(path);
        return name.Equals("WinMasterTools.sys", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("Win11MasterTools.sys", StringComparison.OrdinalIgnoreCase);
    }

    private static void CollectFiles(string dir, List<string> result, ref bool cancelled)
    {
        if (cancelled) return;
        if (IsSelfExcludedPath(dir)) return;

        if (!Console.IsInputRedirected && Console.KeyAvailable)
        {
            var k = Console.ReadKey(intercept: true).Key;
            if (k == ConsoleKey.Escape || k == ConsoleKey.Q)
            {
                cancelled = true;
                return;
            }
        }

        try
        {
            foreach (string f in Directory.EnumerateFiles(dir))
            {
                if (IsSelfExcludedPath(f)) continue;
                result.Add(f);
                if (result.Count % 500 == 0 && !Console.IsOutputRedirected)
                    Console.Write($"\r  {L.T("Найдено файлов", "Files found")}: {result.Count}   ");
            }

            foreach (string sub in Directory.EnumerateDirectories(dir))
            {
                try
                {
                    var di = new DirectoryInfo(sub);
                    if (di.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                    CollectFiles(sub, result, ref cancelled);
                }
                catch { }
            }
        }
        catch { }
    }

    private static string ComputeSha256(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static string TruncatePath(string path, int maxLen)
    {
        if (maxLen < 12 || path.Length <= maxLen) return path;
        int keep = (maxLen - 3) / 2;
        return path[..keep] + "..." + path[^keep..];
    }
}
