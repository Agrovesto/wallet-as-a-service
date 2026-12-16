using Agrovesto.Backend.Infrastructure.Logic.Services;

namespace Agrovesto.Backend.UnitTests.Financing;

public class RepaymentAllocationEngineTests
{
    private readonly RepaymentAllocationEngine _engine = new();

    [Theory]
    [InlineData(1000, 100, 200, 500, 100, 200, 500)]
    [InlineData(150, 100, 200, 500, 100, 50, 0)]
    [InlineData(50, 100, 200, 500, 50, 0, 0)]
    [InlineData(1000, 0, 0, 500, 0, 0, 500)]
    [InlineData(2000, 100, 200, 500, 100, 200, 500)]
    [InlineData(0, 100, 200, 500, 0, 0, 0)]
    public void Allocate_AppliesPenaltyThenInterestThenPrincipal(
        decimal payment,
        decimal penalty,
        decimal interest,
        decimal principal,
        decimal expectedPenalty,
        decimal expectedInterest,
        decimal expectedPrincipal)
    {
        var allocation = _engine.Allocate(payment, penalty, interest, principal);

        Assert.Equal(expectedPenalty, allocation.PenaltyPortion);
        Assert.Equal(expectedInterest, allocation.InterestPortion);
        Assert.Equal(expectedPrincipal, allocation.PrincipalPortion);
    }
}
