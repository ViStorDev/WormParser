# WormParser - Асинхронний Web Парсер

## 🚀 Нові можливості

### 1️⃣ Синхронний API (для швидких запитів)
```http
GET /parser/siteSummary?urls=https://example.com&maxLinks=100
```

### 2️⃣ **Асинхронний API (рекомендовано для великих сайтів)**
```http
POST /parser/siteSummary/async
Content-Type: application/json

{
  "urls": ["https://example.com", "https://example.org"],
  "maxLinks": 1000,
  "isClean": true,
  "sleepTime": 0,
  "useDynamicRendering": false,
  "maxExec": 10
}

# Відповідь:
{
  "jobId": "abc-123-def",
  "status": "pending",
  "message": "Задачу прийнято до обробки",
  "statusUrl": "/parser/jobs/abc-123-def"
}
```

### 3️⃣ Перевірка статусу задачі
```http
GET /parser/jobs/{jobId}

# Відповідь:
{
  "jobId": "abc-123-def",
  "status": "running",
  "progress": 45,
  "processedLinks": 234,
  "createdAt": "2025-12-15T10:00:00Z",
  "startedAt": "2025-12-15T10:00:05Z",
  "results": null  # Буде заповнено після завершення
}
```

### 4️⃣ Статистика черги
```http
GET /parser/jobs/statistics

# Відповідь:
{
  "totalJobs": 15,
  "pendingJobs": 3,
  "runningJobs": 1,
  "completedJobs": 10,
  "failedJobs": 1,
  "queueLength": 3
}
```

## ⚙️ Конфігурація

### appsettings.json
```json
{
  "ParallelExecutions": {
    "GlobalMax": 50,        // Максимум одночасних HTTP-запитів
    "PerRequestMax": 10     // Ліміт на один запит
  }
}
```

## 🎯 Покращення архітектури

### ✅ Вирішені проблеми:
1. **Memory Leaks** - автоматичне очищення з TTL
2. **Race Conditions** - thread-safe Singleton сервіси
3. **StackOverflow** - BFS замість рекурсії
4. **Request Timeout** - фонова обробка через черги
5. **Resource Exhaustion** - глобальний контроль паралелізму

### 📊 Нова архітектура:
```
┌──────────────┐
│  Controller  │ → Приймає запити
└──────┬───────┘
       ↓
┌──────────────┐
│  JobQueue    │ → Черга задач
└──────┬───────┘
       ↓
┌──────────────┐
│  Background  │ → Обробка у фоні
│   Service    │
└──────┬───────┘
       ↓
┌──────────────┐
│ BFS Parser   │ → Контрольований обхід
└──────────────┘
```

## 🔄 Workflow

1. **Клієнт** → POST /parser/siteSummary/async
2. **API** → Повертає `jobId` одразу (202 Accepted)
3. **Background Worker** → Обробляє задачу у фоні
4. **Клієнт** → Періодично перевіряє GET /parser/jobs/{jobId}
5. **API** → Повертає результати коли `status === "completed"`

## 🛡️ Переваги

| Функція | До | Після |
|---------|-----|-------|
| Timeout | 30-120 сек | Необмежено |
| Паралелізм | Хаотичний | Контрольований |
| Скасування | ❌ | ✅ CancellationToken |
| Статус | ❌ | ✅ Real-time progress |
| Стабільність | ⚠️ Краші | ✅ Resilient |

## 🔧 HTTP Timeouts

- **HTTP Client**: 30 секунд
- **Глобальний семафор**: 50 одночасних запитів
- **TTL завершених задач**: 24 години
- **Cleanup interval**: кожні 30 хвилин

## 📝 Приклад використання

### Швидкий парсинг (синхронний)
```bash
curl "http://localhost:5000/parser/siteSummary?urls=https://example.com&maxLinks=50"
```

### Великий сайт (асинхронний)
```bash
# 1. Створюємо задачу
JOB_ID=$(curl -X POST http://localhost:5000/parser/siteSummary/async \
  -H "Content-Type: application/json" \
  -d '{"urls":["https://large-site.com"],"maxLinks":5000}' \
  | jq -r '.jobId')

# 2. Перевіряємо статус
curl "http://localhost:5000/parser/jobs/$JOB_ID"

# 3. Отримуємо результати коли status=completed
curl "http://localhost:5000/parser/jobs/$JOB_ID" | jq '.results'
```

## 🎓 Рекомендації

- **< 100 посилань** → Використовуйте синхронний API
- **> 100 посилань** → Використовуйте асинхронний API
- **Вебхуки** → Результати надсилаються автоматично
- **Polling** → Перевіряйте статус кожні 5-10 секунд

### Docker container
```bash
docker push mulatte8/wormparser:tagname
```
