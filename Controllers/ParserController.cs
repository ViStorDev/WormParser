using WebParser.Services;
using WebParser.Models;

namespace WebParser.Controllers;

/// <summary>
/// Контролер для парсингу веб-сайтів та витягування посилань і контенту
/// </summary>
[ApiController]
[Route("parser")]
public class ParserController : ControllerBase
{
    // Логер для запису інформації про роботу контролера
    private readonly ILogger<ParserController> _logger;
    
    // Регулярний вираз для визначення домену з URL-адреси
    private readonly Regex _urlDomainRegex;
    
    // Конфігурація застосунку (з appsettings.json)
    private readonly IConfiguration _configuration;
    
    // HTTP клієнт фабрика для створення налаштованих клієнтів
    private readonly IHttpClientFactory _httpClientFactory;
    
    // Singleton сервіс для управління станом парсера (замість статичних полів)
    private readonly ParserStateService _stateService;

    // Патерн для витягування домену з конфігурації
    private string DomainNamePattern => _configuration?.GetValue<string>("FilterSettings:DomainNamePattern") ?? "";

    /// <summary>
    /// Конструктор контролера з dependency injection
    /// </summary>
    /// <param name="configuration">Конфігурація застосунку</param>
    /// <param name="logger">Логер для запису подій</param>
    /// <param name="httpClientFactory">Фабрика HTTP-клієнтів</param>
    /// <param name="stateService">Сервіс управління станом парсера</param>
    public ParserController(
        IConfiguration configuration,
        ILogger<ParserController> logger,
        IHttpClientFactory httpClientFactory,
        ParserStateService stateService)
    {
        _configuration = configuration;
        _logger = logger;
        _httpClientFactory = httpClientFactory;
        _stateService = stateService;

        // Створюємо регулярний вираз для визначення домену (ігноруючи регістр)
        _urlDomainRegex = new Regex(DomainNamePattern, RegexOptions.IgnoreCase | RegexOptions.Compiled);
    }

    /// <summary>
    /// Тестовий ендпоінт для перевірки працездатності контролера
    /// </summary>
    /// <returns>Повідомлення про готовність сервісу</returns>
    [HttpGet("test")]
    public IActionResult Index() => Ok("ParserController is ready to parse URLs.");

    /// <summary>
    /// Асинхронний парсинг через фонову чергу (рекомендовано для великих сайтів)
    /// </summary>
    [HttpPost("siteSummary/async")]
    public IActionResult StartAsyncParsing(
        [FromBody] ParsingJob request,
        [FromServices] JobQueueService jobQueue)
    {
        // Додаємо API-ключ з заголовка
        request.ApiKey = Request.Headers["X-API-KEY"].FirstOrDefault();

        // Додаємо задачу до черги
        var jobId = jobQueue.EnqueueJob(request);

        _logger.LogInformation("Створено асинхронну задачу {JobId} для {UrlCount} URL", jobId, request.Urls.Count);

        return Accepted(new
        {
            jobId,
            status = "pending",
            message = "Задачу прийнято до обробки",
            statusUrl = $"/parser/jobs/{jobId}"
        });
    }

    /// <summary>
    /// Перевірка статусу задачі
    /// </summary>
    [HttpGet("jobs/{jobId}")]
    public IActionResult GetJobStatus(
        string jobId,
        [FromServices] JobQueueService jobQueue)
    {
        var job = jobQueue.GetJob(jobId);

        if (job == null)
            return NotFound(new { error = "Задачу не знайдено" });

        return Ok(new
        {
            jobId = job.JobId,
            status = job.Status.ToString().ToLower(),
            progress = job.Progress,
            processedLinks = job.ProcessedLinks,
            createdAt = job.CreatedAt,
            startedAt = job.StartedAt,
            completedAt = job.CompletedAt,
            errorMessage = job.ErrorMessage,
            results = job.Status == JobStatus.Completed && string.IsNullOrEmpty(job.WebhookUrl) 
                ? job.Results 
                : null
        });
    }

    /// <summary>
    /// Отримання статистики черги задач
    /// </summary>
    [HttpGet("jobs/statistics")]
    public IActionResult GetStatistics([FromServices] JobQueueService jobQueue)
    {
        var stats = jobQueue.GetStatistics();
        return Ok(stats);
    }

