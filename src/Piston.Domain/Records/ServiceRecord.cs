using Piston.Domain.Common;

namespace Piston.Domain.Records;

/// <summary>
/// A visit to a workshop (maintenance, repair, modification or inspection) with its line items.
/// Total cost = labour + every part line. Items are added through the record so the total is always right.
/// </summary>
public sealed class ServiceRecord : Entity
{
    private readonly List<ServiceItem> _items = [];

    private ServiceRecord()
    {
        Title = null!;
    }

    public ServiceRecord(
        Guid vehicleId,
        DateOnly date,
        Kilometres odometerKm,
        ServiceType type,
        ServiceCategory category,
        string title,
        Money labourCost,
        string? description = null,
        string? workshop = null)
    {
        VehicleId = Guard.NotEmpty(vehicleId, "Vehicle");
        Title = null!;
        Set(date, odometerKm, type, category, title, labourCost, description, workshop);
    }

    public Guid VehicleId { get; private set; }

    public DateOnly Date { get; private set; }

    public Kilometres OdometerKm { get; private set; }

    public ServiceType Type { get; private set; }

    public ServiceCategory Category { get; private set; }

    public string Title { get; private set; }

    public string? Description { get; private set; }

    public string? Workshop { get; private set; }

    public Money LabourCost { get; private set; }

    public IReadOnlyList<ServiceItem> Items => _items;

    public Money PartsCost => Money.Sum(_items.Select(i => i.Total));

    public Money TotalCost => LabourCost + PartsCost;

    public ServiceItem AddItem(string partName, decimal quantity, Money unitCost, string? brand = null)
    {
        var item = new ServiceItem(Id, partName, quantity, unitCost, brand);
        _items.Add(item);
        return item;
    }

    public void ClearItems() => _items.Clear();

    public void Update(
        DateOnly date,
        Kilometres odometerKm,
        ServiceType type,
        ServiceCategory category,
        string title,
        Money labourCost,
        string? description,
        string? workshop,
        DateTimeOffset now)
    {
        Set(date, odometerKm, type, category, title, labourCost, description, workshop);
        Touch(now);
    }

    private void Set(
        DateOnly date,
        Kilometres odometerKm,
        ServiceType type,
        ServiceCategory category,
        string title,
        Money labourCost,
        string? description,
        string? workshop)
    {
        Date = date;
        OdometerKm = odometerKm;
        Type = type;
        Category = category;
        Title = Guard.Required(title, "Title", 120);
        LabourCost = labourCost;
        Description = Guard.Optional(description, "Description", 2000);
        Workshop = Guard.Optional(workshop, "Workshop", 120);
    }
}

/// <summary>One part line on a service record (e.g. "Oil filter, Toyota Genuine, 1 × 1,200").</summary>
public sealed class ServiceItem : Entity
{
    private ServiceItem()
    {
        PartName = null!;
    }

    internal ServiceItem(Guid serviceRecordId, string partName, decimal quantity, Money unitCost, string? brand)
    {
        if (quantity is <= 0 or > 1000)
        {
            throw new DomainException("invalid_quantity", "Quantity must be between 0 and 1000.");
        }

        ServiceRecordId = serviceRecordId;
        PartName = Guard.Required(partName, "Part name", 120);
        Brand = Guard.Optional(brand, "Brand", 60);
        Quantity = quantity;
        UnitCost = unitCost;
    }

    public Guid ServiceRecordId { get; private set; }

    public string PartName { get; private set; }

    public string? Brand { get; private set; }

    public decimal Quantity { get; private set; }

    public Money UnitCost { get; private set; }

    public Money Total => UnitCost * Quantity;
}
