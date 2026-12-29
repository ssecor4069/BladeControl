# BladeControl — Native Windows x64 Razer Laptop Control Suite

A lightweight, native Windows x64 desktop application (`~545 KB`, `.NET Framework 4.8` WPF, zero external runtimes, zero telemetry) engineered to monitor, configure, and tune **all Razer laptops (2016–2026+: Razer Book 13, Blade Stealth 13, Blade 14, Blade 15 Base/Advanced/Studio, Blade 16, Blade 17/Pro 17, and Blade 18)** with instant live hardware writes and zero antivirus heuristic triggers.

## Highlights (`v1.1.0`)

- **Full Hardware Auto-Detection (41 Razer Models + Live Multi-Vendor Probing)**
  - Auto-detects chassis SKU/PID, cooling architecture (`Heatpipe Dual-Fan`, `Vapor Chamber`, `Tri-Fan Vapor Chamber`), safe fan RPM bounds, EC Battery Health Optimizer support, Per-Key vs. Single-Zone RGB, backlit Lid Logo presence, iGPU/dGPU topology, EDID display panel (`OLED`, `Mini-LED IPS`, `IPS LCD`, Dual-Mode UHD+/FHD+), and installed audio spatial engines.
  - Dynamically hides controls unsupported by detected hardware—zero dead controls.
- **Instant Live Hardware Writes (`23–36 ms` Verified Readback)**
  - Leading-edge live streaming on all **18 custom rotary dials** and color pickers (writes immediately on touch and streams smoothly while dragging).
  - Native Win32 `powrprof.dll` kernel power writes (`< 1 ms`, zero `powercfg.exe` child-process stutter), direct `nvml.dll` & AMD `atiadlxx.dll` ADL2 GPU telemetry, direct 91-byte USB HID EC commands, and multi-monitor direct display-DC 16-bit gamma LUTs.
- **Live Telemetry Dashboard & 60s History Charts**
  - Real-time CPU load/clocks/thermals, NVIDIA NVML & AMD ADL2 GPU wattage/VRAM/clocks/PCIe/temp, fan RPMs, SMBIOS per-DIMM RAM breakdown, full Detected Hardware Inventory, battery health/flow, and one-click unified Profiles.
- **EC Performance Modes & Custom Thermal Fan Curve**
  - Direct Razer USB HID (`0x1532`) performance modes (`Silent`, `Balanced`, `Creator`, `Gaming`, `Custom`), Auto EC curve, manual RPM dial, and draggable custom thermal fan curve with hysteresis.
- **Live Multi-APO Audio & Spatial Studio**
  - Simultaneous live hardware control across **THX Spatial Audio (`VSSrv.exe` COM 31-band)**, **Realtek Hardware APO (10-band high-Q EQ + EAX room acoustics)**, **Microsoft Home Theater APO**, and **Windows Spatial Audio**.
  - Includes anti-clipping headroom protection, 1-click **Pure Clarity** studio reference, rotary Volume/Balance/Boost/Bass/Mid/Treble/Tilt/Spatial dials, 10-band graphic EQ, and WASAPI per-app volume mixer.
- **Display Calibration & Dual-Mode Panel Switcher**
  - Native refresh-rate switching (`ChangeDisplaySettingsEx`), Dual-Mode UHD+/FHD+ switching, live AC/Battery auto-refresh rules, WMI laptop backlight dial, and 10 panel-matched 16-bit hardware RGB gamma LUT profiles (`OLED` & `IPS`).
- **Battery Health Optimizer (BHO) & Automated Calibration**
  - Direct Razer EC charge cap (`50–80%` or `100%` unlock) with live EC readback, plus a hands-free 4-stage `100% → 6% → 100%` automated battery gauge calibration wizard.
- **Single-Page Chroma RGB & 1:1 Per-Key 81-Key Studio**
  - Automatic dual-transport RGB via Direct USB HID (zero Synapse) or Razer Chroma SDK, HSV spectrum picker, Lid Snake Logo control, 1:1 disjoint 81-key Per-Key Studio (Brush/Eraser/Eyedropper/Undo/Redo/Zones/Layouts), plus hardware **Gaming Mode** and **Fn-Row Default** toggles.
- **System Optimization Tools & Live Theming**
  - Win32 RAM Cleaner, NVMe/SSD TRIM, Disk Cleaner, anonymized Hardware Diagnostics export, **8 live accent color themes**, Dark/Light surface toggle, and Windows 11 **Acrylic Glass** backdrop.
- **Clean Security Posture**
  - Zero `schtasks.exe`, `cmd.exe`, `powershell.exe`, `WScript.Shell`, or outbound HTTP downloaders; clean per-user Startup `.lnk` via native COM `IShellLinkW`; passes Windows Defender (`MpCmdRun.exe`) with 0 threats.

## Download & Installation

Download the latest release from the [GitHub Releases](https://github.com/ssecor4069/BladeControl/releases) page:

1. **Recommended — Standard Windows Installer (`BladeControl-1.1.0-x64.msi`)**
   - Double-click `BladeControl-1.1.0-x64.msi`. Installs per-user to `%LOCALAPPDATA%\BladeControl` with Start Menu & Desktop shortcuts and clean uninstall via **Windows Settings → Installed Apps**.
   - Silent install: `msiexec /i BladeControl-1.1.0-x64.msi /qn`
2. **Portable Edition (`BladeControl-1.1.0-Portable-x64.zip`)**
   - Extract anywhere and run `BladeControl.exe` (no installation required).
3. **Verify Integrity**
   - Compare file hashes against `SHA256SUMS.txt` (`Get-FileHash .\BladeControl-1.1.0-x64.msi -Algorithm SHA256`).

## Building & Signing from Source

Requires Windows 10/11 (uses built-in `.NET Framework 4.8` `csc.exe`, `makecab.exe`, and `WindowsInstaller.Installer` — zero external SDKs required):

```powershell
# Local build (EXE + x64 MSI + Setup + Portable ZIP + Defender Submission Kit)
powershell -ExecutionPolicy Bypass -File .\build.ps1 -PrepareDefenderKit -PackagePublicRelease

# Publicly trusted production release (Microsoft Azure Trusted Signing + RFC 3161 timestamp)
powershell -ExecutionPolicy Bypass -File .\build.ps1 -SignMode TrustedSigning -PrepareDefenderKit -PackagePublicRelease
```

See [RELEASE_SIGNING_GUIDE.md](RELEASE_SIGNING_GUIDE.md) for Azure Trusted Signing, Commercial CA, GitHub Actions CI, and Microsoft WDSI submission instructions.

## License & Disclaimer

Licensed under the [MIT License](LICENSE). See [NOTICE.md](NOTICE.md) for trademark notices — BladeControl is an independent utility published by Ssecor and is not affiliated with Razer Inc.
