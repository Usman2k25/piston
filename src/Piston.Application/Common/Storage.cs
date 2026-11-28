namespace Piston.Application.Common;

/// <summary>
/// Where file bytes live (Supabase Storage in production, memory in tests). Keys are paths such as
/// "{ownerId}/{vehicleId}/{documentId}.pdf" and are never shown to users. Files are private: the
/// only way to read one is a short-lived signed URL.
/// </summary>
public interface IFileStorage
{
    Task UploadAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default);

    /// <summary>The file's bytes, for server-side processing (the invoice reader). Throws <see cref="FileStorageUnavailableException"/>.</summary>
    Task<byte[]> DownloadAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>A URL that works without signing in, for <paramref name="lifetime"/> only.</summary>
    Task<string> GetSignedUrlAsync(string key, TimeSpan lifetime, CancellationToken cancellationToken = default);

    /// <summary>Signs many keys in one call. Keys that could not be signed are left out (the UI shows a placeholder).</summary>
    Task<IReadOnlyDictionary<string, string>> GetSignedUrlsAsync(IReadOnlyCollection<string> keys, TimeSpan lifetime, CancellationToken cancellationToken = default);

    /// <summary>Best-effort clean-up: failures are logged, never thrown (the database change already happened).</summary>
    Task DeleteAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default);
}

/// <summary>File storage could not be reached or refused the call. The API answers 503 instead of a bare 500.</summary>
public sealed class FileStorageUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>File types the app accepts, and the extension each one is stored under.</summary>
public static class FileTypes
{
    public static readonly IReadOnlyDictionary<string, string> Images = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp",
        ["image/heic"] = ".heic",
    };

    public static readonly IReadOnlyDictionary<string, string> Documents = new Dictionary<string, string>(Images, StringComparer.OrdinalIgnoreCase)
    {
        ["application/pdf"] = ".pdf",
    };
}
