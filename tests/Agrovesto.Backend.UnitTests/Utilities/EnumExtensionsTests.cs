using Agrovesto.Backend.Core.Models.Businesses.Input;
using Agrovesto.Backend.Infrastructure.Utilities;

namespace Agrovesto.Backend.UnitTests.Utilities;

public class EnumExtensionsTests
{
    [Theory]
    [InlineData("Agent  One", "agent one", true)]
    [InlineData("Agent   One", "Agent One", true)]
    [InlineData("Agent One", "Agent Two", false)]
    [InlineData(null, null, true)]
    [InlineData(null, "", true)]
    [InlineData("", "Agent", false)]
    public void NamesMatch_NormalizesWhitespaceAndCase(string first, string second, bool expected)
    {
        Assert.Equal(expected, EnumExtensions.NamesMatch(first, second));
    }

    [Fact]
    public void GetDisplayName_ReturnsDisplayAttribute_WhenPresent()
    {
        Assert.Equal("Not Set", EnumExtensions.GetDisplayName(RepaymentFrequency.NA));
        Assert.Equal("Daily", EnumExtensions.GetDisplayName(RepaymentFrequency.Daily));
    }

    [Fact]
    public void GetDisplayName_ReturnsEnumName_WhenDisplayAttributeIsAbsent()
    {
        Assert.Equal(nameof(DayOfWeek.Monday), EnumExtensions.GetDisplayName(DayOfWeek.Monday));
    }
}
