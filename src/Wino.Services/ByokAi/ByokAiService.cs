#nullable enable
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Wino.Core.Domain.Enums;
using Wino.Core.Domain.Interfaces;
using Wino.Core.Domain.Messaging.UI;
using Wino.Core.Domain.Models.Ai;
using Wino.Mail.Api.Contracts.Ai;
using Wino.Mail.Api.Contracts.Assistant;
using Wino.Mail.Contracts.Content;
using Wino.Mail.Contracts.Flow;

namespace Wino.Services.ByokAi;

public sealed class ByokAiService : IByokAiService
{
    private readonly IPreferencesService _preferences;
    private readonly ISecureItemStore _secureStore;
    private readonly ByokRateLimiter _rateLimiter;
    private readonly IReadOnlyDictionary<ByokAiProviderType, IByokAiProvider> _providers;
    private readonly IMessenger _messenger;
    private readonly Lock _keyStateLock = new();
    private bool _hasKey;

    public ByokAiService(
        IPreferencesService preferences,
        ISecureItemStore secureStore,
        ByokRateLimiter rateLimiter,
        IEnumerable<IByokAiProvider> providers,
        IMessenger messenger)
    {
        _preferences = preferences ?? throw new ArgumentNullException(nameof(preferences));
        _secureStore = secureStore ?? throw new ArgumentNullException(nameof(secureStore));
        _rateLimiter = rateLimiter ?? throw new ArgumentNullException(nameof(rateLimiter));
        _messenger = messenger ?? throw new ArgumentNullException(nameof(messenger));
        _providers = providers.ToDictionary(static p => p.ProviderType);
        RefreshHasKey();
    }

    public bool IsConfigured
    {
        get
        {
            var provider = _preferences.ByokAiProvider;
            if (!_preferences.ByokAiEnabled || provider == ByokAiProviderType.None || !_providers.ContainsKey(provider))
                return false;

            lock (_keyStateLock)
                return _hasKey;
        }
    }

    public ByokAiSettings GetSettings() => new(
        IsEnabled: _preferences.ByokAiEnabled,
        Provider: _preferences.ByokAiProvider,
        FastModel: _preferences.ByokAiFastModel,
        QualityModel: _preferences.ByokAiQualityModel,
        RequestsPerMinuteLimit: _preferences.ByokAiRequestsPerMinuteLimit,
        MaxConcurrency: _preferences.ByokAiMaxConcurrency);

    public Task SaveSettingsAsync(ByokAiSettings settings, string? apiKey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        cancellationToken.ThrowIfCancellationRequested();

        if (apiKey is not null)
        {
            var accountKey = GetKeyAccount(settings.Provider);
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                _secureStore.Delete(ByokAiConstants.SecureStoreScope, accountKey);
            }
            else
            {
                var bytes = Encoding.UTF8.GetBytes(apiKey.Trim());
                try
                {
                    _secureStore.Write(ByokAiConstants.SecureStoreScope, accountKey, bytes);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(bytes);
                }
            }
        }

        _preferences.ByokAiProvider = settings.Provider;
        _preferences.ByokAiFastModel = string.IsNullOrWhiteSpace(settings.FastModel) ? ByokAiConstants.DefaultFastModel : settings.FastModel.Trim();
        _preferences.ByokAiQualityModel = string.IsNullOrWhiteSpace(settings.QualityModel) ? ByokAiConstants.DefaultQualityModel : settings.QualityModel.Trim();
        _preferences.ByokAiRequestsPerMinuteLimit = Math.Clamp(settings.RequestsPerMinuteLimit, ByokAiConstants.MinRequestsPerMinuteLimit, ByokAiConstants.MaxRequestsPerMinuteLimit);
        _preferences.ByokAiMaxConcurrency = Math.Clamp(settings.MaxConcurrency, ByokAiConstants.MinMaxConcurrency, ByokAiConstants.MaxMaxConcurrency);
        _preferences.ByokAiEnabled = settings.IsEnabled;

