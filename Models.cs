using System.Text.Json.Serialization;

namespace Win11Master;

public sealed class CleanerSettings
{
    /// <summary>
    /// Минимальный возраст файла в часах перед удалением из временных папок (0 = удалять всё).
    /// </summary>
    public int MinFileAgeHours { get; set; } = 24;

    /// <summary>
    /// Если true — только анализ (подсчёт размера без реального удаления).
    /// </summary>
    public bool DryRun { get; set; } = false;

    /// <summary>
    /// Запрашивать подтверждение перед началом очистки.
    /// </summary>
    public bool ConfirmBeforeClean { get; set; } = true;

    /// <summary>
    /// Записывать подробный отчёт в файл cleaner.log рядом с программой.
    /// </summary>
    public bool WriteLogFile { get; set; } = true;

    /// <summary>
    /// Максимальный размер файла лога в мегабайтах перед ротацией.
    /// </summary>
    public int MaxLogSizeMb { get; set; } = 2;

    /// <summary>
    /// Временно останавливать службы wuauserv/bits при очистке кэша Windows Update.
    /// </summary>
    public bool StopUpdateServices { get; set; } = true;

    /// <summary>
    /// Список ID включённых категорий (сохраняется между запусками).
    /// </summary>
    public List<string> EnabledCategoryIds { get; set; } = new();

    /// <summary>
    /// Белый список: фрагменты путей или имена файлов, которые никогда не удаляются.
    /// </summary>
    public List<string> ExcludedPatterns { get; set; } = new()
    {
        "Win11Cleaner",
        "settings.json",
        "cleaner.log"
    };
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(CleanerSettings))]
internal partial class CleanerJsonContext : JsonSerializerContext
{
}

public sealed record PathTarget(
    string DirectoryPath,
    string SearchPattern = "*",
    bool Recursive = true,
    bool RespectMinAge = true
);

public sealed class CleanupCategory
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public bool RequiresAdmin { get; init; }
    public bool DefaultEnabled { get; init; }
    public bool IsRecycleBin { get; init; }
    public bool IsWindowsUpdate { get; init; }
    public bool IsHighRisk { get; init; }
    public List<PathTarget> Targets { get; init; } = new();
    public bool Enabled { get; set; }

    /// <summary>
    /// Кэш последнего анализа (для отображения размера в меню).
    /// </summary>
    public long? LastAnalyzedBytes { get; set; }
    public int? LastAnalyzedFiles { get; set; }
}

public sealed class CategoryStats
{
    public required CleanupCategory Category { get; init; }
    public long BytesFound { get; set; }
    public long BytesFreed { get; set; }
    public int FilesFound { get; set; }
    public int FilesDeleted { get; set; }
    public int FilesSkippedLocked { get; set; }
    public int FilesSkippedRecent { get; set; }
    public int FilesSkippedExcluded { get; set; }
    public int DirsDeleted { get; set; }
    public string? Note { get; set; }
}

public sealed record LargeFileEntry(string FullPath, long SizeBytes, DateTime LastModified);

public sealed record CleanupPreset(string Name, string Description, string[] CategoryIds);

