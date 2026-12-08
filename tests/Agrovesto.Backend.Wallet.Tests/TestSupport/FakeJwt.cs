using System.Text;
using Microsoft.AspNetCore.Http;

namespace Agrovesto.Backend.Wallet.Tests.TestSupport;

/// <summary>
/// Builds an unsigned, structurally valid JWT for controller tests.
/// </summary>
/// <remarks>
/// <c>BaseController.CurrentUserId</c> does not validate the token - it only checks that the
/// header can be *read* as a JWT (<c>JsonWebTokenHandler.CanReadToken</c>) and then reads the
/// <c>sub</c> claim. Signature validation is the JWT bearer middleware's job, which is not in
/// the unit-test path. So a three-segment token with any signature segment is enough.
/// </remarks>
internal static class FakeJwt
{
    public static string ForUser(string userId) =>
        FromPayload($"{{\"sub\":\"{userId}\"}}");

    public static string FromPayload(string payloadJson) =>
        $"{Segment("{\"alg\":\"HS256\",\"typ\":\"JWT\"}")}.{Segment(payloadJson)}.{Segment("not-a-real-signature")}";

    /// <summary>An accessor whose request carries <c>Authorization: Bearer &lt;jwt&gt;</c>, or no header when <paramref name="userId"/> is null.</summary>
    public static HttpContextAccessor AccessorFor(string? userId)
    {
        var httpContext = new DefaultHttpContext();

        if (!string.IsNullOrEmpty(userId))
            httpContext.Request.Headers.Authorization = $"Bearer {ForUser(userId)}";

        return new HttpContextAccessor { HttpContext = httpContext };
    }

    private static string Segment(string json) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(json))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
