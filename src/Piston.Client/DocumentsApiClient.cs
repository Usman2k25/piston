using Piston.Contracts.Documents;

namespace Piston.Client;

/// <summary>Typed client for /api/documents (upload, signed download link, delete).</summary>
public sealed class DocumentsApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<DocumentResponse> UploadAsync(
        Guid vehicleId,
        FileUpload file,
        DocumentType type,
        LinkedRecordType? linkedType = null,
        Guid? linkedRecordId = null,
        CancellationToken ct = default) =>
        SendFileAsync<DocumentResponse>(HttpMethod.Post, "api/documents", file, new Dictionary<string, string?>
        {
            ["vehicleId"] = vehicleId.ToString(),
            ["documentType"] = type.ToString(),
            ["linkedRecordType"] = linkedType?.ToString(),
            ["linkedRecordId"] = linkedRecordId?.ToString(),
        }, ct);

    public Task<DocumentDownloadResponse> GetDownloadAsync(Guid documentId, CancellationToken ct = default) =>
        GetAsync<DocumentDownloadResponse>($"api/documents/{documentId}/download", ct);

    public Task DeleteAsync(Guid documentId, CancellationToken ct = default) => DeleteAsync($"api/documents/{documentId}", ct);
}
