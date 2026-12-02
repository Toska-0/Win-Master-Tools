namespace Win11Master;

public static class SmartSorter
{
    private static readonly Dictionary<string, string> ExtensionMap = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "Images", [".jpeg"] = "Images", [".png"] = "Images", [".gif"] = "Images",
        [".webp"] = "Images", [".bmp"] = "Images", [".svg"] = "Images", [".ico"] = "Images", [".heic"] = "Images",

        [".pdf"] = "Documents", [".doc"] = "Documents", [".docx"] = "Documents", [".xls"] = "Documents",
        [".xlsx"] = "Documents", [".ppt"] = "Documents", [".pptx"] = "Documents", [".txt"] = "Documents",
        [".rtf"] = "Documents", [".md"] = "Documents", [".csv"] = "Documents", [".epub"] = "Documents",

        [".zip"] = "Archives", [".rar"] = "Archives", [".7z"] = "Archives", [".tar"] = "Archives", [".gz"] = "Archives", [".iso"] = "Archives",

        [".exe"] = "Installers", [".msi"] = "Installers", [".msix"] = "Installers", [".bat"] = "Installers", [".cmd"] = "Installers", [".ps1"] = "Installers",

        [".mp4"] = "Videos", [".mkv"] = "Videos", [".avi"] = "Videos", [".mov"] = "Videos", [".webm"] = "Videos", [".wmv"] = "Videos",

        [".mp3"] = "Audio", [".wav"] = "Audio", [".flac"] = "Audio", [".ogg"] = "Audio", [".aac"] = "Audio", [".m4a"] = "Audio",

        [".json"] = "Code_Data", [".xml"] = "Code_Data", [".yaml"] = "Code_Data", [".yml"] = "Code_Data",
        [".sql"] = "Code_Data", [".py"] = "Code_Data", [".cs"] = "Code_Data", [".js"] = "Code_Data", [".html"] = "Code_Data"
    };

    private static string TranslateBucket(string key) => L.IsEnglish ? key : key switch
    {
        "Images" => "Изображения",
        "Documents" => "Документы",
        "Archives" => "Архивы",
        "Installers" => "Установщики",
        "Videos" => "Видео",
        "Audio" => "Аудио",
        "Code_Data" => "Код_и_данные",
        _ => "Прочее"
    };

    public static void Run(bool isAdmin, bool cliDefaultDownloads = false)
    {
        string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        string? targetDir = cliDefaultDownloads ? downloads : SelectTargetFolder(downloads, isAdmin);
        if (targetDir is null || !Directory.Exists(targetDir)) return;

        bool byDate = false;
        if (!cliDefaultDownloads)
        {
            var modeItems = new List<(string Label, ConsoleColor Color)>
            {
                (L.T("Сортировать по типам файлов (Изображения, Документы, Архивы...)", "Sort by file type (Images, Documents, Archives...)"), ConsoleColor.Cyan),
                (L.T("Сортировать по дате изменения (ГГГГ-ММ)", "Sort by modified date (YYYY-MM)"), ConsoleColor.White),
                (L.T("Назад", "Back"), ConsoleColor.DarkGray)
            };
            int mSel = 0;
            int mChoice = UiHelpers.ShowArrowMenu(L.T("УМНЫЙ СОРТИРОВЩИК", "SMART SORTER"), targetDir, isAdmin, modeItems, ref mSel, infoLine: L.T("Выберите режим сортировки:", "Select sorting mode:"));
            if (mChoice == -1 || mChoice == modeItems.Count - 1) return;
            byDate = mChoice == 1;
        }

        var files = Directory.GetFiles(targetDir, "*", SearchOption.TopDirectoryOnly)
            .Select(p => new FileInfo(p))
            .Where(fi => !fi.Attributes.HasFlag(FileAttributes.Hidden) &&
                         !fi.Attributes.HasFlag(FileAttributes.System) &&
                         !fi.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (files.Count == 0)
        {
            UiHelpers.WriteColored(L.T("\n  В корне выбранной папки нет файлов для сортировки.\n", "\n  No files to sort in the folder root.\n"), ConsoleColor.Yellow);
            if (!cliDefaultDownloads) UiHelpers.Pause();
            return;
        }

        var plan = new Dictionary<string, List<FileInfo>>();
        foreach (var fi in files)
        {
            string bucket = byDate
                ? fi.LastWriteTime.ToString("yyyy-MM")
                : TranslateBucket(ExtensionMap.TryGetValue(fi.Extension, out string? cat) ? cat : "Other");

            if (!plan.TryGetValue(bucket, out var list))
            {
                list = new List<FileInfo>();
                plan[bucket] = list;
            }
            list.Add(fi);
        }

        Console.WriteLine(L.T($"\n  План сортировки ({files.Count} файлов):\n", $"\n  Sorting plan ({files.Count} files):\n"));
        foreach (var kv in plan.OrderByDescending(x => x.Value.Count))
        {
            long sum = kv.Value.Sum(f => f.Length);
            Console.WriteLine($"    → {kv.Key,-18} : {kv.Value.Count,4} ({UiHelpers.FormatBytes(sum)})");
        }

        if (!cliDefaultDownloads && !UiHelpers.Confirm(L.T("Выполнить перемещение файлов?", "Move files now?")))
            return;

        int moved = 0, errors = 0;
        foreach (var kv in plan)
        {
            string destFolder = Path.Combine(targetDir, kv.Key);
            Directory.CreateDirectory(destFolder);

            foreach (var fi in kv.Value)
            {
                try
                {
                    fi.MoveTo(GetUniqueDestinationPath(destFolder, fi.Name));
                    moved++;
                }
                catch { errors++; }
            }
        }

        UiHelpers.WriteColored(L.T($"\n  Готово! Перемещено: {moved}, ошибок/занято: {errors}.\n", $"\n  Done! Moved: {moved}, errors/locked: {errors}.\n"), ConsoleColor.Green);
        if (!cliDefaultDownloads) UiHelpers.Pause();
    }

    private static string? SelectTargetFolder(string downloads, bool isAdmin)
    {
        var items = new List<(string Label, ConsoleColor Color)>
        {
            (L.T($"Папка «Загрузки» ({downloads})", $"Downloads ({downloads})"), ConsoleColor.Cyan),
            (L.T("Выбрать другую папку", "Choose another folder"), ConsoleColor.White),
            (L.T("Назад", "Back"), ConsoleColor.DarkGray)
        };
        int sel = 0;
        int c = UiHelpers.ShowArrowMenu(L.T("УМНЫЙ СОРТИРОВЩИК", "SMART SORTER"), L.T("Выбор папки", "Select Folder"), isAdmin, items, ref sel);
        return c switch
        {
            0 => downloads,
            1 => UiHelpers.PromptFolderSelection(L.T("УМНЫЙ СОРТИРОВЩИК", "SMART SORTER"), L.T("Другая папка", "Custom Folder"), isAdmin),
            _ => null
        };
    }

    private static string GetUniqueDestinationPath(string folder, string fileName)
    {
        string dest = Path.Combine(folder, fileName);
        if (!File.Exists(dest)) return dest;

        string baseName = Path.GetFileNameWithoutExtension(fileName);
        string ext = Path.GetExtension(fileName);
        int i = 1;
        while (true)
        {
            string candidate = Path.Combine(folder, $"{baseName} ({i}){ext}");
            if (!File.Exists(candidate)) return candidate;
            i++;
        }
    }
}
