# Changelog

All notable changes to **BladeControl** are documented in this file.

## [1.1.0] — 2026-12-06
### Added
- **41-Model Razer Laptop Auto-Detection Matrix + Live HID Probing**: Covers Razer Book 13, Blade Stealth 13 (2016–2020), Blade 14 (2016–2025), Blade 15 Base/Advanced/Studio (2018–2023), Blade 16 (2023–2025), Blade 17/Pro 17 (2016–2022), Blade 18 Tri-Fan (2023–2025), Mercury editions, plus future 2026+ SMBIOS/PID heuristic detection, `0x9F` transaction ID support, full 3-fan control on Blade 18, and modern `0x0F` Lid Logo LED protocol.
- **Razer Keyboard Hardware EC Toggles**: Added hardware **Gaming Mode (Win-Key Lock, HID `0x03/0x00`)** and **Fn-Row Default (Media vs. F1–F12, HID `0x02/0x06`)** sliding toggle switches with live EC readback and profile persistence.
- **Hardware-Adaptive UI Across All 9 Pages**: Automatically hides inapplicable controls per model (Per-Key Studio on Single-Zone RGB Blades, Lid Logo on Razer Book 13 / Mercury editions, NVIDIA TDP/GPU Boost on iGPU-only models, BHO caps on pre-2020 ECs, WMI brightness on external monitors).
- **Dual-Mode Display Panel Auto-Detection**: Automatically detects Dual-Mode panels (e.g., Blade 16 UHD+ 120Hz ↔ FHD+ 240Hz) and exposes 1-click native mode switching.
- **Clean 3-Tab Hardware-Only Audio Studio**:
  - Intuitive **Sound & Spatial**, **Equalizer & Tone**, and **App Mixer** tabs with collapsible Advanced Spatial and 10-Band EQ panels for a clutter-free default workspace.
  - Persistent `VSSrv.exe` COM bridge (`IVSSrvTHXSettings` + `IVSSrvSettings`) for instant live hardware audio updates to `THXOutAPO.dll`.
  - Automatic output routing between `Audio (THX Spatial Audio)` and physical speakers for Dolby Atmos / DTS:X / Windows Sonic.
  - **10 hardware-backed sliding toggle switches** (`ToggleSwitchControl`) and **8 calibrated rotary dials** (`RotaryDialControl`); zero unsupported `(N/A)` buttons.
- **Standard Windows Installer (`.msi`) & Public Distribution Kit**: Zero-dependency x64 MSI builder (`BladeControl-1.1.0-x64.msi`), Portable ZIP package, WiX v4/v5 & Inno Setup 6 specs, Azure Trusted Signing / Commercial CA / GitHub Actions release pipeline, and Microsoft Defender pre-submission packager.
- **Live PowerCfg Readback & Hardware Diagnostic Report Export**: Battery/Power controls initialize from live Windows power settings; Tools page can export anonymized hardware diagnostics for bug reports.

### Removed
- Removed the built-in Audio Test Tone generator and button.

### Fixed
- Fixed custom profile saving to capture live Lid Logo, CPU Boost, and Max CPU State values, and synchronized all 9 page button highlights after applying any profile.
- Added `TaskScheduler.UnobservedTaskException` crash logging and `.msi` support in the native offline updater.

## [1.0.0] — Initial Release
- Core Razer HID EC performance/fan/BHO/Chroma control, NVML GPU telemetry & TDP/clock tuning, EDID display refresh & LUT profiles, WASAPI audio mixer, profiles, and native setup installer.
