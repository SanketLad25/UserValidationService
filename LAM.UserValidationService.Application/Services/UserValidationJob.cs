using System.Collections.Concurrent;
using LAM.UserValidationService.Application.Interfaces;
using LAM.UserValidationService.Domain.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LAM.UserValidationService.Application.Services;

public sealed class UserValidationJob : IUserValidationJob
{
    private readonly IUserValidationRepository _repository;
    private readonly IAdEmployeeLookup _adLookup;
    private readonly IUserValidationProgressPublisher _publisher;
    private readonly ILogger<UserValidationJob> _logger;
    private readonly UserValidationSettings _settings;

    public UserValidationJob(
        IUserValidationRepository repository,
        IAdEmployeeLookup adLookup,
        IUserValidationProgressPublisher publisher,
        IOptions<UserValidationSettings> options,
        ILogger<UserValidationJob> logger)
    {
        _repository = repository;
        _adLookup = adLookup;
        _publisher = publisher;
        _settings = options.Value;
        _logger = logger;
    }

    public async Task ExecuteAsync(string jobId, int uvSub, CancellationToken cancellationToken)
    {
        var progress = new UserValidationProgress
        {
            JobId = jobId,
            UV_SUB = uvSub,
            JobStatus = JobStatus.Processing,
            StartedDate = DateTimeOffset.UtcNow,
            LastUpdatedDate = DateTimeOffset.UtcNow
        };

        try
        {
            var (runDate, employees) = await _repository.GetEmployeesAsync(uvSub, cancellationToken);
            progress = progress with
            {
                TotalRecords = employees.Count,
                PendingRecords = employees.Count,
                LastUpdatedDate = DateTimeOffset.UtcNow
            };
            await PersistAndPublishAsync(progress, cancellationToken);

            if (employees.Count == 0)
            {
                await CompleteAsync(jobId, uvSub, progress, cancellationToken);
                return;
            }

            var configurations = new Dictionary<string, AdDomainConfiguration>(StringComparer.OrdinalIgnoreCase);
            foreach (var employee in employees)
            {
                if (configurations.ContainsKey(employee.Domain))
                    continue;

                var configuration = await _repository.GetAdConfigurationAsync(employee.Domain, cancellationToken);
                if (configuration is not null)
                    configurations[employee.Domain] = configuration;
            }

            var totalProcessed = 0;
            var totalSuccessful = 0;
            var totalFailed = 0;
            var sync = new object();
            var batches = employees.Chunk(Math.Max(1, _settings.BatchSize));

            foreach (var batch in batches)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var validated = new ConcurrentBag<ValidatedEmployeeDetails>();
                var batchFailures = new ConcurrentBag<EmployeeLookupFailure>();
                var currentDomain = batch.Select(x => x.Domain)
                    .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));

                await Parallel.ForEachAsync(
                    batch,
                    new ParallelOptions
                    {
                        CancellationToken = cancellationToken,
                        MaxDegreeOfParallelism = Math.Max(1, _settings.MaxDegreeOfParallelism)
                    },
                    async (employee, token) =>
                    {
                        if (!configurations.TryGetValue(employee.Domain, out var configuration))
                        {
                            batchFailures.Add(new EmployeeLookupFailure(
                                employee.EmployeeId,
                                employee.Domain,
                                "DomainConfiguration",
                                "AD configuration unavailable or cancelled"));
                            return;
                        }

                        var result = await _adLookup.LookupAsync(employee, configuration, token);
                        if (result.Employee is not null)
                            validated.Add(result.Employee);
                        else if (result.Failure is not null)
                            batchFailures.Add(result.Failure);
                    });

                var failuresBeforeDatabase = batchFailures.ToArray();
                if (failuresBeforeDatabase.Length > 0)
                {
                    await _repository.InsertEmployeeFailuresAsync(
                        jobId,
                        uvSub,
                        failuresBeforeDatabase,
                        cancellationToken);
                }

