using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Serilog;
using Wino.Core.Domain;
using Wino.Core.Domain.Enums;
using Wino.Core.Domain.Interfaces;
using Wino.Core.Domain.Models.Navigation;
using Wino.Core.Domain.Models.Updates;
using Wino.Core.Domain.Messaging.Client.Shell;
using Wino.Core.Domain.Messaging.UI;

namespace Wino.Mail.ViewModels.Common;

public partial class AboutPageViewModel : CoreBaseViewModel,
    IRecipient<PreferenceChangedMessage>
{
    private const string DefaultReleasesUrl = "https://github.com/Sandakan/Wino-Mail/releases";

    private readonly IMicrosoftStoreService _storeService;
    private readonly IMailDialogService _dialogService;
    private readonly IExternalLauncher _externalLauncher;
    private readonly IClipboardService _clipboardService;
    private readonly IAppMetadataService _appMetadataService;
    private readonly IApplicationConfiguration _appInitializerService;
    private readonly IFileService _fileService;
    private readonly IWinoLogger _logInitializer;
    private readonly IPlatformCapabilities _platformCapabilities;
    private CancellationTokenSource _updateCancellation;

    public string VersionName => _appMetadataService.AppVersion;
    public string WebsiteUrl => AppUrls.Website;
    public string DiscordChannelUrl => AppUrls.Discord;
    public string GitHubUrl => AppUrls.GitHub;
    public string SupportEmailUrl => AppUrls.SupportEmail;
    public string PrivacyPolicyUrl => AppUrls.PrivacyPolicy;
    public string PaypalUrl => AppUrls.Paypal;
    public bool IsMicrosoftStoreAvailable => _platformCapabilities.MicrosoftStore;
    public bool IsAppUpdateSupported => _platformCapabilities.MicrosoftStore;

    public IPreferencesService PreferencesService { get; }

    public bool IncludeBetaAppUpdates
    {
        get => PreferencesService.IncludeBetaAppUpdates;
        set
        {
            if (PreferencesService.IncludeBetaAppUpdates == value)
                return;

            PreferencesService.IncludeBetaAppUpdates = value;
            OnPropertyChanged();
        }
    }

    [ObservableProperty]
    public partial string UpdateStatusText { get; set; } = Translator.SettingsAbout_Updates_Description;

    [ObservableProperty]
    public partial string UpdateProgressDetailText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double UpdateProgressValue { get; set; }

    [ObservableProperty]
    public partial bool IsUpdateProgressIndeterminate { get; set; }

    [ObservableProperty]
    public partial bool IsUpdateProgressVisible { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCheckForUpdates), nameof(CanInstallUpdate))]
    public partial bool IsUpdateBusy { get; set; }

    [ObservableProperty]
    public partial bool CanCancelUpdate { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstallUpdate))]
    public partial bool IsUpdateAvailable { get; set; }

    [ObservableProperty]
    public partial bool IsUpdateSuccess { get; set; }

    [ObservableProperty]
    public partial bool IsUpdateError { get; set; }

    [ObservableProperty]
    public partial string UpdateInfoBarMessage { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReleaseUrl))]
    public partial string AvailableReleaseUrl { get; set; } = string.Empty;

    public bool CanCheckForUpdates => !IsUpdateBusy;
    public bool CanInstallUpdate => !IsUpdateBusy && IsUpdateAvailable;
    public bool HasReleaseUrl => !string.IsNullOrWhiteSpace(AvailableReleaseUrl);

    public AboutPageViewModel(IMessenger messenger, IMicrosoftStoreService storeService,
                              IMailDialogService dialogService,
                              IExternalLauncher externalLauncher,
                              IClipboardService clipboardService,
                              IAppMetadataService appMetadataService,
                              IPreferencesService preferencesService,
                              IApplicationConfiguration appInitializerService,
                              IFileService fileService,
                              IWinoLogger logInitializer,
                              IPlatformCapabilities platformCapabilities) : base(messenger)
    {
        _storeService = storeService;
        _dialogService = dialogService;
        _externalLauncher = externalLauncher;
        _clipboardService = clipboardService;
        _appMetadataService = appMetadataService;
        _logInitializer = logInitializer;
        _appInitializerService = appInitializerService;
        _fileService = fileService;
        _platformCapabilities = platformCapabilities;

        PreferencesService = preferencesService;

        if (_storeService.LastUpdateCheckResult is { } cached)
        {
            ApplyCheckResult(cached);
        }
    }

    protected override void RegisterRecipients()
    {
        base.RegisterRecipients();

        Messenger.Register<PreferenceChangedMessage>(this);
    }

    protected override void UnregisterRecipients()
    {
        base.UnregisterRecipients();

        Messenger.Unregister<PreferenceChangedMessage>(this);
    }

    public void Receive(PreferenceChangedMessage message)
    {
        if (message.PropertyName == nameof(IPreferencesService.IsLoggingEnabled))
        {
            _logInitializer.RefreshLoggingLevel();
        }
        else if (message.PropertyName == nameof(IPreferencesService.IncludeBetaAppUpdates))
        {
            OnPropertyChanged(nameof(IncludeBetaAppUpdates));
        }
    }

    [RelayCommand]
    private void OpenWhatsNew() => Messenger.Send(new WhatsNewOpenRequested());

    [RelayCommand]
    private async Task CheckForUpdatesAsync()
    {
        if (IsUpdateBusy || !IsAppUpdateSupported)
            return;

        ClearUpdateBanner();
        IsUpdateBusy = true;
        CanCancelUpdate = true;
        IsUpdateProgressVisible = true;
        IsUpdateProgressIndeterminate = true;
        UpdateProgressValue = 0;
        UpdateProgressDetailText = Translator.SettingsAbout_Updates_Checking;
        UpdateStatusText = Translator.SettingsAbout_Updates_Checking;

        _updateCancellation?.Cancel();
        _updateCancellation?.Dispose();
        _updateCancellation = new CancellationTokenSource();
        var token = _updateCancellation.Token;

        try
        {
            var result = await _storeService.CheckForUpdatesAsync(IncludeBetaAppUpdates, token);
            ApplyCheckResult(result);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            UpdateStatusText = Translator.SettingsAbout_Updates_Cancelled;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Manual update check failed.");
            IsUpdateError = true;
            UpdateInfoBarMessage = string.Format(CultureInfo.CurrentCulture, Translator.SettingsAbout_Updates_Failed, ex.Message);
            UpdateStatusText = UpdateInfoBarMessage;
        }
        finally
        {
            IsUpdateBusy = false;
            CanCancelUpdate = false;
            IsUpdateProgressVisible = false;
            IsUpdateProgressIndeterminate = false;
            UpdateProgressDetailText = string.Empty;
        }
    }

    [RelayCommand]
    private async Task InstallUpdateAsync()
    {
        if (IsUpdateBusy || !IsAppUpdateSupported)
            return;

        ClearUpdateBanner();
        IsUpdateBusy = true;
        CanCancelUpdate = true;
        IsUpdateProgressVisible = true;
        IsUpdateProgressIndeterminate = true;
        UpdateProgressValue = 0;
        UpdateProgressDetailText = Translator.SettingsAbout_Updates_Checking;
        UpdateStatusText = Translator.SettingsAbout_Updates_Checking;

        _updateCancellation?.Cancel();
        _updateCancellation?.Dispose();
        _updateCancellation = new CancellationTokenSource();
        var token = _updateCancellation.Token;

        var progress = new Progress<AppUpdateProgress>(ApplyUpdateProgress);
        var isInstalled = false;

        try
        {
            isInstalled = await _storeService.StartUpdateAsync(progress, IncludeBetaAppUpdates, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            UpdateStatusText = Translator.SettingsAbout_Updates_Cancelled;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Manual update installation failed.");
            IsUpdateError = true;
            UpdateInfoBarMessage = string.Format(CultureInfo.CurrentCulture, Translator.SettingsAbout_Updates_Failed, ex.Message);
            UpdateStatusText = UpdateInfoBarMessage;
            if (string.IsNullOrWhiteSpace(AvailableReleaseUrl))
                AvailableReleaseUrl = DefaultReleasesUrl;
        }
        finally
        {
            if (!isInstalled)
            {
                IsUpdateBusy = false;
                CanCancelUpdate = false;
                IsUpdateProgressVisible = false;
                IsUpdateProgressIndeterminate = false;
            }
        }
    }

    [RelayCommand]
    private void CancelUpdate()
    {
        CanCancelUpdate = false;
        _updateCancellation?.Cancel();
    }

    [RelayCommand]
    private async Task OpenUpdateReleasePageAsync()
    {
        var url = string.IsNullOrWhiteSpace(AvailableReleaseUrl) ? DefaultReleasesUrl : AvailableReleaseUrl;
        try
        {
            (await _externalLauncher.LaunchUriAsync(new Uri(url))).ThrowIfNotSucceeded();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not open release page {Url}.", url);
        }
    }

    private void ApplyCheckResult(AppUpdateCheckResult result)
    {
        ClearUpdateBanner();
        AvailableReleaseUrl = result.ReleaseUrl ?? string.Empty;
        var checkedLocal = result.CheckedAtUtc.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);
        var lastChecked = string.Format(CultureInfo.CurrentCulture, Translator.SettingsAbout_Updates_LastChecked, checkedLocal);

        if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
        {
            IsUpdateAvailable = false;
            IsUpdateError = true;
            UpdateInfoBarMessage = string.Format(CultureInfo.CurrentCulture, Translator.SettingsAbout_Updates_Failed, result.ErrorMessage);
            UpdateStatusText = lastChecked;
            if (string.IsNullOrWhiteSpace(AvailableReleaseUrl))
                AvailableReleaseUrl = DefaultReleasesUrl;
            return;
        }

        if (result.IsUpdateAvailable)
        {
            IsUpdateAvailable = true;
            UpdateInfoBarMessage = AppUpdateProgressFormatter.FormatAvailable(result);
            UpdateStatusText = $"{UpdateInfoBarMessage} · {lastChecked}";
            return;
        }

        IsUpdateAvailable = false;
        IsUpdateSuccess = true;
        var current = string.IsNullOrWhiteSpace(result.CurrentVersion) ? VersionName : result.CurrentVersion;
        UpdateInfoBarMessage = string.Format(CultureInfo.CurrentCulture, Translator.SettingsAbout_Updates_UpToDate, current);
        UpdateStatusText = $"{UpdateInfoBarMessage} · {lastChecked}";
    }

    private void ApplyUpdateProgress(AppUpdateProgress update)
    {
        if (!string.IsNullOrWhiteSpace(update.ReleaseUrl))
            AvailableReleaseUrl = update.ReleaseUrl;

        var text = AppUpdateProgressFormatter.FormatProgress(update);
        if (!string.IsNullOrWhiteSpace(text))
        {
            UpdateProgressDetailText = text;
            UpdateStatusText = text;
        }

        if (update.Percentage >= 0)
        {
            IsUpdateProgressIndeterminate = false;
            UpdateProgressValue = Math.Clamp(update.Percentage, 0, 100);
        }
        else
        {
            IsUpdateProgressIndeterminate = true;
        }

        switch (update.Stage)
        {
            case AppUpdateStage.Downloading:
                CanCancelUpdate = true;
                IsUpdateProgressVisible = true;
                break;
            case AppUpdateStage.Verifying:
            case AppUpdateStage.Installing:
            case AppUpdateStage.Restarting:
                CanCancelUpdate = false;
                IsUpdateProgressVisible = true;
                break;
            case AppUpdateStage.Failed:
                CanCancelUpdate = false;
                IsUpdateProgressVisible = false;
                IsUpdateError = true;
                UpdateInfoBarMessage = text;
                if (string.IsNullOrWhiteSpace(AvailableReleaseUrl))
                    AvailableReleaseUrl = DefaultReleasesUrl;
                break;
            case AppUpdateStage.Cancelled:
                CanCancelUpdate = false;
                IsUpdateProgressVisible = false;
                UpdateStatusText = text;
                break;
            case AppUpdateStage.UpToDate:
                CanCancelUpdate = false;
                IsUpdateProgressVisible = false;
                IsUpdateAvailable = false;
                IsUpdateSuccess = true;
                UpdateInfoBarMessage = text;
                break;
        }
    }

    private void ClearUpdateBanner()
    {
        IsUpdateSuccess = false;
        IsUpdateError = false;
        UpdateInfoBarMessage = string.Empty;
    }

    [RelayCommand]
    private async Task CopyDiagnosticId()
    {
        try
        {
            (await _clipboardService.CopyTextAsync(PreferencesService.DiagnosticId)).ThrowIfNotSucceeded();
        }
        catch (Exception ex)
        {
            _dialogService.InfoBarMessage(Translator.GeneralTitle_Error, string.Format(Translator.ClipboardTextCopyFailed_Message, "Id"), InfoBarMessageType.Error);
            Log.Error(ex, "Failed to copy diagnostic id to clipboard.");
        }
    }

    [RelayCommand]
    private async Task ShareWinoLogAsync()
    {
        var appDataFolder = _appInitializerService.ApplicationDataFolderPath;

        var selectedFolderPath = await _dialogService.PickFolderAsync();

        if (string.IsNullOrEmpty(selectedFolderPath)) return;

        var areLogsSaved = await _fileService.SaveLogsToFolderAsync(appDataFolder, selectedFolderPath);

        if (areLogsSaved)
        {
            _dialogService.InfoBarMessage(Translator.Info_LogsSavedTitle, string.Format(Translator.Info_LogsSavedMessage, Constants.LogArchiveFileName), InfoBarMessageType.Success);
        }
        else
        {
            _dialogService.InfoBarMessage(Translator.Info_LogsNotFoundTitle, Translator.Info_LogsNotFoundMessage, InfoBarMessageType.Error);
        }
    }

    [RelayCommand]
    private async Task UploadWinoLogsAsync()
    {
        var diagnosticId = PreferencesService.DiagnosticId;
        var archiveFileName = $"{GetSafeFileName(diagnosticId)}.zip";
        var archivePath = await _fileService.CreateLogsArchiveAsync(_appInitializerService.ApplicationDataFolderPath,
                                                                     _appInitializerService.ApplicationTempFolderPath,
                                                                     archiveFileName,
                                                                     sanitizeSensitiveData: true);

        if (string.IsNullOrEmpty(archivePath))
        {
            _dialogService.InfoBarMessage(Translator.Info_LogsNotFoundTitle, Translator.Info_LogsNotFoundMessage, InfoBarMessageType.Error);
            return;
        }

        try
        {
            await _logInitializer.UploadDiagnosticLogsAsync(archivePath, diagnosticId);
            _dialogService.InfoBarMessage(Translator.Info_LogsUploadedTitle, string.Format(Translator.Info_LogsUploadedMessage, archiveFileName), InfoBarMessageType.Success);
        }
        catch (Exception ex)
        {
            _dialogService.InfoBarMessage(Translator.GeneralTitle_Error, Translator.Info_LogsUploadFailedMessage, InfoBarMessageType.Error);
            Log.Error(ex, "Failed to upload diagnostic logs to Sentry.");
        }
    }

    private bool CanNavigate(object url)
        => url is string stringUrl && (stringUrl != "Store" || IsMicrosoftStoreAvailable);

    [RelayCommand(CanExecute = nameof(CanNavigate))]
    private async Task Navigate(object url)
    {
        if (!CanNavigate(url))
            return;

        if (url is string stringUrl)
        {
            if (stringUrl == "Store")
                await ShowRateDialogAsync();
            else
            {
                // Discord disclaimer message about server.
                if (stringUrl == DiscordChannelUrl)
                    await _dialogService.ShowMessageAsync(Translator.DiscordChannelDisclaimerMessage,
                                                         Translator.DiscordChannelDisclaimerTitle,
                                                         WinoCustomMessageDialogIcon.Warning);

                (await _externalLauncher.LaunchUriAsync(new Uri(stringUrl))).ThrowIfNotSucceeded();
            }
        }
    }

    private Task ShowRateDialogAsync() => _storeService.LaunchStorePageForReviewAsync();

    private static string GetSafeFileName(string fileName)
    {
        foreach (var invalidChar in Path.GetInvalidFileNameChars())
        {
            fileName = fileName.Replace(invalidChar, '_');
        }

        return fileName;
    }
}
