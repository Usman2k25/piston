using Piston.Domain.Common;

namespace Piston.Domain.Records;

/// <summary>
/// One odometer reading. A reading lower than the previous one is kept (the owner may have made a
/// typo, or the meter was changed) but flagged, so the passport and AI can point it out.
/// </summary>
public sealed class OdometerReading : Entity
{
    private OdometerReading()
    {
    }

    private OdometerReading(Guid vehicleId, Kilometres readingKm, DateTimeOffset recordedAt, OdometerSource source, bool isFlagged)
    {
        VehicleId = Guard.NotEmpty(vehicleId, "Vehicle");
        ReadingKm = readingKm;
        RecordedAt = recordedAt;
        Source = source;
        IsFlagged = isFlagged;
    }

    public Guid VehicleId { get; private set; }

    public Kilometres ReadingKm { get; private set; }

    public DateTimeOffset RecordedAt { get; private set; }

    public OdometerSource Source { get; private set; }

    /// <summary>True when this reading is lower than the reading before it (possible rollback).</summary>
    public bool IsFlagged { get; private set; }

    /// <param name="previous">The latest earlier reading for the car, or null for the first one.</param>
    public static OdometerReading Record(
        Guid vehicleId,
        Kilometres readingKm,
        DateTimeOffset recordedAt,
        OdometerSource source,
        Kilometres? previous)
    {
        var flagged = previous is { } before && readingKm < before;
        return new OdometerReading(vehicleId, readingKm, recordedAt, source, flagged);
    }
}
