namespace Win11Master;

public static class EmptyFolderCleaner
{
    public static void Run(bool isAdmin)
    {
        string? root = UiHelpers.PromptFolderSelection("АВТОУДАЛЕНИЕ ПУСТЫХ ПАПОК", "Выбор папки", isAdmin);
        if (root is null) return;

        UiHelpers.DrawHeader("АВТОУДАЛЕНИЕ ПУСТЫХ ПАПОК", root, isAdmin);
        Console.WriteLine("  Поиск пустых папок (включая вложенные пустые)...\n");

        var emptyDirs = FindEmptyDirectoriesBottomUp(root);
        if (emptyDirs.Count == 0)
        {
            UiHelpers.WriteColored("  Пустые папки не найдены!\n", ConsoleColor.Green);
            UiHelpers.Pause();
            return;
        }

        UiHelpers.WriteColored($"  Найдено пустых папок: {emptyDirs.Count}\n\n", ConsoleColor.Cyan);
        foreach (string dir in emptyDirs.Take(15))
        {
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine($"    • {dir}");
            Console.ResetColor();
        }
        if (emptyDirs.Count > 15)
        {
            Console.WriteLine($"    ... и ещё {emptyDirs.Count - 15}");
        }

        if (!UiHelpers.Confirm($"Удалить все {emptyDirs.Count} пустых папок?"))
            return;

        int deleted = 0;
        int failed = 0;
        foreach (string dir in emptyDirs)
        {
            try
            {
                if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                {
                    Directory.Delete(dir, false);
                    deleted++;
                }
            }
            catch
            {
                failed++;
            }
        }

        UiHelpers.WriteColored($"\n  Удалено пустых папок: {deleted} (ошибок/занято: {failed}).\n", ConsoleColor.Green);
        UiHelpers.Pause();
    }

    private static List<string> FindEmptyDirectoriesBottomUp(string root)
    {
        var result = new List<string>();
        var willBeEmpty = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Traverse(string current, bool isRoot)
        {
            string[] subDirs;
            try
            {
                subDirs = Directory.GetDirectories(current);
            }
            catch
            {
                return;
            }

            foreach (string sub in subDirs)
            {
                try
                {
                    var di = new DirectoryInfo(sub);
                    if (di.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                        di.Attributes.HasFlag(FileAttributes.System) ||
                        di.Attributes.HasFlag(FileAttributes.Hidden) ||
                        di.Name.Equals(".git", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    Traverse(sub, isRoot: false);
                }
                catch { }
            }

            if (isRoot) return;

            try
            {
                bool hasFiles = Directory.EnumerateFiles(current).Any();
                if (hasFiles) return;

                bool hasNonEmptySubdir = Directory.EnumerateDirectories(current)
                    .Any(d => !willBeEmpty.Contains(d));

                if (!hasNonEmptySubdir)
                {
                    willBeEmpty.Add(current);
                    result.Add(current);
                }
            }
            catch { }
        }

        Traverse(root, isRoot: true);
        return result;
    }
}
