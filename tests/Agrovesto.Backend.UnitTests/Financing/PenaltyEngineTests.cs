using Agrovesto.Backend.Infrastructure.Entities.Businesses;
using Agrovesto.Backend.Infrastructure.Logic.Services;

namespace Agrovesto.Backend.UnitTests.Financing;

public class PenaltyEngineTests
{
    private readonly PenaltyEngine _engine = new();
    private readonly DateTimeOffset _dueDate = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CalculatePenalty_ReturnsZero_BeforeDueDate()
    {
        var penalty = _engine.CalculatePenalty(CreatePolicy(), CreateSchedule(), _dueDate.AddDays(-1));

        Assert.Equal(0m, penalty);
    }

    [Fact]
    public void CalculatePenalty_ReturnsZero_DuringGracePeriod()
    {
        var penalty = _engine.CalculatePenalty(CreatePolicy(), CreateSchedule(), _dueDate.AddDays(2));

        Assert.Equal(0m, penalty);
    }

    [Fact]
    public void CalculatePenalty_ReturnsZero_AtGracePeriodEnd()
    {
        var penalty = _engine.CalculatePenalty(CreatePolicy(), CreateSchedule(), _dueDate.AddDays(3));

        Assert.Equal(0m, penalty);
    }

    [Fact]
    public void CalculatePenalty_ChargesFlatFeePlusDailyInterest_AfterGracePeriod()
    {
        var penalty = _engine.CalculatePenalty(CreatePolicy(), CreateSchedule(), _dueDate.AddDays(4));

        Assert.Equal(60m, penalty);
    }

    [Fact]
    public void CalculatePenalty_AppliesMaximumCap()
    {
        var policy = CreatePolicy();
        policy.MaxPenaltyCap = 55m;

        var penalty = _engine.CalculatePenalty(policy, CreateSchedule(), _dueDate.AddDays(10));

        Assert.Equal(55m, penalty);
    }

    [Fact]
    public void CalculatePenalty_UsesOnlyChargeableDays()
    {
        var policy = CreatePolicy();
        policy.GracePeriodDays = 5;

        var penalty = _engine.CalculatePenalty(policy, CreateSchedule(), _dueDate.AddDays(10));

        Assert.Equal(100m, penalty);
    }

    private RepaymentSchedule CreateSchedule() => new()
    {
        DueDate = _dueDate,
        Amount = 1000m
    };

    private static PenaltyPolicy CreatePolicy() => new()
    {
        FlatFee = 50m,
        DailyInterestRate = 0.01m,
        MaxPenaltyCap = 1000m,
        GracePeriodDays = 3,
        IsActive = true
    };
}
