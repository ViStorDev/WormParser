using System.Net.Http;
using HtmlAgilityPack;
using Microsoft.Playwright;
using Serilog;

namespace WebParser.Helpers
{
    /// <summary>
    /// Розумний завантажувач HTML-контенту з підтримкою статичних та динамічних сайтів
    /// </summary>
    public class SmartFetcher
    {
        private readonly HttpClient _httpClient;
        private readonly HashSet<string> _excludedPatterns;

        /// <summary>
        /// Конструктор з ініціалізацією HTTP-клієнта та завантаженням фільтрів з filterConfig.txt
        /// </summary>
        /// <param name="httpClient">Налаштований HTTP-клієнт для запитів</param>
        public SmartFetcher(HttpClient httpClient)
        {
            _httpClient = httpClient;

            // Завантажуємо фільтри з filterConfig.txt (єдине джерело фільтрації)
            _excludedPatterns = LoadFilterConfig();

            // Додаємо стандартний User-Agent для імітації браузера (запобігає блокуванню деякими сайтами)
            if (!_httpClient.DefaultRequestHeaders.UserAgent.Any())
            {
                _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
                    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
                    "(KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36"
                );
            }
        }

        /// <summary>
        /// Завантажує фільтри посилань з файлу filterConfig.txt
        /// </summary>
        /// <returns>HashSet з патернами для фільтрації (schemes, domains, extensions)</returns>
        private static HashSet<string> LoadFilterConfig()
        {
            try
            {
                string configPath = "filterConfig.txt";

                // Спочатку шукаємо у поточній директорії
                if (!File.Exists(configPath))
                {
                    // Якщо не знайдено, шукаємо у базовій директорії додатку
                    var baseDirPath = Path.Combine(AppContext.BaseDirectory, "filterConfig.txt");
                    if (File.Exists(baseDirPath))
                        configPath = baseDirPath;
                    else
                    {
                        Log.Warning("[SmartFetcher] filterConfig.txt не знайдено. Фільтрація вимкнена.");
                        return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    }
                }

                // Читаємо всі рядки з файлу
                var lines = File.ReadAllLines(configPath)
                    .Select(l => l.Trim().TrimStart('\uFEFF', '\u200B')) // Видаляємо BOM
                    .Where(l => !string.IsNullOrWhiteSpace(l) && !l.StartsWith("#")) // Пропускаємо коментарі
                    .ToArray();

                Log.Information("[SmartFetcher] Завантажено {Count} фільтрів з filterConfig.txt", lines.Length);
                return new HashSet<string>(lines, StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "[SmartFetcher] Помилка читання filterConfig.txt");
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        /// <summary>
        /// Отримує HTML-контент з веб-сайту з автоматичним вибором методу
        /// </summary>
        /// <param name="url">URL-адреса для завантаження</param>
        /// <param name="useDynamicRendering">
        /// true = використовувати Playwright (браузер) для сайтів з JavaScript;
        /// false = використовувати HttpClient (швидше, для статичних сайтів)
        /// </param>
        /// <returns>HTML-контент або порожній рядок у разі помилки</returns>
        public async Task<string> GetHtmlAsync(string url, bool useDynamicRendering = false)
        {
            // Режим 1: Динамічний рендеринг за допомогою Playwright (Chromium)
            if (useDynamicRendering)
            {
                try
                {
                    // Запускаємо Playwright для автоматизації браузера
                    using var playwright = await Playwright.CreateAsync();
                    
                    // Відкриваємо Chromium у headless-режимі (без GUI)
                    await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
                    var page = await browser.NewPageAsync();
                    
                    // Переходимо на сайт і чекаємо повного завантаження (включаючи JavaScript)
                    await page.GotoAsync(url, new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle });
                    
                    // Повертаємо HTML-контент після виконання всього JavaScript
                    return await page.ContentAsync();
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "[SmartFetcher] Помилка Playwright для {Url}", url);
                    return string.Empty;
                }
            }
            // Режим 2: Статичне завантаження через HttpClient (швидше)
            else
            {
                try
                {
                    // Виконуємо HTTP GET-запит (завантажуємо лише заголовки спочатку)
                    using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
                    response.EnsureSuccessStatusCode(); // Перевіряємо статус-код (200 OK)
                    
                    // Читаємо вміст відповіді як потік
                    using var stream = await response.Content.ReadAsStreamAsync();
                    using var reader = new StreamReader(stream);
                    return await reader.ReadToEndAsync();
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "[SmartFetcher] Помилка HttpClient для {Url}", url);
                    return string.Empty;
                }
            }
        }

        /// <summary>
        /// Витягує всі посилання з HTML-сторінки, нормалізуючи їх до абсолютних URL
        /// </summary>
        /// <param name="html">HTML-контент</param>
        /// <param name="baseUrl">Базова URL-адреса для розв'язання відносних посилань</param>
        /// <returns>Список унікальних абсолютних URL (без фрагментів #)</returns>
        public List<string> ExtractLinks(string html, string baseUrl)
        {
            var links = new List<string>();
            if (string.IsNullOrEmpty(html)) return links;

            var doc = new HtmlDocument();
            doc.LoadHtml(html);

            var baseUri = new Uri(baseUrl);
            
            // Знаходимо всі <a> теги з атрибутом href
            foreach (var node in doc.DocumentNode.SelectNodes("//a[@href]") ?? Enumerable.Empty<HtmlNode>())
            {
                var href = node.GetAttributeValue("href", "")?.Trim();

                if (string.IsNullOrWhiteSpace(href))
                    continue;

                // Перетворюємо відносні посилання на абсолютні
                if (Uri.TryCreate(baseUri, href, out var absoluteUri))
                {
                    // Нормалізуємо URL: видаляємо фрагменти (#section) та кінцевий слеш
                    var normalized = absoluteUri.GetLeftPart(UriPartial.Path).TrimEnd('/');

                    // Фільтруємо за всіма патернами з filterConfig.txt (схеми, домени, розширення)
                    if (_excludedPatterns.Any(pattern => normalized.Contains(pattern, StringComparison.OrdinalIgnoreCase) || 
                                                          href.StartsWith(pattern, StringComparison.OrdinalIgnoreCase)))
                        continue;
                    
                    if (!string.IsNullOrWhiteSpace(normalized))
                        links.Add(normalized);
                }
            }

            // Повертаємо лише унікальні посилання
            return links.Distinct().ToList();
        }
    }
}
