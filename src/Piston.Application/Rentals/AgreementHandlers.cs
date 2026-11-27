using Piston.Application.Auth;
using Piston.Application.Common;
using Piston.Domain.Documents;
using Piston.Domain.Rentals;
using Piston.Domain.Vehicles;

namespace Piston.Application.Rentals;

/// <summary>Gathers what the rental agreement prints and asks the PDF generator for the bytes.</summary>
public sealed class AgreementBuilder(
    ICurrentUser currentUser,
    IAuthService accounts,
    IRentalRepository rentals,
    BookingLoader loader,
    IPdfGenerator pdf,
    IClock clock)
{
    public async Task<PdfFile> BuildAsync(RentalBooking booking, Vehicle vehicle, CancellationToken ct)
    {
        var owner = currentUser.UserId;
        var profile = await accounts.GetProfileAsync(owner, ct);
        var customer = await rentals.GetCustomerForOwnerAsync(booking.CustomerId, owner, ct);
        var settings = await rentals.GetSettingsAsync(vehicle.Id, ct);
        var dto = await loader.ToDtoAsync(booking, vehicle, ct);

        var model = new RentalAgreementModel(
            dto,
            profile.IsSuccess ? profile.Value.DisplayName : "Owner",
            profile.IsSuccess ? profile.Value.City : null,
            customer?.Cnic,
            customer?.LicenceNo,
            settings?.Terms,
            clock.UtcNow);

        var fileName = $"rental-agreement-{booking.StartDate:yyyyMMdd}-{booking.Id.ToString("N")[..8]}.pdf";
        return new PdfFile(fileName, pdf.RentalAgreement(model));
    }
}

public sealed class GetAgreementPdfHandler(BookingLoader loader, AgreementBuilder builder)
    : IQueryHandler<GetAgreementPdfQuery, Result<PdfFile>>
{
    public async Task<Result<PdfFile>> HandleAsync(GetAgreementPdfQuery q, CancellationToken cancellationToken = default)
    {
        if (await loader.LoadAsync(q.BookingId, cancellationToken) is not { } loaded)
        {
            return Error.NotFound("Booking");
        }

        return await builder.BuildAsync(loaded.Booking, loaded.Vehicle, cancellationToken);
    }
}

/// <summary>
/// Generates the agreement and stores it as a document of the booking (type RentalAgreement), so it
/// can be opened later on any device through the same signed-link flow as receipts.
/// </summary>
public sealed class SaveAgreementHandler(
    BookingLoader loader,
    AgreementBuilder builder,
    IDocumentRepository documents,
    IFileStorage storage,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<SaveAgreementCommand, Result<Documents.DocumentDto>>
{
    public async Task<Result<Documents.DocumentDto>> HandleAsync(SaveAgreementCommand c, CancellationToken cancellationToken = default)
    {
        if (await loader.LoadAsync(c.BookingId, cancellationToken) is not { } loaded)
        {
            return Error.NotFound("Booking");
        }

        var (booking, vehicle) = loaded;
        var file = await builder.BuildAsync(booking, vehicle, cancellationToken);
        var now = clock.UtcNow;
        var key = $"{vehicle.OwnerId}/{vehicle.Id}/{Guid.NewGuid():N}.pdf";
        var document = new Document(vehicle.OwnerId, vehicle.Id, file.FileName, "application/pdf", file.Content.Length, key, DocumentType.RentalAgreement, now);
        document.LinkTo(LinkedRecordType.Booking, booking.Id, now);

        await storage.UploadAsync(key, new MemoryStream(file.Content), document.ContentType, cancellationToken);
        try
        {
            documents.Add(document);
            audit.Record(nameof(Document), document.Id, "AgreementGenerated", vehicle.Id);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await storage.DeleteAsync([key], CancellationToken.None);
            throw;
        }

        return Documents.DocumentDto.From(document);
    }
}