        RefreshHasKey();
        _messenger.Send(new ByokAiSettingsChangedMessage(IsConfigured));
        _messenger.Send(new WinoIntelligenceAccessChanged());
        return Task.CompletedTask;
    }

    public Task<string?> GetApiKeyAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(ReadApiKey(_preferences.ByokAiProvider));
    }

    public Task<ByokConnectionTestResult> TestConnectionAsync(
        ByokAiProviderType provider,
        string apiKey,
        string model,
        CancellationToken cancellationToken = default)
    {
        if (!_providers.TryGetValue(provider, out var impl))
            return Task.FromResult(new ByokConnectionTestResult(false, "Selected AI provider is not supported."));

        if (string.IsNullOrWhiteSpace(apiKey))
            return Task.FromResult(new ByokConnectionTestResult(false, "API key is empty."));

        return impl.TestConnectionAsync(apiKey.Trim(), model, cancellationToken);
    }

    public async Task<AiSummaryResultDto> SummarizeAsync(
        IReadOnlyList<MailContentSegment> segments,
        string targetLanguage,
        CancellationToken cancellationToken = default)
    {
        var (provider, apiKey, settings) = ResolveActive();
        var (system, user) = ByokPromptTemplates.BuildSummarize(segments, targetLanguage);
        var text = await _rateLimiter.ExecuteAsync(
            settings.RequestsPerMinuteLimit,
            settings.MaxConcurrency,
            ct => provider.GenerateTextAsync(apiKey, settings.QualityModel, system, user, 0.2, ct),
            cancellationToken).ConfigureAwait(false);
        return new AiSummaryResultDto(text);
    }

    public async Task<AiTranslationResultDto> TranslateAsync(
        IReadOnlyList<MailContentSegment> segments,
        string? sourceLanguage,
        string targetLanguage,
        CancellationToken cancellationToken = default)
    {
        var (provider, apiKey, settings) = ResolveActive();
        var (system, user) = ByokPromptTemplates.BuildTranslate(segments, sourceLanguage, targetLanguage);
        var json = await _rateLimiter.ExecuteAsync(
            settings.RequestsPerMinuteLimit,
            settings.MaxConcurrency,
            ct => provider.GenerateJsonAsync(apiKey, settings.FastModel, system, user, 0.1, ct),
            cancellationToken).ConfigureAwait(false);

        var payload = JsonSerializer.Deserialize(json, GeminiJsonContext.Default.ByokTranslationPayload)
            ?? throw new InvalidOperationException("Translation JSON response was empty.");
        var detected = string.IsNullOrWhiteSpace(payload.DetectedSourceLanguage) ? (sourceLanguage ?? "und") : payload.DetectedSourceLanguage;
        var translations = payload.Translations ?? [];
        if (translations.Count == 0)
            throw new InvalidOperationException("Translation response returned no segments.");

        return new AiTranslationResultDto(detected, translations);
    }

    public async Task<AiTextResultDto> RewriteAsync(
        string html,
        string mode,
        string language,
        string context,
        CancellationToken cancellationToken = default)
    {
        var (provider, apiKey, settings) = ResolveActive();
        var (system, user) = ByokPromptTemplates.BuildRewrite(html, mode, language, context);
        var json = await _rateLimiter.ExecuteAsync(
            settings.RequestsPerMinuteLimit,
            settings.MaxConcurrency,
            ct => provider.GenerateJsonAsync(apiKey, settings.QualityModel, system, user, 0.3, ct),
            cancellationToken).ConfigureAwait(false);

        var payload = JsonSerializer.Deserialize(json, GeminiJsonContext.Default.ByokRewritePayload);
        if (string.IsNullOrWhiteSpace(payload?.Html))
            throw new InvalidOperationException("Rewrite response returned empty HTML.");

        return new AiTextResultDto(payload.Html);
    }

    public async Task<JsonDocument> ProcessMailFlowAsync(
        MailFlowInput input,
        CancellationToken cancellationToken = default)
    {
        var (provider, apiKey, settings) = ResolveActive();
        var (system, user) = ByokPromptTemplates.BuildMailFlow(input);
        var json = await _rateLimiter.ExecuteAsync(
            settings.RequestsPerMinuteLimit,
            settings.MaxConcurrency,
            ct => provider.GenerateJsonAsync(apiKey, settings.FastModel, system, user, 0.0, ct),
            cancellationToken).ConfigureAwait(false);

        return JsonDocument.Parse(json);
    }

    public async Task<AssistantReading> ReadAssistantCommandAsync(
        AssistantReadRequest request,
        CancellationToken cancellationToken = default)
    {
        var (provider, apiKey, settings) = ResolveActive();
        var (system, user) = ByokPromptTemplates.BuildAssistantRead(request);
        var json = await _rateLimiter.ExecuteAsync(
            settings.RequestsPerMinuteLimit,
            settings.MaxConcurrency,
            ct => provider.GenerateJsonAsync(apiKey, settings.FastModel, system, user, 0.0, ct),
            cancellationToken).ConfigureAwait(false);

        return JsonSerializer.Deserialize(json, GeminiJsonContext.Default.AssistantReading)
            ?? throw new InvalidOperationException("Assistant reading response was empty.");
    }

    public async Task<AssistantComposeResult> ComposeAssistantAsync(
        AssistantComposeRequest request,
        CancellationToken cancellationToken = default)
    {
        var (provider, apiKey, settings) = ResolveActive();
        var (system, user) = ByokPromptTemplates.BuildAssistantCompose(request);
        var json = await _rateLimiter.ExecuteAsync(
            settings.RequestsPerMinuteLimit,
            settings.MaxConcurrency,
            ct => provider.GenerateJsonAsync(apiKey, settings.FastModel, system, user, 0.4, ct),
            cancellationToken).ConfigureAwait(false);

        return JsonSerializer.Deserialize(json, GeminiJsonContext.Default.AssistantComposeResult)
            ?? throw new InvalidOperationException("Assistant compose response was empty.");
    }

    public async Task<SmartSearchPlanDto> PlanSmartSearchAsync(
        SmartSearchPlanRequest request,
        CancellationToken cancellationToken = default)
    {
        var (provider, apiKey, settings) = ResolveActive();
        var (system, user) = ByokPromptTemplates.BuildSmartSearchPlan(request);
        var json = await _rateLimiter.ExecuteAsync(
            settings.RequestsPerMinuteLimit,
            settings.MaxConcurrency,
            ct => provider.GenerateJsonAsync(apiKey, settings.FastModel, system, user, 0.0, ct),
            cancellationToken).ConfigureAwait(false);

        return DeserializeSmartSearchPlan(json);
    }

    public async Task<SmartSearchAnswerDto> AnswerSmartSearchAsync(
        SmartSearchAnswerRequest request,
        CancellationToken cancellationToken = default)
    {
        var (provider, apiKey, settings) = ResolveActive();
        var (system, user) = ByokPromptTemplates.BuildSmartSearchAnswer(request);
        var json = await _rateLimiter.ExecuteAsync(
            settings.RequestsPerMinuteLimit,
            settings.MaxConcurrency,
            ct => provider.GenerateJsonAsync(apiKey, settings.QualityModel, system, user, 0.1, ct),
            cancellationToken).ConfigureAwait(false);

        return DeserializeSmartSearchAnswer(json);
    }

    private static SmartSearchPlanDto DeserializeSmartSearchPlan(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("Smart Search plan response was not a JSON object.");

        var from = ReadOptionalString(root, "from");
        var fromPerson = from is not null && ReadBoolean(root, "fromPerson");
        var fromRelation = ReadOptionalString(root, "fromRelation");
        var after = ReadOptionalString(root, "after");
        var before = ReadOptionalString(root, "before");

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WritePropertyName("words");
            writer.WriteStartArray();
            if (TryGetPropertyIgnoreCase(root, "words", out var words) && words.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in words.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String)
                        continue;

                    var word = item.GetString()?.Trim();
                    if (!string.IsNullOrEmpty(word))
                        writer.WriteStringValue(word);
                }
            }
            writer.WriteEndArray();
            writer.WriteString("from", from);
            writer.WriteBoolean("fromPerson", fromPerson);
            writer.WriteString("fromRelation", fromRelation);
            writer.WriteString("after", after);
            writer.WriteString("before", before);
            writer.WriteEndObject();
        }

        return JsonSerializer.Deserialize(buffer.WrittenSpan, GeminiJsonContext.Default.SmartSearchPlanDto)
            ?? throw new InvalidOperationException("Smart Search plan response was empty.");
    }

    private static SmartSearchAnswerDto DeserializeSmartSearchAnswer(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("Smart Search answer response was not a JSON object.");

        var found = ReadBoolean(root, "found");
        var answer = ReadOptionalString(root, "answer") ?? string.Empty;

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteBoolean("found", found);
            writer.WriteString("answer", answer);
            writer.WritePropertyName("mails");
            writer.WriteStartArray();
            if (TryGetPropertyIgnoreCase(root, "mails", out var mails) && mails.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in mails.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object)
                        continue;

                    if (!TryGetPropertyIgnoreCase(item, "index", out var indexElement) ||
                        indexElement.ValueKind != JsonValueKind.Number ||
                        !indexElement.TryGetInt32(out var index))
                        continue;

                    var reason = ReadOptionalString(item, "reason") ?? string.Empty;
                    writer.WriteStartObject();
                    writer.WriteNumber("index", index);
                    writer.WriteString("reason", reason);
                    writer.WriteEndObject();
                }
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return JsonSerializer.Deserialize(buffer.WrittenSpan, GeminiJsonContext.Default.SmartSearchAnswerDto)
            ?? throw new InvalidOperationException("Smart Search answer response was empty.");
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement root, string propertyName, out JsonElement value)
    {
        if (root.TryGetProperty(propertyName, out value))
            return true;

        foreach (var property in root.EnumerateObject())
        {
            if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static string? ReadOptionalString(JsonElement root, string propertyName)
    {
        if (!TryGetPropertyIgnoreCase(root, propertyName, out var value) || value.ValueKind != JsonValueKind.String)
            return null;

        var text = value.GetString()?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static bool ReadBoolean(JsonElement root, string propertyName)
        => TryGetPropertyIgnoreCase(root, propertyName, out var value) && value.ValueKind == JsonValueKind.True;

    private (IByokAiProvider Provider, string ApiKey, ByokAiSettings Settings) ResolveActive()
    {
        var settings = GetSettings();
        if (!settings.IsEnabled || settings.Provider == ByokAiProviderType.None)
            throw new InvalidOperationException("BYOK AI is not enabled.");

        if (!_providers.TryGetValue(settings.Provider, out var provider))
            throw new InvalidOperationException($"BYOK provider '{settings.Provider}' is not registered.");

        var apiKey = ReadApiKey(settings.Provider);
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("BYOK API key is not configured.");

        return (provider, apiKey, settings);
    }

    private void RefreshHasKey()
    {
        var hasKey = !string.IsNullOrWhiteSpace(ReadApiKey(_preferences.ByokAiProvider));
        lock (_keyStateLock)
            _hasKey = hasKey;
    }

    private string? ReadApiKey(ByokAiProviderType provider)
    {
        if (provider == ByokAiProviderType.None)
            return null;

        byte[]? bytes = null;
        try
        {
            bytes = _secureStore.Read(ByokAiConstants.SecureStoreScope, GetKeyAccount(provider));
            return bytes is { Length: > 0 } ? Encoding.UTF8.GetString(bytes) : null;
        }
        finally
        {
            if (bytes is not null)
                CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static string GetKeyAccount(ByokAiProviderType provider) => provider switch
    {
        ByokAiProviderType.Gemini => ByokAiConstants.GeminiApiKeyAccount,
        _ => provider.ToString().ToLowerInvariant() + "-api-key"
    };
}
