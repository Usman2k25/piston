using Piston.Domain.Common;

namespace Piston.Domain.Rentals;

/// <summary>
/// A renter. Not a login: the owner keeps these records. CNIC and phone are private and are
/// never shown on a passport.
/// </summary>
public sealed class Customer : Entity, IOwned
{
    private Customer()
    {
        FullName = null!;
        Phone = null!;
    }

    public Customer(Guid ownerId, string fullName, string phone, string? cnic = null, string? licenceNo = null, string? notes = null, Guid? userId = null)
    {
        OwnerId = Guard.NotEmpty(ownerId, "Owner");
        UserId = userId;
        FullName = null!;
        Phone = null!;
        Set(fullName, phone, cnic, licenceNo, notes);
    }

    public Guid OwnerId { get; private set; }

    /// <summary>The customer's own login, when they registered themselves. Null for walk-in customers the owner typed in.</summary>
    public Guid? UserId { get; private set; }

    public string FullName { get; private set; }

    public string Phone { get; private set; }

    /// <summary>13-digit national ID, stored as entered (e.g. 35202-1234567-1).</summary>
    public string? Cnic { get; private set; }

    public string? LicenceNo { get; private set; }

    public string? Notes { get; private set; }

    public void Update(string fullName, string phone, string? cnic, string? licenceNo, string? notes, DateTimeOffset now)
    {
        Set(fullName, phone, cnic, licenceNo, notes);
        Touch(now);
    }

    private void Set(string fullName, string phone, string? cnic, string? licenceNo, string? notes)
    {
        FullName = Guard.Required(fullName, "Full name", 120);
        Phone = Guard.Required(phone, "Phone", 30);
        Cnic = Guard.Optional(cnic, "CNIC", 20);
        LicenceNo = Guard.Optional(licenceNo, "Licence number", 40);
        Notes = Guard.Optional(notes, "Notes", 2000);
    }
}
