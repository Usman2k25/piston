using Piston.Domain.Common;

namespace Piston.Domain.Tests.Common;

public class ValueObjectTests
{
    [Fact]
    public void Money_with_the_same_amount_is_equal()
    {
        Assert.Equal(Money.Of(1500), Money.Of(1500.00m));
    }

    [Fact]
    public void Money_rounds_to_two_decimals()
    {
        Assert.Equal(10.13m, Money.Of(10.125m).Amount);
    }

    [Fact]
    public void Money_cannot_be_negative()
    {
        var ex = Assert.Throws<DomainException>(() => Money.Of(-1));
        Assert.Equal("negative_money", ex.Code);
    }

    [Fact]
    public void Money_adds_and_multiplies()
    {
        Assert.Equal(Money.Of(3500), Money.Of(1000) + Money.Of(2500));
        Assert.Equal(Money.Of(7500), Money.Of(2500) * 3);
    }

    [Fact]
    public void Money_sum_of_nothing_is_zero()
    {
        Assert.Equal(Money.Zero, Money.Sum([]));
    }

    [Fact]
    public void Kilometres_cannot_be_negative()
    {
        Assert.Throws<DomainException>(() => Kilometres.Of(-5));
    }

    [Fact]
    public void Distance_between_readings_can_be_negative_for_a_rollback()
    {
        Assert.Equal(-200, Kilometres.Between(Kilometres.Of(50_000), Kilometres.Of(49_800)));
    }
}
