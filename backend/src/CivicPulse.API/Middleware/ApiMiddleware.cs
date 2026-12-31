using System.Diagnostics;
using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Domain.Exceptions;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.API.Middleware;

/// <summary>
/// Converts every exception into an RFC 7807 ProblemDetails response. Internal exception details are logged
/// server-side but never returned to clients for unexpected failures.
/// </summary>
public sealed class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client disconnected; there is nobody left to write a response to.
        }
        catch (Exception exception)
        {
            if (context.Response.HasStarted)
            {
                logger.LogError(exception, "An exception occurred after the response had already started.");
                throw;
            }

            await WriteProblemAsync(context, exception);
        }
    }

    private async Task WriteProblemAsync(HttpContext context, Exception exception)
    {
        var (status, title, detail, errors) = Map(exception);

        if (status >= StatusCodes.Status500InternalServerError)
        {
            logger.LogError(
                exception,
                "Unhandled exception while processing {Method} {Path} (traceId: {TraceId}).",
                context.Request.Method,
                context.Request.Path,
                context.TraceIdentifier);
        }
        else
        {
            logger.LogWarning(
                "Request {Method} {Path} failed with status {Status}: {Message}",
                context.Request.Method,
                context.Request.Path,
                status,
                exception.Message);
        }

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = context.Request.Path,
            Type = $"https://httpstatuses.io/{status}"
        };
        problem.Extensions["traceId"] = Activity.Current?.Id ?? context.TraceIdentifier;
        if (errors is not null)
        {
            problem.Extensions["errors"] = errors;
        }

        context.Response.Clear();
        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json");
    }

    private static (int Status, string Title, string Detail, IDictionary<string, string[]>? Errors) Map(Exception exception) => exception switch
    {
        ValidationException validation => (
            StatusCodes.Status400BadRequest,
            "Validation failed",
            "One or more validation errors occurred.",
            ToErrors(validation)),
        InvalidStatusTransitionException invalid => (StatusCodes.Status409Conflict, "Invalid status transition", invalid.Message, null),
        DomainException domain => (StatusCodes.Status400BadRequest, "Business rule violation", domain.Message, null),
        BadRequestException badRequest => (StatusCodes.Status400BadRequest, "Bad request", badRequest.Message, null),
        UnauthorizedException unauthorized => (StatusCodes.Status401Unauthorized, "Unauthorized", unauthorized.Message, null),
        ForbiddenException forbidden => (StatusCodes.Status403Forbidden, "Forbidden", forbidden.Message, null),
        NotFoundException notFound => (StatusCodes.Status404NotFound, "Not found", notFound.Message, null),
        ConflictException conflict => (StatusCodes.Status409Conflict, "Conflict", conflict.Message, null),
        DbUpdateConcurrencyException => (
            StatusCodes.Status409Conflict,
            "Conflict",
            "The resource was modified by someone else. Please refresh and try again.",
            null),
        BadHttpRequestException badHttpRequest => (
            badHttpRequest.StatusCode,
            "Bad request",
            "The request could not be processed.",
            null),
        _ => (
            StatusCodes.Status500InternalServerError,
            "Internal server error",
            "An unexpected error occurred. Please try again later.",
            null)
    };

    private static IDictionary<string, string[]> ToErrors(ValidationException exception) =>
        exception.Errors
            .GroupBy(error => ToCamelCase(error.PropertyName))
            .ToDictionary(
                group => group.Key,
                group => group.Select(error => error.ErrorMessage).Distinct().ToArray());

    private static string ToCamelCase(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "request";
        }

        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}

/// <summary>Adds baseline security headers to every response.</summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            headers["Cross-Origin-Resource-Policy"] = "same-origin";

            if (context.Request.Path.StartsWithSegments("/api"))
            {
                headers["Cache-Control"] = "no-store";
            }

            return Task.CompletedTask;
        });

        return next(context);
    }
}
