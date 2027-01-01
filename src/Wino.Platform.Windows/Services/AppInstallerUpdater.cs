#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.Management.Deployment;
using Wino.Core.Domain.Interfaces;
using Wino.Core.Domain.Models.Updates;

namespace Wino.Platform.Windows.Services;

/// <summary>
/// Checks, downloads, verifies, and installs Windows sideload/beta fork releases directly from GitHub Releases,
/// providing staged progress and Serilog diagnostics regardless of whether the package was installed via .appinstaller or .msix.
/// </summary>
internal static class AppInstallerUpdater
{
    internal const string LatestReleaseApiUrl = "https://api.github.com/repos/Sandakan/Wino-Mail/releases/latest";
    internal const string AllReleasesApiUrl = "https://api.github.com/repos/Sandakan/Wino-Mail/releases?per_page=15";
    internal const string ReleasesPageUrl = "https://github.com/Sandakan/Wino-Mail/releases";
    private const string UserAgentValue = "WinoMail-Fork-Updater";
    private const string ChecksumsAssetName = "SHA256SUMS.txt";
    private const int DownloadBufferSize = 81920;

    private static readonly TimeSpan ProgressThrottle = TimeSpan.FromMilliseconds(150);

    private static readonly HttpClient MetadataClient = CreateHttpClient(TimeSpan.FromSeconds(30));
    private static readonly HttpClient DownloadClient = CreateHttpClient(Timeout.InfiniteTimeSpan);

    private static readonly ProductInfoHeaderValue UserAgentHeader = new(UserAgentValue, "1.0");

    public static async Task<AppUpdateCheckResult> CheckForUpdatesAsync(
        bool includePreReleases,
        CancellationToken cancellationToken = default)
    {
        var currentVersion = GetCurrentPackageVersion();
        var checkedAt = DateTimeOffset.UtcNow;

        try
        {
            var candidate = await FetchLatestCandidateAsync(includePreReleases, cancellationToken).ConfigureAwait(false);
            if (candidate is null)
            {
                Serilog.Log.Information(
                    "GitHub Releases update check found no installable MSIX release (includePreReleases={IncludePreReleases}, current={CurrentVersion}).",
                    includePreReleases,
                    currentVersion);
                return new AppUpdateCheckResult(false, currentVersion.ToString(), null, includePreReleases, ReleasesPageUrl, null, checkedAt);
            }

            var isAvailable = candidate.Version > currentVersion;
            Serilog.Log.Information(
                "GitHub Releases update check completed (current={CurrentVersion}, latest={LatestVersion}, prerelease={IsPreRelease}, available={IsAvailable}).",
                currentVersion,
                candidate.Version,
                candidate.IsPreRelease,
                isAvailable);

            return new AppUpdateCheckResult(
                isAvailable,
                currentVersion.ToString(),
                candidate.Version.ToString(),
                candidate.IsPreRelease,
                candidate.ReleaseUrl,
                null,
                checkedAt);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Serilog.Log.Warning(ex, "GitHub Releases update check failed (includePreReleases={IncludePreReleases}).", includePreReleases);
            return new AppUpdateCheckResult(false, currentVersion.ToString(), null, includePreReleases, ReleasesPageUrl, ex.Message, checkedAt);
        }
    }

    public static async Task<bool> IsUpdateAvailableAsync(bool includePreReleases = false)
        => (await CheckForUpdatesAsync(includePreReleases).ConfigureAwait(false)).IsUpdateAvailable;

