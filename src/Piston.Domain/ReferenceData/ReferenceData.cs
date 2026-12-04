using Piston.Domain.Common;
using Piston.Domain.Records;

namespace Piston.Domain.ReferenceData;

/// <summary>A car make offered in pick-lists (Suzuki, Toyota, ...). Managed by the admin.</summary>
public sealed class VehicleMake : Entity
{
    private readonly List<VehicleModel> _models = [];

    private VehicleMake()
    {
        Name = null!;
    }

    public VehicleMake(string name)
    {
        Name = Guard.Required(name, "Make", 60);
    }

    public string Name { get; private set; }

    public IReadOnlyList<VehicleModel> Models => _models;

    public VehicleModel AddModel(string name)
    {
        var model = new VehicleModel(Id, name);
        _models.Add(model);
        return model;
    }

    public void Rename(string name, DateTimeOffset now)
    {
        Name = Guard.Required(name, "Make", 60);
        Touch(now);
    }

    /// <summary>
    /// Makes the model list match <paramref name="names"/> (case-insensitive): models still listed are kept,
    /// missing ones removed, new ones added. Cars keep their model as text, so none of them changes.
    /// </summary>
    public void SetModels(IEnumerable<string> names, DateTimeOffset now)
    {
        var wanted = names.Select(n => n.Trim()).Where(n => n.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        _models.RemoveAll(m => !wanted.Contains(m.Name, StringComparer.OrdinalIgnoreCase));
        foreach (var name in wanted.Where(n => !_models.Exists(m => string.Equals(m.Name, n, StringComparison.OrdinalIgnoreCase))))
        {
            AddModel(name);
        }

        Touch(now);
    }
}

/// <summary>A model of a make (Suzuki → Alto, Cultus, Swift...).</summary>
public sealed class VehicleModel : Entity
{
    private VehicleModel()
    {
        Name = null!;
    }

    internal VehicleModel(Guid makeId, string name)
    {
        MakeId = makeId;
        Name = Guard.Required(name, "Model", 60);
    }

    public Guid MakeId { get; private set; }

    public string Name { get; private set; }
}

/// <summary>
/// A default service interval the admin maintains ("Engine oil: 5,000 km / 6 months").
/// Copied into a car's <see cref="Maintenance.MaintenanceSchedule"/> as a suggestion the owner must confirm.
/// </summary>
public sealed class ServiceIntervalTemplate : Entity
{
    private ServiceIntervalTemplate()
    {
        Title = null!;
    }

    public ServiceIntervalTemplate(ServiceCategory category, string title, int? intervalKm, int? intervalMonths)
    {
        Title = null!; // set by Set() just below
        Set(category, title, intervalKm, intervalMonths);
    }

    public ServiceCategory Category { get; private set; }

    public string Title { get; private set; }

    public int? IntervalKm { get; private set; }

    public int? IntervalMonths { get; private set; }

    public void Update(ServiceCategory category, string title, int? intervalKm, int? intervalMonths, DateTimeOffset now)
    {
        Set(category, title, intervalKm, intervalMonths);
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
            throw new DomainException("invalid_interval", "Intervals must be greater than zero.");
        }

        Category = category;
        Title = Guard.Required(title, "Title", 120);
        IntervalKm = intervalKm;
        IntervalMonths = intervalMonths;
    }}
