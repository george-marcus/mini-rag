using Microsoft.AspNetCore.Mvc;
using MiniRag.Core.Common;

namespace MiniRag.Api.Hosting;

public static class ResultExtensions
{
    public static IActionResult ToActionResult(this Result result)
    {
        var statusCode = result.Status.ToStatusCode();
        return result.Body is null ? new StatusCodeResult(statusCode) : new ObjectResult(result.Body) { StatusCode = statusCode };
    }

    public static int ToStatusCode(this ResultStatus status) => status switch
    {
        ResultStatus.Ok => StatusCodes.Status200OK,
        ResultStatus.BadRequest => StatusCodes.Status400BadRequest,
        ResultStatus.Unauthorized => StatusCodes.Status401Unauthorized,
        ResultStatus.Forbidden => StatusCodes.Status403Forbidden,
        ResultStatus.NotFound => StatusCodes.Status404NotFound,
        ResultStatus.Locked => StatusCodes.Status423Locked,
        ResultStatus.TooManyRequests => StatusCodes.Status429TooManyRequests,
        _ => StatusCodes.Status500InternalServerError,
    };
}
