namespace WebParser.Models;

/// <summary>
/// Модель задачі для фонової обробки парсингу
/// </summary>
public class ParsingJob
{
    /// <summary>
    /// Унікальний ідентифікатор задачі
    /// </summary>
    public string JobId { get; set; } = Guid.NewGuid().ToString();

    /// <summary>
    /// Список URL для парсингу
    /// </summary>
    public List<string> Urls { get; set; } = new();

    /// <summary>
    /// URL вебхука для відправки результатів
    /// </summary>
    public string? WebhookUrl { get; set; }

    /// <summary>
    /// Максимальна кількість посилань
    /// </summary>
    public int MaxLinks { get; set; }

    /// <summary>
    /// Чи очищати HTML
    /// </summary>
    public bool IsClean { get; set; } = true;

    /// <summary>
    /// Затримка між вебхуками (секунди)
    /// </summary>
    public int SleepTime { get; set; }

    /// <summary>
    /// Використовувати динамічний рендеринг (Playwright)
    /// </summary>
    public bool UseDynamicRendering { get; set; }

    /// <summary>
    /// Максимальна кількість паралельних запитів
    /// </summary>
    public int MaxExec { get; set; } = 10;

    /// <summary>
    /// API ключ для авторизації вебхуків
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// Статус виконання задачі
    /// </summary>
    public JobStatus Status { get; set; } = JobStatus.Pending;

    /// <summary>
    /// Повідомлення про помилку (якщо є)
    /// </summary>
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// Результати парсингу (якщо не використовується вебхук)
    /// </summary>
    public List<SiteSummary> Results { get; set; } = new();

    /// <summary>
    /// Час створення задачі
    /// </summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Час початку виконання
    /// </summary>
    public DateTime? StartedAt { get; set; }

    /// <summary>
    /// Час завершення
    /// </summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>
    /// Прогрес виконання (0-100%)
    /// </summary>
    public int Progress { get; set; }

    /// <summary>
    /// Кількість оброблених посилань
    /// </summary>
    public int ProcessedLinks { get; set; }
}

/// <summary>
/// Статус виконання задачі
/// </summary>
public enum JobStatus
{
    /// <summary>
    /// Очікує виконання
    /// </summary>
    Pending,

    /// <summary>
    /// Виконується
    /// </summary>
    Running,

    /// <summary>
    /// Успішно завершено
    /// </summary>
    Completed,

    /// <summary>
    /// Завершено з помилкою
    /// </summary>
    Failed,

    /// <summary>
    /// Скасовано
    /// </summary>
    Cancelled
}
