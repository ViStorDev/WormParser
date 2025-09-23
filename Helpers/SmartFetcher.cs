using System.Net.Http;
using HtmlAgilityPack;
using Microsoft.Playwright;

using System.Net.Http;
using HtmlAgilityPack;
using Microsoft.Playwright;

namespace WebParser.Helpers
{
    public class SmartFetcher
    {
        private readonly HttpClient _httpClient;

        public SmartFetcher(HttpClient httpClient)
        {
            _httpClient = httpClient;

            // Додаємо стандартний User-Agent
            if (!_httpClient.DefaultRequestHeaders.UserAgent.Any())
            {
                _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
                    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
                    "(KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36"
                );
            }
        }

        /// <summary>
        /// Отримує HTML з сайту. Використовує Playwright для динамічних сайтів, або HttpClient для статичних.
        /// </summary>
        public async Task<string> GetHtmlAsync(string url, bool useDynamicRendering = false)
        {
            if (useDynamicRendering)
            {
                try
                {
                    using var playwright = await Playwright.CreateAsync();
                    await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
                    var page = await browser.NewPageAsync();
                    await page.GotoAsync(url, new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle });
                    return await page.ContentAsync();
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"SmartFetcher Playwright Error for {url}: {ex.Message}");
                    return string.Empty;
                }
            }
            else
            {
                try
                {
                    using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
                    response.EnsureSuccessStatusCode();
                    using var stream = await response.Content.ReadAsStreamAsync();
                    using var reader = new StreamReader(stream);
                    return await reader.ReadToEndAsync();
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"SmartFetcher HttpClient Error for {url}: {ex.Message}");
                    return string.Empty;
                }
            }
        }

        /// <summary>
        /// Витягує чистий текст зі сторінки
        /// </summary>
        public string ExtractText(string html)
        {
            if (string.IsNullOrEmpty(html)) return string.Empty;

            var doc = new HtmlDocument();
            doc.LoadHtml(html);

            return HtmlEntity.DeEntitize(doc.DocumentNode.InnerText)
                .Replace("\r", "")
                .Replace("\n\n", "\n")
                .Trim();
        }

        /// <summary>
        /// Витягує всі абсолютні посилання з HTML, нормалізує URL без фрагментів, пропускає соцмережі
        /// </summary>
        public List<string> ExtractLinks(string html, string baseUrl)
        {
            var links = new List<string>();
            if (string.IsNullOrEmpty(html)) return links;

            var doc = new HtmlDocument();
            doc.LoadHtml(html);

            var baseUri = new Uri(baseUrl);
            foreach (var node in doc.DocumentNode.SelectNodes("//a[@href]") ?? Enumerable.Empty<HtmlNode>())
            {
                var href = node.GetAttributeValue("href", "").Trim();

                if (string.IsNullOrWhiteSpace(href))
                    continue;

                // Пропускаємо нестандартні схеми та соцмережі
                if (href.StartsWith("mailto:") || href.StartsWith("tel:") || href.StartsWith("viber:") ||
                    href.Contains("facebook.com") || href.Contains("instagram.com") || href.Contains("twitter.com"))
                    continue;

                if (Uri.TryCreate(baseUri, href, out var absoluteUri))
                {
                    var normalized = absoluteUri.GetLeftPart(UriPartial.Path).TrimEnd('/');
                    links.Add(normalized);
                }
            }

            return links.Distinct().ToList();
        }
    }
}
