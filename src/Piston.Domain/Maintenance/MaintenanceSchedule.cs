using Piston.Domain.Common;
using Piston.Domain.Records;

namespace Piston.Domain.Maintenance;

/// <summary>
/// "Change engine oil every 5,000 km or 6 months" for one car. Created from a suggested template
/// (or by the AI planner) and only trusted once the owner confirms it.
/// </summary>
public sealed class MaintenanceSchedule : Entity
{
    private MaintenanceSchedule()
    {
        Title = null!;
    }

    public MaintenanceSchedule(Guid vehicleId, ServiceCategory category, string title, int? intervalKm, int? intervalMonths, bool isOwnerConfirmed)
    {
        VehicleId = Guard.NotEmpty(vehicleId, "Vehicle");
        Title = null!;
        Set(category, title, intervalKm, intervalMonths);
        IsOwnerConfirmed = isOwnerConfirmed;
    }

    public Guid VehicleId { get; private set; }

    public ServiceCategory Category { get; private set; }

    public string Title { get; private set; }

    public int? IntervalKm { get; private set; }

    public int? IntervalMonths { get; private set; }

    /// <summary>False = "suggested — confirm". Suggestions never drive reminders until confirmed.</summary>
    public bool IsOwnerConfirmed { get; private set; }

    public void Confirm(int? intervalKm, int? intervalMonths, DateTimeOffset now)
    {
        Set(Category, Title, intervalKm, intervalMonths);
        IsOwnerConfirmed = true;
        Touch(now);
    }

    private void Set(ServiceCategory category, string title, int? intervalKm, int? intervalMonths)
    {
        if (intervalKm is null && intervalMonths is null)
        {
            throw new DomainException("interval_required", "Give an interval in kilometres, months, or both.");
        }

        if (intervalKm is <= 0 || intervalMonths is <= 0)
        {
            throw new DomainException("must_be_positive", "Intervals must be greater than zero.");
        }

        Category = category;
        Title = Guard.Required(title, "Title", 120);
        IntervalKm = intervalKm;
        IntervalMonths = intervalMonths;
    }
}
