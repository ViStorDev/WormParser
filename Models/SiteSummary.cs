namespace WebParser.Models;

/// <summary>
/// Модель для представлення зведеної інформації про сайт та його посилання
/// </summary>
public class SiteSummary
{
    /// <summary>
    /// Головна URL-адреса сайту, з якої починався парсинг
    /// </summary>
    public string? Url { get; set; }
    
    /// <summary>
    /// Список усіх знайдених посилань з відповідним контентом
    /// </summary>
    public List<Link> Links { get; set; } = new();
}
