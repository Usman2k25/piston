using Piston.Application.Common;
using Piston.Application.Vehicles;
using Piston.Domain.Records;
using Piston.Domain.Vehicles;

namespace Piston.Application.Tests.Vehicles;

public class VehicleHandlerTests
{
    private readonly Guid _ownerA = Guid.NewGuid();
    private readonly Guid _ownerB = Guid.NewGuid();
    private readonly FakeClock _clock = new();
    private readonly FakeVehicleRepository _vehicles = new();
    private readonly FakeRecordRepository _records = new();
    private readonly FakeAuditLog _audit = new();
    private readonly FakeUnitOfWork _unitOfWork = new();

    private CreateVehicleHandler CreateHandler(Guid user) =>
        new(new CreateVehicleValidator(_clock), new FakeCurrentUser(user), _vehicles, _records, _audit, _unitOfWork, new FakeNotificationPublisher(), _clock);

    private static CreateVehicleCommand Cultus(int year = 2019, decimal? price = null, DateOnly? bought = null) =>
        new("Suzuki", "Cultus", year, "VXL", "LEA-19-1234", FuelType.Petrol, Transmission.Manual, "White", 45_000, price, bought, null);

    [Fact]
    public async Task Create_belongs_to_the_signed_in_user_and_saves_once()
    {
        var result = await CreateHandler(_ownerA).HandleAsync(Cultus());

        Assert.True(result.IsSuccess);
        Assert.Equal(_ownerA, _vehicles.Items.Single().OwnerId);
        Assert.Equal(1, _unitOfWork.Saves);
        Assert.Single(_audit.Events);
    }

    [Fact]
    public async Task Create_records_the_starting_odometer_as_the_first_reading()
    {
        var result = await CreateHandler(_ownerA).HandleAsync(Cultus());

        var reading = Assert.Single(_records.Odometer);
        Assert.Equal(result.Value.Id, reading.VehicleId);
        Assert.Equal(45_000, reading.ReadingKm.Value);
        Assert.Equal(OdometerSource.Manual, reading.Source);
    }

    [Fact]
    public async Task Create_with_a_future_year_is_a_validation_error()
    {
        var result = await CreateHandler(_ownerA).HandleAsync(Cultus(year: 2030));

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        Assert.Contains("Year", result.Error.Details!.Keys);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task Create_with_a_price_but_no_date_is_rejected()
    {
        var result = await CreateHandler(_ownerA).HandleAsync(Cultus(price: 2_500_000));

        Assert.Equal(ErrorType.Validation, result.Error!.Type);
    }

    [Fact]
    public async Task Create_with_purchase_details_records_the_purchase()
    {
        var result = await CreateHandler(_ownerA).HandleAsync(Cultus(price: 2_500_000, bought: new DateOnly(2026, 1, 15)));

        Assert.Equal(2_500_000m, result.Value.PurchasePrice);
    }

    [Fact]
    public async Task Another_owners_car_is_not_found()
    {
        var created = await CreateHandler(_ownerA).HandleAsync(Cultus());

        var asB = await new GetVehicleHandler(new FakeCurrentUser(_ownerB), _vehicles, new VehicleDtoMapper(new FakeFileStorage())).HandleAsync(new GetVehicleQuery(created.Value.Id));
        var asA = await new GetVehicleHandler(new FakeCurrentUser(_ownerA), _vehicles, new VehicleDtoMapper(new FakeFileStorage())).HandleAsync(new GetVehicleQuery(created.Value.Id));

        Assert.Equal(ErrorType.NotFound, asB.Error!.Type);
        Assert.True(asA.IsSuccess);
    }

    [Fact]
    public async Task List_returns_only_the_callers_cars()
    {
        await CreateHandler(_ownerA).HandleAsync(Cultus());
        await CreateHandler(_ownerB).HandleAsync(Cultus());
        await CreateHandler(_ownerB).HandleAsync(Cultus());

        var list = await new ListVehiclesHandler(new FakeCurrentUser(_ownerB), _vehicles, new VehicleDtoMapper(new FakeFileStorage())).HandleAsync(new ListVehiclesQuery());

        Assert.Equal(2, list.Value.Count);
    }
}
