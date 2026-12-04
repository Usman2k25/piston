using Piston.Application.Admin;
using Piston.Application.Auth;
using Piston.Application.Common;
using Piston.Domain.Records;
using Piston.Domain.ReferenceData;

namespace Piston.Application.Tests.Admin;

public class AdminHandlerTests
{
    private readonly Harness _h = new();
    private readonly FakeReferenceEditor _editor = new();

    private SaveMakeHandler SaveMake() => new(new SaveMakeValidator(), _editor, _h.Audit, _h.UnitOfWork, _h.Clock);

    private SaveIntervalHandler SaveInterval() => new(new SaveIntervalValidator(), _editor, _h.Audit, _h.UnitOfWork, _h.Clock);

    [Fact]
    public async Task Adding_a_make_saves_it_with_its_models_and_audits_it()
    {
        var result = await SaveMake().HandleAsync(new SaveMakeCommand(null, " Proton ", ["Saga", "X70"]));

        Assert.True(result.IsSuccess);
        var make = Assert.Single(_editor.Makes);
        Assert.Equal("Proton", make.Name);
        Assert.Equal(2, make.Models.Count);
        Assert.Equal(1, _h.UnitOfWork.Saves);
        Assert.Contains(_h.Audit.Events, e => e is { EntityType: nameof(VehicleMake), Action: "Created" });
    }

    [Fact]
    public async Task A_duplicate_make_name_is_a_conflict_and_nothing_is_saved()
    {
        _editor.Makes.Add(new VehicleMake("Toyota"));

        var result = await SaveMake().HandleAsync(new SaveMakeCommand(null, "toyota", []));

        Assert.Equal(ErrorType.Conflict, result.Error!.Type);
        Assert.Equal(0, _h.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Editing_a_make_renames_it_and_replaces_its_models()
    {
        var suzuki = new VehicleMake("Suzki");
        suzuki.AddModel("Mehran");
        _editor.Makes.Add(suzuki);

        await SaveMake().HandleAsync(new SaveMakeCommand(suzuki.Id, "Suzuki", ["Alto", "Cultus"]));

        Assert.Equal("Suzuki", suzuki.Name);
        Assert.Equal(["Alto", "Cultus"], suzuki.Models.Select(m => m.Name).Order().ToArray());
    }

    [Fact]
    public async Task An_interval_without_km_or_months_is_refused()
    {
        var result = await SaveInterval().HandleAsync(new SaveIntervalCommand(null, ServiceCategory.Oil, "Engine oil", null, null));

        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        Assert.Empty(_editor.Intervals);
    }

    [Fact]
    public async Task Deleting_an_unknown_interval_is_not_found()
    {
        var result = await new DeleteIntervalHandler(_editor, _h.Audit, _h.UnitOfWork).HandleAsync(new DeleteIntervalCommand(Guid.NewGuid()));

        Assert.Equal(ErrorType.NotFound, result.Error!.Type);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("Ahmed", true)]
    public void Profile_needs_a_display_name(string name, bool valid) =>
        Assert.Equal(valid, new UpdateProfileValidator().Validate(new UpdateProfileCommand(name, "Lahore", false)).IsValid);

    private sealed class FakeReferenceEditor : IReferenceDataEditor
    {
        public List<VehicleMake> Makes { get; } = [];

        public List<ServiceIntervalTemplate> Intervals { get; } = [];

        public Task<VehicleMake?> GetMakeAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Makes.FirstOrDefault(m => m.Id == id));

        public Task<bool> MakeNameTakenAsync(string name, Guid? exceptId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Makes.Any(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase) && m.Id != exceptId));

        public Task<ServiceIntervalTemplate?> GetIntervalAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Intervals.FirstOrDefault(i => i.Id == id));

        public void Add(VehicleMake make) => Makes.Add(make);

        public void Remove(VehicleMake make) => Makes.Remove(make);

        public void Add(ServiceIntervalTemplate template) => Intervals.Add(template);

        public void Remove(ServiceIntervalTemplate template) => Intervals.Remove(template);
    }
}
