using EvidenceFit.App;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace EvidenceFit.Api.Infrastructure;


/// <summary>
/// Maps exceptions to RFC 7807 problem responses. Expected errors get their own status and message;
/// anything else is a 500 with no internals leaked (details go to the log).
/// </summary>
public sealed class ApiExceptionHandler(IProblemDetailsService problems, ILogger<ApiExceptionHandler> log) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception ex, CancellationToken ct)
    {
        var (status, title, detail) = ex switch
        {
            UserFacingException u => (u.StatusCode, "Request could not be completed", u.Message),
            // Shown on every screen until the newer app is installed; nothing was changed (ADR-026).
            EvidenceFit.Infrastructure.Stores.Local.NewerDataFileException n => (StatusCodes.Status409Conflict, "Data file from a newer version", n.Message),
            KeyNotFoundException k => (StatusCodes.Status404NotFound, "Not found", k.Message),
            ArgumentException a => (StatusCodes.Status400BadRequest, "Invalid request", a.Message),
            _ => (StatusCodes.Status500InternalServerError, "Unexpected error", "Something went wrong. The error has been logged."),
        };
        if (status >= 500) log.LogError(ex, "Unhandled exception");

        http.Response.StatusCode = status;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            Exception = ex,
            ProblemDetails = new ProblemDetails { Status = status, Title = title, Detail = detail },
        });
    }
}