    public static async Task<bool> InstallAsync(
        IProgress<AppUpdateProgress>? progress,
        bool includePreReleases,
        IWinoLogger logger,
        CancellationToken cancellationToken = default)
    {
        var currentVersion = GetCurrentPackageVersion();
        ReleaseCandidate? candidate = null;
        string? localMsixPath = null;

        try
        {
            progress?.Report(new AppUpdateProgress(AppUpdateStage.Checking, Percentage: -1));
            candidate = await FetchLatestCandidateAsync(includePreReleases, cancellationToken).ConfigureAwait(false);
            if (candidate is null || candidate.Version <= currentVersion)
            {
                Serilog.Log.Information(
                    "No newer GitHub Release available to install (current={CurrentVersion}, latest={LatestVersion}).",
                    currentVersion,
                    candidate?.Version);
                progress?.Report(new AppUpdateProgress(
                    AppUpdateStage.UpToDate,
                    Percentage: 100,
                    TargetVersion: currentVersion.ToString(),
                    ReleaseUrl: candidate?.ReleaseUrl ?? ReleasesPageUrl));
                return false;
            }

            var targetVersion = candidate.Version.ToString();
            var updateDir = Path.Combine(Path.GetTempPath(), "WinoMailUpdate");
            PrepareUpdateDirectory(updateDir);

            localMsixPath = Path.Combine(updateDir, candidate.MsixAssetName);
            await DownloadMsixAsync(candidate, localMsixPath, targetVersion, progress, cancellationToken).ConfigureAwait(false);

            if (!string.IsNullOrWhiteSpace(candidate.ChecksumsUrl))
            {
                progress?.Report(new AppUpdateProgress(
                    AppUpdateStage.Verifying,
                    Percentage: -1,
                    TargetVersion: targetVersion,
                    ReleaseUrl: candidate.ReleaseUrl));

                await VerifyChecksumAsync(candidate.ChecksumsUrl, candidate.MsixAssetName, localMsixPath, cancellationToken).ConfigureAwait(false);
            }

            progress?.Report(new AppUpdateProgress(
                AppUpdateStage.Installing,
                Percentage: 0,
                TargetVersion: targetVersion,
                ReleaseUrl: candidate.ReleaseUrl));

            Serilog.Log.Information(
                "Installing update package {AssetName} (version={TargetVersion}, size={SizeBytes} bytes).",
                candidate.MsixAssetName,
                targetVersion,
                new FileInfo(localMsixPath).Length);

            var packageManager = new PackageManager();
            var operation = packageManager.AddPackageAsync(
                new Uri(localMsixPath),
                null,
                DeploymentOptions.ForceTargetApplicationShutdown);

            var deploymentProgress = progress is null
                ? null
                : new Progress<DeploymentProgress>(value => progress.Report(new AppUpdateProgress(
                    AppUpdateStage.Installing,
                    Percentage: value.percentage,
                    TargetVersion: targetVersion,
                    ReleaseUrl: candidate.ReleaseUrl)));

            var result = deploymentProgress is null
                ? await operation
                : await operation.AsTask(deploymentProgress);

            if (result.ExtendedErrorCode is null)
            {
                Serilog.Log.Information("Update package {TargetVersion} installed successfully; restarting.", targetVersion);
                progress?.Report(new AppUpdateProgress(
                    AppUpdateStage.Restarting,
                    Percentage: 100,
                    TargetVersion: targetVersion,
                    ReleaseUrl: candidate.ReleaseUrl));
                return true;
            }

            var hResult = result.ExtendedErrorCode.HResult;
            var hResultHex = $"0x{unchecked((uint)hResult):X8}";
            var errorText = string.IsNullOrWhiteSpace(result.ErrorText) ? result.ExtendedErrorCode.Message : result.ErrorText;
            var isCertError = IsCertificateUntrustedError(hResult, errorText);

            Serilog.Log.Warning(
                "Update installation failed for {TargetVersion} (HRESULT {HResult}, certUntrusted={IsCertUntrusted}): {ErrorText}",
                targetVersion,
                hResultHex,
                isCertError,
                errorText);

            logger.TrackEvent("GitHub Release update installation did not complete", new Dictionary<string, string>
            {
                { "HResult", hResultHex },
                { "TargetVersion", targetVersion },
                { "CertUntrusted", isCertError.ToString() },
                { nameof(result.ErrorText), errorText }
            });

            progress?.Report(new AppUpdateProgress(
                AppUpdateStage.Failed,
                Percentage: -1,
                TargetVersion: targetVersion,
                ReleaseUrl: candidate.ReleaseUrl,
                ErrorMessage: errorText,
                ErrorCode: hResultHex,
                IsCertificateUntrusted: isCertError));

            TryDeleteFile(localMsixPath);
            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Serilog.Log.Information("App update cancelled by user.");
            TryDeleteFile(localMsixPath);
            progress?.Report(new AppUpdateProgress(
                AppUpdateStage.Cancelled,
                Percentage: -1,
                TargetVersion: candidate?.Version.ToString(),
                ReleaseUrl: candidate?.ReleaseUrl ?? ReleasesPageUrl));
            return false;
        }
        catch (Exception ex)
        {
            var hResult = ex.HResult;
            var hResultHex = $"0x{unchecked((uint)hResult):X8}";
            var isCertError = IsCertificateUntrustedError(hResult, ex.Message);

            Serilog.Log.Warning(ex, "App update failed (HRESULT {HResult}, certUntrusted={IsCertUntrusted}).", hResultHex, isCertError);
            logger.TrackEvent("GitHub Release update threw an exception", new Dictionary<string, string>
            {
                { "HResult", hResultHex },
                { "CertUntrusted", isCertError.ToString() },
                { "ErrorMessage", ex.Message }
            });

            TryDeleteFile(localMsixPath);
            progress?.Report(new AppUpdateProgress(
                AppUpdateStage.Failed,
                Percentage: -1,
                TargetVersion: candidate?.Version.ToString(),
                ReleaseUrl: candidate?.ReleaseUrl ?? ReleasesPageUrl,
                ErrorMessage: ex.Message,
                ErrorCode: hResultHex,
                IsCertificateUntrusted: isCertError));
            return false;
        }
    }

