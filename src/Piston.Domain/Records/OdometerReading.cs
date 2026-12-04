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

    /// <summary>Fixes the value or moment of a reading (a typo, or its fuel/service record was edited).</summary>
    public void Correct(Kilometres readingKm, DateTimeOffset recordedAt, DateTimeOffset now)
    {
        ReadingKm = readingKm;
        RecordedAt = recordedAt;
        Touch(now);
    }

    internal void SetFlag(bool isFlagged) => IsFlagged = isFlagged;
}

/// <summary>
/// Re-applies the rollback rule to a car's whole reading history after a reading was edited or deleted:
/// in time order, a reading lower than the one before it is flagged; every other reading is not.
/// </summary>
public static class OdometerHistory
{
    /// <returns>The highest remaining reading (the car's odometer), or null when none remain.</returns>
    public static Kilometres? Reflag(IEnumerable<OdometerReading> readings)
    {
        Kilometres? previous = null;
        Kilometres? highest = null;
        foreach (var reading in readings.OrderBy(r => r.RecordedAt).ThenBy(r => r.CreatedAt))
        {
            reading.SetFlag(previous is { } before && reading.ReadingKm < before);
            previous = reading.ReadingKm;
            highest = highest is { } top && top >= reading.ReadingKm ? top : reading.ReadingKm;
        }

        return highest;
    }
}
