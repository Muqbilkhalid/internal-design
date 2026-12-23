using System.Text.Json;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Workflow.Application;

/// <summary>Table <c>outbox_messages</c> (architecture §7): an event written with the business change, handled after the commit.</summary>
public sealed class OutboxMessage
{
    public Guid Id { get; set; }

    /// <summary>N-01..N-22.</summary>
    public string EventCode { get; set; } = string.Empty;

    public string AggregateType { get; set; } = string.Empty;

    public Guid AggregateId { get; set; }

    /// <summary>jsonb: ids and codes only.</summary>
    public string Payload { get; set; } = "{}";

    public string? CorrelationId { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    /// <summary>PENDING, PROCESSING, PROCESSED, FAILED, DEAD.</summary>
    public string Status { get; set; } = "PENDING";

    public short Attempts { get; set; }

    public DateTimeOffset NextAttemptAt { get; set; }

    public DateTimeOffset? ProcessedAt { get; set; }

    public string? LastError { get; set; }
}

/// <summary>Adds outbox rows to the current unit of work; the caller's <c>SaveChangesAsync</c> writes them with the change.</summary>
public sealed class OutboxDomainEvents(AppDbContext db, TimeProvider clock) : IDomainEvents
{
    public void Raise(string eventCode, string aggregateType, Guid aggregateId, IReadOnlyDictionary<string, string?> payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var now = clock.GetUtcNow();
        db.Set<OutboxMessage>().Add(new OutboxMessage
        {
            Id = Guid.CreateVersion7(),
            EventCode = eventCode,
            AggregateType = aggregateType,
            AggregateId = aggregateId,
            Payload = JsonSerializer.Serialize(payload.Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value)),
            OccurredAt = now,
            NextAttemptAt = now,
        });
    }
}

/// <summary>Which N-events a status transition raises (SRS §7). Project submission (N-01) and the extra-revision grant (N-14) are raised by their own services.</summary>
public static class TransitionEvents
{
    public static IReadOnlyList<string> For(string transitionCode, bool revisionLimitReached) => transitionCode switch
    {
        "T-03" => ["N-02"],
        "T-04" => ["N-03"],
        "T-05" => ["N-04"],
        "T-06" => ["N-05"],
        "T-07" => ["N-08"],
        "T-08" => ["N-06"],
        "T-09" or "T-10" => ["N-07"],
        "T-11" => ["N-09"],
        "T-12" => ["N-10"],
        "T-13" or "T-15" => ["N-11"],
        "T-14" => revisionLimitReached ? ["N-12", "N-13"] : ["N-12"],
        "T-16" => ["N-15"],
        "T-17" or "T-18" => ["N-16"],
        "T-19" or "T-20" => ["N-17"],
        "T-21" => ["N-02", "N-18"],
        _ => [],
    };
}
