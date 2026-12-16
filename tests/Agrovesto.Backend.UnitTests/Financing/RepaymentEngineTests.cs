using Agrovesto.Backend.Core.Models.Businesses.Input;
using Agrovesto.Backend.Infrastructure.Logic.Services;

namespace Agrovesto.Backend.UnitTests.Financing;

public class RepaymentEngineTests
{
    private readonly RepaymentEngine _engine = new();
    private readonly DateTimeOffset _startDate = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void GenerateSchedule_Daily_UsesConsecutiveDays()
    {
        var schedule = _engine.GenerateSchedule(CreateRequest(RepaymentFrequency.Daily, 3));

        Assert.Equal(_startDate.AddDays(1), schedule[0].DueDate);
        Assert.Equal(_startDate.AddDays(2), schedule[1].DueDate);
        Assert.Equal(_startDate.AddDays(3), schedule[2].DueDate);
    }

    [Fact]
    public void GenerateSchedule_Weekly_UsesConsecutiveWeeks()
    {
        var schedule = _engine.GenerateSchedule(CreateRequest(RepaymentFrequency.Weekly, 3));

        Assert.Equal(_startDate.AddDays(7), schedule[0].DueDate);
        Assert.Equal(_startDate.AddDays(14), schedule[1].DueDate);
        Assert.Equal(_startDate.AddDays(21), schedule[2].DueDate);
    }

    [Fact]
    public void GenerateSchedule_Monthly_UsesConsecutiveMonths()
    {
        var schedule = _engine.GenerateSchedule(CreateRequest(RepaymentFrequency.Monthly, 3));

        Assert.Equal(_startDate.AddMonths(1), schedule[0].DueDate);
        Assert.Equal(_startDate.AddMonths(2), schedule[1].DueDate);
        Assert.Equal(_startDate.AddMonths(3), schedule[2].DueDate);
    }

    [Fact]
    public void GenerateSchedule_Quarterly_UsesThreeMonthIntervals()
    {
        var schedule = _engine.GenerateSchedule(CreateRequest(RepaymentFrequency.Quarterly, 2));

        Assert.Equal(_startDate.AddMonths(3), schedule[0].DueDate);
        Assert.Equal(_startDate.AddMonths(6), schedule[1].DueDate);
    }

    [Fact]
    public void GenerateSchedule_Yearly_UsesConsecutiveYears()
    {
        var schedule = _engine.GenerateSchedule(CreateRequest(RepaymentFrequency.Yearly, 2));

        Assert.Equal(_startDate.AddYears(1), schedule[0].DueDate);
        Assert.Equal(_startDate.AddYears(2), schedule[1].DueDate);
    }

    [Fact]
    public void GenerateSchedule_SetsInstallmentNumbersAmountsAndGraceFlags()
    {
        var request = CreateRequest(RepaymentFrequency.Monthly, 3);
        request.TotalAmount = 1200m;
        request.GracePeriod = _startDate.AddMonths(2);

        var schedule = _engine.GenerateSchedule(request);

        Assert.Equal(new[] { 1, 2, 3 }, schedule.Select(x => x.InstallmentNumber).ToArray());
        Assert.All(schedule, installment => Assert.Equal(400m, installment.Amount));
        Assert.True(schedule[0].IsWithinGracePeriod);
        Assert.True(schedule[1].IsWithinGracePeriod);
        Assert.False(schedule[2].IsWithinGracePeriod);
    }

    private RepaymentEngineRequest CreateRequest(RepaymentFrequency frequency, int duration) => new()
    {
        Frequency = frequency,
        Duration = duration,
        StartDate = _startDate,
        TotalAmount = 1200m
    };
}
