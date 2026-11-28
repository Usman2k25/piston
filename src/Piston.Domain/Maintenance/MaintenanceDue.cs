namespace Piston.Domain.Maintenance;

public enum MaintenanceState
{
    /// <summary>Not due yet, and not within the "soon" window.</summary>
    Ok,

    /// <summary>Due within <see cref="MaintenanceDue.SoonKm"/> km or <see cref="MaintenanceDue.SoonDays"/> days.</summary>
    DueSoon,

    /// <summary>Past the due kilometres or the due date.</summary>
    Overdue,

    /// <summary>No matching service on record yet, so it is treated as due now.</summary>
    NoHistory,
}

/// <summary>When one schedule falls due, by kilometres and/or by date (whichever comes first).</summary>
public sealed record MaintenanceDueResult(MaintenanceState State, int? DueAtKm, DateOnly? DueOn, int? KmLeft, int? DaysLeft)
{
    public bool NeedsAttention => State is not MaintenanceState.Ok;
}

/// <summary>
/// "Oil every 5,000 km or 6 months": next due = last matching service + interval. Pure C#, so the
/// dashboard (and the Phase 6 planner) can rely on the numbers; the AI only ever explains them.
/// </summary>
public static class MaintenanceDue
{
    public const int SoonKm = 500;
    public const int SoonDays = 30;

    /// <param name="lastServiceDate">Date of the latest service in the schedule's category, or null if none.</param>
    /// <param name="lastServiceKm">Odometer at that service.</param>
    public static MaintenanceDueResult Calculate(
        MaintenanceSchedule schedule, DateOnly? lastServiceDate, int? lastServiceKm, int currentKm, DateOnly today)
    {
        if (lastServiceDate is null)
        {
            return new MaintenanceDueResult(MaintenanceState.NoHistory, null, null, null, null);
        }

        int? dueAtKm = schedule.IntervalKm is { } km && lastServiceKm is { } at ? at + km : null;
        DateOnly? dueOn = schedule.IntervalMonths is { } months ? lastServiceDate.Value.AddMonths(months) : null;
        int? kmLeft = dueAtKm - currentKm;
        int? daysLeft = dueOn is { } d ? d.DayNumber - today.DayNumber : null;

        var state = (kmLeft, daysLeft) switch
        {
            _ when kmLeft < 0 || daysLeft < 0 => MaintenanceState.Overdue,
            _ when kmLeft <= SoonKm || daysLeft <= SoonDays => MaintenanceState.DueSoon,
            _ => MaintenanceState.Ok,
        };

        return new MaintenanceDueResult(state, dueAtKm, dueOn, kmLeft, daysLeft);
    }
}
