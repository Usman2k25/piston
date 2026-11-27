using Piston.Application.Common;
using Piston.Application.Costs;
using Piston.Application.Passports;
using Piston.Domain.Common;
using Piston.Domain.Documents;
using Piston.Domain.Passports;
using Piston.Domain.Records;

namespace Piston.Application.Tests.Passports;

public class PassportHandlerTests
{
    private readonly Harness _h = new();

    private CreatePassportHandler Create(Guid? user = null) => new(
        new CreatePassportValidator(_h.Clock), _h.User(user), _h.Vehicles, _h.Documents, _h.Passports,
        new FakeQrCodeGenerator(), new FakeAppLinks(), _h.Audit, _h.UnitOfWork, _h.Clock);

    private GetPublicPassportHandler Public() => new(
        new PublicPassportBuilder(_h.Passports, _h.Vehicles, _h.Records, _h.Documents, new CostSummaryService(_h.Records, _h.Clock), _h.Storage, _h.Clock),
        _h.Audit, _h.UnitOfWork);

    private static CreatePassportCommand Share(Guid car, params PassportSection[] sections) => new(car, sections, [], null);

    [Fact]
    public async Task Only_the_hash_of_the_token_is_stored_and_the_link_carries_the_token()
    {
        var car = _h.AddCivic();

        var created = (await Create().HandleAsync(Share(car.Id, PassportSection.Profile))).Value;

        var stored = Assert.Single(_h.Passports.Items);
        Assert.NotEqual(created.Token, stored.TokenHash);
        Assert.Equal(PassportToken.Hash(created.Token), stored.TokenHash);
        Assert.Equal(64, stored.TokenHash.Length);                   // hex SHA-256
        Assert.True(created.Token.Length >= 43);                       // 32 bytes as Base64Url
        Assert.EndsWith("/p/" + created.Token, created.Url);
        Assert.NotEmpty(created.QrPngBase64);
    }

    [Fact]
    public async Task The_public_view_contains_only_the_chosen_sections()
    {
        var car = _h.AddCivic();
        _h.Records.Add(new Expense(car.Id, new DateOnly(2026, 11, 2), ExpenseCategory.Insurance, Money.Of(30_000)));
        var created = (await Create().HandleAsync(Share(car.Id, PassportSection.Profile, PassportSection.ServiceHistory))).Value;

        var view = (await Public().HandleAsync(new GetPublicPassportQuery(created.Token))).Value;

        Assert.NotNull(view.Vehicle);
        Assert.NotNull(view.Services);
        Assert.Null(view.Expenses);
        Assert.Null(view.Costs);
        Assert.Null(view.Documents);
        Assert.Contains("entered by the owner", view.Notice);
    }

    [Fact]
    public async Task A_revoked_or_expired_token_is_not_found()
    {
        var car = _h.AddCivic();
        var revoked = (await Create().HandleAsync(Share(car.Id, PassportSection.Profile))).Value;
        var expiring = (await Create().HandleAsync(new CreatePassportCommand(car.Id, [PassportSection.Profile], [], _h.Clock.Today))).Value;
        await new RevokePassportHandler(_h.User(), _h.Vehicles, _h.Passports, _h.Audit, _h.UnitOfWork, _h.Clock)
            .HandleAsync(new RevokePassportCommand(revoked.Share.Id));

        var beforeExpiry = await Public().HandleAsync(new GetPublicPassportQuery(expiring.Token));
        _h.Clock.UtcNow = _h.Clock.UtcNow.AddDays(2);

        Assert.Equal(ErrorType.NotFound, (await Public().HandleAsync(new GetPublicPassportQuery(revoked.Token))).Error?.Type);
        Assert.True(beforeExpiry.IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await Public().HandleAsync(new GetPublicPassportQuery(expiring.Token))).Error?.Type);
        Assert.Equal(ErrorType.NotFound, (await Public().HandleAsync(new GetPublicPassportQuery("made-up-token"))).Error?.Type);
    }

    [Fact]
    public async Task Documents_of_another_car_cannot_be_shared()
    {
        var mine = _h.AddCivic();
        var other = _h.AddCivic();
        var foreign = new Document(_h.Owner, other.Id, "invoice.pdf", "application/pdf", 1000, "k/invoice.pdf", DocumentType.Invoice, _h.Clock.UtcNow);
        _h.Documents.Add(foreign);

        var result = await Create().HandleAsync(new CreatePassportCommand(mine.Id, [PassportSection.Documents], [foreign.Id], null));

        Assert.Equal(ErrorType.NotFound, result.Error?.Type);
        Assert.Empty(_h.Passports.Items);
    }

    [Fact]
    public async Task Only_the_owner_can_revoke()
    {
        var car = _h.AddCivic();
        var created = (await Create().HandleAsync(Share(car.Id, PassportSection.Profile))).Value;

        var result = await new RevokePassportHandler(_h.User(_h.Stranger), _h.Vehicles, _h.Passports, _h.Audit, _h.UnitOfWork, _h.Clock)
            .HandleAsync(new RevokePassportCommand(created.Share.Id));

        Assert.Equal(ErrorType.NotFound, result.Error?.Type);
        Assert.Null(_h.Passports.Items[0].RevokedAt);
    }
}
