using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Piston.Application.Common;
using Piston.Infrastructure.Options;

namespace Piston.Infrastructure.Storage;

/// <summary>
/// <see cref="IFileStorage"/> on Supabase Storage's REST API, using the server-only secret key.
/// The bucket is private: files are read only through signed URLs that expire.
/// Endpoints (relative to {Supabase:Url}/storage/v1/):
///   POST   object/{bucket}/{key}       upload
///   POST   object/sign/{bucket}/{key}  sign one   → { signedURL }
///   POST   object/sign/{bucket}        sign many  → [{ path, signedURL, error }]
///   DELETE object/{bucket}             delete     { prefixes: [...] }
/// </summary>
public sealed class SupabaseFileStorage : IFileStorage
{
    private readonly HttpClient _http;
    private readonly SupabaseOptions _options;
    private readonly ILogger<SupabaseFileStorage> _logger;

    public SupabaseFileStorage(HttpClient http, IOptions<SupabaseOptions> options, ILogger<SupabaseFileStorage> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;

        if (IsConfigured)
        {
            _http.BaseAddress = new Uri(_options.Url.TrimEnd('/') + "/storage/v1/");
            _http.DefaultRequestHeaders.Add("apikey", _options.ServiceKey);

            // Legacy service_role keys are JWTs and also go in Authorization; new sb_secret_ keys only in apikey.
            if (!_options.ServiceKey.StartsWith("sb_", StringComparison.Ordinal))
            {
                _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _options.ServiceKey);
            }
        }
    }

    private bool IsConfigured => !string.IsNullOrWhiteSpace(_options.Url) && !string.IsNullOrWhiteSpace(_options.ServiceKey);

    private string Bucket => _options.StorageBucket;

    public async Task UploadAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        EnsureConfigured();
        using var body = new StreamContent(content);
        body.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"object/{Bucket}/{EscapeKey(key)}") { Content = body };
        request.Headers.Add("x-upsert", "false");

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken);
            await EnsureSuccessAsync(response, "upload", cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Upload of {Key} failed", key);
            throw new FileStorageUnavailableException("File storage is unavailable right now. Try again later.", ex);
        }
    }

    public async Task<byte[]> DownloadAsync(string key, CancellationToken cancellationToken = default)
    {
        EnsureConfigured();
        try
        {
            using var response = await _http.GetAsync($"object/authenticated/{Bucket}/{EscapeKey(key)}", cancellationToken);
            await EnsureSuccessAsync(response, "download", cancellationToken);
            return await response.Content.ReadAsByteArrayAsync(cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Download of {Key} failed", key);
            throw new FileStorageUnavailableException("File storage is unavailable right now. Try again later.", ex);
        }
    }

    public async Task<string> GetSignedUrlAsync(string key, TimeSpan lifetime, CancellationToken cancellationToken = default)
    {
        EnsureConfigured();
        try
        {
            using var response = await _http.PostAsJsonAsync(
                $"object/sign/{Bucket}/{EscapeKey(key)}", new { expiresIn = (int)lifetime.TotalSeconds }, cancellationToken);
            await EnsureSuccessAsync(response, "sign", cancellationToken);

            var signed = await response.Content.ReadFromJsonAsync<SignedUrl>(cancellationToken);
            return ToAbsolute(signed?.SignedUrlPath ?? throw new HttpRequestException("Supabase returned no signed URL."));
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Signing {Key} failed", key);
            throw new FileStorageUnavailableException("The file cannot be opened right now. Try again later.", ex);
        }
    }

    public async Task<IReadOnlyDictionary<string, string>> GetSignedUrlsAsync(
        IReadOnlyCollection<string> keys, TimeSpan lifetime, CancellationToken cancellationToken = default)
    {
        if (keys.Count == 0 || !IsConfigured)
        {
            return new Dictionary<string, string>();
        }

        try
        {
            using var response = await _http.PostAsJsonAsync(
                $"object/sign/{Bucket}", new { expiresIn = (int)lifetime.TotalSeconds, paths = keys }, cancellationToken);
            await EnsureSuccessAsync(response, "sign", cancellationToken);
            var signed = await response.Content.ReadFromJsonAsync<List<SignedUrl>>(cancellationToken) ?? [];
            return signed
                .Where(s => s is { Path: not null, SignedUrlPath: not null, Error: null })
                .ToDictionary(s => s.Path!, s => ToAbsolute(s.SignedUrlPath!));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            // Photos are decoration: a storage hiccup must not break the vehicle list.
            _logger.LogWarning(ex, "Could not sign {Count} storage keys", keys.Count);
            return new Dictionary<string, string>();
        }
    }

    public async Task DeleteAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default)
    {
        if (keys.Count == 0 || !IsConfigured)
        {
            return;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, $"object/{Bucket}")
            {
                Content = JsonContent.Create(new { prefixes = keys }),
            };
            using var response = await _http.SendAsync(request, cancellationToken);
            await EnsureSuccessAsync(response, "delete", cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Could not delete {Count} storage objects; they are orphaned", keys.Count);
        }
    }

    private static string EscapeKey(string key) => string.Join('/', key.Split('/').Select(Uri.EscapeDataString));

    /// <summary>Supabase answers "/object/sign/..." relative to /storage/v1.</summary>
    private string ToAbsolute(string signedPath) =>
        _options.Url.TrimEnd('/') + "/storage/v1" + (signedPath.StartsWith('/') ? signedPath : "/" + signedPath);

    private void EnsureConfigured()
    {
        if (!IsConfigured)
        {
            throw new FileStorageUnavailableException("File storage is not configured (Supabase:Url and Supabase:ServiceKey).");
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, string action, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"Supabase Storage {action} failed ({(int)response.StatusCode}): {body}", null, response.StatusCode);
        }
    }

    private sealed record SignedUrl(
        [property: JsonPropertyName("path")] string? Path,
        [property: JsonPropertyName("signedURL")] string? SignedUrlPath,
        [property: JsonPropertyName("error")] string? Error);
}
