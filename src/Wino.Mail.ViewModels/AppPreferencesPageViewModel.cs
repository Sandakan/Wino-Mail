using CommunityToolkit.Mvvm.Messaging;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Wino.Core.Domain;
using Wino.Core.Domain.Enums;
using Wino.Core.Domain.Interfaces;
using Wino.Core.Domain.Models.Ai;
using Wino.Core.Domain.Models.Settings;
using Wino.Core.Domain.Models.Navigation;
using Wino.Core.Domain.Models.Translations;
using Wino.Core.Domain.Messaging.Client.Navigation;

namespace Wino.Mail.ViewModels;

/// <summary>
/// App-wide settings that belong to no single mode: display language, how Wino starts, and what
/// happens when the window is closed. Mail behavior lives on <see cref="MailPreferencesPageViewModel"/>
/// and the AI action languages live with Wino Intelligence.
/// </summary>
public partial class AppPreferencesPageViewModel : MailBaseViewModel
{
    private readonly IMailDialogService _dialogService;
    private readonly IStartupIntegrationService _startupIntegrationService;
    public IPlatformCapabilities PlatformCapabilities { get; }
    private readonly ITranslationService _translationService;
    private readonly ILocalAiAvailability _localAiAvailability;
    private readonly IByokAiService? _byokAiService;

    private bool _isLanguageInitialized;
    private string _selectedCloseBehaviorMode;

    public AppPreferencesPageViewModel(
        IMessenger messenger,
        IMailDialogService dialogService,
        IPreferencesService preferencesService,
        IStartupIntegrationService startupIntegrationService,
        IPlatformCapabilities platformCapabilities,
        ITranslationService translationService,
        ILocalAiAvailability localAiAvailability,
        IByokAiService? byokAiService = null) : base(messenger)
    {
        _dialogService = dialogService;
        PreferencesService = preferencesService;
        _startupIntegrationService = startupIntegrationService;
        PlatformCapabilities = platformCapabilities;
        _translationService = translationService;
        _localAiAvailability = localAiAvailability;
        _byokAiService = byokAiService;

        CloseBehaviorModes =
        [
            Translator.SettingsAppPreferences_ServerBackgroundingMode_MinimizeTray_Title,
            Translator.SettingsAppPreferences_ServerBackgroundingMode_Invisible_Title,
            Translator.SettingsAppPreferences_ServerBackgroundingMode_Terminate_Title
        ];

        _selectedCloseBehaviorMode = PlatformCapabilities.Tray
            ? CloseBehaviorModes[(int)PreferencesService.AppCloseBehavior]
            : CloseBehaviorModes[(int)AppCloseBehavior.Terminate];

        AvailableByokProviders =
        [
            new ByokAiProviderOption(ByokAiProviderType.Gemini, "Google Gemini")
        ];
        SelectedByokProvider = AvailableByokProviders[0];
    }

    public IPreferencesService PreferencesService { get; }

    public bool IsByokAiAvailable => _byokAiService is not null;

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

    public bool IsLaunchAtSignInAvailable => SettingAvailability.IsAvailable(PlatformSetting.LaunchAtSignIn, PlatformCapabilities);
    public bool IsCloseBehaviorAvailable => SettingAvailability.IsAvailable(PlatformSetting.CloseBehavior, PlatformCapabilities);
    public bool IsStoreUpdateNotificationsAvailable => SettingAvailability.IsAvailable(PlatformSetting.StoreUpdateNotifications, PlatformCapabilities);
    public bool IsAppModeTaskbarIdentityAvailable => SettingAvailability.IsAvailable(PlatformSetting.AppModeTaskbarIdentity, PlatformCapabilities);
    public bool IsLocalAiSettingAvailable => SettingAvailability.IsAvailable(PlatformSetting.LocalAi, PlatformCapabilities);

    /// <summary>The AI Features runtime cannot run on this device; the switch is disabled.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeLocalAi))]
    public partial bool IsLocalAiUnsupported { get; set; }

