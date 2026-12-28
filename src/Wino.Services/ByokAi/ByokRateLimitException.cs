#nullable enable
using System;
using System.Net;

namespace Wino.Services.ByokAi;

public sealed class ByokRateLimitException(string message, HttpStatusCode statusCode, TimeSpan? retryAfter = null)
    : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;

    public TimeSpan? RetryAfter { get; } = retryAfter;
}
