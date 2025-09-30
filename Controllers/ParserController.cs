namespace WebParser.Controllers;

[ApiController]
[Route("parser")]
public class ParserController : ControllerBase
{
    private static readonly HttpClient _httpClient = new HttpClient();
    private readonly ILogger<ParserController> _logger;
    private readonly Regex _urlDomainRegex;
    private readonly IConfiguration _configuration;

    private static SemaphoreSlim _semaphore;
    private static int _sleepTime = 0;
    private static readonly HashSet<string> _sentLinks = new HashSet<string>();

    private string DomainNamePattern => _configuration?.GetValue<string>("FilterSettings:DomainNamePattern") ?? "";

    public ParserController(IConfiguration configuration, ILogger<ParserController> logger)
    {
        _configuration = configuration;
        _logger = logger;

        //var maxExec = _configuration?.GetValue<int>("ParallelExecutions:MaxNumber") ?? 10;
        //_semaphore = new SemaphoreSlim(maxExec, maxExec);
        _urlDomainRegex = new Regex(DomainNamePattern, RegexOptions.IgnoreCase);
    }

    [HttpGet("test")]
    public IActionResult Index() => Ok("ParserController is ready to parse URLs.");

    [HttpGet("siteSummary")]
    public async Task<IActionResult> Get(
        [FromQuery] IEnumerable<string> urls,
        [FromQuery] string? webhookUrl = null,
        [FromQuery] int maxLinks = 0,
        [FromQuery] bool isClean = true,
        [FromQuery] int sleepTime = 0,
        [FromQuery] bool useDynamicRendering = false,
        [FromQuery] int maxExec = 10)
    {
        _sleepTime = sleepTime;
        var summaries = new ConcurrentBag<SiteSummary>();
        var visitedUrls = new ConcurrentDictionary<string, bool>();
        var tasks = new List<Task>();
        _semaphore = new SemaphoreSlim(maxExec, maxExec);

        // Зчитуємо тимчасовий ключ із заголовку
        var tempApiKey = Request.Headers["X-API-KEY"].FirstOrDefault();

        _logger.LogInformation("Отримано запит на парсинг URL-адрес: {Urls}", string.Join(", ", urls));
        if (!string.IsNullOrEmpty(webhookUrl) && _sleepTime > 0)
            _logger.LogInformation("Використовується інтервал відправки вебхуків: {IntervalSeconds} сек.", _sleepTime);

        var fetcher = new SmartFetcher(_httpClient);

        foreach (var url in urls)
        {
            tasks.Add(Task.Run(() =>
                ProcessUrlAsync(url, summaries, visitedUrls, webhookUrl, maxLinks, isClean, fetcher, useDynamicRendering, tempApiKey)
            ));
        }

        await Task.WhenAll(tasks);

        if (!string.IsNullOrEmpty(webhookUrl))
        {
            _logger.LogInformation("Запит на парсинг завершено (обробка вебхуків).");
            return Ok("Webhook processing initiated. Unique links will be sent to the provided URL.");
        }

        _logger.LogInformation("Запит на парсинг завершено. Знайдено {Count} зведень.", summaries.Count);
        return Ok(summaries);
    }

    private async Task ProcessUrlAsync(
        string url,
        ConcurrentBag<SiteSummary> summaries,
        ConcurrentDictionary<string, bool> visitedUrls,
        string? webhookUrl,
        int maxLinks,
        bool isClean,
        SmartFetcher fetcher,
        bool useDynamicRendering,
        string? tempApiKey) // додано
    {
        try
        {
            await _semaphore.WaitAsync();
            try
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out _))
                {
                    _logger.LogWarning("Недійсний стартовий URL: {Url}", url);
                    return;
                }

                var matchValue = _urlDomainRegex.Matches(url).FirstOrDefault()?.Groups[1].Value;
                var summ = new SiteSummary { Url = url };

                await GetSiteSummaryRecursiveAsync(url, summ, visitedUrls, webhookUrl, matchValue, maxLinks, isClean, fetcher, useDynamicRendering, tempApiKey);

                if (string.IsNullOrEmpty(webhookUrl))
                    summaries.Add(summ);
            }
            finally
            {
                try { _semaphore.Release(); }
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

    private async Task GetSiteSummaryRecursiveAsync(
        string url,
        SiteSummary summ,
        ConcurrentDictionary<string, bool> visitedUrls,
        string? webhookUrl,
        string? matchValue,
        int maxLinks,
        bool isClean,
        SmartFetcher fetcher,
        bool useDynamicRendering,
        string? tempApiKey) // додано
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var currentUri)) return;
        string normalizedUrl = currentUri.AbsoluteUri.TrimEnd('/');

        if (!visitedUrls.TryAdd(normalizedUrl, true)) return;
        if (maxLinks > 0 && summ.Links.Count >= maxLinks) return;

        var link = new Link { Url = normalizedUrl };
        var domainName = _urlDomainRegex.Matches(url).FirstOrDefault()?.Groups[1]?.Value;
        bool isExternalDomain = !string.IsNullOrEmpty(matchValue) && !string.IsNullOrEmpty(domainName) && matchValue != domainName;

        if (isExternalDomain)
        {
            link.Data = "Посилання на додаткові ресурси";
            if (!string.IsNullOrEmpty(webhookUrl)) await SendWebhookAsync(webhookUrl, link, tempApiKey);
            else summ.Links.Add(link);
            return;
        }

        try
        {
            var content = await fetcher.GetHtmlAsync(normalizedUrl, useDynamicRendering);
            if (string.IsNullOrEmpty(content)) return;

            link.Data = isClean ? TextCleaner.ExtractCleanTextFromHtml(content) : content;

            if (!string.IsNullOrEmpty(webhookUrl)) await SendWebhookAsync(webhookUrl, link, tempApiKey);
            else summ.Links.Add(link);

            var linksOnPage = fetcher.ExtractLinks(content, normalizedUrl);
            var tasks = linksOnPage.Select(l =>
                Task.Run(() => GetSiteSummaryRecursiveAsync(l, summ, visitedUrls, webhookUrl, matchValue, maxLinks, isClean, fetcher, useDynamicRendering, tempApiKey))
            );
            await Task.WhenAll(tasks);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Помилка обробки URL {NormalizedUrl}: {ErrorMessage}", normalizedUrl, ex.Message);
        }
    }

    private async Task SendWebhookAsync(string webhookUrl, Link link, string? tempApiKey)
    {
        try
        {
            lock (_sentLinks)
            {
                if (!_sentLinks.Add(link.Url)) return;
            }

            if (_sleepTime > 0) await Task.Delay(_sleepTime * 1000);

            var jsonContent = JsonConvert.SerializeObject(link);
            var httpContent = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            // Використовуємо тимчасовий ключ із запиту, якщо він є
            if (!string.IsNullOrEmpty(tempApiKey))
            {
                httpContent.Headers.Add("X-API-KEY", tempApiKey);
            }

            var response = await _httpClient.PostAsync(webhookUrl, httpContent);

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
