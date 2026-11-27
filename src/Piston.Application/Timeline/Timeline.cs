using System.Globalization;
using Piston.Application.Common;
using Piston.Domain.Records;
using Piston.Domain.Vehicles;

namespace Piston.Application.Timeline;

public enum TimelineEntryKind
{
    Purchase,
    Odometer,
    Fuel,
    Service,
    Expense,
    Sale,
}

/// <summary>One line of a car's history. <see cref="Evidence"/> says whether a document backs it up.</summary>
public sealed record TimelineEntryDto(
    DateOnly Date,
    TimelineEntryKind Kind,
    Guid? RecordId,
    string Title,
    string? Detail,
    decimal? Amount,
    int? OdometerKm,
    EvidenceLevel Evidence,
    bool IsFlagged,
    int DocumentCount);

public sealed record GetTimelineQuery(Guid VehicleId);

/// <summary>
/// Merges every record of a car into one newest-first feed. Pure function (no I/O), so it is unit-tested
/// directly. Readings made by a fuel fill or a service are not repeated: that record already shows the km.
/// </summary>
public static class TimelineBuilder
{
    private static readonly CultureInfo Numbers = CultureInfo.InvariantCulture;

    public static IReadOnlyList<TimelineEntryDto> Build(
        Vehicle vehicle,
        IEnumerable<OdometerReading> readings,
        IEnumerable<FuelEntry> fuel,
        IEnumerable<ServiceRecord> services,
        IEnumerable<Expense> expenses,
        IReadOnlyDictionary<Guid, int> documentCounts)
    {
        var entries = new List<TimelineEntryDto>();

        TimelineEntryDto Entry(DateOnly date, TimelineEntryKind kind, Guid? id, string title, string? detail, decimal? amount, int? km, bool flagged = false)
        {
            var docs = id is { } recordId ? documentCounts.GetValueOrDefault(recordId) : 0;
            return new(date, kind, id, title, detail, amount, km, docs > 0 ? EvidenceLevel.DocumentSupported : EvidenceLevel.OwnerEntered, flagged, docs);
        }

        if (vehicle is { PurchaseDate: { } bought })
        {
            entries.Add(Entry(bought, TimelineEntryKind.Purchase, null, "Bought",
                vehicle.PurchasedFrom is null ? null : $"From {vehicle.PurchasedFrom}", vehicle.PurchasePrice?.Amount, null));
        }

        if (vehicle is { SaleDate: { } sold })
        {
            entries.Add(Entry(sold, TimelineEntryKind.Sale, null, "Sold",
                vehicle.SoldTo is null ? null : $"To {vehicle.SoldTo}", vehicle.SalePrice?.Amount, null));
        }

        foreach (var r in readings.Where(r => r.Source is not (OdometerSource.Fuel or OdometerSource.Service)))
        {
            var title = r.Source switch
            {
                OdometerSource.RentalOut => "Odometer at rental check-out",
                OdometerSource.RentalReturn => "Odometer at rental return",
                _ => "Odometer reading",
            };
            entries.Add(Entry(RecordTime.ToPakistanDate(r.RecordedAt), TimelineEntryKind.Odometer, r.Id, title,
                r.IsFlagged ? "Lower than the previous reading: possible typo or rollback" : null, null, r.ReadingKm.Value, r.IsFlagged));
        }

        foreach (var f in fuel)
        {
            var detail = $"{f.Litres.ToString("0.##", Numbers)} L{(f.IsFullTank ? " · full tank" : " · partial")}{(f.Station is null ? string.Empty : " · " + f.Station)}";
            entries.Add(Entry(f.Date, TimelineEntryKind.Fuel, f.Id, "Fuel", detail, f.TotalPrice.Amount, f.OdometerKm.Value));
        }

        foreach (var s in services)
        {
            var parts = s.Items.Count == 0 ? null : string.Join(", ", s.Items.Select(i => i.PartName));
            var detail = string.Join(" · ", new[] { s.Type.ToString(), s.Workshop, parts }.Where(x => !string.IsNullOrWhiteSpace(x)));
            entries.Add(Entry(s.Date, TimelineEntryKind.Service, s.Id, s.Title, detail, s.TotalCost.Amount, s.OdometerKm.Value));
        }

        foreach (var e in expenses)
        {
            entries.Add(Entry(e.Date, TimelineEntryKind.Expense, e.Id, e.Category.ToString(), e.Description, e.Amount.Amount, null));
        }

        return entries
            .OrderByDescending(e => e.Date)
            .ThenByDescending(e => e.OdometerKm ?? int.MinValue)
            .ThenBy(e => e.Kind)
            .ToList();
    }
}

public sealed class GetTimelineHandler(
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IRecordRepository records,
    IDocumentRepository documents) : IQueryHandler<GetTimelineQuery, Result<IReadOnlyList<TimelineEntryDto>>>
{
    public async Task<Result<IReadOnlyList<TimelineEntryDto>>> HandleAsync(GetTimelineQuery q, CancellationToken cancellationToken = default)
    {
        var vehicle = await vehicles.GetForOwnerAsync(q.VehicleId, currentUser.UserId, cancellationToken);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle");
        }

        var timeline = TimelineBuilder.Build(
            vehicle,
            await records.ListOdometerAsync(vehicle.Id, cancellationToken),
            await records.ListFuelAsync(vehicle.Id, cancellationToken),
            await records.ListServicesAsync(vehicle.Id, cancellationToken),
            await records.ListExpensesAsync(vehicle.Id, cancellationToken),
            await documents.CountByRecordAsync(vehicle.Id, cancellationToken));
        return Result<IReadOnlyList<TimelineEntryDto>>.Success(timeline);
    }
}
