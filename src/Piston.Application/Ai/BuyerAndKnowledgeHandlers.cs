using System.Globalization;
using System.Text;
using System.Text.Json;
using FluentValidation;
using Piston.Application.Common;
using Piston.Application.Jobs;
using Piston.Application.Passports;
using Piston.Domain.Jobs;
using Piston.Domain.Knowledge;
using Piston.Domain.Passports;

namespace Piston.Application.Ai;

// ---- Buyer assistant on the public passport page ----

public sealed record AskPassportCommand(string Token, string Question);

/// <param name="Sources">"P" = the passport itself; "G1".. = global guides. Never the owner's private records.</param>
public sealed record PassportAnswerDto(string Answer, IReadOnlyList<AiSourceDto> Sources, bool AiUsed, string? Notice);

public sealed class AskPassportValidator : AbstractValidator<AskPassportCommand>
{
    public AskPassportValidator() => RuleFor(x => x.Question).NotEmpty().MaximumLength(1000);
}

/// <summary>
/// A buyer's question about a shared passport. The model sees exactly what the buyer can see on the page
/// (the sections the owner chose, built by <see cref="PublicPassportBuilder"/>) plus the global guides. It
/// never sees the owner's other records, purchase price, rentals or customers, because they are not loaded.
/// </summary>
public sealed class AskPassportHandler(
    IValidator<AskPassportCommand> validator,
    PublicPassportBuilder builder,
    KnowledgeRetriever retriever,
    AiExplainer explainer,
    IAuditLog audit,
    IUnitOfWork unitOfWork) : ICommandHandler<AskPassportCommand, Result<PassportAnswerDto>>
{
    public async Task<Result<PassportAnswerDto>> HandleAsync(AskPassportCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        if (await builder.BuildAsync(c.Token, cancellationToken) is not { } built)
        {
            return Error.NotFound("Passport");
        }

        var view = built.View;
        var question = c.Question.Trim();
        var guides = await retriever.FindAsync(question, ownerId: null, vehicleId: null, includeGlobal: true, view.Vehicle?.Make, 4, cancellationToken);
        var passportText = PassportText.Describe(view);
        var prompt = $"""
            PASSPORT DATA [P]
            {passportText}
            GUIDES
            {AiPrompts.NumberedSources(guides, "G")}
            Buyer's question: {question}
            """;

        var words = await explainer.ExplainAsync(AiPrompts.Buyer, prompt, cancellationToken, maxTokens: 800);
        var answer = words.Text is { } text ? AiPrompts.NormaliseCitations(text) : AiPrompts.Fallback(words.Notice ?? "The assistant is not available.", guides)
            + "\nThe passport above shows every record the owner chose to share.";

        var cited = AiPrompts.CitedNumbers(answer, "G");
        var sources = new List<AiSourceDto>
        {
            new("P", view.Title, KnowledgeScope.Owner, KnowledgeSourceType.Record, null, null, "The records shared on this passport (owner-supplied).", null),
        };
        sources.AddRange(guides.Select((g, i) => (g, n: i + 1)).Where(x => !words.AiUsed || cited.Contains(x.n)).Select(x => AiSourceDto.From($"G{x.n}", x.g)));

        audit.Record(nameof(PassportShare), built.Share.Id, "Asked", built.Share.VehicleId);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new PassportAnswerDto(answer, sources, words.AiUsed, words.Notice);
    }
}

