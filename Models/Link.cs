namespace WebParser.Models;

/// <summary>
/// Модель для представлення окремого посилання з його контентом
/// </summary>
public class Link
{
    /// <summary>
    /// URL-адреса посилання
    /// </summary>
    public string? Url { get; set; }
    
    /// <summary>
    /// Заголовок сторінки (витягнутий з <title> тегу)
    /// </summary>
    public string? Title { get; set; }
    
    /// <summary>
    /// Кількість слів у текстовому контенті (обчислюється автоматично)
    /// </summary>
    public int WordCount => Data?.Split(new[] { ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries).Length ?? 0;
    
    /// <summary>
    /// Текстовий контент сторінки (очищений текст або HTML)
    /// </summary>
    public string? Data { get; set; }
}