    /// <summary>
    /// Головний метод для парсингу одного або кількох веб-сайтів
    /// </summary>
    /// <param name="urls">Список URL-адрес для парсингу</param>
    /// <param name="webhookUrl">Опціональний URL вебхука для відправки знайдених посилань</param>
    /// <param name="maxLinks">Максимальна кількість посилань для обробки (0 = без обмежень)</param>
    /// <param name="isClean">Чи потрібно очищати HTML і повертати лише текст</param>
    /// <param name="sleepTime">Затримка між відправкою вебхуків у секундах</param>
    /// <param name="useDynamicRendering">Використовувати Playwright для динамічних сайтів (JavaScript)</param>
    /// <param name="maxExec">Максимальна кількість паралельних запитів</param>
    /// <returns>Колекція знайдених посилань або підтвердження обробки вебхуків</returns>
    [HttpGet("siteSummary")]
    public async Task<IActionResult> Get(
        [FromQuery] IEnumerable<string> urls,
        [FromQuery] string? webhookUrl = null,
        [FromQuery] int maxLinks = 0,
        [FromQuery] bool isClean = true,
        [FromQuery] int sleepTime = 0,
        [FromQuery] bool useDynamicRendering = false,
        [FromQuery] int maxExec = 10,
        CancellationToken cancellationToken = default)
    {
        // Потокобезпечна колекція для зберігання результатів парсингу
        var summaries = new ConcurrentBag<SiteSummary>();
        
        // Словник відвіданих URL-адрес для запобігання повторної обробки (thread-safe)
        var visitedUrls = new ConcurrentDictionary<string, bool>();
        
        // Список асинхронних задач для паралельної обробки
        var tasks = new List<Task>();
        
        // Створюємо локальний семафор для цього запиту (не статичний!)
        using var semaphore = new SemaphoreSlim(maxExec, maxExec);

        // Зчитуємо тимчасовий API-ключ із заголовку запиту (для авторизації вебхуків)
        var tempApiKey = Request.Headers["X-API-KEY"].FirstOrDefault();

        _logger.LogInformation("Отримано запит на парсинг URL-адрес: {Urls}", string.Join(", ", urls));
        if (!string.IsNullOrEmpty(webhookUrl) && sleepTime > 0)
            _logger.LogInformation("Використовується інтервал відправки вебхуків: {IntervalSeconds} сек.", sleepTime);

        // Створюємо HTTP-клієнт з timeout
        var httpClient = _httpClientFactory.CreateClient();
        httpClient.Timeout = TimeSpan.FromSeconds(30);
        
        // Створюємо екземпляр SmartFetcher для завантаження HTML-контенту
        var fetcher = new SmartFetcher(httpClient);

        // Запускаємо паралельну обробку кожної URL-адреси
        foreach (var url in urls)
        {
            tasks.Add(Task.Run(() =>
                ProcessUrlAsync(url, summaries, visitedUrls, webhookUrl, maxLinks, isClean, fetcher, useDynamicRendering, tempApiKey, sleepTime, semaphore, cancellationToken),
                cancellationToken
            ));
        }

        // Очікуємо завершення всіх паралельних задач
        await Task.WhenAll(tasks);

        // Якщо використовується режим вебхуків, повертаємо підтвердження без даних
        if (!string.IsNullOrEmpty(webhookUrl))
        {
            _logger.LogInformation("Запит на парсинг завершено (обробка вебхуків).");
            return Ok("Webhook processing initiated. Unique links will be sent to the provided URL.");
        }

        // Інакше повертаємо всі зібрані дані
        _logger.LogInformation("Запит на парсинг завершено. Знайдено {Count} зведень.", summaries.Count);
        return Ok(summaries);
    }

