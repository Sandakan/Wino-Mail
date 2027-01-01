# Installing Wino Mail (Windows x64)

This guide explains how to install the Wino Mail fork on Windows 10/11 (x64) **without running PowerShell scripts**, plus an optional PowerShell fallback and troubleshooting steps.

## Before you begin

1. Go to the [latest release](https://github.com/Sandakan/Wino-Mail/releases/latest) (or the specific release tag you want).
2. Download **`WinoMail-<version>-x64.zip`** (or download all individual release files into the same folder).
3. *(Recommended)* Before extracting, right-click the `.zip` file → **Properties** → check **Unblock** (if shown at the bottom) → **OK**. This prevents Windows from blocking the extracted files.
4. Extract the `.zip` file to a normal folder (for example, `Downloads\WinoMail`).

You should see these files in the extracted folder:
- `WinoMail-Fork.cer` — the signing certificate for the package
- `WinoMail.appinstaller` — the App Installer descriptor (checks GitHub Releases for updates)
- `WinoMail-<version>-x64.msix` — the application package
- `Install-WinoMail.ps1` — optional installer script
- `SHA256SUMS.txt` — SHA-256 checksums for verifying downloads

---

## Method 1: Install using the Windows GUI (Recommended — No PowerShell)

### Step 1: Trust the signing certificate

1. Double-click **`WinoMail-Fork.cer`**.
2. Click **Install Certificate…**.
3. Under **Store Location**, select **Local Machine**, then click **Next**. (Accept the UAC administrator prompt.)
4. Select **Place all certificates in the following store**, then click **Browse…**.
5. Choose **Trusted People**, then click **OK** → **Next** → **Finish**.
6. Wait for the **"The import was successful."** message and click **OK**.

> If **Trusted People** does not work on your system policy, you can also import into **Trusted Root Certification Authorities**, though **Trusted People** is sufficient and preferred for sideloaded MSIX packages.

### Step 2: Install the app

Close Wino Mail if it is already running, then choose one of the following:

- **With App Installer (recommended):** Double-click **`WinoMail.appinstaller`** and click **Install** (or **Update**). This registers the GitHub Releases update feed.
- **Direct MSIX install:** If `WinoMail.appinstaller` fails or **App Installer** is not available on your PC, double-click **`WinoMail-<version>-x64.msix`** and click **Install** (or **Update**).

### Step 3: Enable sideloading (only if Windows asks)

If Windows says your device does not allow sideloaded apps:
1. Open **Settings** → **System** → **For developers** (on Windows 10: **Settings** → **Update & Security** → **For developers**).
2. Turn on **Developer Mode** (or **Sideload apps**).
3. Retry Step 2.

---

## Method 2: Optional PowerShell fallback

If you prefer using PowerShell or want to automate the steps:

### Run the bundled script bypassing Execution Policy

Open **Terminal / PowerShell** in the extracted folder and run:

```powershell
Get-ChildItem -File | Unblock-File
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-WinoMail.ps1
```

### Run the commands manually (as Administrator)

```powershell
Import-Certificate -FilePath .\WinoMail-Fork.cer -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople'
Add-AppxPackage -Path .\WinoMail.appinstaller -AppInstallerFile -ForceTargetApplicationShutdown
```

If the `AppInstaller` command fails, install the `.msix` directly:

```powershell
$msix = Get-ChildItem -Filter 'WinoMail-*-x64.msix' | Select-Object -First 1
Add-AppxPackage -Path $msix.FullName -ForceApplicationShutdown
```

---

## Upgrading to a new release

Releases built without persistent signing secrets (`WINO_SIGNING_CERT_BASE64` / `WINO_SIGNING_CERT_PASSWORD`) are signed with a **new ephemeral self-signed certificate** on each build.

When upgrading between releases signed with different certificates:
1. Download and extract the new release.
2. Re-import the new **`WinoMail-Fork.cer`** into **Local Machine → Trusted People** (Method 1, Step 1).
3. Double-click **`WinoMail.appinstaller`** or **`WinoMail-<version>-x64.msix`** to update. Your existing mail accounts and local data are preserved as long as the package identity remains the same.

---

## Troubleshooting

### "running scripts is disabled on this system" / `PSSecurityException`
Windows PowerShell blocks `.ps1` scripts by default. Either use **Method 1 (GUI)** above, or run the script with `-ExecutionPolicy Bypass`:
```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-WinoMail.ps1
```

### "Install-WinoMail.ps1 is not digitally signed" / SmartScreen warning
Downloaded files carry a Windows Mark of the Web. Unblock the `.zip` before extracting (Properties → **Unblock** → **OK**), or run `Get-ChildItem -File | Unblock-File` inside the extracted folder.

### Error `0x800B0109` or "The root certificate is not trusted"
`WinoMail-Fork.cer` was not imported into **Local Machine → Trusted People** (maybe it was accidentally imported into **Current User** instead). Re-run Method 1, Step 1 and make sure **Local Machine** and **Trusted People** are selected.

### App Installer fails to open or install
- Ensure **App Installer** is installed/updated from the Microsoft Store.
- If it still fails (for example, on a pre-release or offline machine), double-click **`WinoMail-<version>-x64.msix`** directly instead of `WinoMail.appinstaller`.

### "Package could not be registered" because Wino Mail is open
Close Wino Mail completely (including the system tray icon) and try installing again.

### Verify download integrity (optional)
To confirm the downloaded files match the release checksums:
```powershell
Get-Content .\SHA256SUMS.txt
Get-FileHash .\WinoMail-*-x64.msix -Algorithm SHA256
```

---

## Uninstalling

1. Right-click **Wino Mail** in the Start Menu and choose **Uninstall** (or remove it from **Settings → Apps → Installed apps**).
2. *(Optional)* To remove the imported certificate, press `Win+R`, run `certlm.msc`, open **Trusted People → Certificates**, and delete the **WinoMail** certificate.
