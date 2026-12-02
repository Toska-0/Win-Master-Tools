using System.IO.Enumeration;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace Win11Master;

public static class CleaningEngine
{
    private const uint SHERB_NOCONFIRMATION = 0x00000001;
    private const uint SHERB_NOPROGRESSUI = 0x00000002;
    private const uint SHERB_NOSOUND = 0x00000004;

    [StructLayout(LayoutKind.Sequential)]
    private struct SHQUERYRBINFO
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? pszRootPath, uint dwFlags);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static string GetAppDirectory() => AppContext.BaseDirectory;
    public static string GetSettingsPath() => Path.Combine(GetAppDirectory(), "settings.json");
    public static string GetLogPath() => Path.Combine(GetAppDirectory(), "cleaner.log");

    public static List<CleanupPreset> GetPresets() =>
    [
        new(L.T("Быстрая безопасная", "Quick Safe"),
            L.T("Temp, Корзина, Эскизы, Логи и дампы сбоев", "Temp, Recycle Bin, Thumbnails, Logs & Crash Dumps"),
            ["user_temp", "win_temp", "recycle_bin", "thumbnails", "logs_dumps"]),
        new(L.T("Глубокая системная", "Deep System"),
            L.T("Всё безопасное + Windows Update, Delivery Optimization, Store/UWP, Шейдеры", "Safe items + Windows Update, Delivery Optimization, Store/UWP, Shaders"),
            ["user_temp", "win_temp", "recycle_bin", "win_update_cache", "delivery_opt", "thumbnails", "logs_dumps", "uwp_store_cache", "shader_cache"]),
        new(L.T("Игровая и браузеры", "Gaming & Browsers"),
            L.T("Кэш браузеров, Steam/Discord/Telegram, Шейдеры, Корзина, Temp", "Browser cache, Steam/Discord/Telegram, Shaders, Recycle Bin, Temp"),
            ["user_temp", "recycle_bin", "browser_cache", "apps_launchers_cache", "shader_cache"]),
        new(L.T("Для разработчика", "Developer"),
            L.T("Кэш pip, npm, NuGet, winget, Gradle, Cargo + Temp и Корзина", "pip, npm, NuGet, winget, Gradle, Cargo caches + Temp & Recycle Bin"),
            ["user_temp", "recycle_bin", "dev_cache"])
    ];

    public static List<CleanupCategory> BuildCategories()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        string sysDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
        string userTemp = Path.GetTempPath();

        return
        [
            new()
            {
                Id = "user_temp",
                Name = L.T("Временные файлы пользователя (%TEMP%)", "User Temporary Files (%TEMP%)"),
                Description = L.T("Временные файлы программ и установщиков текущего пользователя.", "Temporary files of apps and installers for the current user."),
                RequiresAdmin = false,
                DefaultEnabled = true,
                Targets = { new(userTemp, "*", true, true) }
            },
            new()
            {
                Id = "win_temp",
                Name = L.T("Системные временные файлы (Windows\\Temp)", "System Temporary Files (Windows\\Temp)"),
                Description = L.T("Временные файлы служб и системных процессов Windows.", "Temporary files of Windows services and system processes."),
                RequiresAdmin = true,
                DefaultEnabled = true,
                Targets = { new(Path.Combine(winDir, "Temp"), "*", true, true) }
            },
            new()
            {
                Id = "recycle_bin",
                Name = L.T("Корзина (Recycle Bin)", "Recycle Bin"),
                Description = L.T("Полная очистка удалённых файлов в Корзине на всех дисках.", "Empty deleted files in the Recycle Bin across all drives."),
                RequiresAdmin = false,
                DefaultEnabled = true,
                IsRecycleBin = true
            },
            new()
            {
                Id = "win_update_cache",
                Name = L.T("Кэш Центра обновления Windows", "Windows Update Cache"),
                Description = L.T("SoftwareDistribution\\Download (с временной остановкой wuauserv/bits).", "SoftwareDistribution\\Download (temporarily pauses wuauserv/bits)."),
                RequiresAdmin = true,
                DefaultEnabled = true,
                IsWindowsUpdate = true,
                Targets = { new(Path.Combine(winDir, "SoftwareDistribution", "Download"), "*", true, false) }
            },
            new()
            {
                Id = "delivery_opt",
                Name = L.T("Кэш оптимизации доставки (Delivery Optimization)", "Delivery Optimization Cache"),
                Description = L.T("Кэш P2P-загрузки обновлений Windows 11.", "P2P Windows 11 update download cache."),
                RequiresAdmin = true,
                DefaultEnabled = true,
                Targets =
                {
                    new(Path.Combine(winDir, "SoftwareDistribution", "DeliveryOptimization", "Cache"), "*", true, false),
                    new(Path.Combine(winDir, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache"), "*", true, false)
                }
            },
            new()
            {
                Id = "thumbnails",
                Name = L.T("Кэш эскизов и иконок проводника", "Explorer Thumbnails & Icon Cache"),
                Description = L.T("Файлы thumbcache_*.db и iconcache_*.db (пересоздаются автоматически).", "thumbcache_*.db and iconcache_*.db files (rebuilt automatically)."),
                RequiresAdmin = false,
                DefaultEnabled = true,
                Targets =
                {
                    new(Path.Combine(localAppData, "Microsoft", "Windows", "Explorer"), "thumbcache_*.db", false, false),
                    new(Path.Combine(localAppData, "Microsoft", "Windows", "Explorer"), "iconcache_*.db", false, false)
                }
            },
            new()
            {
                Id = "logs_dumps",
                Name = L.T("Логи, отчёты об ошибках и дампы памяти", "Logs, Error Reports & Crash Dumps"),
                Description = L.T("Журналы CBS, отчёты WER, файлы Minidump и CrashDumps.", "CBS logs, WER reports, Minidump and CrashDumps."),
                RequiresAdmin = true,
                DefaultEnabled = true,
                Targets =
                {
                    new(Path.Combine(winDir, "Logs", "CBS"), "*.log", false, true),
                    new(Path.Combine(winDir, "Minidump"), "*", true, false),
                    new(Path.Combine(localAppData, "CrashDumps"), "*", true, false),
                    new(Path.Combine(programData, "Microsoft", "Windows", "WER", "ReportArchive"), "*", true, false),
                    new(Path.Combine(programData, "Microsoft", "Windows", "WER", "ReportQueue"), "*", true, false),
                    new(Path.Combine(localAppData, "Microsoft", "Windows", "WER", "ReportArchive"), "*", true, false)
                }
            },
            new()
            {
                Id = "uwp_store_cache",
                Name = L.T("Кэш Microsoft Store и UWP-приложений", "Microsoft Store & UWP Apps Cache"),
                Description = L.T("Папки LocalCache и TempState встроенных приложений Windows.", "LocalCache and TempState folders of Windows Store apps."),
                RequiresAdmin = false,
                DefaultEnabled = false,
                Targets = BuildUwpTargets(localAppData)
            },
            new()
            {
                Id = "browser_cache",
                Name = L.T("Кэш браузеров (Edge, Chrome, Firefox, Yandex)", "Browser Cache (Edge, Chrome, Firefox, Yandex)"),
                Description = L.T("Только временный кэш страниц и GPUCache. Пароли, куки и история НЕ удаляются.", "Temporary web/GPU cache only. Passwords, cookies, and history are kept."),
                RequiresAdmin = false,
                DefaultEnabled = false,
                Targets = BuildBrowserCacheTargets(localAppData, appData)
            },
            new()
            {
                Id = "apps_launchers_cache",
                Name = L.T("Кэш мессенджеров и лаунчеров (Discord, Telegram, Steam, Epic)", "Messengers & Launchers Cache (Discord, Telegram, Steam, Epic)"),
                Description = L.T("Только временный кэш интерфейса и медиафайлов, без логинов и переписок.", "UI and media cache only, no logins or chats deleted."),
                RequiresAdmin = false,
                DefaultEnabled = false,
                Targets = BuildLauncherTargets(localAppData, appData, programData)
            },
            new()
            {
                Id = "shader_cache",
                Name = L.T("Кэш шейдеров DirectX / NVIDIA / AMD", "DirectX / NVIDIA / AMD Shader Cache"),
                Description = L.T("Скомпилированные шейдеры игр и приложений (безопасно пересоздаются).", "Compiled game/app shaders (safely rebuilt on demand)."),
                RequiresAdmin = false,
                DefaultEnabled = false,
                Targets =
                {
                    new(Path.Combine(localAppData, "D3DSCache"), "*", true, false),
                    new(Path.Combine(localAppData, "NVIDIA", "DXCache"), "*", true, false),
                    new(Path.Combine(localAppData, "NVIDIA", "GLCache"), "*", true, false),
                    new(Path.Combine(localAppData, "AMD", "DxCache"), "*", true, false)
                }
            },
            new()
            {
                Id = "dev_cache",
                Name = L.T("Кэш разработчика (pip, npm, NuGet, winget, Gradle, Cargo)", "Developer Cache (pip, npm, NuGet, winget, Gradle, Cargo)"),
                Description = L.T("Локальные кэши загруженных пакетов и сборок.", "Local package manager and build caches."),
                RequiresAdmin = false,
                DefaultEnabled = false,
                Targets =
                {
                    new(Path.Combine(localAppData, "pip", "cache"), "*", true, false),
                    new(Path.Combine(localAppData, "npm-cache"), "*", true, false),
                    new(Path.Combine(appData, "npm-cache"), "*", true, false),
                    new(Path.Combine(localAppData, "NuGet", "v3-cache"), "*", true, false),
                    new(Path.Combine(localAppData, "Temp", "WinGet"), "*", true, false),
                    new(Path.Combine(userProfile, ".gradle", "caches"), "*", true, false),
                    new(Path.Combine(userProfile, ".cargo", "registry", "cache"), "*", true, false)
                }
            },
            new()
            {
                Id = "prefetch",
                Name = L.T("Кэш ускорения запуска (Windows Prefetch)", "Windows Prefetch Cache"),
                Description = L.T("Файлы *.pf. Рекомендуется очищать только при проблемах с диском.", "*.pf files. Only recommended when troubleshooting."),
                RequiresAdmin = true,
                DefaultEnabled = false,
                Targets = { new(Path.Combine(winDir, "Prefetch"), "*.pf", false, true) }
            },
            new()
            {
                Id = "print_spooler",
                Name = L.T("Очередь печати Windows (spool\\PRINTERS)", "Windows Print Spooler (spool\\PRINTERS)"),
                Description = L.T("Зависшие задания печати в C:\\Windows\\System32\\spool\\PRINTERS.", "Stuck print jobs in C:\\Windows\\System32\\spool\\PRINTERS."),
                RequiresAdmin = true,
                DefaultEnabled = false,
                Targets = { new(Path.Combine(winDir, "System32", "spool", "PRINTERS"), "*", false, false) }
            },
            new()
            {
                Id = "windows_old",
                Name = L.T("Предыдущая версия Windows (C:\\Windows.old)", "Previous Windows Installation (C:\\Windows.old)"),
                Description = L.T("Резервная копия после обновления Windows 11. Откат системы станет невозможен!", "Backup after Windows 11 upgrade. Rollback will no longer be possible!"),
                RequiresAdmin = true,
                DefaultEnabled = false,
                IsHighRisk = true,
                Targets = { new(Path.Combine(sysDrive, "Windows.old"), "*", true, false) }
            }
        ];
    }

    private static List<PathTarget> BuildUwpTargets(string localAppData)
    {
        var targets = new List<PathTarget>();
        string packagesDir = Path.Combine(localAppData, "Packages");
        if (!Directory.Exists(packagesDir)) return targets;

        try
        {
            foreach (string pkg in Directory.GetDirectories(packagesDir))
            {
                string localCache = Path.Combine(pkg, "LocalCache");
                if (Directory.Exists(localCache))
                    targets.Add(new PathTarget(localCache, "*", true, true));

                string tempState = Path.Combine(pkg, "TempState");
                if (Directory.Exists(tempState))
                    targets.Add(new PathTarget(tempState, "*", true, true));
            }
        }
        catch { }
        return targets;
    }

    private static List<PathTarget> BuildLauncherTargets(string localAppData, string appData, string programData)
    {
        var targets = new List<PathTarget>();

        // Discord
        string discordRoot = Path.Combine(appData, "discord");
        if (Directory.Exists(discordRoot))
        {
            foreach (string sub in new[] { "Cache", "Code Cache", "GPUCache" })
            {
                string p = Path.Combine(discordRoot, sub);
                if (Directory.Exists(p)) targets.Add(new PathTarget(p, "*", true, false));
            }
        }

        // Telegram Desktop
        string tgCache = Path.Combine(appData, "Telegram Desktop", "tdata", "user_data", "cache");
        if (Directory.Exists(tgCache))
            targets.Add(new PathTarget(tgCache, "*", true, false));

        // Steam (стандартный путь и LocalAppData)
        string[] steamRoots =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"),
            Path.Combine(localAppData, "Steam")
        };
        foreach (string steam in steamRoots)
        {
            if (!Directory.Exists(steam)) continue;
            string httpCache = Path.Combine(steam, "appcache", "httpcache");
            if (Directory.Exists(httpCache)) targets.Add(new PathTarget(httpCache, "*", true, false));
            string htmlCache = Path.Combine(steam, "htmlcache");
            if (Directory.Exists(htmlCache)) targets.Add(new PathTarget(htmlCache, "*", true, false));
        }

        // Epic Games Launcher
        string epicSaved = Path.Combine(localAppData, "EpicGamesLauncher", "Saved");
        if (Directory.Exists(epicSaved))
        {
            try
            {
                foreach (string dir in Directory.GetDirectories(epicSaved, "webcache*"))
                    targets.Add(new PathTarget(dir, "*", true, false));
            }
            catch { }
        }

        return targets;
    }

    private static List<PathTarget> BuildBrowserCacheTargets(string localAppData, string appData)
    {
        var targets = new List<PathTarget>();

        string[] chromiumRoots =
        {
            Path.Combine(localAppData, "Microsoft", "Edge", "User Data"),
            Path.Combine(localAppData, "Google", "Chrome", "User Data"),
            Path.Combine(localAppData, "Yandex", "YandexBrowser", "User Data"),
            Path.Combine(localAppData, "BraveSoftware", "Brave-Browser", "User Data"),
            Path.Combine(appData, "Opera Software", "Opera Stable")
        };

        string[] cacheSubfolders = { "Cache", "Code Cache", "GPUCache", "DawnCache", "GrShaderCache" };

        foreach (string root in chromiumRoots)
        {
            if (!Directory.Exists(root)) continue;

            var profileDirs = new List<string> { root };
            try
            {
                foreach (string dir in Directory.GetDirectories(root))
                {
                    string name = Path.GetFileName(dir);
                    if (name.Equals("Default", StringComparison.OrdinalIgnoreCase) ||
                        name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase))
                    {
                        profileDirs.Add(dir);
                    }
                }
            }
            catch { }

            foreach (string profile in profileDirs)
            {
                foreach (string sub in cacheSubfolders)
                {
                    string cachePath = Path.Combine(profile, sub);
                    if (Directory.Exists(cachePath))
                        targets.Add(new PathTarget(cachePath, "*", true, false));
                }
            }
        }

        string firefoxProfiles = Path.Combine(localAppData, "Mozilla", "Firefox", "Profiles");
        if (Directory.Exists(firefoxProfiles))
        {
            try
            {
                foreach (string profile in Directory.GetDirectories(firefoxProfiles))
                {
                    string cache2 = Path.Combine(profile, "cache2");
                    if (Directory.Exists(cache2))
                        targets.Add(new PathTarget(cache2, "*", true, false));
                }
            }
            catch { }
        }

        return targets;
    }

    public static CleanerSettings LoadSettings(List<CleanupCategory> categories)
    {
        string path = GetSettingsPath();
        CleanerSettings? loaded = null;

        if (File.Exists(path))
        {
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                loaded = JsonSerializer.Deserialize(json, CleanerJsonContext.Default.CleanerSettings);
            }
            catch
            {
                loaded = null;
            }
        }

        if (loaded is null)
        {
            loaded = new CleanerSettings
            {
                EnabledCategoryIds = categories.Where(c => c.DefaultEnabled).Select(c => c.Id).ToList()
            };
        }

        var enabledSet = new HashSet<string>(loaded.EnabledCategoryIds, StringComparer.OrdinalIgnoreCase);
        foreach (var cat in categories)
        {
            cat.Enabled = enabledSet.Contains(cat.Id);
        }

        return loaded;
    }

    public static void SaveSettings(CleanerSettings settings, List<CleanupCategory> categories)
    {
        settings.EnabledCategoryIds = categories.Where(c => c.Enabled).Select(c => c.Id).ToList();
        try
        {
            string json = JsonSerializer.Serialize(settings, CleanerJsonContext.Default.CleanerSettings);
            File.WriteAllText(GetSettingsPath(), json, Encoding.UTF8);
        }
        catch { }
    }

    public static void WriteLogWithRotation(string content, int maxLogSizeMb)
    {
        try
        {
            string logPath = GetLogPath();
            long maxBytes = Math.Max(1, maxLogSizeMb) * 1024L * 1024L;

            if (File.Exists(logPath) && new FileInfo(logPath).Length >= maxBytes)
            {
                string oldPath = logPath + ".old";
                if (File.Exists(oldPath)) File.Delete(oldPath);
                File.Move(logPath, oldPath);
            }

            File.AppendAllText(logPath, content, Encoding.UTF8);
        }
        catch { }
    }

    public static CategoryStats ProcessCategory(
        CleanupCategory category,
        CleanerSettings settings,
        bool analyzeOnly,
        bool isAdmin,
        Action<int, long>? onProgress = null,
        Action<string>? logLine = null)
    {
        var stats = new CategoryStats { Category = category };

        if (category.RequiresAdmin && !isAdmin)
        {
            stats.Note = L.T("Требуются права администратора (пропущено)", "Administrator rights required (skipped)");
            return stats;
        }

        bool dry = analyzeOnly || settings.DryRun;

        if (category.IsRecycleBin)
        {
            ProcessRecycleBin(stats, dry);
            category.LastAnalyzedBytes = stats.BytesFound;
            category.LastAnalyzedFiles = stats.FilesFound;
            return stats;
        }

        bool stoppedWuauserv = false;
        bool stoppedBits = false;

        try
        {
            if (category.IsWindowsUpdate && !dry && settings.StopUpdateServices && isAdmin)
            {
                if (SystemTools.IsServiceRunning("wuauserv"))
                    stoppedWuauserv = SystemTools.StopService("wuauserv");
                if (SystemTools.IsServiceRunning("bits"))
                    stoppedBits = SystemTools.StopService("bits");
            }

            DateTime cutoffUtc = settings.MinFileAgeHours > 0
                ? DateTime.UtcNow.AddHours(-settings.MinFileAgeHours)
                : DateTime.MaxValue;

            foreach (var target in category.Targets)
            {
                if (!Directory.Exists(target.DirectoryPath))
                    continue;

                ProcessDirectory(
                    target.DirectoryPath,
                    target.SearchPattern,
                    target.Recursive,
                    target.RespectMinAge ? cutoffUtc : DateTime.MaxValue,
                    dry,
                    settings.ExcludedPatterns,
                    stats,
                    onProgress,
                    logLine);
            }
        }
        finally
        {
            if (stoppedBits) SystemTools.StartService("bits");
            if (stoppedWuauserv) SystemTools.StartService("wuauserv");
        }

        category.LastAnalyzedBytes = stats.BytesFound;
        category.LastAnalyzedFiles = stats.FilesFound;
        return stats;
    }

    private static void ProcessRecycleBin(CategoryStats stats, bool dryRun)
    {
        try
        {
            var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
            int hr = SHQueryRecycleBin(null, ref info);
            if (hr == 0)
            {
                stats.BytesFound = info.i64Size;
                stats.FilesFound = (int)Math.Min(int.MaxValue, info.i64NumItems);
            }

            if (!dryRun && stats.FilesFound > 0)
            {
                int emptyHr = SHEmptyRecycleBin(IntPtr.Zero, null,
                    SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND);
                if (emptyHr == 0)
                {
                    stats.BytesFreed = stats.BytesFound;
                    stats.FilesDeleted = stats.FilesFound;
                }
                else
                {
                    stats.Note = $"Код возврата Корзины: 0x{emptyHr:X8}";
                }
            }
        }
        catch (Exception ex)
        {
            stats.Note = $"Ошибка Корзины: {ex.Message}";
        }
    }

    private static bool IsExcluded(string fullPath, List<string> excludedPatterns)
    {
        if (excludedPatterns.Count == 0) return false;
        string fileName = Path.GetFileName(fullPath);

        foreach (string pattern in excludedPatterns)
        {
            if (string.IsNullOrWhiteSpace(pattern)) continue;
            string p = pattern.Trim();

            if (p.Contains('*') || p.Contains('?'))
            {
                if (FileSystemName.MatchesSimpleExpression(p, fileName, ignoreCase: true) ||
                    FileSystemName.MatchesSimpleExpression(p, fullPath, ignoreCase: true))
                {
                    return true;
                }
            }
            else if (fullPath.Contains(p, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static void ProcessDirectory(
        string dirPath,
        string searchPattern,
        bool recursive,
        DateTime cutoffUtc,
        bool dryRun,
        List<string> excludedPatterns,
        CategoryStats stats,
        Action<int, long>? onProgress,
        Action<string>? logLine)
    {
        if (IsExcluded(dirPath, excludedPatterns))
            return;

        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(dirPath, searchPattern, SearchOption.TopDirectoryOnly);
        }
        catch
        {
            return;
        }

        foreach (string file in files)
        {
            try
            {
                if (IsExcluded(file, excludedPatterns))
                {
                    stats.FilesSkippedExcluded++;
                    continue;
                }

                var fi = new FileInfo(file);
                if (!fi.Exists || fi.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    continue;

                if (cutoffUtc != DateTime.MaxValue && fi.LastWriteTimeUtc > cutoffUtc)
                {
                    stats.FilesSkippedRecent++;
                    continue;
                }

                long size = fi.Length;
                stats.FilesFound++;
                stats.BytesFound += size;

                if (!dryRun)
                {
                    if (fi.IsReadOnly) fi.IsReadOnly = false;
                    fi.Delete();
                    stats.FilesDeleted++;
                    stats.BytesFreed += size;
                    logLine?.Invoke($"[DEL] {file} ({FormatBytes(size)})");
                }

                if (stats.FilesFound % 50 == 0)
                {
                    onProgress?.Invoke(stats.FilesFound, stats.BytesFound);
                }
            }
            catch
            {
                stats.FilesSkippedLocked++;
            }
        }

        if (recursive)
        {
            IEnumerable<string> subDirs;
            try
            {
                subDirs = Directory.EnumerateDirectories(dirPath);
            }
            catch
            {
                return;
            }

            foreach (string subDir in subDirs)
            {
                try
                {
                    var di = new DirectoryInfo(subDir);
                    if (di.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;

                    ProcessDirectory(subDir, searchPattern, true, cutoffUtc, dryRun, excludedPatterns, stats, onProgress, logLine);

                    if (!dryRun && !IsExcluded(subDir, excludedPatterns) && !Directory.EnumerateFileSystemEntries(subDir).Any())
                    {
                        di.Delete(false);
                        stats.DirsDeleted++;
                    }
                }
                catch { }
            }
        }
    }

    public static List<LargeFileEntry> FindLargestFiles(
        string rootPath,
        int topCount,
        Action<int>? onScannedCount,
        CancellationToken ct)
    {
        var pq = new PriorityQueue<LargeFileEntry, long>();
        int scanned = 0;

        void ScanDir(string dir)
        {
            if (ct.IsCancellationRequested) return;

            try
            {
                foreach (string file in Directory.EnumerateFiles(dir))
                {
                    if (ct.IsCancellationRequested) return;
                    try
                    {
                        var fi = new FileInfo(file);
                        if (fi.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                        long len = fi.Length;
                        scanned++;
                        if (scanned % 250 == 0) onScannedCount?.Invoke(scanned);

                        if (pq.Count < topCount)
                        {
                            pq.Enqueue(new LargeFileEntry(file, len, fi.LastWriteTime), len);
                        }
                        else if (pq.TryPeek(out _, out long minSize) && len > minSize)
                        {
                            pq.Dequeue();
                            pq.Enqueue(new LargeFileEntry(file, len, fi.LastWriteTime), len);
                        }
                    }
                    catch { }
                }

                foreach (string sub in Directory.EnumerateDirectories(dir))
                {
                    if (ct.IsCancellationRequested) return;
                    try
                    {
                        var di = new DirectoryInfo(sub);
                        if (di.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                        ScanDir(sub);
                    }
                    catch { }
                }
            }
            catch { }
        }

        ScanDir(rootPath);

        var result = new List<LargeFileEntry>(pq.Count);
        while (pq.Count > 0)
            result.Add(pq.Dequeue());
        result.Reverse();
        return result;
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = L.IsEnglish ? ["B", "KB", "MB", "GB", "TB"] : ["Б", "КБ", "МБ", "ГБ", "ТБ"];
        double val = bytes;
        int unit = 0;
        while (val >= 1024 && unit < units.Length - 1)
        {
            val /= 1024;
            unit++;
        }
        return unit == 0 ? $"{val:0} {units[unit]}" : $"{val:0.##} {units[unit]}";
    }
}

