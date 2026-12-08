using Agrovesto.Backend.Core.CoreUtils;
using Agrovesto.Backend.Core.Models.Businesses.Input;

namespace Agrovesto.Backend.UnitTests.Responses;

public class ApiResponseTests
{
    [Fact]
    public void Success_SetsResponseDataAndTraceId()
    {
        var response = ApiResponse<string>.Success("payload", "code", traceId: "trace-1");

        Assert.True(response.Succeeded);
        Assert.Equal("payload", response.Data);
        Assert.Equal("trace-1", response.TraceId);
        Assert.Equal(Constants.ResponseCodes.Success, response.Code);
    }

    [Fact]
    public void Fail_SetsFailureDataAndTraceId()
    {
        var response = ApiResponse<string>.Fail("declined", "code", "trace-1", "details");

        Assert.False(response.Succeeded);
        Assert.Equal("declined", response.Message);
        Assert.Equal("details", response.Data);
        Assert.Equal("trace-1", response.TraceId);
        Assert.Equal(Constants.ResponseCodes.Failed, response.Code);
    }

    [Fact]
    public void ValidationFail_IncludesFieldErrors()
    {
        var errors = new Dictionary<string, string[]>
        {
            ["Amount"] = new[] { "Amount is required" }
        };

        var response = ApiResponse<string>.ValidationFail("invalid", "code", errors, "trace-1");

        Assert.False(response.Succeeded);
        Assert.Same(errors, response.Errors);
        Assert.Equal("trace-1", response.TraceId);
    }

    [Fact]
    public void SuccessPaged_CopiesPaginationMetadata()
    {
        var page = new PagedResult<string>
        {
            Data = new List<string> { "one", "two" },
            Count = 21,
            PageNumber = 2,
            PageSize = 10
        };

        var response = ApiResponse<List<string>>.SuccessPaged(page, traceId: "trace-1");

        Assert.True(response.Succeeded);
        Assert.Same(page.Data, response.Data);
        Assert.Equal(21, response.Count);
        Assert.Equal(2, response.PageNumber);
        Assert.Equal(10, response.PageSize);
        Assert.Equal(3, response.TotalPages);
        Assert.Equal("trace-1", response.TraceId);
    }
}
