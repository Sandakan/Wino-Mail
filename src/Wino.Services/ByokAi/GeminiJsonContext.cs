#nullable enable
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Wino.Mail.Api.Contracts.Ai;
using Wino.Mail.Api.Contracts.Assistant;
using Wino.Mail.Contracts.Content;

namespace Wino.Services.ByokAi;

internal sealed record GeminiGenerateContentRequest(
    List<GeminiContent> Contents,
    GeminiContent? SystemInstruction = null,
    GeminiGenerationConfig? GenerationConfig = null);

internal sealed record GeminiContent(
    List<GeminiPart> Parts,
    string? Role = null);

internal sealed record GeminiPart(string Text);

internal sealed record GeminiGenerationConfig(
    double? Temperature = null,
    string? ResponseMimeType = null,
    int? MaxOutputTokens = null);

internal sealed record GeminiGenerateContentResponse(
    List<GeminiCandidate>? Candidates,
    GeminiErrorDetail? Error = null);

internal sealed record GeminiCandidate(GeminiContent? Content);

internal sealed record GeminiErrorEnvelope(GeminiErrorDetail? Error);

internal sealed record GeminiErrorDetail(int? Code, string? Message, string? Status);

internal sealed record ByokTranslationPayload(
    string? DetectedSourceLanguage,
    List<MailTranslation>? Translations);

internal sealed record ByokRewritePayload(string? Html);

[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Web,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(GeminiGenerateContentRequest))]
[JsonSerializable(typeof(GeminiGenerateContentResponse))]
[JsonSerializable(typeof(GeminiErrorEnvelope))]
[JsonSerializable(typeof(ByokTranslationPayload))]
[JsonSerializable(typeof(ByokRewritePayload))]
[JsonSerializable(typeof(List<MailContentSegment>))]
[JsonSerializable(typeof(AssistantReadRequest))]
[JsonSerializable(typeof(AssistantReading))]
[JsonSerializable(typeof(AssistantComposeRequest))]
[JsonSerializable(typeof(AssistantComposeResult))]
[JsonSerializable(typeof(SmartSearchPlanRequest))]
[JsonSerializable(typeof(SmartSearchPlanDto))]
[JsonSerializable(typeof(SmartSearchAnswerRequest))]
[JsonSerializable(typeof(SmartSearchAnswerDto))]
internal sealed partial class GeminiJsonContext : JsonSerializerContext;
