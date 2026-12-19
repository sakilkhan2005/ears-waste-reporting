using Ears.Api.Security;
using Ears.Application.Abstractions;
using Ears.Infrastructure.Jobs;

namespace Ears.Api.Worker;

/// <summary>
/// Background worker inside the API process (modular monolith). Polls the SQL job queue and runs extraction.
/// More instances can run side by side; the queue's claim stamp stops two workers taking the same job.
/// </summary>
public sealed class JobWorker(IServiceScopeFactory scopes, JobOptions options, ILogger<JobWorker> logger) : BackgroundService
{
    private readonly string _workerId = $"{Environment.MachineName}-{Guid.NewGuid():N}" is var id && id.Length > 100 ? id[..100] : id;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var processed = await RunOnceAsync(scopes, _workerId, stoppingToken);
                if (processed > 0) logger.LogInformation("Processed {Count} extraction job(s)", processed);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Job worker loop failed; retrying after the poll interval");
            }
            await Task.Delay(options.PollInterval, stoppingToken);
        }
    }

    public static async Task<int> RunOnceAsync(IServiceScopeFactory scopes, string workerId, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<ScopedCompanyAccess>().Set(FixedCompanyAccess.System);
        return await scope.ServiceProvider.GetRequiredService<DocumentProcessor>().RunPendingAsync(workerId, cancellationToken: cancellationToken);
    }
}