/// <summary>The buyer's view of a passport as plain lines for the model (no links, no ids).</summary>
public static class PassportText
{
    public static string Describe(PublicPassportDto p)
    {
        var n = CultureInfo.InvariantCulture;
        var t = new StringBuilder();
        t.AppendLine(n, $"Title: {p.Title}. Generated {p.GeneratedAt:yyyy-MM-dd}. Shared sections: {string.Join(", ", p.Sections)}.");
        t.AppendLine("Notice: " + p.Notice);
        if (p.Vehicle is { } v)
        {
            t.AppendLine(n, $"Car: {v.Year} {v.Make} {v.Model} {v.Variant}, {v.FuelType}, {v.Transmission}, colour {v.Colour ?? "not given"}, last recorded odometer {v.CurrentOdometerKm.ToString("N0", n)} km.");
        }

        if (p.Costs is { } c)
        {
            t.AppendLine(n, $"Recorded running costs: Rs {c.TotalCost.ToString("N0", n)} over {c.DistanceKm.ToString("N0", n)} km; flagged odometer readings: {c.FlaggedReadings}.");
        }

        if (p.FuelEconomy is { } f)
        {
            t.AppendLine(f.KmPerLitre is { } k ? $"Fuel economy: {k.ToString("0.#", n)} km/L." : "Fuel economy: not enough full-tank fills.");
        }

        if (p.Services is { } services)
        {
            t.AppendLine(n, $"Service history ({services.Count} records):");
            foreach (var s in services.OrderBy(s => s.Date))
            {
                t.AppendLine(n, $"- {s.Date:yyyy-MM-dd}, {s.OdometerKm.ToString("N0", n)} km, {s.Type} ({s.Category}): {s.Title}{(s.Workshop is null ? string.Empty : " at " + s.Workshop)}" +
                                $"{(s.Parts.Count > 0 ? "; parts " + string.Join(", ", s.Parts) : string.Empty)}; Rs {s.TotalCost.ToString("N0", n)}; {(s.Evidence == Domain.Records.EvidenceLevel.DocumentSupported ? "invoice attached" : "owner entered, no invoice")}.");
            }
        }

        if (p.Expenses is { Count: > 0 } expenses)
        {
            t.AppendLine("Other expenses:");
            foreach (var e in expenses.OrderBy(e => e.Date))
            {
                t.AppendLine(n, $"- {e.Date:yyyy-MM-dd} {e.Category}{(e.Description is null ? string.Empty : " (" + e.Description + ")")}: Rs {e.Amount.ToString("N0", n)}.");
            }
        }

        if (p.Odometer is { Count: > 0 } readings)
        {
            t.AppendLine(n, $"Odometer readings: {string.Join("; ", readings.OrderBy(r => r.Date).Select(r => $"{r.Date:yyyy-MM-dd} {r.Km.ToString("N0", n)} km{(r.IsFlagged ? " (LOWER than previous)" : string.Empty)}"))}.");
        }

        if (p.Documents is { Count: > 0 } docs)
        {
            t.AppendLine("Documents shared: " + string.Join(", ", docs.Select(d => $"{d.FileName} ({d.DocumentType})")) + ".");
        }

        return t.ToString();
    }
}

// ---- Admin: global knowledge (guides) ----

/// <summary>An admin guide upload (.pdf, .md or .txt). The text is chunked and embedded by an IndexKnowledgeDoc job.</summary>
public sealed record UploadKnowledgeCommand(string Title, string? Make, string? Model, string FileName, string ContentType, byte[] Content);

public sealed record ListKnowledgeQuery;

public sealed record DeleteKnowledgeCommand(Guid DocumentId);

public sealed record KnowledgeDocumentDto(Guid Id, string Title, string? Make, string? Model, KnowledgeSourceType SourceType, int Chunks, DateTimeOffset CreatedAt);

public sealed record QueuedKnowledgeDto(KnowledgeDocumentDto Document, JobDto Job);

/// <summary>Payload of an IndexKnowledgeDoc job: the guide to fill and its text (pages).</summary>
public sealed record IndexKnowledgePayload(Guid DocumentId, IReadOnlyList<string> Pages);

public static class KnowledgeFileTypes
{
    public const long MaxBytes = 5 * 1024 * 1024;

    /// <summary>Text-length cap so a job payload stays small; split bigger guides into parts.</summary>
    public const int MaxCharacters = 90_000;

    public static readonly IReadOnlySet<string> Accepted = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf", "text/plain", "text/markdown",
    };

    /// <summary>Browsers often send .md files as application/octet-stream; trust the extension for text files.</summary>
    public static string Normalise(string contentType, string fileName) =>
        Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".md" or ".markdown" => "text/markdown",
            ".txt" => "text/plain",
            ".pdf" => "application/pdf",
            _ => contentType.ToLowerInvariant(),
        };
}

public sealed class UploadKnowledgeValidator : AbstractValidator<UploadKnowledgeCommand>
{
    public UploadKnowledgeValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Make).MaximumLength(60);
        RuleFor(x => x.Model).MaximumLength(60);
        RuleFor(x => KnowledgeFileTypes.Normalise(x.ContentType, x.FileName)).Must(KnowledgeFileTypes.Accepted.Contains)
            .WithName("File").WithMessage("Upload a PDF, Markdown (.md) or text (.txt) file.");
        RuleFor(x => x.Content.Length).InclusiveBetween(1, (int)KnowledgeFileTypes.MaxBytes).WithName("File").WithMessage("Files must be smaller than 5 MB.");
    }
}

