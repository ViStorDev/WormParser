# 🧪 Тестування WormParser Webhooks

## Швидкий старт

### 1. Встановлення залежностей

```bash
pip install -r requirements.txt
```

### 2. Запуск контейнера WormParser

```bash
docker run -d --name wormparser-test -p 5000:8080 wormparser:latest
```

### 3. Запуск тестового скрипта

```bash
python test_webhook.py
```

## Доступні тести

### Тест 1: Синхронний парсинг
Швидкий тест для невеликих сайтів (< 100 посилань)
- Використовує `GET /parser/siteSummary`
- Повертає результати одразу

### Тест 2: Асинхронний парсинг з вебхуком
Рекомендований для великих сайтів
- Запускає Flask webhook сервер на порту 8888
- WormParser відправляє кожне знайдене посилання на webhook
- Можна спостерігати за парсингом в реальному часі

### Тест 3: Job Queue API
Асинхронна обробка через чергу завдань
- Створює завдання через `POST /parser/siteSummary/async`
- Перевіряє статус через `GET /parser/jobs/{jobId}`
- Підходить для дуже великих сайтів

### Тест 4: Статистика черги
Переглядає поточну статистику Job Queue
- Кількість завдань у черзі
- Кількість виконуваних завдань
- Завершені/помилкові завдання

## Приклади використання

### Тестування з Docker контейнером

Webhook URL для Docker:
```python
webhook_url = "http://host.docker.internal:8888/webhook"
```

### Тестування локально (без Docker)

Webhook URL для локального WormParser:
```python
webhook_url = "http://localhost:8888/webhook"
```

## Корисні endpoints

- `GET /parser/siteSummary` - синхронний парсинг
- `POST /parser/siteSummary/async` - асинхронне завдання
- `GET /parser/jobs/{jobId}` - статус завдання
- `GET /parser/jobs/statistics` - статистика черги

## Webhook формат

WormParser відправляє POST запит на webhook URL з таким JSON:

```json
{
  "url": "https://example.com/page",
  "title": "Page Title",
  "text": "Extracted text content..."
}
```

Заголовки:
- `Content-Type: application/json`
- `X-API-KEY: your-api-key` (якщо вказано tempApiKey)

## Перевірка логів контейнера

```bash
docker logs wormparser-test --follow
```

## Зупинка контейнера

```bash
docker stop wormparser-test
docker rm wormparser-test
```

## Troubleshooting

**Проблема:** Webhook не отримує дані
- Перевірте чи доступний webhook сервер: `curl http://localhost:8888/stats`
- Для Docker використовуйте `host.docker.internal` замість `localhost`
- Перегляньте логи контейнера для помилок webhook

**Проблема:** Parser не знаходить посилання
- Перевірте filterConfig.txt - можливо занадто багато фільтрів
- Збільште maxDepth та maxLinks параметри
- Спробуйте useDynamicRendering=true для JavaScript сайтів

**Проблема:** Timeout при синхронному парсингу
- Використовуйте асинхронний API замість синхронного
- Зменшіть maxDepth та maxLinks
- Збільште timeout в клієнті
