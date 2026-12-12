namespace Piston.Application.Common;

/// <summary>
/// One use case that changes something. Every feature handler implements this (or
/// <see cref="IQueryHandler{TQuery,TResult}"/>), so controllers all look the same.
/// </summary>
public interface ICommandHandler<in TCommand, TResult>
{
    Task<TResult> HandleAsync(TCommand command, CancellationToken cancellationToken = default);
}

/// <summary>One use case that only reads.</summary>
public interface IQueryHandler<in TQuery, TResult>
{
    Task<TResult> HandleAsync(TQuery query, CancellationToken cancellationToken = default);
}

/// <summary>The current time. Handlers use this instead of DateTime.Now so tests can freeze time.</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }

    DateOnly Today { get; }
}

/// <summary>Who is calling, read from the JWT. Handlers use <see cref="UserId"/> for every ownership check.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    /// <summary>The caller's id. Throws if nobody is signed in (controllers are [Authorize]d, so that is a bug).</summary>
    Guid UserId { get; }

    bool IsInRole(string role);
}

/// <summary>Saves everything the repositories changed in one database transaction.</summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Records "who did what" (written in the same save as the change itself).</summary>
public interface IAuditLog
{
    void Record(string entityType, Guid entityId, string action, Guid? vehicleId = null);
}

/// <summary>What the mock payment gateway is asked to charge.</summary>
public sealed record GatewayCharge(Piston.Domain.Rentals.PaymentMethod Method, decimal Amount, string Payer, string? CardLast4, string? WalletNumber);

public sealed record GatewayResult(bool Approved, string Reference, string? Message);

/// <summary>
/// Port for taking an online payment. The only implementation is a mock (no real money moves): it approves
/// everything except the test card 4000 0000 0000 0002 and wallet numbers ending in 0000.
/// </summary>
public interface IPaymentGateway
{
    Task<GatewayResult> ChargeAsync(GatewayCharge charge, CancellationToken cancellationToken = default);
}
