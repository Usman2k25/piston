namespace Piston.Contracts.Documents;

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

public enum LinkedRecordType
{
    Vehicle,
    Fuel,
    Service,
    Expense,
    Booking,
}

public sealed record DocumentResponse(
    Guid Id,
    Guid? VehicleId,
    string FileName,
    string ContentType,
    long SizeBytes,
    DocumentType DocumentType,
    LinkedRecordType? LinkedRecordType,
    Guid? LinkedRecordId,
    DateTimeOffset UploadedAt);

/// <summary>A signed link to the private file; it stops working at <see cref="ExpiresAt"/>.</summary>
public sealed record DocumentDownloadResponse(string Url, DateTimeOffset ExpiresAt);
