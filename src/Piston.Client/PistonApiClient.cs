using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Piston.Client;

/// <summary>
/// Base class for every typed API client. Holds the shared JSON options and turns
/// non-success responses (RFC 7807 ProblemDetails from the API) into <see cref="ApiException"/>.
/// </summary>
public abstract class PistonApiClient(HttpClient http)
{
    protected static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }, // enums travel as names, same as the API
    };

    protected HttpClient Http { get; } = http;

    protected async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken = default)
    {
        using var response = await Http.GetAsync(path, cancellationToken);
        return await ReadAsync<T>(response, cancellationToken);
    }

    /// <summary>GET that may legitimately answer 204 No Content (e.g. "not set yet"): null then.</summary>
    protected async Task<T?> GetOrNullAsync<T>(string path, CancellationToken cancellationToken = default)
        where T : class
    {
        using var response = await Http.GetAsync(path, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            return null;
        }

        return await ReadAsync<T>(response, cancellationToken);
    }

    protected async Task<TResponse> PostAsync<TRequest, TResponse>(string path, TRequest body, CancellationToken cancellationToken = default)
    {
        using var response = await Http.PostAsJsonAsync(path, body, JsonOptions, cancellationToken);
        return await ReadAsync<TResponse>(response, cancellationToken);
    }

    /// <summary>POST whose success response has no body (204).</summary>
    protected async Task PostAsync<TRequest>(string path, TRequest body, CancellationToken cancellationToken = default)
    {
        using var response = await Http.PostAsJsonAsync(path, body, JsonOptions, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    protected async Task<TResponse> PutAsync<TRequest, TResponse>(string path, TRequest body, CancellationToken cancellationToken = default)
    {
        using var response = await Http.PutAsJsonAsync(path, body, JsonOptions, cancellationToken);
        return await ReadAsync<TResponse>(response, cancellationToken);
    }

    /// <summary>PUT whose success response has no body (204).</summary>
    protected async Task PutAsync<TRequest>(string path, TRequest body, CancellationToken cancellationToken = default)
    {
        using var response = await Http.PutAsJsonAsync(path, body, JsonOptions, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    /// <summary>Multipart upload (POST or PUT) of one file plus form fields.</summary>
    protected async Task<TResponse> SendFileAsync<TResponse>(
        HttpMethod method,
        string path,
        FileUpload file,
        IReadOnlyDictionary<string, string?>? fields = null,
        CancellationToken cancellationToken = default)
    {
        using var form = new MultipartFormDataContent();
        var content = new StreamContent(file.Content);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(file.ContentType);
        form.Add(content, "file", file.FileName);
        foreach (var (name, value) in fields ?? new Dictionary<string, string?>())
        {
            if (value is not null)
            {
                form.Add(new StringContent(value), name);
            }
        }

        using var request = new HttpRequestMessage(method, path) { Content = form };
        using var response = await Http.SendAsync(request, cancellationToken);
        return await ReadAsync<TResponse>(response, cancellationToken);
    }

    protected async Task DeleteAsync(string path, CancellationToken cancellationToken = default)
    {
        using var response = await Http.DeleteAsync(path, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await EnsureSuccessAsync(response, cancellationToken);
        var value = await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
        return value ?? throw new ApiException(response.StatusCode, "The API returned an empty response.");
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        ProblemResponse? problem = null;
        try
        {
            problem = await response.Content.ReadFromJsonAsync<ProblemResponse>(JsonOptions, cancellationToken);
        }
        catch (JsonException)
        {
            // Body was not ProblemDetails JSON; fall back to the status code text below.
        }
        catch (NotSupportedException)
        {
            // Body had a non-JSON content type.
        }

        throw new ApiException(
            response.StatusCode,
            problem?.Title ?? response.ReasonPhrase ?? "Request failed.",
            problem?.Errors);
    }

    /// <summary>Subset of RFC 7807 ProblemDetails the clients care about.</summary>
    private sealed record ProblemResponse(string? Title, int? Status, Dictionary<string, string[]>? Errors);
}

/// <summary>A file to upload. The caller owns (and disposes) <see cref="Content"/>.</summary>
public sealed record FileUpload(string FileName, string ContentType, Stream Content);

/// <summary>A failed API call, carrying the HTTP status and any field validation errors.</summary>
public sealed class ApiException(HttpStatusCode statusCode, string message, IReadOnlyDictionary<string, string[]>? errors = null)
    : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;

    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors ?? new Dictionary<string, string[]>();
}
