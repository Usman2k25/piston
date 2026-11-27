namespace Piston.Application.Common;

/// <summary>
/// Records carry a calendar date, but odometer readings need a moment in time so they can be
/// ordered. A reading for today uses "now"; one for an earlier day goes at noon Pakistan time.
/// </summary>
public static class RecordTime
{
    public static readonly TimeSpan PakistanOffset = TimeSpan.FromHours(5);

    public static DateTimeOffset ToTimestamp(DateOnly date, IClock clock) =>
        date == clock.Today
            ? clock.UtcNow
            : new DateTimeOffset(date.ToDateTime(new TimeOnly(12, 0)), PakistanOffset).ToUniversalTime();

    public static DateOnly ToPakistanDate(DateTimeOffset moment) =>
        DateOnly.FromDateTime(moment.ToOffset(PakistanOffset).DateTime);
}