    private static async Task<ReleaseCandidate?> FetchLatestCandidateAsync(bool includePreReleases, CancellationToken cancellationToken)
    {
        if (!includePreReleases)
        {
            using var request = CreateGitHubRequest(LatestReleaseApiUrl);
            using var response = await MetadataClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var release = JsonSerializer.Deserialize(json, GitHubReleaseJsonContext.Default.GitHubReleaseDto);
            return release is null ? null : TryCreateCandidate(release);
        }

        using var listRequest = CreateGitHubRequest(AllReleasesApiUrl);
        using var listResponse = await MetadataClient.SendAsync(listRequest, cancellationToken).ConfigureAwait(false);
        listResponse.EnsureSuccessStatusCode();

        var listJson = await listResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var releases = JsonSerializer.Deserialize(listJson, GitHubReleaseJsonContext.Default.ListGitHubReleaseDto);
        return SelectLatestCandidate(releases);
    }

    internal static ReleaseCandidate? SelectLatestCandidate(IEnumerable<GitHubReleaseDto>? releases)
    {
        if (releases is null)
            return null;

        ReleaseCandidate? best = null;
        foreach (var release in releases)
        {
            var candidate = TryCreateCandidate(release);
            if (candidate is null)
                continue;

            if (best is null || candidate.Version > best.Version)
                best = candidate;
        }

        return best;
    }

