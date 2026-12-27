using Amazon.S3;
using Npgsql;
using Platform.Modules.Files.Application;

/// <summary>
/// <c>storage-copy [--dry-run] [--create-bucket]</c>: copies the bytes of every <c>files.storage_key</c> from the local uploads folder to the
/// S3 bucket. Settings (same names as the API; environment variables like <c>Storage__S3__Bucket</c> win over user-secrets):
/// <c>Storage:LocalRootPath</c>, <c>Storage:S3:*</c>. The database is only read (the app role's SELECT). Local files are never deleted.
/// Exit codes: 0 all good, 1 at least one copy failed or the setup is wrong, 2 bad arguments.
/// </summary>
internal static class StorageCopyCommand
{
    public static async Task<int> RunAsync(string[] args, Func<string, string?> setting, string connectionString)
    {
        var dryRun = args.Contains("--dry-run");
        var createBucket = args.Contains("--create-bucket");
        foreach (var a in args.Skip(1))
        {
            if (a is not ("--dry-run" or "--create-bucket"))
            {
                Console.Error.WriteLine("Usage: storage-copy [--dry-run] [--create-bucket]");
                return 2;
            }
        }

        var s3 = new S3StorageOptions
        {
            ServiceUrl = setting("Storage:S3:ServiceUrl"),
            Region = setting("Storage:S3:Region") is { Length: > 0 } r ? r : "us-east-1",
            Bucket = setting("Storage:S3:Bucket"),
            AccessKey = setting("Storage:S3:AccessKey"),
            SecretKey = setting("Storage:S3:SecretKey"),
            ForcePathStyle = bool.TryParse(setting("Storage:S3:ForcePathStyle"), out var fps) ? fps : null,
            KeyPrefix = setting("Storage:S3:KeyPrefix"),
            ServerSideEncryption = setting("Storage:S3:ServerSideEncryption") is { Length: > 0 } sse ? sse : "AES256",
        };
        var problems = s3.Validate();
        if (problems.Count > 0)
        {
            Console.Error.WriteLine("S3 settings invalid: " + string.Join("; ", problems));
            return 1;
        }

        var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") is { Length: > 0 } e ? e : "Development";
        var localRoot = setting("Storage:LocalRootPath") is { Length: > 0 } p
            ? p
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Platform", "uploads", environment);
        if (!Directory.Exists(localRoot))
        {
            Console.Error.WriteLine("The local uploads folder does not exist (Storage:LocalRootPath): " + localRoot);
            return 1;
        }

        using var client = s3.CreateClient();
        if (createBucket && !dryRun)
        {
            try
            {
                await client.PutBucketAsync(s3.Bucket);
                Console.WriteLine("Bucket created: " + s3.Bucket);
            }
            catch (AmazonS3Exception ex) when (ex.ErrorCode is "BucketAlreadyOwnedByYou" or "BucketAlreadyExists")
            {
                Console.WriteLine("Bucket already exists: " + s3.Bucket);
            }
        }

        var items = new List<StorageCopyItem>();
        await using (var connection = new NpgsqlConnection(connectionString))
        {
            await connection.OpenAsync();
            await using var cmd = new NpgsqlCommand("select storage_key, size_bytes, sha256, scan_status, storage_deleted_at is not null, delete_requested_at is not null from app.files order by storage_key", connection);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                items.Add(new StorageCopyItem(reader.GetString(0), reader.GetInt64(1), reader.IsDBNull(2) ? null : (byte[])reader.GetValue(2),
                    StorageCopyItem.DescribeRow(reader.GetString(3), reader.GetBoolean(4), reader.GetBoolean(5))));
            }
        }

        Console.WriteLine($"{(dryRun ? "DRY RUN" : "COPY")}: {items.Count} file rows, source {localRoot}, bucket {s3.Bucket}" + (string.IsNullOrWhiteSpace(s3.KeyPrefix) ? "" : $", prefix {s3.KeyPrefix}"));
        var copier = new StorageCopier(new LocalDiskFileStorage(localRoot), new S3FileStorage(client, s3));
        var report = await copier.RunAsync(items, dryRun, Console.WriteLine, CancellationToken.None);
        Console.WriteLine($"total {report.Total} | already there {report.AlreadyThere} | {(dryRun ? "would copy" : "copied")} {report.Copied} | missing locally {report.MissingLocally} | failed {report.Failed}");
        return report.Succeeded ? 0 : 1;
    }
}
