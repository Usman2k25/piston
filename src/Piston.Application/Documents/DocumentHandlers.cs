using FluentValidation;
using Piston.Application.Common;
using Piston.Domain.Documents;

namespace Piston.Application.Documents;

/// <summary>
/// A receipt, invoice or photo for a car, optionally attached to one record of that car.
/// <see cref="Content"/> is streamed straight to storage.
/// </summary>
public sealed record UploadDocumentCommand(
    Guid VehicleId,
    string FileName,
    string ContentType,
    long SizeBytes,
    Stream Content,
    DocumentType DocumentType,
    LinkedRecordType? LinkedRecordType,
    Guid? LinkedRecordId);

public sealed record ListDocumentsQuery(Guid VehicleId);

public sealed record GetDocumentDownloadQuery(Guid DocumentId);

public sealed record DeleteDocumentCommand(Guid DocumentId);

public sealed record DocumentDto(
    Guid Id,
    Guid? VehicleId,
    string FileName,
    string ContentType,
    long SizeBytes,
    DocumentType DocumentType,
    LinkedRecordType? LinkedRecordType,
    Guid? LinkedRecordId,
    DateTimeOffset UploadedAt)
{
    public static DocumentDto From(Document d) =>
        new(d.Id, d.VehicleId, d.FileName, d.ContentType, d.SizeBytes, d.DocumentType, d.LinkedRecordType, d.LinkedRecordId, d.UploadedAt);
}

public sealed record DocumentDownloadDto(string Url, DateTimeOffset ExpiresAt);

public sealed class UploadDocumentValidator : AbstractValidator<UploadDocumentCommand>
{
    public UploadDocumentValidator()
    {
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.ContentType).Must(FileTypes.Documents.ContainsKey)
            .WithMessage("Upload a PDF or a photo (JPEG, PNG, WebP, HEIC).");
        RuleFor(x => x.SizeBytes).InclusiveBetween(1, Document.MaxSizeBytes).WithMessage("Files must be smaller than 10 MB.");
        RuleFor(x => x.DocumentType).IsInEnum();
        RuleFor(x => x.LinkedRecordType).IsInEnum().When(x => x.LinkedRecordType is not null);
        RuleFor(x => x.LinkedRecordId).NotNull().When(x => x.LinkedRecordType is not null and not Domain.Documents.LinkedRecordType.Vehicle)
            .WithMessage("Say which record the document belongs to.");
    }
}

/// <summary>
/// Checks the car and the record belong to the caller, uploads the bytes, then saves the row.
/// If the save fails the uploaded file is removed again, so storage never holds unknown files.
/// </summary>
public sealed class UploadDocumentHandler(
    IValidator<UploadDocumentCommand> validator,
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IRecordRepository records,
    IRentalRepository rentals,
    IDocumentRepository documents,
    IFileStorage storage,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<UploadDocumentCommand, Result<DocumentDto>>
{
    public async Task<Result<DocumentDto>> HandleAsync(UploadDocumentCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        var owner = currentUser.UserId;
        var vehicle = await vehicles.GetForOwnerAsync(c.VehicleId, owner, cancellationToken);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle");
        }

        vehicle.EnsureEditable();
        if (c.LinkedRecordType is { } type and not LinkedRecordType.Vehicle
            && !await RecordBelongsToVehicleAsync(type, c.LinkedRecordId!.Value, vehicle.Id, owner, cancellationToken))
        {
            return Error.NotFound("Record");
        }

        var now = clock.UtcNow;
        // Random file name: the user's own file name never becomes part of a storage path.
        var key = $"{owner}/{vehicle.Id}/{Guid.NewGuid():N}{FileTypes.Documents[c.ContentType]}";
        var document = new Document(owner, vehicle.Id, Path.GetFileName(c.FileName), c.ContentType.ToLowerInvariant(),
            c.SizeBytes, key, c.DocumentType, now);
        document.LinkTo(c.LinkedRecordType ?? LinkedRecordType.Vehicle, c.LinkedRecordId ?? vehicle.Id, now);

        await storage.UploadAsync(key, c.Content, document.ContentType, cancellationToken);
        try
        {
            documents.Add(document);
            audit.Record(nameof(Document), document.Id, "Uploaded", vehicle.Id);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await storage.DeleteAsync([key], CancellationToken.None);
            throw;
        }

        return DocumentDto.From(document);
    }

    private async Task<bool> RecordBelongsToVehicleAsync(LinkedRecordType type, Guid recordId, Guid vehicleId, Guid owner, CancellationToken ct) =>
        type switch
        {
            LinkedRecordType.Fuel => (await records.GetFuelAsync(recordId, ct))?.VehicleId == vehicleId,
            LinkedRecordType.Service => (await records.GetServiceAsync(recordId, ct))?.VehicleId == vehicleId,
            LinkedRecordType.Expense => (await records.GetExpenseAsync(recordId, ct))?.VehicleId == vehicleId,
            LinkedRecordType.Booking => (await rentals.GetBookingForOwnerAsync(recordId, owner, ct))?.VehicleId == vehicleId,
            _ => false,
        };
}

public sealed class ListDocumentsHandler(ICurrentUser currentUser, IVehicleRepository vehicles, IDocumentRepository documents)
    : IQueryHandler<ListDocumentsQuery, Result<IReadOnlyList<DocumentDto>>>
{
    public async Task<Result<IReadOnlyList<DocumentDto>>> HandleAsync(ListDocumentsQuery q, CancellationToken cancellationToken = default)
    {
        if (await vehicles.GetForOwnerAsync(q.VehicleId, currentUser.UserId, cancellationToken) is null)
        {
            return Error.NotFound("Vehicle");
        }

        var list = await documents.ListForVehicleAsync(q.VehicleId, cancellationToken);
        return Result<IReadOnlyList<DocumentDto>>.Success(list.Select(DocumentDto.From).ToList());
    }
}

/// <summary>A signed URL valid for 5 minutes, only for the document's owner.</summary>
public sealed class GetDocumentDownloadHandler(ICurrentUser currentUser, IDocumentRepository documents, IFileStorage storage, IClock clock)
    : IQueryHandler<GetDocumentDownloadQuery, Result<DocumentDownloadDto>>
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    public async Task<Result<DocumentDownloadDto>> HandleAsync(GetDocumentDownloadQuery q, CancellationToken cancellationToken = default)
    {
        var document = await documents.GetForOwnerAsync(q.DocumentId, currentUser.UserId, cancellationToken);
        if (document is null)
        {
            return Error.NotFound("Document");
        }

        var url = await storage.GetSignedUrlAsync(document.StorageKey, Lifetime, cancellationToken);
        return new DocumentDownloadDto(url, clock.UtcNow + Lifetime);
    }
}

public sealed class DeleteDocumentHandler(
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IDocumentRepository documents,
    IFileStorage storage,
    IAuditLog audit,
    IUnitOfWork unitOfWork) : ICommandHandler<DeleteDocumentCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteDocumentCommand c, CancellationToken cancellationToken = default)
    {
        var owner = currentUser.UserId;
        var document = await documents.GetForOwnerAsync(c.DocumentId, owner, cancellationToken);
        if (document is null)
        {
            return Result.Failure(Error.NotFound("Document"));
        }

        if (document.VehicleId is { } vehicleId)
        {
            (await vehicles.GetForOwnerAsync(vehicleId, owner, cancellationToken))?.EnsureEditable();
        }

        documents.Remove(document);
        audit.Record(nameof(Document), document.Id, "Deleted", document.VehicleId);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await storage.DeleteAsync([document.StorageKey], cancellationToken);
        return Result.Success();
    }
}
