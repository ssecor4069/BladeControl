# BladeControl Public Release, Signing & Zero-SmartScreen Guide

To ship **BladeControl** to other Windows users with a **blue "Verified Publisher" banner**, **zero SmartScreen warnings**, and **zero antivirus false positives**, follow these 3 steps (all automation is already wired into this repository).

---

## Step 1 — Sign with a Publicly Trusted Certificate (Eliminates "Unknown Publisher" & SmartScreen)

Local builds default to `-SignMode DevSelfSigned` (which is only trusted on your own PC). For public users, pick one of the three publicly trusted signing backends already wired into `build.ps1` and `scripts\Sign-Release.ps1`:

### Option A: Microsoft Azure Trusted Signing *(Recommended — ~\$9.99/mo, fastest SmartScreen reputation)*
1. Create an Azure Trusted Signing Account & Public Trust Certificate Profile in Azure Portal.
2. Install the Windows 10/11 SDK (`signtool.exe`) and `Microsoft.Trusted.Signing.Client` (`Azure.CodeSigning.Dlib.dll`).
3. Copy `certs\trusted-signing.metadata.json.template` → `certs\trusted-signing.metadata.json` and fill in your `Endpoint`, `CodeSigningAccountName`, and `CertificateProfileName`.
4. Sign in (`az login`) and build:
   ```powershell
   .\build.ps1 -SignMode TrustedSigning -PrepareDefenderKit
   ```
   *(Or push a Git tag `v1.1.0` to trigger `.github\workflows\release.yml`, which automatically signs via `azure/trusted-signing-action@v0.5.0` with RFC 3161 timestamping.)*

### Option B: Commercial CA Certificate / USB Hardware Token (Certum, SSL.com, Sectigo, DigiCert)
```powershell
# Using certificate installed in Cert:\CurrentUser\My (USB token or Cloud HSM)
.\build.ps1 -SignMode CertStore -CertThumbprint "<YOUR_CA_THUMBPRINT>" -PrepareDefenderKit

# Or using a Commercial CA .pfx file
.\build.ps1 -SignMode Pfx -PfxPath "C:\secure\codesign.pfx" -PfxPassword "<PASSWORD>" -PrepareDefenderKit
```
Both automatically apply **SHA-256 Authenticode** + **RFC 3161 timestamping** (`http://timestamp.digicert.com`).

### Option C: SignPath Foundation *(Free for Open-Source Projects)*
Use `.github\workflows\release.yml` to build the unsigned artifacts (`.\build.ps1 -SkipSigning`) and submit them to SignPath for publicly trusted signing.

---

## Step 2 — Distribute the Standard Windows Installer (`.msi`)

`build.ps1` automatically builds a **standard x64 Windows Installer MSI** (`dist\BladeControl-1.1.0-x64.msi`) using Windows' native `makecab.exe` + `WindowsInstaller.Installer` COM API — with **zero custom `.exe`-inside-`.exe` dropper heuristics**:
- Installs per-user to `%LocalAppData%\BladeControl` (**no admin UAC prompt needed during installation**).
- Creates Start Menu + Desktop shortcuts with the app icon.
- Registers cleanly in **Windows Settings → Installed Apps** with automatic major-upgrade (`UpgradeCode`) and clean uninstall.
- Optional **WiX v4/v5** (`installer\BladeControl.wxs`) and **Inno Setup 6** (`installer\BladeControl.iss`) scripts are also included if you prefer those toolchains.

> **Recommendation for public download pages:** Offer **`BladeControl-1.1.0-x64.msi`** as the primary download (alongside `SHA256SUMS.txt`).

---

## Step 3 — Pre-Submit Each Signed Release to Microsoft Defender

Before sharing a new public release URL:
1. Run:
   ```powershell
   .\scripts\Prepare-DefenderSubmission.ps1 -RequireTrustedSignature
   ```
   This verifies the CA signature & RFC 3161 timestamp, scans all artifacts locally with `MpCmdRun.exe`, and creates `dist\BladeControl-1.1.0-DefenderSubmission.zip` containing the signed binaries, `SHA256SUMS.txt`, and `SUBMISSION_INFO.txt`.
2. Open **https://www.microsoft.com/en-us/wdsi/filesubmission**.
3. Select **Software developer** → upload `dist\BladeControl-1.1.0-DefenderSubmission.zip` → paste the summary from `SUBMISSION_INFO.txt` → submit.
4. Once Microsoft marks the submission **Clean** (typically a few hours), publish the signed `.msi` and `SHA256SUMS.txt`.