                var committedCount = 0;
                var batchRows = validated.ToArray();
                if (batchRows.Length > 0)
                {
                    for (var attempt = 1; attempt <= Math.Max(1, _settings.MaxRetryAttempts); attempt++)
                    {
                        try
                        {
                            await _repository.InsertValidatedEmployeesAsync(batchRows, cancellationToken);
                            committedCount = batchRows.Length;
                            break;
                        }
                        catch (Exception exception) when (
                            attempt < Math.Max(1, _settings.MaxRetryAttempts))
                        {
                            _logger.LogWarning(
                                exception,
                                "Batch insert retry {Attempt} for job {JobId}",
                                attempt,
                                jobId);
                            await Task.Delay(TimeSpan.FromSeconds(attempt * 2), cancellationToken);
                        }
                        catch (Exception exception)
                        {
                            _logger.LogError(
                                exception,
                                "Batch insert failed for job {JobId}; {Count} records were not committed",
                                jobId,
                                batchRows.Length);
                            batchFailures.Add(new EmployeeLookupFailure(
                                string.Empty,
                                currentDomain ?? string.Empty,
                                "DatabaseBatch",
                                "Validated batch could not be committed"));
                        }
                    }
                }

                var batchFailedCount = batchFailures.Count + (batchRows.Length - committedCount);
                var batchSuccessfulCount = committedCount;

                lock (sync)
                {
                    totalProcessed += batch.Length;
                    totalSuccessful += batchSuccessfulCount;
                    totalFailed += batchFailedCount;
                    var pending = Math.Max(0, employees.Count - totalProcessed);

                    progress = progress with
                    {
                        ProcessedRecords = totalProcessed,
                        SuccessfulRecords = totalSuccessful,
                        FailedRecords = totalFailed,
                        PendingRecords = pending,
                        CurrentDomain = currentDomain,
                        ProcessingPercentage = employees.Count == 0
                            ? 100
                            : (int)((long)totalProcessed * 100 / employees.Count),
                        JobStatus = JobStatus.Processing,
                        LastUpdatedDate = DateTimeOffset.UtcNow
                    };
                }

                await PersistAndPublishAsync(progress, cancellationToken);
            }

            await CompleteAsync(jobId, uvSub, progress, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            var cancelled = progress with
            {
                JobStatus = JobStatus.Failed,
                ErrorMessage = "Job was cancelled",
                CompletedDate = DateTimeOffset.UtcNow,
                LastUpdatedDate = DateTimeOffset.UtcNow
            };
            await PersistAndPublishAsync(cancelled, CancellationToken.None);
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "User validation job {JobId} failed fatally", jobId);
            var failed = progress with
            {
                JobStatus = JobStatus.Failed,
                ErrorMessage = "Fatal job error",
                CompletedDate = DateTimeOffset.UtcNow,
                LastUpdatedDate = DateTimeOffset.UtcNow
            };
            await PersistAndPublishAsync(failed, CancellationToken.None);
        }
    }

    private async Task CompleteAsync(
        string jobId,
        int uvSub,
        UserValidationProgress progress,
        CancellationToken cancellationToken)
    {
        var status = progress.FailedRecords > 0
            ? JobStatus.PartiallyCompleted
            : JobStatus.Completed;

        var completed = progress with
        {
            JobId = jobId,
            UV_SUB = uvSub,
            PendingRecords = 0,
            ProcessingPercentage = 100,
            JobStatus = status,
            CompletedDate = DateTimeOffset.UtcNow,
            LastUpdatedDate = DateTimeOffset.UtcNow
        };
        await PersistAndPublishAsync(completed, cancellationToken);
    }

    private async Task PersistAndPublishAsync(
        UserValidationProgress progress,
        CancellationToken cancellationToken)
    {
        await _repository.UpsertProgressAsync(progress, cancellationToken);
        await _publisher.PublishAsync(progress, cancellationToken);
    }
}
