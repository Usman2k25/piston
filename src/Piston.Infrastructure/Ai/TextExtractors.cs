using System.Text;
using Piston.Application.Ai;
using Piston.Application.Common;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Piston.Infrastructure.Ai;

/// <summary>Text of a PDF, page by page, with PdfPig (works for PDFs that contain text, not for scans).</summary>
public sealed class PdfTextExtractor : IDocumentTextExtractor
{
    public bool CanRead(string contentType) => contentType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase);

    public Task<IReadOnlyList<string>> ExtractAsync(byte[] content, string contentType, CancellationToken cancellationToken = default)
    {
        try
        {
            using var pdf = PdfDocument.Open(content);
            var pages = pdf.GetPages().Select(p => ContentOrderTextExtractor.GetText(p)).ToList();
            return Task.FromResult<IReadOnlyList<string>>(pages);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidOperationException("The PDF could not be read (damaged or password protected).", ex);
        }
    }
}

/// <summary>Plain text and Markdown files (admin guides).</summary>
public sealed class PlainTextExtractor : IDocumentTextExtractor
{
    public bool CanRead(string contentType) => contentType is "text/plain" or "text/markdown";

    public Task<IReadOnlyList<string>> ExtractAsync(byte[] content, string contentType, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<string>>([new UTF8Encoding(false).GetString(content).TrimStart('﻿')]);
}

/// <summary>Text of an invoice photo, transcribed by the Groq vision model (Groq:VisionModel).</summary>
public sealed class PhotoTextExtractor(IAiChatService ai) : IDocumentTextExtractor
{
    public bool CanRead(string contentType) => FileTypes.Images.ContainsKey(contentType);

    public async Task<IReadOnlyList<string>> ExtractAsync(byte[] content, string contentType, CancellationToken cancellationToken = default)
    {
        if (!ai.IsEnabled)
        {
            throw new AiUnavailableException("Reading a photo needs the AI, which is switched off.");
        }

        var text = await ai.CompleteAsync(
            new AiChatRequest(AiPrompts.ReadPhoto, [new AiChatTurn(AiChatRole.User, "Transcribe this invoice.")],
                Image: new AiImage(content, contentType), Model: AiModelKind.Vision, MaxTokens: 2000),
            cancellationToken);
        return [text];
    }
}
