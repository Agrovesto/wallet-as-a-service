using Agrovesto.Backend.Core.CoreUtils;
using Agrovesto.Backend.Core.Models.Businesses.Input;

namespace Agrovesto.Backend.UnitTests.Utilities;

public class CoreExtensionsTests
{
    [Fact]
    public void ToEnum_ParsesCaseInsensitively()
    {
        var result = "daily".ToEnum<RepaymentFrequency>();

        Assert.Equal(RepaymentFrequency.Daily, result);
    }

    [Fact]
    public void ToEnum_Throws_ForInvalidValue()
    {
        Assert.Throws<ArgumentException>(() => "not-a-frequency".ToEnum<RepaymentFrequency>());
    }

    [Fact]
    public void GetInnerMessage_ReturnsDeepestExceptionMessage()
    {
        var exception = new Exception("outer", new Exception("middle", new Exception("inner")));

        Assert.Equal("inner", exception.GetInnerMessage());
    }

    [Fact]
    public void GetInnerMessage_ReturnsNull_ForNullInput()
    {
        Exception exception = null!;

        Assert.Null(exception.GetInnerMessage());
    }
}
