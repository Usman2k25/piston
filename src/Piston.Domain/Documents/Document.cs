using Piston.Domain.Common;

namespace Piston.Domain.Documents;

public enum DocumentType
{
    Receipt,
    Invoice,
    Photo,
    RegistrationPaper,
    InsurancePolicy,
    RentalAgreement,
    Other,
}

/// <summary>Which kind of record a document is attached to (if any).</summary>
public enum LinkedRecordType
{
    Vehicle,
    Fuel,
    Service,
    Expense,
    Booking,
}

/// <summary>
/// A file (receipt, invoice, photo) the owner uploaded. The bytes live in Supabase Storage under
/// <see cref="StorageKey"/>; this row is the metadata and the link to a record.
/// </summary>
public sealed class Document : Entity, IOwned
{
    public const long MaxSizeBytes = 10 * 1024 * 1024;

    private Document()
    {
        FileName = null!;
        ContentType = null!;
        StorageKey = null!;
    }

    public Document(
        Guid ownerId,
        Guid? vehicleId,
        string fileName,
        string contentType,
        long sizeBytes,
        string storageKey,
        DocumentType documentType,
        DateTimeOffset uploadedAt)
    {
        if (sizeBytes is <= 0 or > MaxSizeBytes)
        {
            throw new DomainException("invalid_file_size", "Files must be between 1 byte and 10 MB.");
        }

        OwnerId = Guard.NotEmpty(ownerId, "Owner");
        VehicleId = vehicleId;
        FileName = Guard.Required(fileName, "File name", 255);
        ContentType = Guard.Required(contentType, "Content type", 100);
        SizeBytes = sizeBytes;
        StorageKey = Guard.Required(storageKey, "Storage key", 500);
        DocumentType = documentType;
        UploadedAt = uploadedAt;
    }

    public Guid OwnerId { get; private set; }

    public Guid? VehicleId { get; private set; }

    public LinkedRecordType? LinkedRecordType { get; private set; }

    public Guid? LinkedRecordId { get; private set; }

    public string FileName { get; private set; }

    public string ContentType { get; private set; }

    public long SizeBytes { get; private set; }

    public string StorageKey { get; private set; }

    public DocumentType DocumentType { get; private set; }

    public DateTimeOffset UploadedAt { get; private set; }

    public void LinkTo(LinkedRecordType type, Guid recordId, DateTimeOffset now)
    {
        LinkedRecordType = type;
        LinkedRecordId = Guard.NotEmpty(recordId, "Record");
        Touch(now);
    }

    /// <summary>The record it belonged to was deleted: the file stays with the car, just unattached.</summary>
    public void Unlink(DateTimeOffset now)
    {
        LinkedRecordType = null;
        LinkedRecordId = null;
        Touch(now);
    }
}
