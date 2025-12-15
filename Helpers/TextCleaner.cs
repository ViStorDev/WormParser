namespace WebParser.Helpers;

/// <summary>
/// Статичний клас для розширеного очищення HTML-контенту з логуванням
/// </summary>
public static class TextCleaner
{
    // Статичні скомпільовані regex для оптимізації продуктивності
    private static readonly Regex ParagraphNormalizer = new(@"(\r?\n\s*){2,}", 
        RegexOptions.Compiled | RegexOptions.Multiline);
    
    private static readonly Regex WhitespaceNormalizer = new(@"[ \t]+", 
        RegexOptions.Compiled);
    
    // Видаляємо керуючі символи, але зберігаємо \t(09), \n(0A), \r(0D)
    private static readonly Regex ControlCharsRemover = new(@"[\u0000-\u0008\u000B\u000C\u000E-\u001F\u007F-\u009F]", 
        RegexOptions.Compiled);

    /// <summary>
    /// Витягує чистий текст з HTML з додатковою обробкою та логуванням
    /// </summary>
    /// <param name="htmlString">HTML-контент для обробки</param>
    /// <returns>Очищений текст з збереженням абзаців</returns>
    public static string ExtractCleanTextFromHtml(string htmlString)
    {
        // Перевіряємо, чи не порожній вхідний HTML
        if (string.IsNullOrWhiteSpace(htmlString))
        {
            Log.Warning("[TextCleaner] Вхідний HTML-контент відсутній або некоректний.");
            return string.Empty;
        }

        // Парсимо HTML-документ
        var htmlDoc = new HtmlDocument();
        htmlDoc.LoadHtml(htmlString);

        // Видаляємо скрипти та стилі, які не містять корисного тексту
        var scriptsAndStyles = htmlDoc.DocumentNode.SelectNodes("//script|//style");
        if (scriptsAndStyles != null)
        {
            foreach (var node in scriptsAndStyles)
            {
                node.Remove();
            }
        }

        // Замінюємо всі <a> теги на їхній внутрішній текст (зберігаємо назви посилань)
        var linkNodes = htmlDoc.DocumentNode.SelectNodes("//a");
        if (linkNodes != null)
        {
            foreach (var link in linkNodes.ToList()) // ToList() для уникнення змін під час ітерації
            {
                if (link.InnerText?.Trim().Length > 0)
                {
                    link.ParentNode?.ReplaceChild(HtmlNode.CreateNode(link.InnerText), link);
                }
                else
                {
                    link.Remove(); // Видаляємо порожні посилання
                }
            }
        }

        // Декодуємо HTML-ентіті (&amp; -> &, &lt; -> <, тощо)
        string cleanText = WebUtility.HtmlDecode(htmlDoc.DocumentNode.InnerText);

        // Нормалізуємо множинні пусті рядки: >\n\n\n\n< -> >\n\n<
        cleanText = ParagraphNormalizer.Replace(cleanText, "\n\n");

        // Нормалізуємо пробіли та табуляції: кілька пробілів -> один (не чіпаємо \n\n)
        cleanText = WhitespaceNormalizer.Replace(cleanText, " ");

        // Видаляємо керуючі символи (NULL, BEL, ESC, тощо), але ЗБЕРІГАЄМО \t, \n, \r
        cleanText = ControlCharsRemover.Replace(cleanText, "");

        // Видаляємо пробіли на початку та в кінці
        cleanText = cleanText.Trim();

        // Логуємо тільки проблемні випадки
        if (string.IsNullOrWhiteSpace(cleanText))
        {
            Log.Warning("[TextCleaner] Після очищення текст порожній. Вхідний HTML: {Length} символів", htmlString.Length);
        }
        else if (cleanText.Length < 10)
        {
            Log.Debug("[TextCleaner] Отримано дуже короткий текст: {Length} символів", cleanText.Length);
        }

        // Нормалізуємо абзаци: два і більше переносів рядка -> подвійний перенос
        cleanText = Regex.Replace(cleanText, @"(\r?\n\s*){2,}", "\n\n", RegexOptions.Multiline | RegexOptions.Compiled);

        // Нормалізуємо пробіли та табуляції: кілька пробілів -> один (не чіпаємо \n\n)
        cleanText = Regex.Replace(cleanText, @"[ \t]+", " ", RegexOptions.Compiled);

        // Видаляємо керуючі символи (NULL, BEL, ESC, тощо)
        cleanText = Regex.Replace(cleanText, @"[\u0000-\u001F\u007F-\u009F]", "", RegexOptions.Compiled);

        // Видаляємо пробіли на початку та в кінці
        cleanText = cleanText.Trim();

        Log.Information("[TextCleaner] Успішно вилучено чистий текст. Довжина: {Length} символів.", cleanText.Length);
        return cleanText;
    }
}
