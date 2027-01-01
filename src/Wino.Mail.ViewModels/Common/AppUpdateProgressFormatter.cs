#nullable enable
using System;
using System.Globalization;
using Wino.Core.Domain;
using Wino.Core.Domain.Models.Updates;

namespace Wino.Mail.ViewModels.Common;

internal static class AppUpdateProgressFormatter
{
    public static string FormatBytes(long bytes)
    {
        if (bytes >= 1024L * 1024L)
            return $"{bytes / (1024.0 * 1024.0):0.0} MB";
        if (bytes >= 1024L)
            return $"{bytes / 1024.0:0.0} KB";
        return $"{bytes} B";
    }

    public static string FormatAvailable(AppUpdateCheckResult result)
    {
        if (!string.IsNullOrWhiteSpace(result.AvailableVersion))
        {
            var template = result.IsPreRelease
                ? Translator.SettingsAbout_Updates_AvailableBeta
                : Translator.SettingsAbout_Updates_Available;
            return string.Format(CultureInfo.CurrentCulture, template, result.AvailableVersion, result.CurrentVersion);
        }

        return Translator.Notifications_AppUpdateAvailableMessage;
    }

    public static string FormatProgress(AppUpdateProgress update) => update.Stage switch
    {
        AppUpdateStage.Checking => Translator.SettingsAbout_Updates_Checking,
        AppUpdateStage.UpToDate => string.Format(CultureInfo.CurrentCulture, Translator.SettingsAbout_Updates_UpToDate, update.TargetVersion ?? string.Empty),
        AppUpdateStage.Downloading when update.TotalBytes is > 0 && update.BytesReceived is { } received
            => string.Format(CultureInfo.CurrentCulture, Translator.SettingsAbout_Updates_Downloading, Math.Clamp(update.Percentage, 0, 100), FormatBytes(received), FormatBytes(update.TotalBytes.Value)),
        AppUpdateStage.Downloading when update.BytesReceived is { } received
            => string.Format(CultureInfo.CurrentCulture, Translator.SettingsAbout_Updates_DownloadingUnknownSize, FormatBytes(received)),
        AppUpdateStage.Downloading => Translator.SettingsAbout_Updates_DownloadingUnknownSize.Replace("{0}", "…"),
        AppUpdateStage.Verifying => Translator.SettingsAbout_Updates_Verifying,
        AppUpdateStage.Installing when update.Percentage >= 0
            => string.Format(CultureInfo.CurrentCulture, Translator.SettingsAbout_Updates_Installing, Math.Clamp(update.Percentage, 0, 100)),
        AppUpdateStage.Installing => Translator.SettingsAbout_Updates_InstallingIndeterminate,
        AppUpdateStage.Restarting => Translator.SettingsAbout_Updates_Restarting,
        AppUpdateStage.Cancelled => Translator.SettingsAbout_Updates_Cancelled,
        AppUpdateStage.Failed => FormatFailure(update),
        _ => string.Empty
    };

    public static string FormatFailure(AppUpdateProgress update)
    {
        if (update.IsCertificateUntrusted)
            return Translator.SettingsAbout_Updates_CertUntrusted;

        var detail = string.IsNullOrWhiteSpace(update.ErrorMessage)
            ? Translator.Notifications_AppUpdateFailedMessage
            : string.IsNullOrWhiteSpace(update.ErrorCode)
                ? update.ErrorMessage
                : $"{update.ErrorMessage} ({update.ErrorCode})";

        return string.Format(CultureInfo.CurrentCulture, Translator.SettingsAbout_Updates_Failed, detail);
    }
}