    /// <summary>
    /// Обробляє окремий URL в асинхронному режимі з використанням семафора
    /// </summary>
    /// <param name="url">Стартова URL-адреса для парсингу</param>
    /// <param name="summaries">Колекція для зберігання результатів</param>
    /// <param name="visitedUrls">Словник відвіданих URL</param>
    /// <param name="webhookUrl">URL вебхука (опціонально)</param>
    /// <param name="maxLinks">Максимальна кількість посилань</param>
    /// <param name="isClean">Чи очищати HTML</param>
    /// <param name="fetcher">Екземпляр SmartFetcher</param>
    /// <param name="useDynamicRendering">Використовувати Playwright</param>
    /// <param name="tempApiKey">API-ключ для вебхуків</param>
    private async Task ProcessUrlAsync(
        string url,
        ConcurrentBag<SiteSummary> summaries,
        ConcurrentDictionary<string, bool> visitedUrls,
        string? webhookUrl,
        int maxLinks,
        bool isClean,
        SmartFetcher fetcher,
        bool useDynamicRendering,
        string? tempApiKey,
        int sleepTime,
        SemaphoreSlim semaphore,
        CancellationToken cancellationToken)
    {
        try
        {
            // Очікуємо дозволу від семафора (обмеження паралельних запитів)
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                // Перевіряємо коректність URL
                if (!Uri.TryCreate(url, UriKind.Absolute, out _))
                {
                    _logger.LogWarning("Недійсний стартовий URL: {Url}", url);
                    return;
                }

                // Витягуємо домен з URL за допомогою регулярного виразу
                var matchValue = _urlDomainRegex.Matches(url).FirstOrDefault()?.Groups[1].Value;
                
                // Створюємо об'єкт для зберігання результатів парсингу сайту
                var summ = new SiteSummary { Url = url };

                // Запускаємо BFS-обхід сайту (ширина спочатку замість глибини)
                await GetSiteSummaryBfsAsync(url, summ, visitedUrls, webhookUrl, matchValue, maxLinks, isClean, fetcher, useDynamicRendering, tempApiKey, sleepTime, cancellationToken);

                // Якщо не використовуються вебхуки, додаємо результат до колекції
                if (string.IsNullOrEmpty(webhookUrl))
                    summaries.Add(summ);
            }
            finally
            {
                // Звільняємо семафор для наступного запиту
                try { semaphore.Release(); }
                catch (SemaphoreFullException)
                {
                    _logger.LogWarning("Спроба звільнити семафор більше ніж max count для URL {Url}", url);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Помилка ProcessUrlAsync для URL {Url}", url);
        }
    }

    /// <summary>
    /// Обходить сайт за алгоритмом BFS (ширина спочатку), збираючи посилання та контент
    /// </summary>
    /// <param name="startUrl">Стартова URL-адреса</param>
    /// <param name="summ">Об'єкт для зберігання результатів</param>
    /// <param name="visitedUrls">Словник відвіданих URL</param>
    /// <param name="webhookUrl">URL вебхука</param>
    /// <param name="matchValue">Домен стартового URL для порівняння</param>
    /// <param name="maxLinks">Максимальна кількість посилань</param>
    /// <param name="isClean">Чи очищати HTML</param>
    /// <param name="fetcher">Екземпляр SmartFetcher</param>
    /// <param name="useDynamicRendering">Використовувати Playwright</param>
    /// <param name="tempApiKey">API-ключ для вебхуків</param>
    private async Task GetSiteSummaryBfsAsync(
        string startUrl,
        SiteSummary summ,
        ConcurrentDictionary<string, bool> visitedUrls,
        string? webhookUrl,
        string? matchValue,
        int maxLinks,
        bool isClean,
        SmartFetcher fetcher,
        bool useDynamicRendering,
        string? tempApiKey,
        int sleepTime,
        CancellationToken cancellationToken)
    {
        // Черга URL для BFS (ширина спочатку)
        var urlQueue = new Queue<string>();
        urlQueue.Enqueue(startUrl);

        // Обробляємо чергу поки вона не порожня
        while (urlQueue.Count > 0 && !cancellationToken.IsCancellationRequested)
        {
            // Перевіряємо ліміт кількості посилань
            if (maxLinks > 0 && summ.Links.Count >= maxLinks)
                break;

            var currentUrl = urlQueue.Dequeue();

            // Нормалізуємо URL
            if (!Uri.TryCreate(currentUrl, UriKind.Absolute, out var currentUri))
                continue;
            
            string normalizedUrl = currentUri.AbsoluteUri.TrimEnd('/');

            // Перевіряємо, чи не відвідували цей URL раніше
            if (!visitedUrls.TryAdd(normalizedUrl, true))
                continue;

            // Створюємо об'єкт посилання
            var link = new Link { Url = normalizedUrl };

            // Витягуємо домен поточного URL
            var domainName = _urlDomainRegex.Matches(normalizedUrl).FirstOrDefault()?.Groups[1]?.Value;

            // Перевіряємо, чи це зовнішнє посилання
            bool isExternalDomain = !string.IsNullOrEmpty(matchValue) && 
                                   !string.IsNullOrEmpty(domainName) && 
                                   matchValue != domainName;

            // Якщо це зовнішнє посилання, маркуємо його і не робимо глибокий парсинг
            if (isExternalDomain)
            {
                link.Data = "Посилання на додаткові ресурси";
                if (!string.IsNullOrEmpty(webhookUrl))
                    await SendWebhookAsync(webhookUrl, link, tempApiKey, sleepTime, cancellationToken);
                else
                    summ.Links.Add(link);
                continue;
            }

            try
            {
                // Використовуємо глобальний семафор для обмеження HTTP-запитів
                using (await _stateService.AcquireGlobalLockAsync(cancellationToken))
                {
                    // Завантажуємо HTML-контент сторінки
                    var content = await fetcher.GetHtmlAsync(normalizedUrl, useDynamicRendering);
                    if (string.IsNullOrEmpty(content))
                        continue;

                    // Витягуємо Title з HTML
                    var htmlDoc = new HtmlAgilityPack.HtmlDocument();
                    htmlDoc.LoadHtml(content);
                    link.Title = htmlDoc.DocumentNode.SelectSingleNode("//title")?.InnerText?.Trim() ?? "Без назви";

                    // Очищуємо HTML або залишаємо як є
                    link.Data = isClean ? TextCleaner.ExtractCleanTextFromHtml(content) : content;

                    // Відправляємо дані на вебхук або зберігаємо локально
                    if (!string.IsNullOrEmpty(webhookUrl))
                        await SendWebhookAsync(webhookUrl, link, tempApiKey, sleepTime, cancellationToken);
                    else
                        summ.Links.Add(link);

                    // Витягуємо всі посилання зі сторінки
                    var linksOnPage = fetcher.ExtractLinks(content, normalizedUrl);

                    // Додаємо нові посилання в чергу (BFS)
                    foreach (var newLink in linksOnPage)
                    {
                        if (maxLinks > 0 && summ.Links.Count >= maxLinks)
                            break;
                        urlQueue.Enqueue(newLink);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Операція скасована користувачем для URL {Url}", normalizedUrl);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Помилка обробки URL {Url}: {Message}", normalizedUrl, ex.Message);
                // Продовжуємо обробку інших URL
            }
        }
    }

    /// <summary>
    /// Відправляє дані про посилання на вебхук
    /// </summary>
    /// <param name="webhookUrl">URL вебхука</param>
    /// <param name="link">Об'єкт посилання з даними</param>
    /// <param name="tempApiKey">API-ключ для авторизації</param>
    /// <param name="sleepTime">Затримка між запитами</param>
    /// <param name="cancellationToken">Токен скасування</param>
    private async Task SendWebhookAsync(string webhookUrl, Link link, string? tempApiKey, int sleepTime, CancellationToken cancellationToken)
    {
        try
        {
            // Перевіряємо, чи не відправляли це посилання раніше (thread-safe через Singleton)
            if (string.IsNullOrEmpty(link.Url) || !_stateService.TryAddSentLink(link.Url))
            {
                _logger.LogDebug("Посилання вже відправлено: {Url}", link.Url);
                return; // Якщо вже відправляли - пропускаємо
            }

            // Затримка між запитами (якщо вказана)
            if (sleepTime > 0) await Task.Delay(sleepTime * 1000, cancellationToken);

            // Серіалізуємо об'єкт посилання у JSON
            var jsonContent = JsonConvert.SerializeObject(link);
            var httpContent = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            // Додаємо API-ключ до заголовків запиту, якщо він переданий
            if (!string.IsNullOrEmpty(tempApiKey))
            {
                httpContent.Headers.Add("X-API-KEY", tempApiKey);
            }

            // Створюємо HTTP-клієнт для вебхуків
            var httpClient = _httpClientFactory.CreateClient();
            httpClient.Timeout = TimeSpan.FromSeconds(30);
            
            // Відправляємо POST-запит на вебхук
            var response = await httpClient.PostAsync(webhookUrl, httpContent, cancellationToken);

            // Логуємо результат
            if (response.IsSuccessStatusCode)
                _logger.LogInformation("Успішно відправлено Link на вебхук {WebhookUrl} для URL: {LinkUrl}", webhookUrl, link.Url);
            else
                _logger.LogWarning("Помилка відправки Link на вебхук {WebhookUrl} для URL {LinkUrl}: {StatusCode} - {ReasonPhrase}",
                    webhookUrl, link.Url, response.StatusCode, response.ReasonPhrase);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Критична помилка при відправці вебхука на {WebhookUrl} для URL {LinkUrl}: {ErrorMessage}",
                webhookUrl, link.Url, ex.Message);
        }
    }
}
