using Ears.Domain.Processing;
using Ears.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Ears.Infrastructure.Jobs;

public sealed class JobOptions
{
    public int MaxAttempts { get; set; } = 3;
    /// <summary>Delay before the first retry; doubles on each further attempt.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromMinutes(1);
    /// <summary>How long a claimed job stays locked. A worker that dies releases it when this expires.</summary>
    public TimeSpan LockDuration { get; set; } = TimeSpan.FromMinutes(10);
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);
    /// <summary>Set false to run only the API (e.g. when a separate worker instance processes the queue).</summary>
    public bool RunWorker { get; set; } = true;
}

/// <summary>SQL table job queue. Claims are protected by an optimistic concurrency stamp, so several workers can run.</summary>
public sealed class JobQueue(EarsDbContext db, TimeProvider clock, JobOptions options)
{
    public async Task<ProcessingJob?> ClaimAsync(string workerId, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var candidates = await db.Jobs
            .Where(j => (j.Status == JobStatus.Pending && j.AvailableAt <= now) || (j.Status == JobStatus.Running && j.LockedUntil < now))
            .OrderBy(j => j.AvailableAt)
            .Take(5)
            .ToListAsync(cancellationToken);

        foreach (var job in candidates)
        {
            job.Status = JobStatus.Running;
            job.LockedBy = workerId;
            job.LockedUntil = now + options.LockDuration;
            job.Attempts++;
            job.ConcurrencyStamp = Guid.NewGuid();
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return job;
            }
            catch (DbUpdateConcurrencyException)
            {
                db.Entry(job).State = EntityState.Detached; // another worker claimed it first
            }
        }
        return null;
    }

    public async Task CompleteAsync(ProcessingJob job, CancellationToken cancellationToken = default)
    {
        job.Status = JobStatus.Succeeded;
        job.CompletedAt = clock.GetUtcNow();
        job.LockedUntil = null;
        job.LastError = null;
        job.ConcurrencyStamp = Guid.NewGuid();
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <returns>True when the job will be retried; false when it has failed for good.</returns>
    public async Task<bool> FailAsync(ProcessingJob job, string error, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var retry = job.Attempts < options.MaxAttempts;
        job.Status = retry ? JobStatus.Pending : JobStatus.Failed;
        job.AvailableAt = retry ? now + options.RetryDelay * Math.Pow(2, job.Attempts - 1) : job.AvailableAt;
        job.CompletedAt = retry ? null : now;
        job.LockedUntil = null;
        job.LastError = error.Length > 2000 ? error[..2000] : error;
        job.ConcurrencyStamp = Guid.NewGuid();
        await db.SaveChangesAsync(cancellationToken);
        return retry;
    }
}
