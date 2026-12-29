# Security Policy & Download Verification

## Verifying Official Releases

Every official BladeControl release publishes a `SHA256SUMS.txt` manifest alongside Authenticode-signed installers.

### 1. Verify SHA-256 Checksum (PowerShell)
```powershell
Get-FileHash .\BladeControl-1.1.0-x64.msi -Algorithm SHA256
```
Compare the output hash against `SHA256SUMS.txt` from the official release page.

### 2. Verify Authenticode Digital Signature
```powershell
Get-AuthenticodeSignature .\BladeControl-1.1.0-x64.msi | Format-List Status, SignerCertificate, TimeStamperCertificate
```
Public releases signed via Microsoft Azure Trusted Signing or a publicly trusted CA report `Status : Valid` with an RFC 3161 timestamp.

## Privilege & Safety Model
- **Standard Installer (`BladeControl-1.1.0-x64.msi`)**: Installs per-user into `%LOCALAPPDATA%\BladeControl` with **no Administrator elevation required**.
- **Application (`BladeControl.exe`)**: Requests `highestAvailable` only so hardware features that require elevated privileges (NVIDIA NVML clock locks, Razer EC HID when Synapse is closed, Windows SysFx toggles, and Standby RAM flush) work cleanly. The app also launches and runs cleanly under a standard user account with read-only fallback where elevation is declined.
- **No Telemetry / No Analytics**: BladeControl makes **zero** outbound network requests unless you explicitly click **Check for Updates** on the Tools page (HTTPS-only with mandatory SHA-256 verification).

## Reporting a Vulnerability
Please open a private security advisory on the project's GitHub repository rather than posting exploit details publicly. Include reproduction steps, affected version, and Windows build number.
