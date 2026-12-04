using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using AllTech.Shared.Exceptions;

namespace AllTech.Shared.Middlewares;

/// <summary>
/// Central unhandled-exception handler. Returns a RFC 7807 problem document
/// and keeps the API from leaking stack traces to clients.
/// </summary>
public class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is DomainException domain)
        {
            var domainProblem = new ProblemDetails
            {
                Status = domain.StatusCode,
                Title = domain.Message,
                Type = "https://tools.ietf.org/html/rfc7807",
                Detail = domain.Message
            };
            domainProblem.Extensions["code"] = domain.Code;
            domainProblem.Extensions["traceId"] = httpContext.TraceIdentifier;

            httpContext.Response.StatusCode = domain.StatusCode;
            await httpContext.Response.WriteAsJsonAsync(domainProblem, cancellationToken);
            return true;
        }

        logger.LogError(exception, "Unhandled exception for {TraceId}", httpContext.TraceIdentifier);

        // Never leak internal exception details (stack traces, connection strings,
        // Npgsql internals) outside Development.
        var showDetails = httpContext.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment();

        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "An unexpected error occurred.",
            Type = "https://tools.ietf.org/html/rfc7807",
            Detail = showDetails ? exception.Message : null
        };
        problem.Extensions["traceId"] = httpContext.TraceIdentifier;

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);

        return true;
    }
}