using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KhaledTasks.Api.Infrastructure;

/// <summary>
/// Turns every unhandled exception into an RFC 9457 problem+json response, so clients
/// never receive an HTML error page or a stack trace.
/// </summary>
public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger,
        IHostEnvironment environment)
    {
        _next = next;
        _logger = logger;
        _environment = environment;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception exception)
        {
            await HandleAsync(context, exception);
        }
    }

    private async Task HandleAsync(HttpContext context, Exception exception)
    {
        if (context.Response.HasStarted)
        {
            _logger.LogError(exception, "The response already started, the error cannot be converted to problem details");
            return;
        }

        var problem = Map(exception);
        problem.Instance = context.Request.Path;
        problem.Extensions["traceId"] = context.TraceIdentifier;

        if (problem.Status >= StatusCodes.Status500InternalServerError)
        {
            _logger.LogError(exception, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
        }
        else
        {
            _logger.LogWarning("{Status} for {Method} {Path}: {Message}",
                problem.Status, context.Request.Method, context.Request.Path, exception.Message);
        }

        context.Response.Clear();
        context.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(
            problem,
            options: (System.Text.Json.JsonSerializerOptions?)null,
            contentType: "application/problem+json",
            cancellationToken: context.RequestAborted);
    }

    private ProblemDetails Map(Exception exception)
    {
        switch (exception)
        {
            case ApiException apiException:
            {
                var problem = new ProblemDetails
                {
                    Status = apiException.StatusCode,
                    Title = apiException.Title,
                    Detail = apiException.Message,
                    Type = $"https://httpstatuses.io/{apiException.StatusCode}"
                };

                if (apiException.Extensions is not null)
                {
                    foreach (var (key, value) in apiException.Extensions)
                    {
                        problem.Extensions[key] = value;
                    }
                }

                return problem;
            }

            case DbUpdateConcurrencyException:
                return new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "The resource was modified by another request.",
                    Detail = "Reload the resource and try again.",
                    Type = "https://httpstatuses.io/409"
                };

            case DbUpdateException:
                return new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "The request conflicts with the current data.",
                    Detail = "A database constraint rejected the change.",
                    Type = "https://httpstatuses.io/409"
                };

            default:
                return new ProblemDetails
                {
                    Status = StatusCodes.Status500InternalServerError,
                    Title = "An unexpected error occurred.",
                    Detail = _environment.IsDevelopment()
                        ? exception.ToString()
                        : "The request could not be completed. Quote the traceId when reporting it.",
                    Type = "https://httpstatuses.io/500"
                };
        }
    }
}
