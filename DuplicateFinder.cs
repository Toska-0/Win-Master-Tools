using System.Security.Cryptography;
using System.Text;

namespace Win11Master;

public static class DuplicateFinder
{
    public static void Run(bool isAdmin)
    {
        string? folder = UiHelpers.PromptFolderSelection(
            L.T("ПОИСК ДУБЛИКАТОВ ФАЙЛОВ", "DUPLICATE FILES FINDER"),
            L.T("Выбор папки", "Select Folder"),
            isAdmin);
        if (folder is null) return;

        UiHelpers.DrawHeader(L.T("ПОИСК ДУБЛИКАТОВ ФАЙЛОВ", "DUPLICATE FILES FINDER"), folder, isAdmin);
        Console.WriteLine(L.T("  Шаг 1/2: Сканирование размеров файлов...", "  Step 1/2: Scanning file sizes..."));

        var bySize = new Dictionary<long, List<FileInfo>>();
        int scanned = 0;

        void Scan(string dir)
        {
            try
            {
                foreach (string f in Directory.EnumerateFiles(dir))
                {
                    try
                    {
                        var fi = new FileInfo(f);
                        if (fi.Attributes.HasFlag(FileAttributes.ReparsePoint) || fi.Length == 0) continue;
                        if (!bySize.TryGetValue(fi.Length, out var list))
                        {
                            list = new List<FileInfo>();
                            bySize[fi.Length] = list;
                        }
                        list.Add(fi);
                        scanned++;
                        if (scanned % 300 == 0 && !Console.IsOutputRedirected)
                            Console.Write($"\r  {L.T("Проверено файлов", "Files scanned")}: {scanned}   ");
                    }
                    catch { }
                }

                foreach (string sub in Directory.EnumerateDirectories(dir))
                {
                    try
                    {
                        var di = new DirectoryInfo(sub);
                        if (di.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                        Scan(sub);
                    }
                    catch { }
                }
            }
            catch { }
        }

        Scan(folder);
        Console.WriteLine($"\r  {L.T("Проверено файлов", "Files scanned")}: {scanned}        ");

        var candidates = bySize.Values.Where(g => g.Count > 1).ToList();
        if (candidates.Count == 0)
        {
            UiHelpers.WriteColored(L.T("\n  Дубликаты не найдены!\n", "\n  No duplicates found!\n"), ConsoleColor.Green);
            UiHelpers.Pause();
            return;
        }

        Console.WriteLine(L.T(
            $"  Шаг 2/2: Сравнение SHA-256 ({candidates.Count} групп с одинаковым размером)...",
            $"  Step 2/2: Comparing SHA-256 ({candidates.Count} size-matched groups)..."));

        var duplicateGroups = new List<List<FileInfo>>();
        int hashed = 0;

        foreach (var group in candidates)
        {
            var byHash = new Dictionary<string, List<FileInfo>>();
            foreach (var fi in group)
            {
                try
                {
                    string hash = ComputeSha256(fi.FullName);
                    if (!byHash.TryGetValue(hash, out var list))
                    {
                        list = new List<FileInfo>();
                        byHash[hash] = list;
                    }
                    list.Add(fi);
                    hashed++;
                    if (hashed % 50 == 0 && !Console.IsOutputRedirected)
                        Console.Write($"\r  {L.T("Проверено хэшей", "Hashes computed")}: {hashed}   ");
                }
                catch { }
            }

            foreach (var hg in byHash.Values)
            {
                if (hg.Count > 1) duplicateGroups.Add(hg);
            }
        }

        Console.WriteLine("\r" + new string(' ', 45));

        if (duplicateGroups.Count == 0)
        {
            UiHelpers.WriteColored(L.T("  Дубликаты не найдены!\n", "  No duplicates found!\n"), ConsoleColor.Green);
            UiHelpers.Pause();
            return;
        }

        duplicateGroups = duplicateGroups
            .OrderByDescending(g => g[0].Length * (g.Count - 1))
            .ToList();

        int totalDupFiles = duplicateGroups.Sum(g => g.Count - 1);
        long totalWastedBytes = duplicateGroups.Sum(g => g[0].Length * (g.Count - 1));

        UiHelpers.WriteColored(L.T($"  Найдено групп дубликатов: {duplicateGroups.Count}\n", $"  Duplicate groups found: {duplicateGroups.Count}\n"), ConsoleColor.Cyan);
        UiHelpers.WriteColored(L.T($"  Лишних копий: {totalDupFiles} ({UiHelpers.FormatBytes(totalWastedBytes)})\n\n", $"  Extra copies: {totalDupFiles} ({UiHelpers.FormatBytes(totalWastedBytes)})\n\n"), ConsoleColor.Yellow);

        int preview = Math.Min(8, duplicateGroups.Count);
        for (int i = 0; i < preview; i++)
        {
            var g = duplicateGroups[i];
            Console.WriteLine(L.T(
                $"  Группа {i + 1} ({UiHelpers.FormatBytes(g[0].Length)}, копий: {g.Count}):",
                $"  Group {i + 1} ({UiHelpers.FormatBytes(g[0].Length)}, copies: {g.Count}):"));
            foreach (var fi in g.Take(4))
            {
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.WriteLine($"    • {fi.FullName}");
                Console.ResetColor();
            }
        }

        var actItems = new List<(string Label, ConsoleColor Color)>
        {
            (L.T("Удалить лишние копии в Корзину (оставить самый СТАРЫЙ файл)", "Move duplicates to Recycle Bin (keep OLDEST)"), ConsoleColor.Yellow),
            (L.T("Удалить лишние копии в Корзину (оставить самый НОВЫЙ файл)", "Move duplicates to Recycle Bin (keep NEWEST)"), ConsoleColor.Yellow),
            (L.T("Сохранить полный список дубликатов в файл", "Save full list to file"), ConsoleColor.Cyan),
            (L.T("Назад", "Back"), ConsoleColor.DarkGray)
        };
        int actSel = 0;
        int choice = UiHelpers.ShowArrowMenu(
            L.T("ПОИСК ДУБЛИКАТОВ ФАЙЛОВ", "DUPLICATE FILES FINDER"),
            L.T($"Найдено: {totalDupFiles} копий ({UiHelpers.FormatBytes(totalWastedBytes)})", $"Found: {totalDupFiles} copies ({UiHelpers.FormatBytes(totalWastedBytes)})"),
            isAdmin,
            actItems,
            ref actSel);

        switch (choice)
        {
            case 0: DeleteDuplicates(duplicateGroups, keepOldest: true); break;
            case 1: DeleteDuplicates(duplicateGroups, keepOldest: false); break;
            case 2: SaveReport(duplicateGroups); break;
        }
    }

    private static void DeleteDuplicates(List<List<FileInfo>> groups, bool keepOldest)
    {
        if (!UiHelpers.Confirm(L.T("Переместить все лишние копии в Корзину Windows?", "Move all duplicate copies to Recycle Bin?")))
            return;

        int deleted = 0;
        long freed = 0;

        foreach (var group in groups)
        {
            var ordered = keepOldest
                ? group.OrderBy(f => f.LastWriteTimeUtc).ToList()
                : group.OrderByDescending(f => f.LastWriteTimeUtc).ToList();

            foreach (var dup in ordered.Skip(1))
            {
                if (UiHelpers.MoveToRecycleBin(dup.FullName))
                {
                    deleted++;
                    freed += dup.Length;
                }
            }
        }

        UiHelpers.WriteColored(L.T(
            $"\n  Перемещено в Корзину: {deleted} файлов ({UiHelpers.FormatBytes(freed)}).\n",
            $"\n  Moved to Recycle Bin: {deleted} files ({UiHelpers.FormatBytes(freed)}).\n"), ConsoleColor.Green);
        UiHelpers.Pause();
    }

    private static void SaveReport(List<List<FileInfo>> groups)
    {
        string path = Path.Combine(AppContext.BaseDirectory, $"duplicates_{DateTime.Now:yyyy-MM-dd_HH-mm}.txt");
        var sb = new StringBuilder();
        sb.AppendLine($"Duplicates report {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine(new string('=', 66));

        for (int i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            sb.AppendLine($"\nGroup #{i + 1} — {UiHelpers.FormatBytes(g[0].Length)} ({g.Count} files):");
            foreach (var f in g) sb.AppendLine($"  {f.FullName}");
        }

        try
        {
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            UiHelpers.WriteColored(L.T($"\n  Список сохранён: {path}\n", $"\n  List saved: {path}\n"), ConsoleColor.Green);
        }
        catch (Exception ex)
        {
            UiHelpers.WriteColored($"\n  {ex.Message}\n", ConsoleColor.Red);
        }
        UiHelpers.Pause();
    }

    private static string ComputeSha256(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
