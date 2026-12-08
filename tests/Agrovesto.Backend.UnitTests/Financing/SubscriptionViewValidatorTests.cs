using Agrovesto.Backend.Core.Models.Businesses.Input;
using Agrovesto.Backend.Infrastructure.Entities.Businesses;
using Agrovesto.Backend.Infrastructure.Utilities;

namespace Agrovesto.Backend.UnitTests.Financing;

public class SubscriptionViewValidatorTests
{
    [Theory]
    [InlineData(SubscriptionView.PendingApproval, SubscriptionStatus.PendingApproval, true)]
    [InlineData(SubscriptionView.PendingApproval, SubscriptionStatus.Approved, false)]
    [InlineData(SubscriptionView.Approved, SubscriptionStatus.Approved, true)]
    [InlineData(SubscriptionView.PendingCommitment, SubscriptionStatus.PendingCommitment, true)]
    [InlineData(SubscriptionView.CommitmentPaid, SubscriptionStatus.CommitmentPaid, true)]
    [InlineData(SubscriptionView.InputReleaseRequest, SubscriptionStatus.PendingReleaseApproval, true)]
    [InlineData(SubscriptionView.PendingDisbursement, SubscriptionStatus.PendingDisbursement, true)]
    [InlineData(SubscriptionView.Active, SubscriptionStatus.Disbursed, true)]
    [InlineData(SubscriptionView.Active, SubscriptionStatus.PartiallyDisbursed, true)]
    [InlineData(SubscriptionView.Active, SubscriptionStatus.Active, true)]
    [InlineData(SubscriptionView.InputReleased, SubscriptionStatus.Active, true)]
    [InlineData(SubscriptionView.Completed, SubscriptionStatus.Completed, true)]
    [InlineData(SubscriptionView.Defaulted, SubscriptionStatus.Defaulted, true)]
    [InlineData(SubscriptionView.Rejected, SubscriptionStatus.Rejected, true)]
    [InlineData(SubscriptionView.Rejected, SubscriptionStatus.Approved, false)]
    public void Matches_UsesSubscriptionStatus(
        SubscriptionView view,
        SubscriptionStatus status,
        bool expected)
    {
        var subscription = CreateSubscription(status, repaymentRequired: true);

        var result = SubscriptionViewValidator.Matches(view, subscription);

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(SubscriptionStatus.Disbursed)]
    [InlineData(SubscriptionStatus.Active)]
    public void Matches_CompletedIncludesDisbursedOrActive_WhenRepaymentIsNotRequired(SubscriptionStatus status)
    {
        var subscription = CreateSubscription(status, repaymentRequired: false);

        var result = SubscriptionViewValidator.Matches(SubscriptionView.Completed, subscription);

        Assert.True(result);
    }

    [Theory]
    [InlineData(SubscriptionStatus.Disbursed)]
    [InlineData(SubscriptionStatus.Active)]
    public void Matches_CompletedExcludesDisbursedOrActive_WhenRepaymentIsRequired(SubscriptionStatus status)
    {
        var subscription = CreateSubscription(status, repaymentRequired: true);

        var result = SubscriptionViewValidator.Matches(SubscriptionView.Completed, subscription);

        Assert.False(result);
    }

    [Fact]
    public void Matches_AllReturnsTrue()
    {
        var subscription = CreateSubscription(SubscriptionStatus.Rejected, repaymentRequired: true);

        Assert.True(SubscriptionViewValidator.Matches(SubscriptionView.All, subscription));
    }

    private static InputPackageSubscription CreateSubscription(SubscriptionStatus status, bool repaymentRequired) => new()
    {
        Status = status,
        InputPackage = new InputPackage { RepaymentRequired = repaymentRequired }
    };
}
