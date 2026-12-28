#nullable enable
using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Wino.Core.Domain.Enums;
using Wino.Core.Domain.Models.Ai;

namespace Wino.Services.ByokAi;

public sealed class GeminiAiProvider(HttpClient? httpClient = null) : IByokAiProvider
{
    private const string DefaultBaseUrl = "https://generativelanguage.googleapis.com/v1beta/models/";
    private readonly HttpClient _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

    public ByokAiProviderType ProviderType => ByokAiProviderType.Gemini;

    public string BaseUrl { get; init; } = DefaultBaseUrl;

    public Task<string> GenerateTextAsync(
        string apiKey,
        string model,
        string systemInstruction,
        string userPrompt,
        double temperature,
        CancellationToken cancellationToken)
        => SendGenerateContentAsync(apiKey, model, systemInstruction, userPrompt, responseMimeType: null, temperature, maxOutputTokens: null, cancellationToken);

    public async Task<string> GenerateJsonAsync(
        string apiKey,
        string model,
        string systemInstruction,
        string userPrompt,
        double temperature,
        CancellationToken cancellationToken)
    {
        var raw = await SendGenerateContentAsync(
            apiKey,
            model,
            systemInstruction,
            userPrompt,
            responseMimeType: "application/json",
            temperature,
            maxOutputTokens: null,
            cancellationToken).ConfigureAwait(false);
        return StripCodeFence(raw);
    }

    public async Task<ByokConnectionTestResult> TestConnectionAsync(
        string apiKey,
        string model,
        CancellationToken cancellationToken)
    {
        try
        {
            var reply = await SendGenerateContentAsync(
                apiKey,
                model,
                "Reply with OK only.",
                "ping",
                responseMimeType: null,
                temperature: 0,
                maxOutputTokens: 8,
                cancellationToken).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(reply)
                ? new ByokConnectionTestResult(false, "Empty response from Gemini.")
                : new ByokConnectionTestResult(true, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new ByokConnectionTestResult(false, ex.Message);
        }
    }

    private async Task<string> SendGenerateContentAsync(
        string apiKey,
        string model,
        string systemInstruction,
        string userPrompt,
        string? responseMimeType,
        double temperature,
        int? maxOutputTokens,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Gemini API key is not configured.");

        var normalizedModel = string.IsNullOrWhiteSpace(model) ? ByokAiConstants.DefaultFastModel : model.Trim();
        var endpoint = $"{BaseUrl.TrimEnd('/')}/{Uri.EscapeDataString(normalizedModel)}:generateContent";

        var payload = new GeminiGenerateContentRequest(
            Contents: [new GeminiContent([new GeminiPart(userPrompt)], Role: "user")],
            SystemInstruction: string.IsNullOrWhiteSpace(systemInstruction)
                ? null
                : new GeminiContent([new GeminiPart(systemInstruction)]),
            GenerationConfig: new GeminiGenerationConfig(
                Temperature: temperature,
                ResponseMimeType: responseMimeType,
                MaxOutputTokens: maxOutputTokens));

        var jsonBytes = JsonSerializer.SerializeToUtf8Bytes(payload, GeminiJsonContext.Default.GeminiGenerateContentRequest);
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new ByteArrayContent(jsonBytes)
        };
        request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json")
        {
            CharSet = "utf-8"
        };
        request.Headers.Add("x-goog-api-key", apiKey.Trim());

        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var detail = ExtractErrorMessage(body);
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            {
                var retryAfter = response.Headers.RetryAfter?.Delta
                    ?? (response.Headers.RetryAfter?.Date is { } date ? date - DateTimeOffset.UtcNow : null);
                throw new ByokRateLimitException(detail ?? $"Gemini rate limit ({(int)response.StatusCode}).", response.StatusCode, retryAfter);
            }

            throw response.StatusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                    => new InvalidOperationException(detail ?? "Invalid Gemini API key or insufficient permissions."),
                HttpStatusCode.NotFound
                    => new InvalidOperationException(detail ?? $"Gemini model '{normalizedModel}' was not found."),
                _ => new InvalidOperationException(detail ?? $"Gemini request failed with HTTP {(int)response.StatusCode}.")
            };
        }

        GeminiGenerateContentResponse? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize(body, GeminiJsonContext.Default.GeminiGenerateContentResponse);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Could not parse Gemini response: {ex.Message}", ex);
        }

        if (parsed?.Error is { Message: { Length: > 0 } apiError })
            throw new InvalidOperationException(apiError);

        var parts = parsed?.Candidates is { Count: > 0 } candidates
            ? candidates[0].Content?.Parts
            : null;
        if (parts is null || parts.Count == 0)
            throw new InvalidOperationException("Gemini returned no content.");

        var builder = new StringBuilder();
        foreach (var part in parts)
        {
            if (!string.IsNullOrEmpty(part.Text))
                builder.Append(part.Text);
        }

        return builder.ToString().Trim();
    }

    private static string? ExtractErrorMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;

        try
        {
            var envelope = JsonSerializer.Deserialize(body, GeminiJsonContext.Default.GeminiErrorEnvelope);
            if (!string.IsNullOrWhiteSpace(envelope?.Error?.Message))
                return envelope.Error.Message;
        }
        catch (JsonException)
        {
        }

        return null;
    }

    internal static string StripCodeFence(string text)
    {
        var trimmed = text.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal))
            return trimmed;

        var firstNewLine = trimmed.IndexOf('\n');
        if (firstNewLine < 0)
            return trimmed;

        var withoutOpening = trimmed[(firstNewLine + 1)..];
        var closingIndex = withoutOpening.LastIndexOf("```", StringComparison.Ordinal);
        return closingIndex >= 0 ? withoutOpening[..closingIndex].Trim() : withoutOpening.Trim();
    }
}
