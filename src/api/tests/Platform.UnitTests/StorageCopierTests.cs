using System.Security.Cryptography;
using Platform.Modules.Files.Application;

namespace Platform.UnitTests;

public class StorageCopierTests
{
    private sealed class MemoryStorage : IFileStorage
    {
        public Dictionary<string, byte[]> Files { get; } = new();
        public Func<string, byte[], byte[]>? Corrupt { get; set; }
        public HashSet<string> FailSave { get; } = [];
        public int Deletes { get; private set; }

        public Task SaveAsync(string key, Stream content, CancellationToken ct)
        {
            if (FailSave.Contains(key)) throw new IOException("boom");
            if (Files.ContainsKey(key)) throw new IOException("exists");
            var ms = new MemoryStream();
            content.CopyTo(ms);
            var bytes = ms.ToArray();
            Files[key] = Corrupt?.Invoke(key, bytes) ?? bytes;
            return Task.CompletedTask;
        }

        public Task<Stream> OpenReadAsync(string key, CancellationToken ct)
            => Files.TryGetValue(key, out var b) ? Task.FromResult<Stream>(new MemoryStream(b)) : throw new FileNotFoundException(key);

        public Task DeleteAsync(string key, CancellationToken ct) { Deletes++; Files.Remove(key); return Task.CompletedTask; }
        public Task<bool> ExistsAsync(string key, CancellationToken ct) => Task.FromResult(Files.ContainsKey(key));
    }

    private static StorageCopyItem Item(string key, byte[] bytes, bool withHash = true)
        => new(key, bytes.Length, withHash ? SHA256.HashData(bytes) : null);

    [Fact]
    public async Task Copies_missing_skips_existing_and_counts_missing_locally()
    {
        byte[] a = [1, 2, 3], b = [4, 5], c = [6];
        var src = new MemoryStorage { Files = { ["a"] = a, ["b"] = b } };
        var dst = new MemoryStorage { Files = { ["b"] = b } };
        var log = new List<string>();
        var r = await new StorageCopier(src, dst).RunAsync([Item("a", a), Item("b", b), Item("c", c)], dryRun: false, log.Add, default);

        Assert.Equal((3, 1, 1, 1, 0), (r.Total, r.AlreadyThere, r.Copied, r.MissingLocally, r.Failed));
        Assert.True(r.Succeeded);
        Assert.Equal(a, dst.Files["a"]);
        Assert.False(dst.Files.ContainsKey("c"));
        Assert.Equal(2, src.Files.Count);   // the source is never touched
        Assert.Contains(log, l => l.Contains("MISSING") && l.Contains('c'));
    }

    [Fact]
    public async Task Dry_run_reports_and_writes_nothing()
    {
        byte[] a = [1, 2, 3];
        var src = new MemoryStorage { Files = { ["a"] = a } };
        var dst = new MemoryStorage();
        var r = await new StorageCopier(src, dst).RunAsync([Item("a", a)], dryRun: true, null, default);
        Assert.Equal(1, r.Copied);
        Assert.Empty(dst.Files);
    }

    [Fact]
    public async Task A_second_run_copies_nothing_new()
    {
        byte[] a = [1, 2, 3];
        var src = new MemoryStorage { Files = { ["a"] = a } };
        var dst = new MemoryStorage();
        var copier = new StorageCopier(src, dst);
        await copier.RunAsync([Item("a", a)], false, null, default);
        var again = await copier.RunAsync([Item("a", a)], false, null, default);
        Assert.Equal((1, 0, 0), (again.AlreadyThere, again.Copied, again.Failed));
    }

    [Fact]
    public async Task Size_mismatch_fails_and_removes_the_new_object()
    {
        byte[] a = [1, 2, 3];
        var src = new MemoryStorage { Files = { ["a"] = a } };
        var dst = new MemoryStorage();
        var r = await new StorageCopier(src, dst).RunAsync([new StorageCopyItem("a", 99, null)], false, null, default);
        Assert.Equal(1, r.Failed);
        Assert.False(r.Succeeded);
        Assert.Equal(["a"], r.FailedKeys);
        Assert.Empty(dst.Files);
        Assert.Single(src.Files);
    }

    [Fact]
    public async Task Hash_mismatch_fails_when_the_target_bytes_differ()
    {
        byte[] a = [1, 2, 3];
        var src = new MemoryStorage { Files = { ["a"] = a } };
        var dst = new MemoryStorage { Corrupt = (_, bytes) => [bytes[0], bytes[1], 9] };   // same size, other content
        var r = await new StorageCopier(src, dst).RunAsync([Item("a", a)], false, null, default);
        Assert.Equal(1, r.Failed);
        Assert.Empty(dst.Files);
    }

    [Fact]
    public async Task Without_a_stored_hash_only_the_size_is_checked()
    {
        byte[] a = [1, 2, 3];
        var src = new MemoryStorage { Files = { ["a"] = a } };
        var dst = new MemoryStorage { Corrupt = (_, bytes) => [bytes[0], bytes[1], 9] };
        var r = await new StorageCopier(src, dst).RunAsync([Item("a", a, withHash: false)], false, null, default);
        Assert.Equal(1, r.Copied);
    }

    [Fact]
    public async Task One_failure_does_not_stop_the_rest_and_duplicates_count_once()
    {
        byte[] a = [1], b = [2];
        var src = new MemoryStorage { Files = { ["a"] = a, ["b"] = b } };
        var dst = new MemoryStorage { FailSave = { "a" } };
        var r = await new StorageCopier(src, dst).RunAsync([Item("a", a), Item("b", b), Item("b", b)], false, null, default);
        Assert.Equal((2, 1, 1), (r.Total, r.Copied, r.Failed));
        Assert.Equal(b, dst.Files["b"]);
    }
}
