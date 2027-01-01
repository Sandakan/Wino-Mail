# Sandakan/Wino-Mail Fork Maintenance Guide

This document tracks every customization maintained in `Sandakan/Wino-Mail` on top of upstream [`bkaankose/Wino-Mail`](https://github.com/bkaankose/Wino-Mail), so upstream release merges and CI builds remain predictable.

## Upstream Relationship

- **Upstream repository:** `https://github.com/bkaankose/Wino-Mail.git`
- **Sync policy:** Merge **tagged releases only** (stable `v*` or pre-release `beta-*`). Do **not** merge untagged commits from `upstream/main`.
- **Release target:** Windows x64 MSIX + App Installer feed + ZIP bundle via `.github/workflows/windows-build-release.yml`.
- **End-user installation guide:** [`scripts/release/windows/INSTALL.md`](scripts/release/windows/INSTALL.md) (GUI no-PowerShell primary method + optional PowerShell fallback).

---

## Maintained Fork Features & File Map

### 1. Payment, Pro, Unlimited Accounts & Local AI Unlock

Unlocks Pro, unlimited mail accounts, and Local AI / Magika without requiring a paid store license.

| File | Purpose |
| --- | --- |
| `src/Wino.Services/WinoBillingService.cs` | Returns `HasUnlimitedAccounts: true` and `HasPro: true` in `WinoPlanSnapshot`. |
| `src/Wino.Mail.ViewModels/Common/AccountManagementPageViewModelBase.cs` | Unlocks account-limit / Pro gates in account management base ViewModel. |
| `src/Wino.Mail.ViewModels/Common/WinoAccountManagementPageViewModel.cs` | Reflects active BYOK entitlement alongside upstream `IAgentRuntimeHost? _memory`, exposes `IsByokAiAvailable` and `OpenByokAiSettingsCommand`. |

### 2. Standalone BYOK AI Layer (Google Gemini)

Provides summaries, translations, draft rewrites, Mail Flow / Daily Briefing, Smart Search (Plan + Answer), and text-only Wino Assistant using the user's own API key (stored locally via `ISecureItemStore`, never synced).

**New fork files:**
- `src/Wino.Core.Domain/Enums/ByokAiProviderType.cs`
- `src/Wino.Core.Domain/Interfaces/IByokAiService.cs`
- `src/Wino.Core.Domain/Messaging/UI/ByokAiSettingsChangedMessage.cs`
- `src/Wino.Core.Domain/Models/Ai/ByokAiSettings.cs`
- `src/Wino.Services/ByokAi/ByokAiService.cs`
- `src/Wino.Services/ByokAi/ByokPromptTemplates.cs`
- `src/Wino.Services/ByokAi/ByokRateLimitException.cs`
- `src/Wino.Services/ByokAi/ByokRateLimiter.cs`
- `src/Wino.Services/ByokAi/GeminiAiProvider.cs`
- `src/Wino.Services/ByokAi/GeminiJsonContext.cs`
- `src/Wino.Services/ByokAi/IByokAiProvider.cs`

**Modified upstream files (minimal hooks):**
- `src/Wino.Core.Domain/Interfaces/IPreferencesService.cs` — `ByokAi*` preference properties
- `src/Wino.Services/PreferencesService.cs` — backing implementation for `ByokAi*` preferences
- `src/Wino.Core.Domain/Translations/en_US/resources.json` — `SettingsAppPreferences_ByokAi_*`, `WinoIntelligence_ByokActiveLine`, `WinoIntelligence_ByokLink_*`, `WinoAssistant_ByokTextOnly`
- `src/Wino.Services/ServicesContainerSetup.cs` — registers `ByokRateLimiter`, `GeminiAiProvider`, and `IByokAiService`
- `src/Wino.Services/WinoAccountIntelligenceSnapshotService.cs` — returns synthetic active entitlement when BYOK is configured
- `src/Wino.Services/WinoIntelligenceCoordinator.cs` — routes summarize/translate/rewrite through `IByokAiService` when configured
- `src/Wino.Services/SmartSearch/SmartSearchService.cs` — routes Smart Search planning (fast model) and answering (quality model) through `IByokAiService` when configured, surfacing actual provider error messages
- `src/Wino.Services/Briefing/BriefingOpenItemsService.cs` — BYOK routing for Daily Briefing
- `src/Wino.Services/Briefing/MailFlowClient.cs` — BYOK routing and rate-limit handling for Mail Flow
- `src/Wino.Services/IntelligenceSetupService.cs` — skips cloud quota estimate when BYOK is configured
- `src/Wino.Services/Assistant/AssistantReadingClient.cs` — BYOK text-only assistant reading
- `src/Wino.Services/Assistant/AssistantCommandService.cs` — BYOK text-only assistant command handling
- `src/Wino.Mail.ViewModels/Voice/VoiceBubbleController.cs` — maps `ByokAiConstants.TextOnlyErrorCode` to `Translator.WinoAssistant_ByokTextOnly`

### 3. WinUI BYOK Settings UI & Navigation

BYOK configuration lives at the **top of Settings → AI Features** (expanded by default), linked directly from **Settings → Wino Intelligence** (in both the Offer and Subscribed panels), and indexed by Settings Search.

| File | Purpose |
| --- | --- |
| `src/Wino.Mail.ViewModels/Ai/ByokAiSettingsViewModel.cs` | Dedicated child ViewModel holding BYOK settings state, load, save, and connection test commands. |
| `src/Wino.Mail.ViewModels/AiFeaturesPageViewModel.cs` | Composes `ByokAiSettingsViewModel` alongside `OnDeviceAiSettingsViewModel` and `McpServerSettingsViewModel`. |
| `src/Wino.Mail.ViewModels/WinoViewModelRegistration.cs` | Registers `Ai.ByokAiSettingsViewModel` as transient. |
| `src/Wino.Mail.ViewModels/Common/WinoAccountManagementPageViewModel.cs` | Exposes `IsByokAiAvailable` and `OpenByokAiSettingsCommand` (`SettingsRootNavigationRequested(WinoPage.AiFeaturesPage)`). |
| `src/Wino.Core.Domain/Models/Settings/SettingsSearchEntry.cs` | Adds BYOK search keywords (`byok;api key;gemini;google;ai;intelligence;custom model`) to `AiFeaturesPage` and a dedicated BYOK setting entry. |
| `src/Wino.Mail.WinUI/Views/Settings/AiFeaturesPage.xaml` | Renders the BYOK `SettingsExpander` at the top of AI Features (`IsExpanded="True"`). |
| `src/Wino.Mail.WinUI/Views/Settings/WinoIntelligencePage.xaml` | Adds clickable **Bring Your Own AI Key (BYOK)** link cards in both `OfferPanel` and `SubscribedPanel`. |
| `src/Wino.Mail.WinUI/WinRTExposedTypes.cs` | Exposes `ByokAiSettingsViewModel`, `ByokAiProviderOption`, and `List<ByokAiProviderOption>` for Release Native AOT XAML bindings. |

> **Note:** `src/Wino.Mail.WinUI/Views/Settings/AppPreferencesPage.xaml` and `src/Wino.Mail.ViewModels/AppPreferencesPageViewModel.cs` are intentionally kept **identical to upstream** to minimize merge conflicts.

### 4. Windows CI/Release Pipeline & Packaging

| File | Purpose |
| --- | --- |
| `.github/workflows/windows-build-release.yml` | Builds, signs, packages MSIX + App Installer feed + ZIP bundle, uploads artifacts, and publishes stable/beta releases with a link to `scripts/release/windows/INSTALL.md`. Triggered manually via `workflow_dispatch` (or release tags). |
| `scripts/release/windows/Install-WinoMail.ps1` | Optional PowerShell installer script that trusts `WinoMail-Fork.cer` and installs via App Installer or MSIX. |
| `scripts/release/windows/INSTALL.md` | User-facing installation guide (GUI no-PowerShell primary method, optional PowerShell fallback, upgrades, troubleshooting). |
| `src/Wino.Mail.WinUI/Wino.Mail.WinUI.csproj` | Adds `SkipNotificationHostPublish` / `SkipWidgetHostPublish` properties used by CI. |
| `FORK.md` | This maintenance document. |

---

## Upstream Merge & Conflict Preservation Checklist

When merging a new upstream release tag (`v*` or `beta-*`):

1. Always preserve all fork files listed in sections 1–4 above.
2. Keep upstream improvements everywhere else — especially `AppPreferencesPage.xaml` and `AppPreferencesPageViewModel.cs` (zero fork diff).
3. In `WinoAccountManagementPageViewModel.cs`, preserve both upstream constructor parameters/fields (e.g., `IAgentRuntimeHost? _memory`) and fork members (`IByokAiService? _byokAi`, `IsByokAiAvailable`, `OpenByokAiSettingsCommand`, BYOK access/subscription hooks).
4. In `src/Wino.Core.Domain/Translations/en_US/resources.json`, keep all fork `SettingsAppPreferences_ByokAi_*`, `WinoIntelligence_Byok*`, and `WinoAssistant_ByokTextOnly` keys alongside new upstream keys. Ensure valid JSON with no duplicate keys.
5. Do not introduce null-forgiving operators (`!`), warning suppressions, or reflection-based JSON (`WINOAOT001`, Native AOT, trimming, and `IDE0130` are enforced).
6. Note that `/docs/*` is ignored in `.gitignore`; keep fork docs at root (`FORK.md`) or under `scripts/release/windows/` (`INSTALL.md`) rather than modifying `.gitignore`.

---

## Release & Signing Notes

- **Stable release dispatch:** `create_release=true`, `release_tag="vX.Y.Z.W"`, `draft=false`, `prerelease=false` (published as Latest).
- **Beta pre-release dispatch:** `create_release=true`, `release_tag="beta-X.Y.Z.W"`, `draft=false`, `prerelease=true` (published as Pre-release).
- **Certificates:** When `WINO_SIGNING_CERT_BASE64` and `WINO_SIGNING_CERT_PASSWORD` repository secrets are not configured, CI signs each release with an ephemeral self-signed certificate (`WinoMail-Fork.cer`). Users must re-import the new certificate when upgrading across ephemeral builds.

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
6. If there are merge conflicts, read `FORK.md` first and resolve conflicts carefully while **preserving all fork changes**:
   - Payment & Pro/Local AI unlock (`WinoBillingService.cs`, `AccountManagementPageViewModelBase.cs`, `WinoAccountManagementPageViewModel.cs`)
   - Standalone Gemini BYOK AI layer (`src/Wino.Services/ByokAi/`, domain contracts/models/messages/preferences/en_US strings, and minimal hooks in `WinoAccountIntelligenceSnapshotService`, `WinoIntelligenceCoordinator`, `SmartSearchService`, `BriefingOpenItemsService`, `MailFlowClient`, `IntelligenceSetupService`, `AssistantReadingClient`, `AssistantCommandService`, `ServicesContainerSetup`)
   - WinUI BYOK Settings UI & Wino Intelligence link (`src/Wino.Mail.ViewModels/Ai/ByokAiSettingsViewModel.cs`, `AiFeaturesPageViewModel.cs`, `WinoViewModelRegistration.cs`, `WinoAccountManagementPageViewModel.cs`, `SettingsSearchEntry.cs`, `AiFeaturesPage.xaml`, `WinoIntelligencePage.xaml`, `WinRTExposedTypes.cs`, `VoiceBubbleController.cs`)
   - Windows CI/release workflow, installer, and fork docs (`.github/workflows/windows-build-release.yml`, `scripts/release/windows/Install-WinoMail.ps1`, `scripts/release/windows/INSTALL.md`, `FORK.md`, `SkipNotificationHostPublish` / `SkipWidgetHostPublish` in `Wino.Mail.WinUI.csproj`)
   Take upstream improvements everywhere else (including keeping `AppPreferencesPage.xaml` and `AppPreferencesPageViewModel.cs` aligned with upstream). Do not introduce null-forgiving operators (`!`), warning suppressions, or reflection JSON.
7. Verify the merged code (compile shared Release projects if .NET 11 is installed, and validate modified JSON/XML files). If verification fails or a conflict cannot be resolved safely, abort without pushing and summarize the exact conflict/error.
8. Push `main` to `origin` (this will NOT trigger a duplicate CI run because push-to-branch triggers are disabled).
9. Trigger a single release build for `$TAG` (stable published as Latest, beta published as Pre-release):
   - If `IS_BETA` is `true`:
     `gh workflow run windows-build-release.yml --repo Sandakan/Wino-Mail --ref main -f create_release=true -f release_tag="$TAG" -f draft=false -f prerelease=true`
   - If `IS_BETA` is `false`:
     `gh workflow run windows-build-release.yml --repo Sandakan/Wino-Mail --ref main -f create_release=true -f release_tag="$TAG" -f draft=false -f prerelease=false`
10. Report the upstream release tag merged, whether it was stable or beta, any conflicts resolved, the push commit SHA, and the GitHub Actions run URL.
```
