using FluentValidation;
using Piston.Application.Common;
using Piston.Application.Costs;
using Piston.Domain.Documents;
using Piston.Domain.Passports;
using Piston.Domain.Records;

namespace Piston.Application.Passports;

public sealed class CreatePassportValidator : AbstractValidator<CreatePassportCommand>
{
    public const int MaxDays = 365;

    public CreatePassportValidator(IClock clock)
    {
        RuleFor(x => x.Sections).NotEmpty().WithMessage("Choose at least one section to share.");
        RuleForEach(x => x.Sections).IsInEnum();
        RuleFor(x => x.DocumentIds).Must(ids => ids.Count <= 50).WithMessage("Share at most 50 documents.");
        RuleFor(x => x.ExpiresOn)
            .Must(d => d >= clock.Today && d <= clock.Today.AddDays(MaxDays))
            .When(x => x.ExpiresOn is not null)
            .WithMessage($"Expiry must be between today and {MaxDays} days from now.");
    }
}

/// <summary>
/// Creates a share: random token (only its hash is saved), the owner's chosen sections and documents
/// (documents must be this car's), optional expiry. Returns the link and its QR code once.
/// </summary>
public sealed class CreatePassportHandler(
    IValidator<CreatePassportCommand> validator,
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IDocumentRepository documents,
    IPassportRepository passports,
    IQrCodeGenerator qr,
    IAppLinks links,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<CreatePassportCommand, Result<CreatedPassportDto>>
{
    public async Task<Result<CreatedPassportDto>> HandleAsync(CreatePassportCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        var vehicle = await vehicles.GetForOwnerAsync(c.VehicleId, currentUser.UserId, cancellationToken);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle");
        }

        var documentIds = new List<Guid>();
        if (c.Sections.Contains(PassportSection.Documents))
        {
            var mine = (await documents.ListForVehicleAsync(vehicle.Id, cancellationToken)).Select(d => d.Id).ToHashSet();
            if (c.DocumentIds.Any(id => !mine.Contains(id)))
            {
                return Error.NotFound("Document");
            }

            documentIds.AddRange(c.DocumentIds.Distinct());
        }

        var token = PassportToken.New();
        var now = clock.UtcNow;
        DateTimeOffset? expiresAt = c.ExpiresOn is { } last
            ? new DateTimeOffset(last.AddDays(1).ToDateTime(TimeOnly.MinValue), RecordTime.PakistanOffset).ToUniversalTime()
            : null;
        var share = new PassportShare(vehicle.Id, PassportToken.Hash(token), c.Sections, documentIds, expiresAt);

        passports.Add(share);
        audit.Record(nameof(PassportShare), share.Id, "Created", vehicle.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var url = links.PassportUrl(token);
        return new CreatedPassportDto(PassportShareDto.From(share, vehicle.DisplayName, now), token, url, Convert.ToBase64String(qr.Png(url)));
    }
}

/// <summary>Revoking is immediate: the next request with that token gets 404.</summary>
public sealed class RevokePassportHandler(
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IPassportRepository passports,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<RevokePassportCommand, Result>
{
    public async Task<Result> HandleAsync(RevokePassportCommand c, CancellationToken cancellationToken = default)
    {
        var share = await passports.GetAsync(c.PassportId, cancellationToken);
        if (share is null || await vehicles.GetForOwnerAsync(share.VehicleId, currentUser.UserId, cancellationToken) is null)
        {
            return Result.Failure(Error.NotFound("Passport"));
        }

        share.Revoke(clock.UtcNow);
        audit.Record(nameof(PassportShare), share.Id, "Revoked", share.VehicleId);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed class ListPassportsHandler(ICurrentUser currentUser, IVehicleRepository vehicles, IPassportRepository passports, IClock clock)
    : IQueryHandler<ListPassportsQuery, Result<IReadOnlyList<PassportShareDto>>>
{
    public async Task<Result<IReadOnlyList<PassportShareDto>>> HandleAsync(ListPassportsQuery q, CancellationToken cancellationToken = default)
    {
        var owner = currentUser.UserId;
        var cars = (await vehicles.ListForOwnerAsync(owner, cancellationToken)).ToDictionary(v => v.Id, v => v.DisplayName);
        if (q.VehicleId is { } id && !cars.ContainsKey(id))
        {
            return Error.NotFound("Vehicle");
        }

        var shares = q.VehicleId is { } vehicleId
            ? await passports.ListForVehicleAsync(vehicleId, cancellationToken)
            : await passports.ListForOwnerAsync(owner, cancellationToken);
        var now = clock.UtcNow;
        return Result<IReadOnlyList<PassportShareDto>>.Success(shares
            .Select(p => PassportShareDto.From(p, cars.GetValueOrDefault(p.VehicleId, "Car"), now))
            .ToList());
    }
}

/// <summary>
/// Resolves a token to its share and builds the buyer's view from the chosen sections only.
/// Unknown, expired and revoked tokens all give the same "not found".
/// </summary>
public sealed class PublicPassportBuilder(
    IPassportRepository passports,
    IVehicleRepository vehicles,
    IRecordRepository records,
    IDocumentRepository documents,
    ICostSummaryService costs,
    IFileStorage storage,
    IClock clock)
{
    public static readonly TimeSpan FileUrlLifetime = TimeSpan.FromHours(1);

    public async Task<(PassportShare Share, PublicPassportDto View)?> BuildAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > PassportToken.MaxLength)
        {
            return null;
        }

        var share = await passports.GetByTokenHashAsync(PassportToken.Hash(token), ct);
        if (share is null || !share.IsActive(clock.UtcNow))
        {
            return null;
        }

        var vehicle = await vehicles.GetByIdAsync(share.VehicleId, ct);
        if (vehicle is null)
        {
            return null;
        }

        var counts = await documents.CountByRecordAsync(vehicle.Id, ct);
        EvidenceLevel Evidence(Guid id) => counts.GetValueOrDefault(id) > 0 ? EvidenceLevel.DocumentSupported : EvidenceLevel.OwnerEntered;
        var has = share.Includes;

        PassportVehicleDto? profile = null;
        if (has(PassportSection.Profile))
        {
            var photo = vehicle.PhotoKey is { } key ? await storage.GetSignedUrlAsync(key, FileUrlLifetime, ct) : null;
            profile = new PassportVehicleDto(vehicle.Make, vehicle.Model, vehicle.Year, vehicle.Variant, vehicle.FuelType, vehicle.Transmission,
                vehicle.Colour, vehicle.RegistrationNo, vehicle.CurrentOdometerKm.Value, photo);
        }

        var odometer = has(PassportSection.OdometerHistory)
            ? (await records.ListOdometerAsync(vehicle.Id, ct))
                .OrderByDescending(r => r.RecordedAt)
                .Select(r => new PassportReadingDto(RecordTime.ToPakistanDate(r.RecordedAt), r.ReadingKm.Value, r.Source, r.IsFlagged))
                .ToList()
            : null;

        var services = has(PassportSection.ServiceHistory)
            ? (await records.ListServicesAsync(vehicle.Id, ct))
                .OrderByDescending(s => s.Date)
                .Select(s => new PassportServiceDto(s.Date, s.OdometerKm.Value, s.Type, s.Category, s.Title, s.Workshop, s.TotalCost.Amount,
                    s.Items.Select(i => i.PartName).ToList(), Evidence(s.Id)))
                .ToList()
            : null;

        var expenses = has(PassportSection.Expenses)
            ? (await records.ListExpensesAsync(vehicle.Id, ct))
                .OrderByDescending(e => e.Date)
                .Select(e => new PassportExpenseDto(e.Date, e.Category, e.Amount.Amount, e.Description, Evidence(e.Id)))
                .ToList()
            : null;

        CostSummaryDto? summary = has(PassportSection.FuelEconomy) || has(PassportSection.OwnershipCosts)
            ? await costs.GetAsync(vehicle.OwnerId, vehicle.Id, ct)
            : null;

        List<PassportDocumentDto>? files = null;
        if (has(PassportSection.Documents))
        {
            var chosen = (await documents.ListForVehicleAsync(vehicle.Id, ct)).Where(d => share.IncludedDocumentIds.Contains(d.Id)).ToList();
            var urls = chosen.Count == 0
                ? new Dictionary<string, string>()
                : await storage.GetSignedUrlsAsync(chosen.Select(d => d.StorageKey).ToList(), FileUrlLifetime, ct);
            files = chosen
                .Select(d => new PassportDocumentDto(d.Id, d.FileName, d.DocumentType, d.ContentType, urls.GetValueOrDefault(d.StorageKey)))
                .ToList();
        }

        var view = new PublicPassportDto(
            vehicle.DisplayName,
            share.IncludedSections,
            share.CreatedAt,
            share.ExpiresAt,
            clock.UtcNow,
            PublicPassportDto.OwnerSuppliedNotice,
            profile,
            odometer,
            has(PassportSection.FuelEconomy) ? summary!.FuelEconomy : null,
            services,
            expenses,
            has(PassportSection.OwnershipCosts)
                ? new PassportCostsDto(summary!.FuelCost, summary.ServiceCost, summary.ExpenseCost, summary.TotalCost, summary.DistanceKm, summary.CostPerKm, summary.FlaggedReadings)
                : null,
            files);
        return (share, view);
    }
}

public sealed class GetPublicPassportHandler(PublicPassportBuilder builder, IAuditLog audit, IUnitOfWork unitOfWork)
    : IQueryHandler<GetPublicPassportQuery, Result<PublicPassportDto>>
{
    public async Task<Result<PublicPassportDto>> HandleAsync(GetPublicPassportQuery q, CancellationToken cancellationToken = default)
    {
        if (await builder.BuildAsync(q.Token, cancellationToken) is not { } built)
        {
            return Error.NotFound("Passport");
        }

        audit.Record(nameof(PassportShare), built.Share.Id, "Viewed", built.Share.VehicleId);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return built.View;
    }
}

public sealed class GetPublicPassportPdfHandler(PublicPassportBuilder builder, IPdfGenerator pdf, IQrCodeGenerator qr, IAppLinks links)
    : IQueryHandler<GetPublicPassportPdfQuery, Result<Rentals.PdfFile>>
{
    public async Task<Result<Rentals.PdfFile>> HandleAsync(GetPublicPassportPdfQuery q, CancellationToken cancellationToken = default)
    {
        if (await builder.BuildAsync(q.Token, cancellationToken) is not { } built)
        {
            return Error.NotFound("Passport");
        }

        var url = links.PassportUrl(q.Token);
        var bytes = pdf.Passport(new PassportPdfModel(built.View, url, qr.Png(url)));
        return new Rentals.PdfFile($"piston-passport-{built.View.GeneratedAt:yyyyMMdd}.pdf", bytes);
    }
}
