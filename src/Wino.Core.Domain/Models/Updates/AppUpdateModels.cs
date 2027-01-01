#nullable enable
using System;

namespace Wino.Core.Domain.Models.Updates;

public enum AppUpdateStage
{
    Idle,
    Checking,
    UpToDate,
    Available,
    Downloading,
    Verifying,
    Installing,
    Restarting,
    Failed,
    Cancelled
}

public sealed record AppUpdateCheckResult(
    bool IsUpdateAvailable,
    string CurrentVersion,
    string? AvailableVersion,
    bool IsPreRelease,
    string? ReleaseUrl,
    string? ErrorMessage,
    DateTimeOffset CheckedAtUtc);

public sealed record AppUpdateProgress(
    AppUpdateStage Stage,
    double Percentage = -1,
    long? BytesReceived = null,
    long? TotalBytes = null,
    string? TargetVersion = null,
    string? ReleaseUrl = null,
    string? ErrorMessage = null,
    string? ErrorCode = null,
    bool IsCertificateUntrusted = false);
