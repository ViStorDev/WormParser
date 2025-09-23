using HtmlAgilityPack;
using System.Text.RegularExpressions;

namespace WebParser.Helpers;

public static class HtmlCleaner
{
    public static string ExtractCleanText(string html)
    {
        if (string.IsNullOrEmpty(html))
            return string.Empty;

        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        // Отримуємо весь текст без тегів
        var text = doc.DocumentNode.InnerText;

        // Додатково видаляємо зайві пробіли та перенос рядків
        text = Regex.Replace(text, @"\s+", " ").Trim();

        return text;
    }
}
