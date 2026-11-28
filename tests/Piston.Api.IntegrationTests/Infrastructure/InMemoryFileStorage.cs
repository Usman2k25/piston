using System.Collections.Concurrent;
using Piston.Application.Common;

namespace Piston.Api.IntegrationTests.Infrastructure;

/// <summary>Stands in for Supabase Storage in tests, so no test file ever reaches the real bucket.</summary>
public sealed class InMemoryFileStorage : IFileStorage
{
    public ConcurrentDictionary<string, (byte[] Bytes, string ContentType)> Files { get; } = new();

    public async Task UploadAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        Files[key] = (buffer.ToArray(), contentType);
    }

    public Task<byte[]> DownloadAsync(string key, CancellationToken cancellationToken = default) =>
        Files.TryGetValue(key, out var file) ? Task.FromResult(file.Bytes) : throw new FileStorageUnavailableException($"No file {key}.");

    public Task<string> GetSignedUrlAsync(string key, TimeSpan lifetime, CancellationToken cancellationToken = default) =>
        Task.FromResult($"https://storage.test/{key}?expires={(int)lifetime.TotalSeconds}");

    public Task<IReadOnlyDictionary<string, string>> GetSignedUrlsAsync(IReadOnlyCollection<string> keys, TimeSpan lifetime, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(keys.Where(Files.ContainsKey).ToDictionary(k => k, k => $"https://storage.test/{k}"));

    public Task DeleteAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default)
    {
        foreach (var key in keys)
        {
            Files.TryRemove(key, out _);
        }

        return Task.CompletedTask;
    }
}
