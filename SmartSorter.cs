namespace Win11Master;

public static class SmartSorter
{
    private static readonly Dictionary<string, string> ExtensionMap = new(StringComparer.OrdinalIgnoreCase)
    {
        // Изображения
        [".jpg"] = "Изображения", [".jpeg"] = "Изображения", [".png"] = "Изображения",
        [".gif"] = "Изображения", [".webp"] = "Изображения", [".bmp"] = "Изображения",
        [".svg"] = "Изображения", [".ico"] = "Изображения", [".heic"] = "Изображения",

        // Документы
        [".pdf"] = "Документы", [".doc"] = "Документы", [".docx"] = "Документы",
        [".xls"] = "Документы", [".xlsx"] = "Документы", [".ppt"] = "Документы",
        [".pptx"] = "Документы", [".txt"] = "Документы", [".rtf"] = "Документы",
        [".md"] = "Документы", [".csv"] = "Документы", [".epub"] = "Документы",

        // Архивы
        [".zip"] = "Архивы", [".rar"] = "Архивы", [".7z"] = "Архивы",
        [".tar"] = "Архивы", [".gz"] = "Архивы", [".iso"] = "Архивы",

        // Установщики и программы
        [".exe"] = "Установщики", [".msi"] = "Установщики", [".msix"] = "Установщики",
        [".bat"] = "Установщики", [".cmd"] = "Установщики", [".ps1"] = "Установщики",

        // Видео
        [".mp4"] = "Видео", [".mkv"] = "Видео", [".avi"] = "Видео",
        [".mov"] = "Видео", [".webm"] = "Видео", [".wmv"] = "Видео",

        // Аудио
        [".mp3"] = "Аудио", [".wav"] = "Аудио", [".flac"] = "Аудио",
        [".ogg"] = "Аудио", [".aac"] = "Аудио", [".m4a"] = "Аудио",

        // Код и данные
        [".json"] = "Код_и_данные", [".xml"] = "Код_и_данные", [".yaml"] = "Код_и_данные",
        [".yml"] = "Код_и_данные", [".sql"] = "Код_и_данные", [".py"] = "Код_и_данные",
        [".cs"] = "Код_и_данные", [".js"] = "Код_и_данные", [".html"] = "Код_и_данные"
    };

    public static void Run(bool isAdmin, bool cliDefaultDownloads = false)
    {
        string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        string? targetDir = cliDefaultDownloads
            ? downloads
            : SelectTargetFolder(downloads, isAdmin);

        if (targetDir is null || !Directory.Exists(targetDir)) return;

        bool byDate = false;
        if (!cliDefaultDownloads)
        {
            UiHelpers.DrawHeader("УМНЫЙ СОРТИРОВЩИК", targetDir, isAdmin);
            UiHelpers.WriteMenuOption("1", "Сортировать по типам файлов (Изображения, Документы, Архивы, Установщики...)");
            UiHelpers.WriteMenuOption("2", "Сортировать по дате изменения (ГГГГ-ММ)");
            UiHelpers.WriteMenuOption("0", "Назад", ConsoleColor.DarkGray);
            Console.Write("\n  Выберите режим: ");
            string? mode = Console.ReadLine()?.Trim();
            if (mode == "0" || string.IsNullOrEmpty(mode)) return;
            byDate = mode == "2";
        }

        var files = Directory.GetFiles(targetDir, "*", SearchOption.TopDirectoryOnly)
            .Select(p => new FileInfo(p))
            .Where(fi => !fi.Attributes.HasFlag(FileAttributes.Hidden) &&
                         !fi.Attributes.HasFlag(FileAttributes.System) &&
                         !fi.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (files.Count == 0)
        {
            UiHelpers.WriteColored("\n  В корне выбранной папки нет файлов для сортировки.\n", ConsoleColor.Yellow);
            if (!cliDefaultDownloads) UiHelpers.Pause();
            return;
        }

        var plan = new Dictionary<string, List<FileInfo>>();
        foreach (var fi in files)
        {
            string bucket = byDate
                ? fi.LastWriteTime.ToString("yyyy-MM")
                : (ExtensionMap.TryGetValue(fi.Extension, out string? cat) ? cat : "Прочее");

            if (!plan.TryGetValue(bucket, out var list))
            {
                list = new List<FileInfo>();
                plan[bucket] = list;
            }
            list.Add(fi);
        }

        Console.WriteLine($"\n  План сортировки ({files.Count} файлов):\n");
        foreach (var kv in plan.OrderByDescending(x => x.Value.Count))
        {
            long sum = kv.Value.Sum(f => f.Length);
            Console.WriteLine($"    → {kv.Key,-18} : {kv.Value.Count,4} файл. ({UiHelpers.FormatBytes(sum)})");
        }

        if (!cliDefaultDownloads && !UiHelpers.Confirm("Выполнить перемещение файлов?"))
            return;

        int moved = 0;
        int errors = 0;
        foreach (var kv in plan)
        {
            string destFolder = Path.Combine(targetDir, kv.Key);
            Directory.CreateDirectory(destFolder);

            foreach (var fi in kv.Value)
            {
                try
                {
                    string destPath = GetUniqueDestinationPath(destFolder, fi.Name);
                    fi.MoveTo(destPath);
                    moved++;
                }
                catch
                {
                    errors++;
                }
            }
        }

        UiHelpers.WriteColored($"\n  Готово! Перемещено: {moved}, ошибок/занято: {errors}.\n", ConsoleColor.Green);
        if (!cliDefaultDownloads) UiHelpers.Pause();
    }

    private static string? SelectTargetFolder(string downloads, bool isAdmin)
    {
        UiHelpers.DrawHeader("УМНЫЙ СОРТИРОВЩИК", "Выбор папки", isAdmin);
        UiHelpers.WriteMenuOption("1", $"Папка «Загрузки» ({downloads})");
        UiHelpers.WriteMenuOption("2", "Выбрать другую папку");
        UiHelpers.WriteMenuOption("0", "Назад", ConsoleColor.DarkGray);
        Console.Write("\n  Выбор: ");
        string? c = Console.ReadLine()?.Trim();
        return c switch
        {
            "1" => downloads,
            "2" => UiHelpers.PromptFolderSelection("УМНЫЙ СОРТИРОВЩИК", "Другая папка", isAdmin),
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