/// <summary>Reads the guide's text now (so a bad file is refused at once), saves the document and queues its indexing.</summary>
public sealed class UploadKnowledgeHandler(
    IValidator<UploadKnowledgeCommand> validator,
    ICurrentUser currentUser,
    IEnumerable<IDocumentTextExtractor> extractors,
    IKnowledgeRepository knowledge,
    JobScheduler scheduler,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<UploadKnowledgeCommand, Result<QueuedKnowledgeDto>>
{
    public async Task<Result<QueuedKnowledgeDto>> HandleAsync(UploadKnowledgeCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        var type = KnowledgeFileTypes.Normalise(c.ContentType, c.FileName);
        var extractor = extractors.First(e => e.CanRead(type));
        var pages = (await extractor.ExtractAsync(c.Content, type, cancellationToken)).Select(TextChunker.Normalise).Where(p => p.Length > 0).ToList();
        var length = pages.Sum(p => p.Length);
        if (length == 0)
        {
            return Error.Validation("No text could be read from this file.");
        }

        if (length > KnowledgeFileTypes.MaxCharacters)
        {
            return Error.Validation($"The guide is too long ({length:N0} characters); split it into files under {KnowledgeFileTypes.MaxCharacters:N0}.");
        }

        var document = new KnowledgeDocument(c.Title.Trim(), KnowledgeScope.Global,
            type == "application/pdf" ? KnowledgeSourceType.Manual : KnowledgeSourceType.Guide, make: c.Make, model: c.Model);
        knowledge.Add(document);
        var job = scheduler.Add(currentUser.UserId, JobType.IndexKnowledgeDoc, new IndexKnowledgePayload(document.Id, pages));
        audit.Record(nameof(KnowledgeDocument), document.Id, "Uploaded");
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await scheduler.StartAsync(job, cancellationToken);

        return new QueuedKnowledgeDto(
            new KnowledgeDocumentDto(document.Id, document.Title, document.Make, document.Model, document.SourceType, 0, clock.UtcNow), JobDto.From(job));
    }
}

/// <summary>Chunks (~500 tokens, 50 overlap) and embeds an admin guide.</summary>
public sealed class IndexKnowledgeJobHandler(IKnowledgeRepository knowledge, IEmbeddingService embeddings) : IJobHandler
{
    public JobType Type => JobType.IndexKnowledgeDoc;

    public async Task<string> RunAsync(ProcessingJob job, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<IndexKnowledgePayload>(job.PayloadJson, JobScheduler.Json)
            ?? throw new InvalidOperationException("The job has no payload.");
        var document = await knowledge.GetAsync(payload.DocumentId, cancellationToken);
        if (document is null)
        {
            return JsonSerializer.Serialize(new { payload.DocumentId, Chunks = 0, Note = "The guide was deleted." }, JobScheduler.Json);
        }

        var chunks = TextChunker.Split(payload.Pages);
        foreach (var chunk in chunks)
        {
            var vector = embeddings.IsAvailable ? await embeddings.EmbedAsync(chunk.Content, cancellationToken) : null;
            knowledge.AddChunk(new KnowledgeChunk(document.Id, null, null, chunk.Index, chunk.Content, chunk.PageNumber), vector);
        }

        return JsonSerializer.Serialize(new { payload.DocumentId, Chunks = chunks.Count, Embedded = embeddings.IsAvailable }, JobScheduler.Json);
    }
}

public sealed class ListKnowledgeHandler(IKnowledgeRepository knowledge) : IQueryHandler<ListKnowledgeQuery, Result<IReadOnlyList<KnowledgeDocumentDto>>>
{
    public async Task<Result<IReadOnlyList<KnowledgeDocumentDto>>> HandleAsync(ListKnowledgeQuery q, CancellationToken cancellationToken = default)
    {
        var list = await knowledge.ListGlobalAsync(cancellationToken);
        return Result<IReadOnlyList<KnowledgeDocumentDto>>.Success(list
            .Select(x => new KnowledgeDocumentDto(x.Document.Id, x.Document.Title, x.Document.Make, x.Document.Model, x.Document.SourceType, x.Chunks, x.Document.CreatedAt))
            .ToList());
    }
}

public sealed class DeleteKnowledgeHandler(IKnowledgeRepository knowledge, IAuditLog audit, IUnitOfWork unitOfWork)
    : ICommandHandler<DeleteKnowledgeCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteKnowledgeCommand c, CancellationToken cancellationToken = default)
    {
        var document = await knowledge.GetAsync(c.DocumentId, cancellationToken);
        if (document is not { Scope: KnowledgeScope.Global })
        {
            return Result.Failure(Error.NotFound("Guide")); // owners' own knowledge is managed through their records
        }

        knowledge.Remove(document);
        audit.Record(nameof(KnowledgeDocument), document.Id, "Deleted");
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
