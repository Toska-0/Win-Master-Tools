namespace Win11Master;

public static class EmptyFolderCleaner
{
    public static void Run(bool isAdmin)
    {
        string? root = UiHelpers.PromptFolderSelection(
            L.T("АВТОУДАЛЕНИЕ ПУСТЫХ ПАПОК", "EMPTY FOLDERS CLEANER"),
            L.T("Выбор папки", "Select Folder"),
            isAdmin);
        if (root is null) return;

        UiHelpers.DrawHeader(L.T("АВТОУДАЛЕНИЕ ПУСТЫХ ПАПОК", "EMPTY FOLDERS CLEANER"), root, isAdmin);
        Console.WriteLine(L.T("  Поиск пустых папок (включая вложенные пустые)...\n", "  Searching for empty folders...\n"));

        var emptyDirs = FindEmptyDirectoriesBottomUp(root);
        if (emptyDirs.Count == 0)
        {
            UiHelpers.WriteColored(L.T("  Пустые папки не найдены!\n", "  No empty folders found!\n"), ConsoleColor.Green);
            UiHelpers.Pause();
            return;
        }

        UiHelpers.WriteColored(L.T($"  Найдено пустых папок: {emptyDirs.Count}\n\n", $"  Empty folders found: {emptyDirs.Count}\n\n"), ConsoleColor.Cyan);
        foreach (string dir in emptyDirs.Take(15))
        {
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine($"    • {dir}");
            Console.ResetColor();
        }
        if (emptyDirs.Count > 15)
            Console.WriteLine(L.T($"    ... и ещё {emptyDirs.Count - 15}", $"    ... and {emptyDirs.Count - 15} more"));

        if (!UiHelpers.Confirm(L.T($"Удалить все {emptyDirs.Count} пустых папок?", $"Delete all {emptyDirs.Count} empty folders?")))
            return;

        int deleted = 0, failed = 0;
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
            catch { failed++; }
        }

        UiHelpers.WriteColored(L.T(
            $"\n  Удалено пустых папок: {deleted} (ошибок/занято: {failed}).\n",
            $"\n  Deleted empty folders: {deleted} (failed/locked: {failed}).\n"), ConsoleColor.Green);
        UiHelpers.Pause();
    }

    private static List<string> FindEmptyDirectoriesBottomUp(string root)
    {
        var result = new List<string>();
        var willBeEmpty = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Traverse(string current, bool isRoot)
        {
            string[] subDirs;
            try { subDirs = Directory.GetDirectories(current); }
            catch { return; }

            foreach (string sub in subDirs)
            {
                try
                {
                    var di = new DirectoryInfo(sub);
                    if (di.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                        di.Attributes.HasFlag(FileAttributes.System) ||
                        di.Attributes.HasFlag(FileAttributes.Hidden) ||
                        di.Name.Equals(".git", StringComparison.OrdinalIgnoreCase))
                        continue;

                    Traverse(sub, isRoot: false);
                }
                catch { }
            }

            if (isRoot) return;

            try
            {
                if (Directory.EnumerateFiles(current).Any()) return;
                bool hasNonEmptySubdir = Directory.EnumerateDirectories(current).Any(d => !willBeEmpty.Contains(d));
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
