# Sandakan/Wino-Mail Fork Maintenance & Conflict Resolution Guide

This document is the **source of truth** for every customization maintained in `Sandakan/Wino-Mail` on top of upstream [`bkaankose/Wino-Mail`](https://github.com/bkaankose/Wino-Mail). When merging an upstream release creates conflicts, use the tables below to see **what is ours to keep**, **what to take from upstream**, and **how to merge each file cleanly**.

## Upstream Relationship & Branch Policy

- **Upstream repository:** `https://github.com/bkaankose/Wino-Mail.git`
- **Sync policy:** Merge **tagged releases only** (stable `v*` or pre-release `beta-*`). Do **not** merge untagged commits from `upstream/main`.
- **Last upstream release merged:** `v2.2.25.0` (upstream commit `bd44e2b`, merge commit `e16648b`).
- **Release target:** Windows x64 MSIX + App Installer feed + ZIP bundle via `.github/workflows/windows-build-release.yml`.
- **Fork patch versioning:** When shipping a fork-only fix between upstream releases, bump the 4th segment (e.g., `v2.2.25.1`, `v2.2.25.2`). The workflow automatically updates `Package.appxmanifest` and `WinoMail.appinstaller` to match so in-app updates and App Installer detect it.
- **End-user installation guide:** [`scripts/release/windows/INSTALL.md`](scripts/release/windows/INSTALL.md).

---

## Quick Conflict-Resolution Rule

| File Category | On Merge Conflict |
| --- | --- |
| **Fork-only files** (Section A) | Always keep **ours** (`git checkout --ours <file>`). Upstream does not own these. |
| **Modified upstream files** (Section B) | **Three-way merge manually.** Take all upstream changes and re-apply only the small fork hook described in that row. Never blindly `--ours` or `--theirs` a shared upstream file. |
| **Upstream-clean files** (Section C) | Always keep **upstream** (`git checkout --theirs <file>`). Do not re-introduce fork diffs here. |

---

## Section A: Fork-Only Files (Always Keep Ours)

Upstream does not ship these files. Always preserve them verbatim during merges:

| Area | Files |
| --- | --- |
| **CI / Release & Docs** | `.github/workflows/windows-build-release.yml`, `FORK.md`, `scripts/release/windows/INSTALL.md`, `scripts/release/windows/Install-WinoMail.ps1` |
| **BYOK AI Domain** | `src/Wino.Core.Domain/Enums/ByokAiProviderType.cs`, `src/Wino.Core.Domain/Interfaces/IByokAiService.cs`, `src/Wino.Core.Domain/Messaging/UI/ByokAiSettingsChangedMessage.cs`, `src/Wino.Core.Domain/Models/Ai/ByokAiSettings.cs` |
| **BYOK AI Implementation** | `src/Wino.Services/ByokAi/ByokAiService.cs`, `src/Wino.Services/ByokAi/ByokPromptTemplates.cs`, `src/Wino.Services/ByokAi/ByokRateLimitException.cs`, `src/Wino.Services/ByokAi/ByokRateLimiter.cs`, `src/Wino.Services/ByokAi/GeminiAiProvider.cs`, `src/Wino.Services/ByokAi/GeminiJsonContext.cs`, `src/Wino.Services/ByokAi/IByokAiProvider.cs` |
| **BYOK Settings ViewModel** | `src/Wino.Mail.ViewModels/Ai/ByokAiSettingsViewModel.cs` |
| **App Updater Models & Formatter** | `src/Wino.Core.Domain/Models/Updates/AppUpdateModels.cs`, `src/Wino.Mail.ViewModels/Common/AppUpdateProgressFormatter.cs` |

---

## Section B: Modified Upstream Files (Exact Hooks to Preserve)

### 1. Pro / Unlimited Accounts / Local AI Unlock

| File | What's Ours (Keep) | On Merge Conflict |
| --- | --- | --- |
| `src/Wino.Services/WinoBillingService.cs` | Returns `HasUnlimitedAccounts: true` and `HasPro: true` in `WinoPlanSnapshot`. | Keep upstream billing logic/signature changes; ensure the returned `WinoPlanSnapshot` keeps both flags `true`. |
| `src/Wino.Mail.ViewModels/Common/AccountManagementPageViewModelBase.cs` | Removes/bypasses the account-limit / Pro gate block (`6` lines removed vs upstream). | Keep upstream account-management improvements; ensure adding accounts is not blocked by free-tier limits. |

### 2. Core Contracts, Preferences, Search & Translations

| File | What's Ours (Keep) | On Merge Conflict |
| --- | --- | --- |
| `src/Wino.Core.Domain/Interfaces/IPreferencesService.cs` | `bool IncludeBetaAppUpdates { get; set; }` (next to `IsStoreUpdateNotificationsEnabled`), plus `ByokAiEnabled`, `ByokAiProvider`, `ByokAiFastModel`, `ByokAiQualityModel`, `ByokAiRequestsPerMinuteLimit`, `ByokAiMaxConcurrency` (in the AI region). | Keep every upstream property and keep all 7 fork properties. |
| `src/Wino.Services/PreferencesService.cs` | Backing properties for `IncludeBetaAppUpdates` (default `false`) and the 6 `ByokAi*` properties. | Keep every upstream property and keep all 7 fork backing properties. |
| `src/Wino.Core.Domain/Interfaces/IMicrosoftStoreService.cs` | Default-implemented `IsAppUpdateInProgress`, `LastUpdateCheckResult`, `CheckForUpdatesAsync(bool, CancellationToken)`, and `StartUpdateAsync(IProgress<AppUpdateProgress>?, bool, CancellationToken)`. | Keep all upstream members; preserve our 4 default-implemented update members (so non-Windows heads require zero changes). |
| `src/Wino.Core.Domain/Models/Settings/SettingsSearchEntry.cs` | (1) `Translator.SettingsAppPreferences_ByokAi_SearchKeywords` appended to the `AiFeaturesPage` entry. (2) Dedicated `ByokAi` search entry targeting `WinoPage.AiFeaturesPage` (`id: SettingsSearchIds.Setting(nameof(Interfaces.IByokAiService))`). (3) Dedicated **App updates** search entry targeting `WinoPage.AboutPage` (`id: SettingsSearchIds.Setting(nameof(Interfaces.IMicrosoftStoreService))`, `availability: PlatformSetting.StoreUpdateNotifications`). | Keep all upstream entries and re-append our 2 entries + the BYOK search keywords. |
| `src/Wino.Core.Domain/Translations/en_US/resources.json` | Fork keys only: `SettingsAppPreferences_ByokAi_*`, `WinoIntelligence_ByokActiveLine`, `WinoIntelligence_ByokLink_*`, `WinoAssistant_ByokTextOnly`, and `SettingsAbout_Updates_*`. | Keep all new/changed upstream keys alongside our fork keys. Never edit non-`en_US` locales by hand. Validate with strict JSON parse + zero duplicate keys. |

### 3. Shared Services & AI Routing Hooks

| File | What's Ours (Keep) | On Merge Conflict |
| --- | --- | --- |
| `src/Wino.Services/ServicesContainerSetup.cs` | Registers `ByokRateLimiter`, `GeminiAiProvider` (as `IByokAiProvider`), and `ByokAiService` (as `IByokAiService`) in `RegisterSharedServices`. | Keep all upstream registrations and keep those 3 BYOK registration lines. |
| `src/Wino.Services/WinoAccountIntelligenceSnapshotService.cs` | Implements `IRecipient<ByokAiSettingsChangedMessage>`; optional `IByokAiService? byokAi = null` constructor param; returns synthetic `Active` entitlement (`CreateByokActiveEntitlement`) in constructor, `GetEntitlementAsync`, `RefreshEntitlementAsync`, and `SetSignedOut` when `_byokAi?.IsConfigured == true`. | Keep all upstream entitlement/caching logic; keep the optional `IByokAiService? byokAi = null` param, `ByokAiSettingsChangedMessage` registration, and the early BYOK `Active` returns. |
| `src/Wino.Services/WinoIntelligenceCoordinator.cs` | Optional `IByokAiService? byokAi = null` constructor param; `GetAccessAsync` returns `new(true, true, localAccountId, true)` when BYOK is configured; `SummarizeAsync`, `TranslateAsync`, and `RewriteDraftAsync` route through `_byokAi` when configured. | Keep all upstream access/caching/mail-flow logic; preserve the optional param, `GetAccessAsync` short-circuit, and the 3 `_byokAi` ternary call sites. |
| `src/Wino.Services/SmartSearch/SmartSearchService.cs` | Optional `IByokAiService? byokAi = null` constructor param; Step 1 (`PlanSmartSearchAsync`, fast model) and Step 2 (`AnswerSmartSearchAsync`, quality model) route through `CallByokAsync(...)` when `byokAi?.IsConfigured == true`, surfacing raw provider error messages while preserving `isMailMissing` and cancellation. | Keep all upstream ranking, language, person-recall, and index logic; preserve the optional param, both `byokAi?.IsConfigured == true` branches, and `CallByokAsync<T>`. |
| `src/Wino.Services/Briefing/BriefingOpenItemsService.cs` | BYOK routing hooks so Daily Briefing / Mail Flow runs without a Wino Account when `_byokAi?.IsConfigured == true`. | Keep upstream queue/batch/DB logic; keep the `_byokAi` guards where Wino Account session/token checks would otherwise block Mail Flow. |
| `src/Wino.Services/Briefing/MailFlowClient.cs` | Optional `IByokAiService?` path using `ProcessMailFlowAsync`, local chain processing, `ByokRateLimitException` backoff handling, and `MailFlowResultValidator` validation. | Keep upstream NDJSON/encrypted server path untouched; preserve the BYOK branch and `ByokRateLimitException` catch block. |
| `src/Wino.Services/IntelligenceSetupService.cs` | Skips cloud quota estimate API call when BYOK is configured. | Keep upstream setup logic; preserve the BYOK early return in the estimate check. |
| `src/Wino.Services/Assistant/AssistantReadingClient.cs` | Optional `IByokAiService? byokAi = null` param; calls `_byokAi.ReadAssistantCommandAsync` (and compose) when configured. | Keep upstream client logic; preserve the optional param and BYOK branch. |
| `src/Wino.Services/Assistant/AssistantCommandService.cs` | Optional `IByokAiService? byokAi = null` param; returns `ByokAiConstants.TextOnlyErrorCode` on voice capture start when BYOK is configured. | Keep upstream voice streaming logic; preserve the optional param and text-only guard. |

### 4. ViewModels & WinUI Head

| File | What's Ours (Keep) | On Merge Conflict |
| --- | --- | --- |
| `src/Wino.Mail.ViewModels/WinoViewModelRegistration.cs` | Registers `Ai.ByokAiSettingsViewModel` as transient. | Keep all upstream registrations + this single registration line. |
| `src/Wino.Mail.ViewModels/AiFeaturesPageViewModel.cs` | Composes `ByokAiSettingsViewModel` (`ByokAi` property + `IsByokAiAvailable`) alongside `OnDeviceAiSettingsViewModel` and `McpServerSettingsViewModel`. | Keep all upstream child ViewModels and preserve `ByokAi` / `IsByokAiAvailable`. |
| `src/Wino.Mail.ViewModels/Common/WinoAccountManagementPageViewModel.cs` | Implements `IRecipient<ByokAiSettingsChangedMessage>`; optional `IByokAiService? byokAi = null` param; exposes `IsByokAiAvailable`, `OpenByokAiSettingsCommand` (navigates to `WinoPage.AiFeaturesPage`), and active BYOK status/access hooks. | **High-conflict file.** Always preserve **both** upstream params/fields (e.g., `IAgentRuntimeHost? _memory`, `MemoryDescription`) and all fork BYOK members/message registrations. |
| `src/Wino.Mail.ViewModels/Voice/VoiceBubbleController.cs` | Maps `ByokAiConstants.TextOnlyErrorCode` to `Translator.WinoAssistant_ByokTextOnly`. | Keep all upstream voice/Smart Search logic; preserve the single error-code switch arm. |
| `src/Wino.Mail.WinUI/Views/Settings/AiFeaturesPage.xaml` | Renders the BYOK `SettingsExpander` at the **top** of AI Features (`IsExpanded="True"`, bound to `ViewModel.ByokAi.*`). | Keep upstream On-Device AI and MCP Server sections below it; preserve our BYOK section header + expander at top. |
| `src/Wino.Mail.WinUI/Views/Settings/WinoIntelligencePage.xaml` | Clickable **Bring Your Own AI Key (BYOK)** link cards in both `OfferPanel` and `SubscribedPanel` (`Command="{x:Bind ViewModel.OpenByokAiSettingsCommand}"`). | Keep all upstream intelligence UI; preserve both link cards. |
| `src/Wino.Mail.WinUI/WinRTExposedTypes.cs` | `[assembly: GeneratedWinRTExposedExternalType(...)]` for `ByokAiSettingsViewModel`, `ByokAiProviderOption`, and `List<ByokAiProviderOption>`. | Keep all upstream entries + our 3 BYOK entries. Required for Release Native AOT XAML bindings. |
| `src/Wino.Mail.WinUI/Wino.Mail.WinUI.csproj` | `SkipNotificationHostPublish` / `SkipWidgetHostPublish` MSBuild properties used by CI (`4` lines). | Keep upstream project changes; preserve those two conditional properties. |

### 5. Direct GitHub Releases Auto-Updater & Check for Updates UI

| File | What's Ours (Keep) | On Merge Conflict |
| --- | --- | --- |
| `src/Wino.Platform.Windows/Services/AppInstallerUpdater.cs` | **Full fork replacement** (`#nullable enable`): direct GitHub Releases API client (`GitHubReleaseJsonContext`, zero reflection), `releases/latest` (stable) or `releases?per_page=15` (when `includePreReleases` is `true`), cancellable `.msix` download to `%TEMP%\WinoMailUpdate` with `%` + MB progress, `SHA256SUMS.txt` integrity check, `PackageManager.AddPackageAsync(..., DeploymentOptions.ForceTargetApplicationShutdown)`, Serilog error logging, and `0x800B0109`/`0x800B010A` untrusted-cert detection. | Always keep **ours** unless upstream switches away from `Package.Current.CheckUpdateAvailabilityAsync` / `AddPackageByAppInstallerFileAsync` in a way that supersedes GitHub Releases updates. |
| `src/Wino.Platform.Windows/Services/MicrosoftStoreService.cs` | Implements `IsAppUpdateInProgress`, `LastUpdateCheckResult`, `CheckForUpdatesAsync`, and staged `StartUpdateAsync(IProgress<AppUpdateProgress>, bool, CancellationToken)`. Routes `WindowsAppDistribution.Sideload` and `Beta` through `AppInstallerUpdater`; keeps `Store` on `StoreContext` with staged progress and Serilog failure logging. | Keep upstream Store purchase/review/license logic verbatim; preserve only the `#region Updates` implementation and the 2 state properties. |
| `src/Wino.Mail.ViewModels/Common/AboutPageViewModel.cs` | **App updates** state/commands: `IsAppUpdateSupported`, `IncludeBetaAppUpdates`, progress/status/InfoBar properties, `CheckForUpdatesCommand`, `InstallUpdateCommand`, `CancelUpdateCommand`, `OpenUpdateReleasePageCommand`, and cached `LastUpdateCheckResult` initialization. | Keep all upstream About commands (WhatsNew, Diagnostics, Logs, Navigate); preserve our update state properties, commands, and `IncludeBetaAppUpdates` handler in `Receive(PreferenceChangedMessage)`. |
| `src/Wino.Mail.WinUI/Views/Settings/AboutPage.xaml` | Expanded **App updates** `SettingsExpander` (right below the app description, above What's New) with Check/Install/Cancel buttons, `ProgressBar` + detail text, Success/Error `InfoBar`s, **Open release page** buttons, and **Include beta pre-releases** `ToggleSwitch`. | Keep all upstream About cards (What's New, links, Diagnostics, Version); preserve our `AboutPageUpdatesExpander` block. |
| `src/Wino.Mail.ViewModels/Shell/WinoAppShellViewModel.cs` | `ShowStoreUpdateCardIfNeededAsync` calls `_storeService.CheckForUpdatesAsync(PreferencesService.IncludeBetaAppUpdates)` and formats offered version; `InstallStoreUpdateAsync` uses staged `IProgress<AppUpdateProgress>` with `AppUpdateProgressFormatter` to display live download/verify/install/error details. | Keep all upstream shell/mode/menu logic; preserve only those two update methods. |

---

## Section C: Intentionally Upstream-Clean Files

Keep these **identical to upstream** (zero fork diff) to avoid pointless merge conflicts:

- `src/Wino.Mail.WinUI/Views/Settings/AppPreferencesPage.xaml`
- `src/Wino.Mail.ViewModels/AppPreferencesPageViewModel.cs`
- `src/Wino.Services/WinoAccountProfileService.cs`
- `src/Wino.Mail.WinUI/Package.appxmanifest` (version is updated dynamically at build time in CI from `release_tag`)

---

## Release & Signing Notes

- **Stable release dispatch:** `create_release=true`, `release_tag="vX.Y.Z.W"`, `draft=false`, `prerelease=false` (published as Latest).
- **Beta pre-release dispatch:** `create_release=true`, `release_tag="beta-X.Y.Z.W"`, `draft=false`, `prerelease=true` (published as Pre-release).
- **Fork patch release:** Bump the 4th digit (e.g., `v2.2.25.2`) when releasing fork fixes on top of an existing upstream version. The workflow automatically prepends a *Fork fix release* note and bumps `Package.appxmanifest` + `WinoMail.appinstaller`.
- **Signing certificates:** `WINO_SIGNING_CERT_BASE64` and `WINO_SIGNING_CERT_PASSWORD` are configured in `Sandakan/Wino-Mail` GitHub Secrets. All releases built with those secrets share the same certificate thumbprint so in-app updates install silently once the public `WinoMail-Fork.cer` is trusted in **Local Machine → Trusted People**.
- **If a cert needs to be generated/rotated again** (Windows PowerShell):
  ```powershell
  $password = Read-Host -Prompt 'Choose a PFX password' -AsSecureString
  $cert = New-SelfSignedCertificate `
    -Type Custom `
    -Subject 'CN=WinoMail-Fork' `
    -KeyUsage DigitalSignature `
    -FriendlyName 'WinoMail Fork Signing Cert' `
    -CertStoreLocation 'Cert:\CurrentUser\My' `
    -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}') `
    -NotAfter (Get-Date).AddYears(10)

  Export-PfxCertificate -Cert $cert -FilePath .\WinoMail-Fork.pfx -Password $password | Out-Null
  Export-Certificate -Cert $cert -FilePath .\WinoMail-Fork.cer -Type CERT | Out-Null
  [Convert]::ToBase64String([IO.File]::ReadAllBytes((Resolve-Path .\WinoMail-Fork.pfx))) | Set-Clipboard
  Write-Host "Thumbprint: $($cert.Thumbprint)"
  ```
  Update `WINO_SIGNING_CERT_BASE64` and `WINO_SIGNING_CERT_PASSWORD` in **GitHub → `Sandakan/Wino-Mail` → Settings → Secrets and variables → Actions**, then import the new `WinoMail-Fork.cer` once into **Local Machine → Trusted People**.

---

## Coding & Build Rules to Respect During Conflict Resolution

- **Zero null-forgiving operators (`!`)** and **zero warning suppressions** (`#pragma warning`, `NoWarn`, `SuppressMessage`).
- **Zero reflection-based JSON** — always use source-generated `JsonSerializerContext` (`GeminiJsonContext`, `GitHubReleaseJsonContext`).
- **WinUI Release Native AOT:** compiled `x:Bind` only (never runtime `{Binding}` through shared types), concrete collection types for `ItemsSource` (`WINOAOT001`), and keep `WinRTExposedTypes.cs` updated.
- **Namespaces match folder paths (`IDE0130` is an error).**
- **`.gitignore` ignores `/docs/*`** — keep fork documentation at root (`FORK.md`) or under `scripts/release/windows/`.

---

## Remote Automation Sync Prompt

```markdown
Check if the upstream repo https://github.com/bkaankose/Wino-Mail.git has a new **tagged release** (either a stable `v*` release or a `beta-*` pre-release) not yet merged/released in `Sandakan/Wino-Mail`. Do NOT merge untagged commits from `upstream/main`.

1. Query the latest upstream release (including pre-releases):
   `gh release list --repo bkaankose/Wino-Mail --limit 5 --json tagName,isPrerelease,isDraft,publishedAt`
   Pick the newest non-draft release whose `tagName` starts with `v` or `beta-`. Record `TAG` and `IS_BETA` (`true` if `isPrerelease` is true or `TAG` starts with `beta-`, else `false`).
2. Check if `Sandakan/Wino-Mail` already has a published release with that exact `TAG`:
   `gh release view "$TAG" --repo Sandakan/Wino-Mail`
   If it exists (and is not a draft), stop and report that the fork is already up to date with `$TAG`.
3. Ensure git remote `upstream` points to `https://github.com/bkaankose/Wino-Mail.git`, then fetch the exact upstream release tag and `origin/main`:
   `git fetch upstream "refs/tags/$TAG:refs/tags/$TAG" && git fetch origin main`
4. Checkout `main` tracking `origin/main`.
5. Merge `refs/tags/$TAG` into `main` (`git merge --no-ff "refs/tags/$TAG"`). (If already an ancestor and no new commits exist, continue to step 8.)
6. If there are merge conflicts, read `FORK.md` first and resolve every conflict using Sections A, B, and C:
   - Keep all Section A fork-only files verbatim.
   - Manually three-way merge Section B modified upstream files, keeping both upstream updates and the exact fork hook listed in each row.
   - Keep all Section C files identical to upstream (`AppPreferencesPage.*`, `WinoAccountProfileService.cs`, `Package.appxmanifest`).
   - Do not introduce null-forgiving operators (`!`), warning suppressions, or reflection JSON.
7. Verify the merged code (compile shared Release projects with .NET 11, validate `en_US/resources.json` for valid JSON and zero duplicates, validate modified XAML XML). If verification fails or a conflict cannot be resolved safely, abort without pushing and summarize the exact conflict/error.
8. Push `main` to `origin`.
9. Trigger a single release build for `$TAG`:
   - If `IS_BETA` is `true`:
     `gh workflow run windows-build-release.yml --repo Sandakan/Wino-Mail --ref main -f create_release=true -f release_tag="$TAG" -f draft=false -f prerelease=true`
   - If `IS_BETA` is `false`:
     `gh workflow run windows-build-release.yml --repo Sandakan/Wino-Mail --ref main -f create_release=true -f release_tag="$TAG" -f draft=false -f prerelease=false`
10. Report the upstream release tag merged, whether it was stable or beta, any conflicts resolved, the push commit SHA, and the GitHub Actions run URL.
```