    /// <summary>The AI Features runtime failed to start; the switch is disabled.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeLocalAi))]
    public partial bool IsLocalAiFailed { get; set; }

    public bool CanChangeLocalAi => !IsLocalAiUnsupported && !IsLocalAiFailed;

    /// <summary>AI Features is on but the plan has no Wino Pro, so nothing runs.</summary>
    [ObservableProperty]
    public partial bool IsLocalAiNotEntitled { get; set; }

    [RelayCommand]
    private void OpenPlans() => Messenger.Send(new SettingsRootNavigationRequested(WinoPage.WinoAccountManagementPage));

    [ObservableProperty]
    public partial List<string> CloseBehaviorModes { get; set; }

    [ObservableProperty]
    public partial List<AppLanguageModel> AvailableLanguages { get; set; } = [];

    [ObservableProperty]
    public partial AppLanguageModel SelectedLanguage { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStartupBehaviorEnabled))]
    [NotifyPropertyChangedFor(nameof(StartupBehaviorActionText))]
    public partial StartupBehaviorResult StartupBehaviorResult { get; set; }

    public bool IsStartupBehaviorEnabled => StartupBehaviorResult == StartupBehaviorResult.Enabled;

    /// <summary>The action the launch-at-sign-in button performs for the current state.</summary>
    public string StartupBehaviorActionText => IsStartupBehaviorEnabled
        ? Translator.SettingsAppPreferences_StartupBehavior_Disable
        : Translator.SettingsAppPreferences_StartupBehavior_Enable;

    public string SelectedCloseBehaviorMode
    {
        get => _selectedCloseBehaviorMode;
        set
        {
            if (!SetProperty(ref _selectedCloseBehaviorMode, value))
                return;

            var selectedIndex = CloseBehaviorModes.IndexOf(value);

            if (selectedIndex >= 0 && (PlatformCapabilities.Tray || selectedIndex == (int)AppCloseBehavior.Terminate))
            {
                PreferencesService.AppCloseBehavior = (AppCloseBehavior)selectedIndex;
            }
        }
    }

    public override async void OnNavigatedTo(NavigationMode mode, object? parameters)
        => await InitializeNavigationAsync(mode, parameters);

    public async Task InitializeNavigationAsync(NavigationMode mode, object? parameters)
    {
        base.OnNavigatedTo(mode, parameters);

        if (IsLocalAiSettingAvailable)
        {
            _localAiAvailability.StateChanged -= LocalAiStateChanged;
            _localAiAvailability.StateChanged += LocalAiStateChanged;
        }

        // Checks the device without loading the runtime, so one that cannot run it shows the InfoBar.
        var localAiState = IsLocalAiSettingAvailable
            ? await _localAiAvailability.ProbeAsync()
            : LocalAiState.Unsupported;

        var availableLanguages = _translationService.GetAvailableLanguages();
        var startupBehaviorResult = PlatformCapabilities.StartupIntegration
            ? await _startupIntegrationService.GetCurrentBehaviorAsync()
            : StartupBehaviorResult.Unavailable;

        var byokSettings = _byokAiService?.GetSettings();
        var byokApiKey = _byokAiService is null ? string.Empty : (await _byokAiService.GetApiKeyAsync() ?? string.Empty);

        await ExecuteUIThread(() =>
        {
            AvailableLanguages = availableLanguages;
            SelectedLanguage = AvailableLanguages.Find(language => language.Language == PreferencesService.CurrentLanguage)
                               ?? (AvailableLanguages.Count > 0 ? AvailableLanguages[0] : null);
            _isLanguageInitialized = true;

            StartupBehaviorResult = startupBehaviorResult;
            ApplyLocalAiState(localAiState);

            if (byokSettings is not null)
            {
                IsByokAiEnabled = byokSettings.IsEnabled;
                SelectedByokProvider = AvailableByokProviders.Find(p => p.Provider == byokSettings.Provider) ?? AvailableByokProviders[0];
                ByokApiKey = byokApiKey;
                ByokFastModel = byokSettings.FastModel;
                ByokQualityModel = byokSettings.QualityModel;
                ByokRequestsPerMinuteLimit = byokSettings.RequestsPerMinuteLimit;
                ByokMaxConcurrency = byokSettings.MaxConcurrency;
            }
        });
    }

    public override void OnNavigatedFrom(NavigationMode mode, object? parameters)
    {
        base.OnNavigatedFrom(mode, parameters);
        _localAiAvailability.StateChanged -= LocalAiStateChanged;
    }

    private void LocalAiStateChanged(object? sender, EventArgs e)
    {
        var state = _localAiAvailability.State;
        _ = ExecuteUIThread(() => ApplyLocalAiState(state));
    }

    private void ApplyLocalAiState(LocalAiState state)
    {
        IsLocalAiUnsupported = state == LocalAiState.Unsupported;
        IsLocalAiFailed = state == LocalAiState.RuntimeFailed;
        IsLocalAiNotEntitled = state == LocalAiState.NotEntitled;
    }

    partial void OnSelectedLanguageChanged(AppLanguageModel value)
    {
        if (!_isLanguageInitialized || value == null)
            return;

        _ = _translationService.InitializeLanguageAsync(value.Language);
    }

    /// <summary>Allows an owned presentation to await language changes before releasing navigation.</summary>
    public async Task SelectLanguageAsync(AppLanguageModel value)
    {
        if (value == null) return;

        var previous = SelectedLanguage;
        _isLanguageInitialized = false;
        SelectedLanguage = value;
        try { await _translationService.InitializeLanguageAsync(value.Language); }
        catch
        {
            SelectedLanguage = previous;
            throw;
        }
        finally { _isLanguageInitialized = true; }
    }

    [RelayCommand(CanExecute = nameof(CanToggleStartupBehavior))]
    private async Task ToggleStartupBehaviorAsync()
    {
        if (!CanToggleStartupBehavior())
            return;

        if (IsStartupBehaviorEnabled)
            await DisableStartupAsync();
        else
            await EnableStartupAsync();

        OnPropertyChanged(nameof(IsStartupBehaviorEnabled));
        OnPropertyChanged(nameof(StartupBehaviorActionText));
    }

    private async Task EnableStartupAsync()
    {
        StartupBehaviorResult = await _startupIntegrationService.SetEnabledAsync(true);
        NotifyCurrentStartupState();
    }

    private async Task DisableStartupAsync()
    {
        StartupBehaviorResult = await _startupIntegrationService.SetEnabledAsync(false);
        NotifyCurrentStartupState();
    }

    private bool CanToggleStartupBehavior() => PlatformCapabilities.StartupIntegration;

    private void NotifyCurrentStartupState()
    {
        if (StartupBehaviorResult == StartupBehaviorResult.Enabled)
        {
            _dialogService.InfoBarMessage(Translator.GeneralTitle_Info, Translator.SettingsAppPreferences_LaunchAtSignIn_Enabled, InfoBarMessageType.Success);
        }
        else if (StartupBehaviorResult == StartupBehaviorResult.Disabled)
        {
            _dialogService.InfoBarMessage(Translator.GeneralTitle_Info, Translator.SettingsAppPreferences_LaunchAtSignIn_Disabled, InfoBarMessageType.Warning);
        }
        else if (StartupBehaviorResult == StartupBehaviorResult.DisabledByPolicy)
        {
            _dialogService.InfoBarMessage(Translator.GeneralTitle_Info, Translator.SettingsAppPreferences_LaunchAtSignIn_DisabledByPolicy, InfoBarMessageType.Warning);
        }
        else if (StartupBehaviorResult == StartupBehaviorResult.DisabledByUser)
        {
            _dialogService.InfoBarMessage(Translator.GeneralTitle_Info, Translator.SettingsAppPreferences_LaunchAtSignIn_DisabledByUser, InfoBarMessageType.Warning);
        }
        else
        {
            _dialogService.InfoBarMessage(Translator.GeneralTitle_Error, Translator.SettingsAppPreferences_StartupBehavior_FatalError, InfoBarMessageType.Error);
        }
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
