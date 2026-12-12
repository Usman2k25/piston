using Piston.Domain.Common;

namespace Piston.Domain.Rentals;

public enum PaymentMethod
{
    Cash,
    BankTransfer,
    Other,
    Card,
    JazzCash,
    Easypaisa,
}

/// <summary>What a payment is for. Deposits are held (not income); refunds reduce income.</summary>
public enum PaymentKind
{
    Deposit,
    Rent,
    Extra,
    Refund,
}

/// <summary>Money received (or refunded) on a booking. Recorded by hand by the owner, or paid online by the customer (mock gateway).</summary>
public sealed class RentalPayment : Entity
{
    private RentalPayment()
    {
    }

    internal RentalPayment(Guid bookingId, DateOnly date, Money amount, PaymentMethod method, PaymentKind kind, string? reference)
    {
        if (amount == Money.Zero)
        {
            throw new DomainException("must_be_positive", "Payment amount must be greater than zero.");
        }

        BookingId = bookingId;
        Date = date;
        Amount = amount;
        Method = method;
        Kind = kind;
        Reference = Guard.Optional(reference, "Reference", 100);
    }

    public Guid BookingId { get; private set; }

    public DateOnly Date { get; private set; }

    public Money Amount { get; private set; }

    public PaymentMethod Method { get; private set; }

    public PaymentKind Kind { get; private set; }

    public string? Reference { get; private set; }
}
