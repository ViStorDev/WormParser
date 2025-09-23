namespace WebParser.Helpers;

public static class LinkExtractor
{
    public static List<string> ExtractLinks(string html, string? baseUrl = null)
    {
        var links = new List<string>();
        if (string.IsNullOrEmpty(html))
            return links;

        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        foreach (var node in doc.DocumentNode.SelectNodes("//a[@href]") ?? Enumerable.Empty<HtmlNode>())
        {
            var href = node.GetAttributeValue("href", "").Trim();
            if (string.IsNullOrEmpty(href))
                continue;

            try
            {
                Uri absoluteUri;

                if (!string.IsNullOrEmpty(baseUrl))
                    absoluteUri = new Uri(new Uri(baseUrl), href);
                else
                    absoluteUri = new Uri(href, UriKind.RelativeOrAbsolute);

                if (absoluteUri.IsAbsoluteUri)
                    links.Add(absoluteUri.AbsoluteUri);
            }
            catch
            {
                // Пропускаємо некоректні URL
                continue;
            }
        }

        return links.Distinct().ToList();
    }
}
