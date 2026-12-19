namespace Ears.Domain.Processing;

public enum JobStatus { Pending, Running, Succeeded, Failed }

/// <summary>
/// One extraction job in the SQL job queue (architecture decision: a table-based queue, no extra service).
/// A worker claims a job by setting Running + LockedUntil; a job whose lock expired is picked up again.
/// Failed attempts are retried with a growing delay, then the job is marked Failed for a person to look at.
/// </summary>
public sealed class ProcessingJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DocumentId { get; set; }
    public JobStatus Status { get; set; } = JobStatus.Pending;
    public int Attempts { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset AvailableAt { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public string? LockedBy { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? LastError { get; set; }
    /// <summary>Changed on every claim; two workers claiming the same job cannot both save.</summary>
    public Guid ConcurrencyStamp { get; set; } = Guid.NewGuid();
}
