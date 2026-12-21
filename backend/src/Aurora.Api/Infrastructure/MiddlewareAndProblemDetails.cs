using System.Text.Json;
using Aurora.Application.Abstractions;
using Aurora.Domain.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Aurora.Api.Infrastructure;

public sealed class CorrelationAndSecurityMiddleware
{
    public const string CorrelationHeader = "X-Correlation-ID";
    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationAndSecurityMiddleware> _logger;

    public CorrelationAndSecurityMiddleware(
        RequestDelegate next,
        ILogger<CorrelationAndSecurityMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = ResolveSafeCorrelationId(context.Request.Headers[CorrelationHeader].FirstOrDefault());

        context.TraceIdentifier = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[CorrelationHeader] = correlationId;
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["X-Frame-Options"] = "DENY";
            context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            context.Response.Headers["Cross-Origin-Resource-Policy"] = "cross-origin";
            context.Response.Headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
            return Task.CompletedTask;
        });

        // Strip CR/LF explicitly so static analysis (CodeQL cs/log-forging) verifies log safety.
        var logSafeCorrelationId = LogSanitizer.Sanitize(correlationId);
        using (_logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = logSafeCorrelationId }))
        {
            await _next(context);
        }
    }

    public static string ResolveSafeCorrelationId(string? rawHeader)
    {
        if (string.IsNullOrWhiteSpace(rawHeader))
        {
            return Guid.NewGuid().ToString("N");
        }

        var trimmed = rawHeader.Trim();
        if (trimmed.Length <= 64 && trimmed.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            return LogSanitizer.Sanitize(trimmed);
        }

        return Guid.NewGuid().ToString("N");
    }
}

public static class LogSanitizer
{
    public static string Sanitize(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        var cleaned = input
            .Replace(Environment.NewLine, string.Empty, StringComparison.Ordinal)
            .Replace("\r", string.Empty, StringComparison.Ordinal)
            .Replace("\n", string.Empty, StringComparison.Ordinal);

        return cleaned.Length > 128 ? cleaned[..128] : cleaned;
    }

    public static string SanitizeHttpMethod(string? method)
    {
        if (string.IsNullOrWhiteSpace(method))
        {
            return "OTHER";
        }

        return method.Trim().ToUpperInvariant() switch
        {
            "GET" => "GET",
            "POST" => "POST",
            "PUT" => "PUT",
            "PATCH" => "PATCH",
            "DELETE" => "DELETE",
            "HEAD" => "HEAD",
            "OPTIONS" => "OPTIONS",
            _ => "OTHER",
        };
    }
}

public sealed class GlobalProblemDetailsHandler : IExceptionHandler
{
    private readonly ILogger<GlobalProblemDetailsHandler> _logger;

    public GlobalProblemDetailsHandler(ILogger<GlobalProblemDetailsHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            httpContext.Response.StatusCode = 499;
            return true;
        }

        var (statusCode, errorCode, title, detail) = MapException(exception);

        if (statusCode >= 500)
        {
            var safeMethod = LogSanitizer.SanitizeHttpMethod(httpContext.Request.Method);
            var safePath = LogSanitizer.Sanitize(httpContext.Request.Path.Value);
            _logger.LogError(
                "Unhandled platform failure ({ErrorCode}) on {Method} {Path}.",
                errorCode,
                safeMethod,
                safePath);
        }

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Type = $"https://aurora-fx.dev/problems/{errorCode}",
            Instance = httpContext.Request.Path,
        };
        problem.Extensions["errorCode"] = errorCode;
        problem.Extensions["correlationId"] = httpContext.TraceIdentifier;

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(
            problem,
            options: null,
            contentType: "application/problem+json",
            cancellationToken: cancellationToken);
        return true;
    }

    private static (int Status, string Code, string Title, string Detail) MapException(Exception exception) =>
        exception switch
        {
            DomainException dex => dex.Code switch
            {
                "unsupported_currency" => (StatusCodes.Status422UnprocessableEntity, dex.Code, "Unsupported currency", dex.Message),
                "indicator_not_found" => (StatusCodes.Status404NotFound, dex.Code, "Indicator not found", dex.Message),
                _ => (StatusCodes.Status400BadRequest, dex.Code, "Validation error", dex.Message),
            },
            BadHttpRequestException or JsonException => (
                StatusCodes.Status400BadRequest,
                "invalid_request_payload",
                "Invalid request payload",
                "The request payload is malformed or violates the expected schema."),
            ExternalProviderException pex => pex.ErrorCode switch
            {
                ExternalProviderErrorCode.RateLimited => (
                    StatusCodes.Status429TooManyRequests,
                    "upstream_rate_limited",
                    "Upstream rate limit exceeded",
                    "The upstream financial data source temporarily throttled requests."),
                ExternalProviderErrorCode.Timeout => (
                    StatusCodes.Status504GatewayTimeout,
                    "upstream_timeout",
                    "Upstream provider timed out",
                    "The upstream financial data source did not respond within the permitted deadline."),
                ExternalProviderErrorCode.UnsupportedSymbol => (
                    StatusCodes.Status422UnprocessableEntity,
                    "unsupported_symbol",
                    "Unsupported financial symbol",
                    pex.Message),
                _ => (
                    StatusCodes.Status503ServiceUnavailable,
                    "upstream_unavailable",
                    "Financial data temporarily unavailable",
                    "Authorized financial data providers are temporarily unavailable and no valid cached snapshot exists."),
            },
            _ => (
                StatusCodes.Status500InternalServerError,
                "internal_error",
                "Unexpected platform error",
                "An unexpected error occurred while processing the request."),
        };
}
