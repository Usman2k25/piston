using Piston.Application.Common;

namespace Piston.Infrastructure.Services;

/// <summary>
/// A pretend payment provider so the whole pay-and-receipt flow can be tried without real money.
/// Approves every payment except the test card ending 0002 and wallet numbers ending 0000 (so a declined payment can be shown).
/// </summary>
public sealed class MockPaymentGateway(IClock clock) : IPaymentGateway
{
    public async Task<GatewayResult> ChargeAsync(GatewayCharge charge, CancellationToken cancellationToken = default)
    {
        await Task.Delay(600, cancellationToken); // feels like a real gateway
        var reference = $"TXN-{clock.UtcNow:yyyyMMdd}-{Random.Shared.Next(100000, 999999)}";
        var declined = charge.CardLast4 == "0002" || (charge.WalletNumber?.EndsWith("0000", StringComparison.Ordinal) ?? false);
        return declined
            ? new GatewayResult(false, reference, "The payment was declined by the bank (test card). Try another method.")
            : new GatewayResult(true, reference, null);
    }
}
