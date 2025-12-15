using WebParser.Services;

// Створюємо білдер для веб-застосунку ASP.NET Core
var builder = WebApplication.CreateBuilder(args);

// ============================================
// Конфігурація системи логування Serilog
// ============================================
// Налаштовуємо глобальний логер Serilog для всього застосунку
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Debug() // Мінімальний рівень логування: Debug і вище (Verbose < Debug < Information < Warning < Error < Fatal)
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning) // Зменшуємо рівень для логів від Microsoft-компонентів (не показуємо Info і Debug)
    .MinimumLevel.Override("System", LogEventLevel.Warning)    // Зменшуємо рівень для логів від System-компонентів
    .Enrich.FromLogContext() // Додаємо можливість збагачувати логи контекстом через LogContext
    .Enrich.WithMachineName() // Додаємо ім'я машини до кожного лог-запису (потрібен пакет Serilog.Enrichers.Environment)
    .Enrich.WithProcessId()   // Додаємо ID процесу до логів (потрібен пакет Serilog.Enrichers.Process)
    .Enrich.WithThreadId()    // Додаємо ID потоку до логів (потрібен пакет Serilog.Enrichers.Thread)
    .WriteTo.Console() // Виводимо логи у консоль (корисно для Docker-контейнерів)
    .WriteTo.File(
        path: "logs/log-.txt", // Шлях до файлів логів з динамічною датою у назві (log-20231215.txt)
        rollingInterval: RollingInterval.Day, // Створюємо новий файл щодня (потрібен пакет Serilog.Sinks.File)
        fileSizeLimitBytes: 10 * 1024 * 1024, // Максимальний розмір одного файлу: 10 МБ
        rollOnFileSizeLimit: true, // Створюємо новий файл при досягненні ліміту розміру
        retainedFileCountLimit: 7, // Зберігаємо лише останні 7 файлів логів (автоматичне видалення старих)
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}"
    )
    .CreateLogger(); // Створюємо та активуємо конфігурацію логера

// Реєструємо HttpClient для SmartFetcher у DI-контейнері
builder.Services.AddHttpClient<SmartFetcher>();

// Реєструємо Singleton сервіси для управління станом та чергою
builder.Services.AddSingleton<ParserStateService>();
builder.Services.AddSingleton<JobQueueService>();

// Реєструємо фоновий сервіс для обробки задач
builder.Services.AddHostedService<ParsingBackgroundService>();

// Інтегруємо Serilog у систему логування ASP.NET Core
// Замінює стандартний ILogger на Serilog (потрібен пакет Serilog.AspNetCore)
builder.Host.UseSerilog();
// ============================================
// Кінець конфігурації Serilog
// ============================================

// Реєструємо сервіс HttpClientFactory для створення HTTP-клієнтів
builder.Services.AddHttpClient();

// Додаємо підтримку контролерів Web API
builder.Services.AddControllers();

// Додаємо підтримку OpenAPI (Swagger) для документування API
builder.Services.AddOpenApi();

// Будуємо застосунок
var app = builder.Build();

// ============================================
// Налаштування конвеєра обробки HTTP-запитів
// ============================================

// У режимі розробки вмикаємо ендпоінт OpenAPI для доступу до Swagger UI
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Middleware для логування HTTP-запитів через Serilog
// Автоматично логує всі вхідні запити та відповіді (потрібен пакет Serilog.AspNetCore)
app.UseSerilogRequestLogging();

// Middleware для перенаправлення HTTP на HTTPS
app.UseHttpsRedirection();

// Middleware для авторизації (навіть якщо зараз не використовується)
app.UseAuthorization();

// Маршрутизація контролерів - підключаємо всі API-ендпоінти
app.MapControllers();

// Запускаємо веб-сервер та слухаємо вхідні запити
app.Run();