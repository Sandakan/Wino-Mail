#nullable enable
using System;
using Wino.Core.Domain.Enums;

namespace Wino.Core.Domain.Models.Ai;

public static class ByokAiConstants
{
    public static readonly Guid SyntheticWinoAccountId = new("4b594f4b-4149-4000-8000-57494e4f4149");
    public const string DefaultFastModel = "gemini-2.5-flash";
    public const string DefaultQualityModel = "gemini-2.5-flash";
    public const int DefaultRequestsPerMinuteLimit = 10;
    public const int DefaultMaxConcurrency = 2;
    public const int MinRequestsPerMinuteLimit = 1;
    public const int MaxRequestsPerMinuteLimit = 10000;
    public const int MinMaxConcurrency = 1;
    public const int MaxMaxConcurrency = 32;
    public const string SecureStoreScope = "byok-ai";
    public const string GeminiApiKeyAccount = "gemini-api-key";
    public const string TextOnlyErrorCode = "BYOK_TEXT_ONLY";
}

public sealed record ByokAiSettings(
    bool IsEnabled,
    ByokAiProviderType Provider,
    string FastModel,
    string QualityModel,
    int RequestsPerMinuteLimit,
    int MaxConcurrency);

public sealed record ByokAiProviderOption(
    ByokAiProviderType Provider,
    string DisplayName);

public sealed record ByokConnectionTestResult(
    bool IsSuccess,
    string? Message);
