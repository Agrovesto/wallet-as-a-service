using System.Diagnostics;
using Agrovesto.Backend.Core.Observability;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Agrovesto.Backend.API.Observability;

public sealed class ApiMetricsFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var startedAt = Stopwatch.GetTimestamp();
        var outcome = "success";

        try
        {
            var result = await next();
            var statusCode = result.HttpContext.Response.StatusCode;

            outcome = statusCode >= 500
                ? "error"
                : statusCode >= 400
                    ? "failure"
                    : "success";

            if (result.Exception is not null)
                outcome = "exception";

            return result;
        }
        catch
        {
            outcome = "exception";
            throw;
        }
        finally
        {
            var controller = context.ActionDescriptor.RouteValues.TryGetValue("controller", out var controllerValue)
                ? controllerValue?.ToString() ?? context.Controller.GetType().Name
                : context.Controller.GetType().Name;
            var action = context.ActionDescriptor.RouteValues.TryGetValue("action", out var actionValue)
                ? actionValue?.ToString() ?? "unknown"
                : context.ActionDescriptor.DisplayName ?? "unknown";

            var statusCode = context.HttpContext.Response.StatusCode;
            if (outcome == "exception" && statusCode < 400)
                statusCode = StatusCodes.Status500InternalServerError;

            NomaosMetrics.RecordApiRequest(
                controller,
                action,
                outcome,
                statusCode,
                Stopwatch.GetElapsedTime(startedAt).TotalSeconds);
        }
    }
}
