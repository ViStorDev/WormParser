namespace WebParser.Services;

/// <summary>
/// Singleton сервіс для управління станом парсера (замість статичних полів)
/// Вирішує проблеми: memory leaks, thread safety, testability
/// </summary>
public class ParserStateService
{
    // Thread-safe множина для відстеження відправлених посилань
    private readonly ConcurrentDictionary<string, DateTime> _sentLinks = new();
    
    // Період очищення старих записів (TTL)
    private readonly TimeSpan _linkExpirationTime = TimeSpan.FromHours(24);
    
    // Глобальний семафор для обмеження паралельних HTTP-запитів (захист від перевантаження)
    private readonly SemaphoreSlim _globalSemaphore;
    
    // Логер для діагностики
    private readonly ILogger<ParserStateService> _logger;

    public ParserStateService(ILogger<ParserStateService> logger, IConfiguration configuration)
    {
        _logger = logger;
        
        // Читаємо максимальну кількість глобальних паралельних запитів з конфігурації
        var maxGlobalConcurrency = configuration?.GetValue<int>("ParallelExecutions:GlobalMax") ?? 50;
        _globalSemaphore = new SemaphoreSlim(maxGlobalConcurrency, maxGlobalConcurrency);
        
        _logger.LogInformation("ParserStateService ініціалізовано з глобальним лімітом паралелізму: {MaxConcurrency}", maxGlobalConcurrency);
        
        // Запускаємо фонове очищення старих записів кожні 30 хвилин
        _ = Task.Run(async () => await CleanupExpiredLinksAsync());
    }

    /// <summary>
    /// Очікує дозволу від глобального семафора для виконання HTTP-запиту
    /// </summary>
    public async Task<IDisposable> AcquireGlobalLockAsync(CancellationToken cancellationToken = default)
    {
        await _globalSemaphore.WaitAsync(cancellationToken);
        return new SemaphoreReleaser(_globalSemaphore);
    }
    
    /// <summary>
    /// Helper клас для автоматичного звільнення семафора
    /// </summary>
    private class SemaphoreReleaser : IDisposable
    {
        private readonly SemaphoreSlim _semaphore;
        private bool _disposed;

        public SemaphoreReleaser(SemaphoreSlim semaphore)
        {
            _semaphore = semaphore;
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _semaphore.Release();
                _disposed = true;
            }
        }
    }



    /// <summary>
    /// Перевіряє і додає посилання до списку відправлених
    /// </summary>
    /// <returns>true якщо посилання нове, false якщо вже було відправлено</returns>
    public bool TryAddSentLink(string url)
    {
        return _sentLinks.TryAdd(url, DateTime.UtcNow);
    }

    /// <summary>
    /// Отримує кількість відправлених посилань
    /// </summary>
    public int GetSentLinksCount() => _sentLinks.Count;

    /// <summary>
    /// Очищає старі записи для запобігання витіку пам'яті
    /// </summary>
    private async Task CleanupExpiredLinksAsync()
    {
        while (true)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(30));

                var now = DateTime.UtcNow;
                var expiredKeys = _sentLinks
                    .Where(kvp => now - kvp.Value > _linkExpirationTime)
                    .Select(kvp => kvp.Key)
                    .ToList();

                foreach (var key in expiredKeys)
                {
                    _sentLinks.TryRemove(key, out _);
                }

                if (expiredKeys.Count > 0)
                {
                    _logger.LogInformation(
                        "Очищено {Count} застарілих посилань. Залишилось: {Remaining}",
                        expiredKeys.Count,
                        _sentLinks.Count);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Помилка при очищенні застарілих посилань");
            }
        }
    }

    /// <summary>
    /// Очищає всі відправлені посилання (для тестування)
    /// </summary>
    public void ClearSentLinks()
    {
        _sentLinks.Clear();
        _logger.LogInformation("Список відправлених посилань очищено");
    }
}
