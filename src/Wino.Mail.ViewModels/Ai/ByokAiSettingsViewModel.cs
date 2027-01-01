#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Wino.Core.Domain;
using Wino.Core.Domain.Enums;
using Wino.Core.Domain.Interfaces;
using Wino.Core.Domain.Models.Ai;
using Wino.Core.Domain.Models.Navigation;
using Wino.Mail.ViewModels.Common;

namespace Wino.Mail.ViewModels.Ai;

public sealed partial class ByokAiSettingsViewModel : CoreBaseViewModel
{
    private readonly IByokAiService? _byokAiService;

    public ByokAiSettingsViewModel(
        IMessenger messenger,
        IByokAiService? byokAiService = null) : base(messenger)
    {
        _byokAiService = byokAiService;
        AvailableByokProviders =
        [
            new ByokAiProviderOption(ByokAiProviderType.Gemini, "Google Gemini")
        ];
        SelectedByokProvider = AvailableByokProviders[0];
    }

    public bool IsAvailable => _byokAiService is not null;

    [ObservableProperty]
    public partial bool IsByokAiEnabled { get; set; }

    [ObservableProperty]
    public partial List<ByokAiProviderOption> AvailableByokProviders { get; set; }

    [ObservableProperty]
    public partial ByokAiProviderOption SelectedByokProvider { get; set; }

