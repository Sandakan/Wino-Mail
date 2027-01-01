#nullable enable
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Wino.Core.Domain.Enums;
using Wino.Core.Domain.Models.Ai;
using Wino.Mail.Api.Contracts.Ai;
using Wino.Mail.Api.Contracts.Assistant;
using Wino.Mail.Contracts.Content;
using Wino.Mail.Contracts.Flow;

namespace Wino.Core.Domain.Interfaces;

public interface IByokAiService
{
    bool IsConfigured { get; }

    ByokAiSettings GetSettings();

    Task SaveSettingsAsync(ByokAiSettings settings, string? apiKey, CancellationToken cancellationToken = default);

    Task<string?> GetApiKeyAsync(CancellationToken cancellationToken = default);

    Task<ByokConnectionTestResult> TestConnectionAsync(ByokAiProviderType provider, string apiKey, string model, CancellationToken cancellationToken = default);

    Task<AiSummaryResultDto> SummarizeAsync(IReadOnlyList<MailContentSegment> segments, string targetLanguage, CancellationToken cancellationToken = default);

    Task<AiTranslationResultDto> TranslateAsync(IReadOnlyList<MailContentSegment> segments, string? sourceLanguage, string targetLanguage, CancellationToken cancellationToken = default);

    Task<AiTextResultDto> RewriteAsync(string html, string mode, string language, string context, CancellationToken cancellationToken = default);

    Task<JsonDocument> ProcessMailFlowAsync(MailFlowInput input, CancellationToken cancellationToken = default);

    Task<AssistantReading> ReadAssistantCommandAsync(AssistantReadRequest request, CancellationToken cancellationToken = default);

    Task<AssistantComposeResult> ComposeAssistantAsync(AssistantComposeRequest request, CancellationToken cancellationToken = default);

    Task<SmartSearchPlanDto> PlanSmartSearchAsync(SmartSearchPlanRequest request, CancellationToken cancellationToken = default);

    Task<SmartSearchAnswerDto> AnswerSmartSearchAsync(SmartSearchAnswerRequest request, CancellationToken cancellationToken = default);
}
