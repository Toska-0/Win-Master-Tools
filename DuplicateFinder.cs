using System.Security.Cryptography;
using System.Text;

namespace Win11Master;

public static class DuplicateFinder
{
    public static void Run(bool isAdmin)
    {
        string? folder = UiHelpers.PromptFolderSelection("ПОИСК ДУБЛИКАТОВ ФАЙЛОВ", "Выбор папки", isAdmin);
        if (folder is null) return;

        UiHelpers.DrawHeader("ПОИСК ДУБЛИКАТОВ ФАЙЛОВ", folder, isAdmin);
        Console.WriteLine("  Шаг 1/2: Сканирование размеров файлов...");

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
                            Console.Write($"\r  Проверено файлов: {scanned}   ");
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
        Console.WriteLine($"\r  Проверено файлов: {scanned}        ");

        var candidates = bySize.Values.Where(g => g.Count > 1).ToList();
        if (candidates.Count == 0)
        {
            UiHelpers.WriteColored("\n  Дубликаты не найдены!\n", ConsoleColor.Green);
            UiHelpers.Pause();
            return;
        }

        Console.WriteLine($"  Шаг 2/2: Сравнение SHA-256 ({candidates.Count} групп с одинаковым размером)...");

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
                        Console.Write($"\r  Проверено хэшей: {hashed}   ");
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
            UiHelpers.WriteColored("  Дубликаты не найдены!\n", ConsoleColor.Green);
            UiHelpers.Pause();
            return;
        }

        duplicateGroups = duplicateGroups
            .OrderByDescending(g => g[0].Length * (g.Count - 1))
            .ToList();

        int totalDupFiles = duplicateGroups.Sum(g => g.Count - 1);
        long totalWastedBytes = duplicateGroups.Sum(g => g[0].Length * (g.Count - 1));

        UiHelpers.WriteColored($"  Найдено групп дубликатов: {duplicateGroups.Count}\n", ConsoleColor.Cyan);
        UiHelpers.WriteColored($"  Лишних копий: {totalDupFiles} ({UiHelpers.FormatBytes(totalWastedBytes)})\n\n", ConsoleColor.Yellow);

        int preview = Math.Min(8, duplicateGroups.Count);
        for (int i = 0; i < preview; i++)
        {
            var g = duplicateGroups[i];
            Console.WriteLine($"  Группа {i + 1} ({UiHelpers.FormatBytes(g[0].Length)}, копий: {g.Count}):");
            foreach (var fi in g.Take(4))
            {
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.WriteLine($"    • {fi.FullName}");
                Console.ResetColor();
            }
        }

        Console.WriteLine();
        UiHelpers.WriteMenuOption("1", "Удалить лишние копии в Корзину (оставить самый СТАРЫЙ файл)");
        UiHelpers.WriteMenuOption("2", "Удалить лишние копии в Корзину (оставить самый НОВЫЙ файл)");
        UiHelpers.WriteMenuOption("3", "Сохранить полный список дубликатов в файл");
        UiHelpers.WriteMenuOption("0", "Назад", ConsoleColor.DarkGray);

        Console.Write("\n  Выбор: ");
        string? choice = Console.ReadLine()?.Trim();
        switch (choice)
        {
            case "1":
                DeleteDuplicates(duplicateGroups, keepOldest: true);
                break;
            case "2":
                DeleteDuplicates(duplicateGroups, keepOldest: false);
                break;
            case "3":
                SaveReport(duplicateGroups);
                break;
        }
    }

    private static void DeleteDuplicates(List<List<FileInfo>> groups, bool keepOldest)
    {
        if (!UiHelpers.Confirm("Переместить все лишние копии в Корзину Windows?"))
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

        UiHelpers.WriteColored($"\n  Перемещено в Корзину: {deleted} файлов ({UiHelpers.FormatBytes(freed)}).\n", ConsoleColor.Green);
        UiHelpers.Pause();
    }

    private static void SaveReport(List<List<FileInfo>> groups)
    {
        string path = Path.Combine(AppContext.BaseDirectory, $"duplicates_{DateTime.Now:yyyy-MM-dd_HH-mm}.txt");
        var sb = new StringBuilder();
        sb.AppendLine($"Отчёт о дубликатах от {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine(new string('=', 66));

        for (int i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            sb.AppendLine($"\nГруппа #{i + 1} — {UiHelpers.FormatBytes(g[0].Length)} ({g.Count} шт.):");
            foreach (var f in g)
                sb.AppendLine($"  {f.FullName}");
        }

        try
        {
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            UiHelpers.WriteColored($"\n  Список сохранён: {path}\n", ConsoleColor.Green);
        }
        catch (Exception ex)
        {
            UiHelpers.WriteColored($"\n  Ошибка: {ex.Message}\n", ConsoleColor.Red);
        }
        UiHelpers.Pause();
    }

    private static string ComputeSha256(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        byte[] hash = SHA256.HashData(stream);
        return Convert.ToHexString(hash);
    }
}
