using Piston.Domain.Common;
using Piston.Domain.Records;
using Piston.Domain.ReferenceData;

namespace Piston.Domain.Tests.ReferenceData;

public class ReferenceDataTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void SetModels_keeps_listed_models_removes_missing_ones_and_ignores_case_duplicates()
    {
        var make = new VehicleMake("Suzuki");
        var alto = make.AddModel("Alto");
        make.AddModel("Mehran");

        make.SetModels(["alto", "Swift", " swift ", ""], Now);

        Assert.Equal(["Alto", "Swift"], make.Models.Select(m => m.Name).Order().ToArray());
        Assert.Contains(alto, make.Models); // kept, not re-created
    }

    [Fact]
    public void Interval_needs_km_or_months_and_both_must_be_positive()
    {
        var template = new ServiceIntervalTemplate(ServiceCategory.Oil, "Engine oil", 5_000, 6);

        Assert.Throws<DomainException>(() => template.Update(ServiceCategory.Oil, "Engine oil", null, null, Now));
        Assert.Throws<DomainException>(() => template.Update(ServiceCategory.Oil, "Engine oil", 0, 6, Now));

        template.Update(ServiceCategory.Brakes, "Brake check", null, 12, Now);
        Assert.Equal((ServiceCategory.Brakes, (int?)null, (int?)12), (template.Category, template.IntervalKm, template.IntervalMonths));
    }
}
