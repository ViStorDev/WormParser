using WebParser.Models;
using WebParser.Helpers;

namespace WebParser.Services;

/// <summary>
/// Background сервіс для обробки задач парсингу у фоні
/// </summary>
public class ParsingBackgroundService : BackgroundService
{
    private readonly JobQueueService _jobQueue;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<ParsingBackgroundService> _logger;

    public ParsingBackgroundService(
        JobQueueService jobQueue,
        IServiceProvider serviceProvider,
        ILogger<ParsingBackgroundService> logger)
    {
        _jobQueue = jobQueue;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Фоновий сервіс парсингу запущено");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Очікуємо наступну задачу
                var job = await _jobQueue.DequeueJobAsync(stoppingToken);

                if (job != null)
                {
                    _logger.LogInformation("Початок обробки задачі {JobId}", job.JobId);

                    try
                    {
                        // Обробляємо задачу
                        await ProcessJobAsync(job, stoppingToken);

                        _jobQueue.UpdateJobStatus(job.JobId, JobStatus.Completed);
                        _logger.LogInformation("Задача {JobId} успішно завершена", job.JobId);
                    }
                    catch (OperationCanceledException)
                    {
                        _jobQueue.UpdateJobStatus(job.JobId, JobStatus.Cancelled, "Операцію скасовано");
                        _logger.LogWarning("Задачу {JobId} скасовано", job.JobId);
                    }
                    catch (Exception ex)
                    {
                        _jobQueue.UpdateJobStatus(job.JobId, JobStatus.Failed, ex.Message);
                        _logger.LogError(ex, "Помилка обробки задачі {JobId}", job.JobId);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Нормальне завершення
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Критична помилка у фоновому сервісі");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }

        _logger.LogInformation("Фоновий сервіс парсингу зупинено");
    }

    /// <summary>
    /// Обробляє окрему задачу парсингу
    /// </summary>
    private async Task ProcessJobAsync(ParsingJob job, CancellationToken cancellationToken)
    {
        // Створюємо scope для отримання scoped сервісів
        using var scope = _serviceProvider.CreateScope();
        
        var httpClientFactory = scope.ServiceProvider.GetRequiredService<IHttpClientFactory>();
        var stateService = scope.ServiceProvider.GetRequiredService<ParserStateService>();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<ParsingBackgroundService>>();

        // Створюємо HTTP-клієнт з timeout
        var httpClient = httpClientFactory.CreateClient();
        httpClient.Timeout = TimeSpan.FromSeconds(30);

        var fetcher = new SmartFetcher(httpClient);
        var summaries = new ConcurrentBag<SiteSummary>();
        var visitedUrls = new ConcurrentDictionary<string, bool>();

        // Отримуємо regex pattern з конфігурації
        var domainPattern = configuration.GetValue<string>("FilterSettings:DomainNamePattern") ?? "";
        var urlDomainRegex = new Regex(domainPattern, RegexOptions.IgnoreCase | RegexOptions.Compiled);

        int totalProcessed = 0;

        // Обробляємо кожен URL
        foreach (var url in job.Urls)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            try
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out _))
                {
                    logger.LogWarning("Недійсний URL: {Url}", url);
                    continue;
                }

                var matchValue = urlDomainRegex.Matches(url).FirstOrDefault()?.Groups[1].Value;
                var summ = new SiteSummary { Url = url };

                // Викликаємо BFS парсинг
                await ProcessSingleUrlBfsAsync(
                    url, summ, visitedUrls, job.WebhookUrl, matchValue,
                    job.MaxLinks, job.IsClean, fetcher, job.UseDynamicRendering,
                    job.ApiKey, job.SleepTime, stateService, urlDomainRegex,
                    logger, cancellationToken);

                if (string.IsNullOrEmpty(job.WebhookUrl))
                    summaries.Add(summ);

                totalProcessed++;

                // Оновлюємо прогрес
                int progress = (int)((double)totalProcessed / job.Urls.Count * 100);
                _jobQueue.UpdateJobProgress(job.JobId, visitedUrls.Count, progress);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Помилка обробки URL {Url} в задачі {JobId}", url, job.JobId);
            }
        }

        // Зберігаємо результати
        if (!string.IsNullOrEmpty(job.WebhookUrl))
        {
            job.Results = new List<SiteSummary>();
        }
        else
        {
            _jobQueue.SetJobResults(job.JobId, summaries.ToList());
        }
    }

    /// <summary>
    /// Спрощена версія BFS для background processing
    /// </summary>
    private async Task ProcessSingleUrlBfsAsync(
        string startUrl, SiteSummary summ, ConcurrentDictionary<string, bool> visitedUrls,
        string? webhookUrl, string? matchValue, int maxLinks, bool isClean,
        SmartFetcher fetcher, bool useDynamicRendering, string? apiKey, int sleepTime,
        ParserStateService stateService, Regex urlDomainRegex,
        Microsoft.Extensions.Logging.ILogger logger, CancellationToken cancellationToken)
    {
        var urlQueue = new Queue<string>();
        urlQueue.Enqueue(startUrl);

        while (urlQueue.Count > 0 && !cancellationToken.IsCancellationRequested)
        {
            if (maxLinks > 0 && summ.Links.Count >= maxLinks)
                break;

            var currentUrl = urlQueue.Dequeue();

            if (!Uri.TryCreate(currentUrl, UriKind.Absolute, out var currentUri))
                continue;

            string normalizedUrl = currentUri.AbsoluteUri.TrimEnd('/');

            if (!visitedUrls.TryAdd(normalizedUrl, true))
                continue;

            var link = new Link { Url = normalizedUrl };
            var domainName = urlDomainRegex.Matches(normalizedUrl).FirstOrDefault()?.Groups[1]?.Value;
            bool isExternalDomain = !string.IsNullOrEmpty(matchValue) &&
                                   !string.IsNullOrEmpty(domainName) &&
                                   matchValue != domainName;

            if (isExternalDomain)
            {
                link.Data = "Посилання на додаткові ресурси";
                if (!string.IsNullOrEmpty(webhookUrl))
                    await SendWebhookAsync(webhookUrl, link, apiKey, sleepTime, cancellationToken);
                else
                    summ.Links.Add(link);
                continue;
            }

            try
            {
                using (await stateService.AcquireGlobalLockAsync(cancellationToken))
                {
                    var content = await fetcher.GetHtmlAsync(normalizedUrl, useDynamicRendering);
                    if (string.IsNullOrEmpty(content))
                        continue;

                    // Витягуємо Title з HTML
                    var htmlDoc = new HtmlAgilityPack.HtmlDocument();
                    htmlDoc.LoadHtml(content);
                    link.Title = htmlDoc.DocumentNode.SelectSingleNode("//title")?.InnerText?.Trim() ?? "Без назви";

                    link.Data = isClean ? TextCleaner.ExtractCleanTextFromHtml(content) : content;

                    if (!string.IsNullOrEmpty(webhookUrl))
                        await SendWebhookAsync(webhookUrl, link, apiKey, sleepTime, cancellationToken);
                    else
                        summ.Links.Add(link);

                    var linksOnPage = fetcher.ExtractLinks(content, normalizedUrl);

                    foreach (var newLink in linksOnPage)
                    {
                        if (maxLinks > 0 && summ.Links.Count >= maxLinks)
                            break;
                        urlQueue.Enqueue(newLink);
                    }
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Помилка обробки URL {Url}", normalizedUrl);
            }
        }
    }

    /// <summary>
    /// Відправляє дані на вебхук
    /// </summary>
    private async Task SendWebhookAsync(string webhookUrl, Link link, string? apiKey, 
        int sleepTime, CancellationToken cancellationToken)
    {
        if (sleepTime > 0)
            await Task.Delay(sleepTime * 1000, cancellationToken);

        using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        var jsonContent = JsonConvert.SerializeObject(link);
        var httpContent = new StringContent(jsonContent, Encoding.UTF8, "application/json");

        if (!string.IsNullOrEmpty(apiKey))
            httpContent.Headers.Add("X-API-KEY", apiKey);

        await httpClient.PostAsync(webhookUrl, httpContent, cancellationToken);
    }
}
