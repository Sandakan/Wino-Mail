#nullable enable
using System.Threading;
using System.Threading.Tasks;
using Wino.Core.Domain.Enums;
using Wino.Core.Domain.Models.Ai;

namespace Wino.Services.ByokAi;

public interface IByokAiProvider
{
    ByokAiProviderType ProviderType { get; }

    Task<string> GenerateTextAsync(
        string apiKey,
        string model,
        string systemInstruction,
        string userPrompt,
        double temperature,
        CancellationToken cancellationToken);

    Task<string> GenerateJsonAsync(
        string apiKey,
        string model,
        string systemInstruction,
        string userPrompt,
        double temperature,
        CancellationToken cancellationToken);

    Task<ByokConnectionTestResult> TestConnectionAsync(
        string apiKey,
        string model,
        CancellationToken cancellationToken);
}
