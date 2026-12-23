using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Platform.Modules.Projects.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Projects.Application;

/// <summary>The answer of an idempotent operation: the HTTP status to send, the body, and whether it is a replay of a stored answer.</summary>
public sealed record IdempotentOutcome<T>(int Status, T Value, bool Replayed);

/// <summary>
/// <c>Idempotency-Key</c> support (architecture 11.5.1): the answer of a successful POST is stored for 24 h per user and
/// operation key. A replay with the same body returns the stored answer; the same key with another body is 422
/// <c>idempotency_key_reused</c>. Failures are not stored, so a corrected request can use the same key.
/// </summary>
public sealed class IdempotencyService(AppDbContext db, TimeProvider clock)
{
    public const int MaxKeyLength = 100;
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Runs <paramref name="run"/> unless the key was already used. <paramref name="request"/> (everything that identifies the
    /// request: route ids and body) is hashed to detect a key reused for something else.
    /// </summary>
    public async Task<Result<IdempotentOutcome<T>>> RunAsync<T>(
        Guid userId, string? key, string operation, object? request, int successStatus, Func<Task<Result<T>>> run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (string.IsNullOrWhiteSpace(key))
        {
            var plain = await run();
            return plain.IsSuccess ? Result.Success(new IdempotentOutcome<T>(successStatus, plain.Value, false)) : Result.Failure<IdempotentOutcome<T>>(plain.Error);
        }

        key = key.Trim();
        if (key.Length > MaxKeyLength)
        {
            return Result.Failure<IdempotentOutcome<T>>(ProjectErrors.Invalid(new Dictionary<string, string[]> { ["Idempotency-Key"] = [$"max_{MaxKeyLength}"] }));
        }

        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { operation, request }, Json));
        var now = clock.GetUtcNow();
        var stored = await db.Set<IdempotencyRecord>().AsNoTracking().FirstOrDefaultAsync(r => r.UserId == userId && r.IdempotencyKey == key, ct);
        if (stored is not null && now - stored.CreatedAt < Lifetime)
        {
            if (stored.Operation != operation || !stored.RequestHash.AsSpan().SequenceEqual(hash))
            {
                return Result.Failure<IdempotentOutcome<T>>(ProjectErrors.IdempotencyKeyReused);
            }

            var replay = JsonSerializer.Deserialize<T>(stored.ResponseBody ?? "null", Json)!;
            return Result.Success(new IdempotentOutcome<T>(stored.ResponseStatus, replay, true));
        }

        var result = await run();
        if (result.IsFailure)
        {
            return Result.Failure<IdempotentOutcome<T>>(result.Error);
        }

        if (stored is not null)
        {
            await db.Set<IdempotencyRecord>().Where(r => r.UserId == userId && r.IdempotencyKey == key).ExecuteDeleteAsync(ct);   // expired
        }

        db.Set<IdempotencyRecord>().Add(new IdempotencyRecord
        {
            UserId = userId,
            IdempotencyKey = key,
            Operation = operation,
            RequestHash = hash,
            ResponseStatus = successStatus,
            ResponseBody = JsonSerializer.Serialize(result.Value, Json),
            CreatedAt = now,
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // a concurrent request with the same key stored its answer first: ours is still correct, keep theirs
        }

        return Result.Success(new IdempotentOutcome<T>(successStatus, result.Value, false));
    }
}
