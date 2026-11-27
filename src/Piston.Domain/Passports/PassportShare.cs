using Piston.Domain.Common;

namespace Piston.Domain.Passports;

/// <summary>Parts of a car's history an owner can choose to show on a passport.</summary>
public enum PassportSection
{
    Profile,
    OdometerHistory,
    FuelEconomy,
    ServiceHistory,
    Expenses,
    OwnershipCosts,
    Documents,
}

/// <summary>
/// A read-only link a buyer can open. Only the SHA-256 hash of the token is stored, so a database
/// leak cannot be turned into working links. Expires or can be revoked at any time.
/// </summary>
public sealed class PassportShare : Entity
{
    private PassportShare()
    {
        TokenHash = null!;
    }

    public PassportShare(
        Guid vehicleId,
        string tokenHash,
        IEnumerable<PassportSection> includedSections,
        IEnumerable<Guid> includedDocumentIds,
        DateTimeOffset? expiresAt)
    {
        var sections = includedSections.Distinct().ToList();
        if (sections.Count == 0)
        {
            throw new DomainException("no_sections", "Choose at least one section to share.");
        }

        VehicleId = Guard.NotEmpty(vehicleId, "Vehicle");
        TokenHash = Guard.Required(tokenHash, "Token hash", 128);
        IncludedSections = sections;
        IncludedDocumentIds = includedDocumentIds.Distinct().ToList();
        ExpiresAt = expiresAt;
    }

    public Guid VehicleId { get; private set; }

    public string TokenHash { get; private set; }

    public List<PassportSection> IncludedSections { get; private set; } = [];

    public List<Guid> IncludedDocumentIds { get; private set; } = [];

    public DateTimeOffset? ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && (ExpiresAt is null || ExpiresAt > now);

    public bool Includes(PassportSection section) => IncludedSections.Contains(section);

    public void Revoke(DateTimeOffset now)
    {
        if (RevokedAt is null)
        {
            RevokedAt = now;
            Touch(now);
        }
    }
}
