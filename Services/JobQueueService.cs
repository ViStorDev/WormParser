using System.Collections.Concurrent;
using WebParser.Models;

namespace WebParser.Services;

/// <summary>
/// Сервіс черги задач для фонової обробки парсингу
/// </summary>
public class JobQueueService
{
    // Черга задач для обробки
    private readonly ConcurrentQueue<ParsingJob> _jobQueue = new();
    
    // Словник всіх задач (для перевірки статусу)
    private readonly ConcurrentDictionary<string, ParsingJob> _jobs = new();
    
    // Семафор для сигналізації про нові задачі
    private readonly SemaphoreSlim _signal = new(0);
    
    // Логер
    private readonly ILogger<JobQueueService> _logger;
    
    // TTL для завершених задач (24 години)
    private readonly TimeSpan _completedJobTtl = TimeSpan.FromHours(24);

    public JobQueueService(ILogger<JobQueueService> logger)
    {
        _logger = logger;
        
        // Запускаємо фонове очищення старих задач
        _ = Task.Run(async () => await CleanupOldJobsAsync());
    }

    /// <summary>
    /// Додає нову задачу до черги
    /// </summary>
    public string EnqueueJob(ParsingJob job)
    {
        job.JobId = Guid.NewGuid().ToString();
        job.CreatedAt = DateTime.UtcNow;
        job.Status = JobStatus.Pending;

        _jobs.TryAdd(job.JobId, job);
        _jobQueue.Enqueue(job);
        
        // Сигналізуємо про нову задачу
        _signal.Release();

        _logger.LogInformation("Задача {JobId} додана до черги. URLs: {UrlCount}", 
            job.JobId, job.Urls.Count);

        return job.JobId;
    }

    /// <summary>
    /// Очікує наступну задачу з черги
    /// </summary>
    public async Task<ParsingJob?> DequeueJobAsync(CancellationToken cancellationToken)
    {
        await _signal.WaitAsync(cancellationToken);

        if (_jobQueue.TryDequeue(out var job))
        {
            job.Status = JobStatus.Running;
            job.StartedAt = DateTime.UtcNow;
            return job;
        }

        return null;
    }

    /// <summary>
    /// Отримує статус задачі
    /// </summary>
    public ParsingJob? GetJob(string jobId)
    {
        _jobs.TryGetValue(jobId, out var job);
        return job;
    }

    /// <summary>
    /// Оновлює статус задачі
    /// </summary>
    public void UpdateJobStatus(string jobId, JobStatus status, string? errorMessage = null)
    {
        if (_jobs.TryGetValue(jobId, out var job))
        {
            job.Status = status;
            job.ErrorMessage = errorMessage;

            if (status == JobStatus.Completed || status == JobStatus.Failed || status == JobStatus.Cancelled)
            {
                job.CompletedAt = DateTime.UtcNow;
            }

            _logger.LogInformation("Статус задачі {JobId} оновлено: {Status}", jobId, status);
        }
    }

    /// <summary>
    /// Оновлює прогрес виконання
    /// </summary>
    public void UpdateJobProgress(string jobId, int processedLinks, int progress)
    {
        if (_jobs.TryGetValue(jobId, out var job))
        {
            job.ProcessedLinks = processedLinks;
            job.Progress = Math.Min(100, Math.Max(0, progress));
        }
    }

    /// <summary>
    /// Встановлює результати задачі
    /// </summary>
    public void SetJobResults(string jobId, List<SiteSummary> results)
    {
        if (_jobs.TryGetValue(jobId, out var job))
        {
            job.Results = results;
        }
    }

    /// <summary>
    /// Отримує кількість задач у черзі
    /// </summary>
    public int GetQueueCount() => _jobQueue.Count;

    /// <summary>
    /// Отримує статистику по всіх задачах
    /// </summary>
    public JobStatistics GetStatistics()
    {
        return new JobStatistics
        {
            TotalJobs = _jobs.Count,
            PendingJobs = _jobs.Count(j => j.Value.Status == JobStatus.Pending),
            RunningJobs = _jobs.Count(j => j.Value.Status == JobStatus.Running),
            CompletedJobs = _jobs.Count(j => j.Value.Status == JobStatus.Completed),
            FailedJobs = _jobs.Count(j => j.Value.Status == JobStatus.Failed),
            QueueLength = _jobQueue.Count
        };
    }

    /// <summary>
    /// Очищення старих завершених задач
    /// </summary>
    private async Task CleanupOldJobsAsync()
    {
        while (true)
        {
            try
            {
                await Task.Delay(TimeSpan.FromHours(1));

                var now = DateTime.UtcNow;
                var expiredJobs = _jobs
                    .Where(kvp => 
                        kvp.Value.CompletedAt.HasValue &&
                        now - kvp.Value.CompletedAt.Value > _completedJobTtl)
                    .Select(kvp => kvp.Key)
                    .ToList();

                foreach (var jobId in expiredJobs)
                {
                    _jobs.TryRemove(jobId, out _);
                }

                if (expiredJobs.Count > 0)
                {
                    _logger.LogInformation("Очищено {Count} застарілих задач", expiredJobs.Count);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Помилка при очищенні старих задач");
            }
        }
    }
}

/// <summary>
/// Статистика черги задач
/// </summary>
public class JobStatistics
{
    public int TotalJobs { get; set; }
    public int PendingJobs { get; set; }
    public int RunningJobs { get; set; }
    public int CompletedJobs { get; set; }
    public int FailedJobs { get; set; }
    public int QueueLength { get; set; }
}
