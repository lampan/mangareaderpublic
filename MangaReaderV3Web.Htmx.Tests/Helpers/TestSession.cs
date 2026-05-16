using System.Text;
using System.Diagnostics.CodeAnalysis;

namespace MangaReaderV3Web.Htmx.Tests.Helpers;

public class TestSession : Microsoft.AspNetCore.Http.ISession
{
    private readonly Dictionary<string, byte[]> _store = new();

    public bool IsAvailable => true;
    public string Id => "test-session-id";
    public IEnumerable<string> Keys => _store.Keys;

    public void Clear() => _store.Clear();
    public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public void Remove(string key) => _store.Remove(key);
    public void Set(string key, byte[] value) => _store[key] = value;
    public bool TryGetValue(string key, [MaybeNullWhen(false)] out byte[] value) => _store.TryGetValue(key, out value);

    public void SetString(string key, string value) =>
        Set(key, Encoding.UTF8.GetBytes(value));

    public string? GetString(string key) =>
        TryGetValue(key, out var bytes) && bytes is not null ? Encoding.UTF8.GetString(bytes) : null;
}