    internal static ReleaseCandidate? TryCreateCandidate(GitHubReleaseDto release)
    {
        if (release.Draft || release.Assets is null || release.Assets.Count == 0)
            return null;

        var version = TryParseReleaseVersion(release.TagName);
        if (version is null)
            return null;

        var msix = release.Assets.FirstOrDefault(static asset =>
            !string.IsNullOrWhiteSpace(asset.Name) &&
            !string.IsNullOrWhiteSpace(asset.BrowserDownloadUrl) &&
            asset.Name.StartsWith("WinoMail-", StringComparison.OrdinalIgnoreCase) &&
            asset.Name.EndsWith("-x64.msix", StringComparison.OrdinalIgnoreCase));

        if (msix is null || string.IsNullOrWhiteSpace(msix.Name) || string.IsNullOrWhiteSpace(msix.BrowserDownloadUrl))
            return null;

        var checksums = release.Assets.FirstOrDefault(static asset =>
            string.Equals(asset.Name, ChecksumsAssetName, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(asset.BrowserDownloadUrl));

        var releaseUrl = string.IsNullOrWhiteSpace(release.HtmlUrl) ? ReleasesPageUrl : release.HtmlUrl;
        return new ReleaseCandidate(
            version,
            release.Prerelease || (release.TagName?.StartsWith("beta-", StringComparison.OrdinalIgnoreCase) == true),
            releaseUrl,
            msix.Name,
            msix.BrowserDownloadUrl,
            msix.Size > 0 ? msix.Size : null,
            checksums?.BrowserDownloadUrl);
    }

    internal static Version? TryParseReleaseVersion(string? tagName)
    {
        if (string.IsNullOrWhiteSpace(tagName))
            return null;

        var value = tagName.Trim();
        if (value.StartsWith("refs/tags/", StringComparison.OrdinalIgnoreCase))
            value = value["refs/tags/".Length..];

        if (value.StartsWith("beta-", StringComparison.OrdinalIgnoreCase))
            value = value["beta-".Length..];
        else if (value.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            value = value[1..];

        var parts = value.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is < 3 or > 4)
            return null;

        if (!int.TryParse(parts[0], out var major) ||
            !int.TryParse(parts[1], out var minor) ||
            !int.TryParse(parts[2], out var build))
            return null;

        var revision = 0;
        if (parts.Length == 4 && !int.TryParse(parts[3], out revision))
            return null;

        return new Version(major, minor, build, revision);
    }

    internal static string? TryReadExpectedSha256(string sumsContent, string assetName)
    {
        if (string.IsNullOrWhiteSpace(sumsContent) || string.IsNullOrWhiteSpace(assetName))
            return null;

        foreach (var rawLine in sumsContent.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.TrimStart('\uFEFF').Trim();
            if (line.Length == 0)
                continue;

            var parts = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
                continue;

            var hash = parts[0].Trim();
            var name = parts[1].Trim().TrimStart('*');
            if (hash.Length == 64 && string.Equals(name, assetName, StringComparison.OrdinalIgnoreCase))
                return hash.ToLowerInvariant();
        }

        return null;
    }

    internal static bool IsCertificateUntrustedError(int hResult, string? errorText)
    {
        if (unchecked((uint)hResult) is 0x800B0109u or 0x800B010Au)
            return true;

        if (string.IsNullOrWhiteSpace(errorText))
            return false;

        return errorText.Contains("0x800B0109", StringComparison.OrdinalIgnoreCase) ||
               errorText.Contains("0x800B010A", StringComparison.OrdinalIgnoreCase) ||
               errorText.Contains("untrusted", StringComparison.OrdinalIgnoreCase) ||
               errorText.Contains("root certificate", StringComparison.OrdinalIgnoreCase) ||
               errorText.Contains("certificate chain", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task DownloadMsixAsync(
        ReleaseCandidate candidate,
        string localMsixPath,
        string targetVersion,
        IProgress<AppUpdateProgress>? progress,
        CancellationToken cancellationToken)
    {
        Serilog.Log.Information("Downloading update package {AssetName} from {Url}.", candidate.MsixAssetName, candidate.MsixDownloadUrl);

        using var request = new HttpRequestMessage(HttpMethod.Get, candidate.MsixDownloadUrl);
        request.Headers.UserAgent.Add(UserAgentHeader);

        using var response = await DownloadClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength ?? candidate.MsixSize;
        progress?.Report(new AppUpdateProgress(
            AppUpdateStage.Downloading,
            Percentage: totalBytes is > 0 ? 0 : -1,
            BytesReceived: 0,
            TotalBytes: totalBytes,
            TargetVersion: targetVersion,
            ReleaseUrl: candidate.ReleaseUrl));

        await using var sourceStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var targetStream = new FileStream(localMsixPath, FileMode.Create, FileAccess.Write, FileShare.None, DownloadBufferSize, useAsync: true);

        var buffer = new byte[DownloadBufferSize];
        long totalRead = 0;
        var lastReported = DateTimeOffset.UtcNow;

        while (true)
        {
            var read = await sourceStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
                break;

            await targetStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            totalRead += read;

            var now = DateTimeOffset.UtcNow;
            if (progress is not null && now - lastReported >= ProgressThrottle)
            {
                lastReported = now;
                var pct = totalBytes is > 0 ? Math.Clamp(totalRead * 100.0 / totalBytes.Value, 0, 100) : -1;
                progress.Report(new AppUpdateProgress(
                    AppUpdateStage.Downloading,
                    Percentage: pct,
                    BytesReceived: totalRead,
                    TotalBytes: totalBytes,
                    TargetVersion: targetVersion,
                    ReleaseUrl: candidate.ReleaseUrl));
            }
        }

        await targetStream.FlushAsync(cancellationToken).ConfigureAwait(false);

        progress?.Report(new AppUpdateProgress(
            AppUpdateStage.Downloading,
            Percentage: 100,
            BytesReceived: totalRead,
            TotalBytes: totalBytes ?? totalRead,
            TargetVersion: targetVersion,
            ReleaseUrl: candidate.ReleaseUrl));
    }

    private static async Task VerifyChecksumAsync(
        string checksumsUrl,
        string assetName,
        string localMsixPath,
        CancellationToken cancellationToken)
    {
        string sumsContent;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, checksumsUrl);
            request.Headers.UserAgent.Add(UserAgentHeader);
            using var response = await MetadataClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Serilog.Log.Warning("Could not download {ChecksumsAssetName} (HTTP {StatusCode}); skipping integrity check.", ChecksumsAssetName, (int)response.StatusCode);
                return;
            }

            sumsContent = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Serilog.Log.Warning(ex, "Could not fetch {ChecksumsAssetName}; skipping integrity check.", ChecksumsAssetName);
            return;
        }

        var expected = TryReadExpectedSha256(sumsContent, assetName);
        if (expected is null)
        {
            Serilog.Log.Warning("No SHA-256 entry found for {AssetName} in {ChecksumsAssetName}; skipping integrity check.", assetName, ChecksumsAssetName);
            return;
        }

        await using var stream = new FileStream(localMsixPath, FileMode.Open, FileAccess.Read, FileShare.Read, DownloadBufferSize, useAsync: true);
        var actualBytes = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        var actual = Convert.ToHexStringLower(actualBytes);

        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
        {
            Serilog.Log.Warning("SHA-256 mismatch for {AssetName}: expected={Expected}, actual={Actual}.", assetName, expected, actual);
            throw new InvalidOperationException($"Package integrity verification failed for {assetName} (SHA-256 mismatch).");
        }

        Serilog.Log.Information("SHA-256 verification succeeded for {AssetName}.", assetName);
    }