    [ObservableProperty]
    public partial string ByokApiKey { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ByokFastModel { get; set; } = ByokAiConstants.DefaultFastModel;

    [ObservableProperty]
    public partial string ByokQualityModel { get; set; } = ByokAiConstants.DefaultQualityModel;

    [ObservableProperty]
    public partial double ByokRequestsPerMinuteLimit { get; set; } = ByokAiConstants.DefaultRequestsPerMinuteLimit;

    [ObservableProperty]
    public partial double ByokMaxConcurrency { get; set; } = ByokAiConstants.DefaultMaxConcurrency;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveByokSettingsCommand))]
    [NotifyCanExecuteChangedFor(nameof(TestByokConnectionCommand))]
    public partial bool IsByokBusy { get; set; }

    [ObservableProperty]
    public partial string ByokStatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsByokStatusSuccess { get; set; }

    [ObservableProperty]
    public partial bool IsByokStatusError { get; set; }

    public override async void OnNavigatedTo(NavigationMode mode, object? parameters)
    {
        base.OnNavigatedTo(mode, parameters);
        await LoadAsync();
    }

    public async Task LoadAsync()
    {
        if (_byokAiService is null)
            return;

        var settings = _byokAiService.GetSettings();
        var apiKey = await _byokAiService.GetApiKeyAsync().ConfigureAwait(false) ?? string.Empty;

        await ExecuteUIThread(() =>
        {
            IsByokAiEnabled = settings.IsEnabled;
            SelectedByokProvider = AvailableByokProviders.Find(p => p.Provider == settings.Provider) ?? AvailableByokProviders[0];
            ByokApiKey = apiKey;
            ByokFastModel = settings.FastModel;
            ByokQualityModel = settings.QualityModel;
            ByokRequestsPerMinuteLimit = settings.RequestsPerMinuteLimit;
            ByokMaxConcurrency = settings.MaxConcurrency;
        });
    }

    private bool CanRunByokAction() => _byokAiService is not null && !IsByokBusy;

    [RelayCommand(CanExecute = nameof(CanRunByokAction))]
    private async Task SaveByokSettingsAsync()
    {
        if (_byokAiService is null)
            return;

        var provider = SelectedByokProvider?.Provider ?? ByokAiProviderType.Gemini;
        var fastModel = string.IsNullOrWhiteSpace(ByokFastModel) ? ByokAiConstants.DefaultFastModel : ByokFastModel.Trim();
        var qualityModel = string.IsNullOrWhiteSpace(ByokQualityModel) ? ByokAiConstants.DefaultQualityModel : ByokQualityModel.Trim();
        var rpm = double.IsNaN(ByokRequestsPerMinuteLimit)
            ? ByokAiConstants.DefaultRequestsPerMinuteLimit
            : Math.Clamp((int)Math.Round(ByokRequestsPerMinuteLimit), ByokAiConstants.MinRequestsPerMinuteLimit, ByokAiConstants.MaxRequestsPerMinuteLimit);
        var concurrency = double.IsNaN(ByokMaxConcurrency)
            ? ByokAiConstants.DefaultMaxConcurrency
            : Math.Clamp((int)Math.Round(ByokMaxConcurrency), ByokAiConstants.MinMaxConcurrency, ByokAiConstants.MaxMaxConcurrency);

        await ExecuteUIThread(() =>
        {
            IsByokBusy = true;
            IsByokStatusSuccess = false;
            IsByokStatusError = false;
            ByokStatusMessage = string.Empty;
        });

        try
        {
            var settings = new ByokAiSettings(IsByokAiEnabled, provider, fastModel, qualityModel, rpm, concurrency);
            await _byokAiService.SaveSettingsAsync(settings, ByokApiKey).ConfigureAwait(false);
            await ExecuteUIThread(() =>
            {
                ByokFastModel = fastModel;
                ByokQualityModel = qualityModel;
                ByokRequestsPerMinuteLimit = rpm;
                ByokMaxConcurrency = concurrency;
                ByokStatusMessage = Translator.SettingsAppPreferences_ByokAi_Saved;
                IsByokStatusSuccess = true;
            });
        }
        catch (Exception ex)
        {
            await ExecuteUIThread(() =>
            {
                ByokStatusMessage = string.Format(Translator.SettingsAppPreferences_ByokAi_ConnectionFailed, ex.Message);
                IsByokStatusError = true;
            });
        }
        finally
        {
            await ExecuteUIThread(() => IsByokBusy = false);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRunByokAction))]
    private async Task TestByokConnectionAsync()
    {
        if (_byokAiService is null)
            return;

        if (string.IsNullOrWhiteSpace(ByokApiKey))
        {
            await ExecuteUIThread(() =>
            {
                IsByokStatusSuccess = false;
                IsByokStatusError = true;
                ByokStatusMessage = Translator.SettingsAppPreferences_ByokAi_ApiKeyRequired;
            });
            return;
        }

        var providerOption = SelectedByokProvider ?? AvailableByokProviders[0];
        var model = string.IsNullOrWhiteSpace(ByokFastModel) ? ByokAiConstants.DefaultFastModel : ByokFastModel.Trim();

        await ExecuteUIThread(() =>
        {
            IsByokBusy = true;
            IsByokStatusSuccess = false;
            IsByokStatusError = false;
            ByokStatusMessage = Translator.SettingsAppPreferences_ByokAi_Testing;
        });

        try
        {
            var result = await _byokAiService.TestConnectionAsync(providerOption.Provider, ByokApiKey, model).ConfigureAwait(false);
            await ExecuteUIThread(() =>
            {
                if (result.IsSuccess)
                {
                    ByokStatusMessage = string.Format(Translator.SettingsAppPreferences_ByokAi_ConnectionSucceeded, providerOption.DisplayName);
                    IsByokStatusSuccess = true;
                    IsByokStatusError = false;
                }
                else
                {
                    ByokStatusMessage = string.Format(Translator.SettingsAppPreferences_ByokAi_ConnectionFailed, result.Message ?? string.Empty);
                    IsByokStatusSuccess = false;
                    IsByokStatusError = true;
                }
            });
        }
        catch (Exception ex)
        {
            await ExecuteUIThread(() =>
            {
                ByokStatusMessage = string.Format(Translator.SettingsAppPreferences_ByokAi_ConnectionFailed, ex.Message);
                IsByokStatusSuccess = false;
                IsByokStatusError = true;
            });
        }
        finally
        {
            await ExecuteUIThread(() => IsByokBusy = false);
        }
    }
}
