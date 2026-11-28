using System.Text;
using Piston.Application.Common;
using Piston.Application.Documents;
using Piston.Application.Vehicles;
using Piston.Domain.Common;
using Piston.Domain.Documents;
using Piston.Domain.Records;

namespace Piston.Application.Tests.Documents;

public class DocumentHandlerTests
{
    private readonly Harness _h = new();

    private UploadDocumentHandler Upload(Guid? user = null) => new(new UploadDocumentValidator(), _h.User(user), _h.Vehicles, _h.Records,
        _h.Rentals, _h.Documents, _h.Storage, _h.Audit, _h.UnitOfWork, _h.Clock);

    private static UploadDocumentCommand Pdf(Guid car, LinkedRecordType? type = null, Guid? record = null, string contentType = "application/pdf") =>
        new(car, "invoice.pdf", contentType, 12, new MemoryStream(Encoding.UTF8.GetBytes("%PDF-1.7 test")), DocumentType.Invoice, type, record);

    [Fact]
    public async Task Upload_stores_the_bytes_under_the_owners_folder_and_saves_the_row()
    {
        var civic = _h.AddCivic();
        var service = new ServiceRecord(civic.Id, new DateOnly(2026, 11, 1), Kilometres.Of(60_000), ServiceType.Repair,
            ServiceCategory.Brakes, "Brakes", Money.Of(500));
        _h.Records.Add(service);

        var result = await Upload().HandleAsync(Pdf(civic.Id, LinkedRecordType.Service, service.Id));

        Assert.True(result.IsSuccess);
        var key = Assert.Single(_h.Storage.Files.Keys);
        Assert.StartsWith($"{_h.Owner}/{civic.Id}/", key);
        Assert.EndsWith(".pdf", key);
        Assert.Equal(service.Id, Assert.Single(_h.Documents.Items).LinkedRecordId);
    }

    [Fact]
    public async Task Only_pdfs_and_photos_are_accepted()
    {
        var civic = _h.AddCivic();

        var result = await Upload().HandleAsync(Pdf(civic.Id, contentType: "application/x-msdownload"));

        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        Assert.Empty(_h.Storage.Files);
    }

    [Fact]
    public async Task A_document_cannot_be_attached_to_a_record_of_another_car()
    {
        var mine = _h.AddCivic();
        var other = _h.AddCivic();
        var fuelOfOther = new FuelEntry(other.Id, new DateOnly(2026, 11, 1), Kilometres.Of(60_000), 30, Money.Of(8_000), true);
        _h.Records.Add(fuelOfOther);

        var result = await Upload().HandleAsync(Pdf(mine.Id, LinkedRecordType.Fuel, fuelOfOther.Id));

        Assert.Equal(ErrorType.NotFound, result.Error!.Type);
        Assert.Empty(_h.Storage.Files);
    }

    [Fact]
    public async Task Download_link_is_short_lived_and_only_for_the_owner()
    {
        var civic = _h.AddCivic();
        var doc = (await Upload().HandleAsync(Pdf(civic.Id))).Value;

        var mine = await new GetDocumentDownloadHandler(_h.User(), _h.Documents, _h.Storage, _h.Clock).HandleAsync(new GetDocumentDownloadQuery(doc.Id));
        var theirs = await new GetDocumentDownloadHandler(_h.User(_h.Stranger), _h.Documents, _h.Storage, _h.Clock).HandleAsync(new GetDocumentDownloadQuery(doc.Id));

        Assert.Contains("ttl=300", mine.Value.Url);
        Assert.Equal(_h.Clock.UtcNow.AddMinutes(5), mine.Value.ExpiresAt);
        Assert.Equal(ErrorType.NotFound, theirs.Error!.Type);
    }

    [Fact]
    public async Task Deleting_a_car_removes_its_files_from_storage()
    {
        var civic = _h.AddCivic();
        await Upload().HandleAsync(Pdf(civic.Id));

        var result = await new DeleteVehicleHandler(_h.User(), _h.Vehicles, _h.Documents, _h.Storage, _h.CostCache, _h.Audit, _h.Notifications, _h.UnitOfWork)
            .HandleAsync(new DeleteVehicleCommand(civic.Id));

        Assert.True(result.IsSuccess);
        Assert.Empty(_h.Vehicles.Items);
        Assert.Empty(_h.Storage.Files);
    }
}
