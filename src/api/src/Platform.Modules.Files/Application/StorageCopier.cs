using System.Security.Cryptography;

namespace Platform.Modules.Files.Application;

/// <summary>One stored file as the <c>files</c> table knows it (size and, when stored, SHA-256).</summary>
public sealed record StorageCopyItem(string Key, long SizeBytes, byte[]? Sha256, string? Reason = null)
{
    /// <summary>Why a row may have no bytes: scan status (INFECTED, REJECTED...), storage deleted, delete requested. Only used for the report.</summary>
    public static string DescribeRow(string scanStatus, bool storageDeleted, bool deleteRequested)
    {
        var parts = new List<string> { "scan " + scanStatus };
        if (storageDeleted) parts.Add("storage deleted");
        if (deleteRequested) parts.Add("delete requested");
        return string.Join(", ", parts);
    }
}

/// <summary>Counts of one copy run. In a dry run <see cref="Copied"/> counts the files that WOULD be copied.</summary>
public sealed record StorageCopyReport(int Total, int AlreadyThere, int Copied, int MissingLocally, int Failed, IReadOnlyList<string> FailedKeys)
{
    public bool Succeeded => Failed == 0;
}

/// <summary>
/// One-off copy of file bytes from one <see cref="IFileStorage"/> (the local disk) to another (the bucket). A key that already exists in
/// the target is skipped; a copied object is read back and checked (size, and SHA-256 when the table stores one). Nothing is ever deleted
/// from the source, and a failed copy removes only the half-written object it just created.
/// </summary>
public sealed class StorageCopier(IFileStorage source, IFileStorage target)
{
    public async Task<StorageCopyReport> RunAsync(IEnumerable<StorageCopyItem> items, bool dryRun, Action<string>? log, CancellationToken ct)
    {
        int total = 0, there = 0, copied = 0, missing = 0;
        var failed = new List<string>();
        foreach (var item in items.DistinctBy(i => i.Key, StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            total++;
            try
            {
                if (await target.ExistsAsync(item.Key, ct))
                {
                    there++;
                    continue;
                }

                if (!await source.ExistsAsync(item.Key, ct))
                {
                    missing++;
                    log?.Invoke($"MISSING locally: {item.Key}" + (string.IsNullOrWhiteSpace(item.Reason) ? "" : $" ({item.Reason})"));
                    continue;
                }

                if (dryRun)
                {
                    copied++;
                    log?.Invoke($"would copy: {item.Key}");
                    continue;
                }

                await CopyOneAsync(item, ct);
                copied++;
                log?.Invoke($"copied: {item.Key}");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed.Add(item.Key);
                log?.Invoke($"FAILED: {item.Key} ({ex.GetType().Name}: {ex.Message})");
            }
        }

        return new StorageCopyReport(total, there, copied, missing, failed.Count, failed);
    }

    private async Task CopyOneAsync(StorageCopyItem item, CancellationToken ct)
    {
        await using (var from = await source.OpenReadAsync(item.Key, ct))
        {
            await target.SaveAsync(item.Key, from, ct);
        }

        try
        {
            if (!await target.ExistsAsync(item.Key, ct))
            {
                throw new IOException("The object is not in the target after the copy.");
            }

            await using var back = await target.OpenReadAsync(item.Key, ct);
            using var hash = SHA256.Create();
            var buffer = new byte[81920];
            long size = 0;
            int read;
            while ((read = await back.ReadAsync(buffer, ct)) > 0)
            {
                hash.TransformBlock(buffer, 0, read, null, 0);
                size += read;
            }

            hash.TransformFinalBlock([], 0, 0);
            if (size != item.SizeBytes)
            {
                throw new IOException($"Size mismatch after the copy (table {item.SizeBytes}, target {size}).");
            }

            if (item.Sha256 is { Length: > 0 } expected && !CryptographicOperations.FixedTimeEquals(expected, hash.Hash!))
            {
                throw new IOException("SHA-256 mismatch after the copy.");
            }
        }
        catch
        {
            await target.DeleteAsync(item.Key, CancellationToken.None);   // only the object this run just wrote
            throw;
        }
    }
}