    private static HttpRequestMessage CreateGitHubRequest(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.Add(UserAgentHeader);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return request;
    }

    private static HttpClient CreateHttpClient(TimeSpan timeout) => new() { Timeout = timeout };

    private static Version GetCurrentPackageVersion()
    {
        var v = Package.Current.Id.Version;
        return new Version(v.Major, v.Minor, v.Build, v.Revision);
    }

    private static void PrepareUpdateDirectory(string updateDir)
    {
        Directory.CreateDirectory(updateDir);
        foreach (var file in Directory.EnumerateFiles(updateDir))
        {
            TryDeleteFile(file);
        }
    }

    private static void TryDeleteFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex)
        {
            Serilog.Log.Debug(ex, "Could not delete temporary update file {Path}.", path);
        }
    }

    internal sealed record ReleaseCandidate(
        Version Version,
        bool IsPreRelease,
        string ReleaseUrl,
        string MsixAssetName,
        string MsixDownloadUrl,
        long? MsixSize,
        string? ChecksumsUrl);
}

internal sealed record GitHubReleaseDto(
    [property: JsonPropertyName("tag_name")] string? TagName,
    [property: JsonPropertyName("html_url")] string? HtmlUrl,
    [property: JsonPropertyName("draft")] bool Draft,
    [property: JsonPropertyName("prerelease")] bool Prerelease,
    [property: JsonPropertyName("assets")] List<GitHubReleaseAssetDto>? Assets);

internal sealed record GitHubReleaseAssetDto(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("browser_download_url")] string? BrowserDownloadUrl,
    [property: JsonPropertyName("size")] long Size);

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(GitHubReleaseDto))]
[JsonSerializable(typeof(List<GitHubReleaseDto>))]
internal sealed partial class GitHubReleaseJsonContext : JsonSerializerContext;
