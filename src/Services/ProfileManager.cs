using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using BladeControl.Hardware;
using BladeControl.Models;

namespace BladeControl.Services
{
    public class ProfileManager
    {
        public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string AppRegName = "BladeControl";

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class StartupShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IStartupShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder targetBuf, int maxChars, IntPtr dataPtr, int flags);
            void GetIDList(out IntPtr idListPtr);
            void SetIDList(IntPtr idListPtr);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder descBuf, int maxChars);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string descText);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dirBuf, int maxChars);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dirText);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder argBuf, int maxChars);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string argText);
            void GetHotkey(out short keyCode);
            void SetHotkey(short keyCode);
            void GetShowCmd(out int showState);
            void SetShowCmd(int showState);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder iconBuf, int maxChars, out int iconIdx);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconFile, int iconIdx);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string relPath, int reserved);
            void Resolve(IntPtr ownerHwnd, int resolveFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string exeFile);
        }

        private readonly string _dataDir;
        private readonly string _settingsFile;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();

        public AppSettings Settings { get; set; }
        public string SettingsFilePath { get { return _settingsFile; } }

        public ProfileManager()
        {
            _dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BladeControl");
            _settingsFile = Path.Combine(_dataDir, "settings.json");
            Load();
        }

        public void SynchronizeWithHardware(BladeLaptopCapabilities bladeCaps, AudioCapabilitiesInfo audioCaps,
            int minHz, int maxHz, int minGpuW, int maxGpuW, int defGpuW)
        {
            if (Settings == null || Settings.Profiles == null) return;
            minHz = Math.Max(48, minHz);
            maxHz = Math.Max(minHz, maxHz);
            int minRpm = bladeCaps != null ? bladeCaps.MinFanRpm : 2000;
            int maxRpm = bladeCaps != null ? bladeCaps.MaxFanRpm : 5300;
            bool supportsBho = bladeCaps != null ? bladeCaps.SupportsBho : true;
            SurroundEngineMode recAudio = audioCaps != null ? audioCaps.RecommendedEngine : SurroundEngineMode.WindowsSonic;

            if (Settings.AcRefreshRateHz < minHz || Settings.AcRefreshRateHz > maxHz) Settings.AcRefreshRateHz = maxHz;
            if (Settings.BatteryRefreshRateHz < minHz || Settings.BatteryRefreshRateHz > maxHz) Settings.BatteryRefreshRateHz = minHz;

            if (Settings.CustomFanCurve != null)
            {
                foreach (FanCurvePoint pt in Settings.CustomFanCurve)
                {
                    if (pt.TargetRpm < minRpm) pt.TargetRpm = minRpm;
                    if (pt.TargetRpm > maxRpm) pt.TargetRpm = maxRpm;
                }
            }

            foreach (BladeProfile p in Settings.Profiles)
            {
                if (p.ManualFanRpm < minRpm) p.ManualFanRpm = minRpm;
                if (p.ManualFanRpm > maxRpm) p.ManualFanRpm = maxRpm;
                if (!supportsBho) p.BhoEnabled = false;
                if (p.GpuPowerLimitWatts < minGpuW) p.GpuPowerLimitWatts = minGpuW;
                if (p.GpuPowerLimitWatts > maxGpuW) p.GpuPowerLimitWatts = maxGpuW;

                if (audioCaps != null && !IsAudioModeAvailable(p.SurroundMode, audioCaps))
                    p.SurroundMode = recAudio;

                if (p.IsBuiltIn && !string.IsNullOrEmpty(p.Name))
                {
                    if (p.Name.IndexOf("Silent", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        p.TargetRefreshRateHz = minHz;
                        p.GpuPowerLimitWatts = Math.Max(minGpuW, Math.Min(maxGpuW, minGpuW + 10));
                    }
                    else if (p.Name.IndexOf("Balanced", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        p.TargetRefreshRateHz = maxHz;
                        p.GpuPowerLimitWatts = defGpuW;
                    }
                    else if (p.Name.IndexOf("Creator", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        p.TargetRefreshRateHz = maxHz;
                        p.GpuPowerLimitWatts = defGpuW;
                    }
                    else if (p.Name.IndexOf("Gaming", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        p.TargetRefreshRateHz = maxHz;
                        p.ManualFanRpm = Math.Max(minRpm, maxRpm - 300);
                        p.GpuPowerLimitWatts = maxGpuW;
                    }
                }
                if (p.TargetRefreshRateHz < minHz) p.TargetRefreshRateHz = minHz;
                if (p.TargetRefreshRateHz > maxHz) p.TargetRefreshRateHz = maxHz;
            }

            if (audioCaps != null && !IsAudioModeAvailable(Settings.AudioSurroundMode, audioCaps))
                Settings.AudioSurroundMode = recAudio;
            Save();
        }

        private static bool IsAudioModeAvailable(SurroundEngineMode mode, AudioCapabilitiesInfo caps)
        {
            if (mode == SurroundEngineMode.StereoOff || mode == SurroundEngineMode.WindowsSonic) return true;
            if (mode == SurroundEngineMode.ThxSpatial) return caps.SupportsThxSpatial;
            if (mode == SurroundEngineMode.DolbyAtmosSpeakers || mode == SurroundEngineMode.DolbyAtmosHeadphones) return caps.SupportsDolbyAtmos;
            if (mode == SurroundEngineMode.DtsSpatial) return caps.SupportsDtsSpatial;
            return false;
        }

        public void Load()
        {
            try
            {
                if (File.Exists(_settingsFile))
                {
                    string txt = File.ReadAllText(_settingsFile);
                    AppSettings loaded = _json.Deserialize<AppSettings>(txt);
                    if (loaded != null && loaded.Profiles != null && loaded.Profiles.Count > 0)
                    {
                        Settings = loaded;
                        if (Settings.CustomFanCurve == null || Settings.CustomFanCurve.Count < 3)
                            Settings.CustomFanCurve = CreateDefaultFanCurve();
                        if (Settings.PollingIntervalMs < 500) Settings.PollingIntervalMs = 1000;
                        if (string.IsNullOrWhiteSpace(Settings.UpdateChannel)) Settings.UpdateChannel = "Stable";
                        if (string.IsNullOrWhiteSpace(Settings.UpdateManifestUrl))
                            Settings.UpdateManifestUrl = UpdateService.DefaultManifestUrl;
                        if (Settings.CustomRgbSwatches == null) Settings.CustomRgbSwatches = CreateDefaultCustomSwatches();
                        Settings.StartWithWindows = IsStartupEnabledInRegistry();
                        return;
                    }
                }
            }
            catch { }

            Settings = CreateDefaultSettings();
            Save();
        }

        public void Save()
        {
            try
            {
                if (!Directory.Exists(_dataDir)) Directory.CreateDirectory(_dataDir);
                File.WriteAllText(_settingsFile, _json.Serialize(Settings));
            }
            catch { }
        }

        public BladeProfile FindProfile(string name)
        {
            if (Settings == null || Settings.Profiles == null || string.IsNullOrEmpty(name)) return null;
            foreach (BladeProfile p in Settings.Profiles)
            {
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p;
            }
            return null;
        }

        public void SaveOrUpdateProfile(BladeProfile profile)
        {
            BladeProfile existing = FindProfile(profile.Name);
            if (existing != null)
            {
                int idx = Settings.Profiles.IndexOf(existing);
                Settings.Profiles[idx] = profile;
            }
            else
            {
                Settings.Profiles.Add(profile);
            }
            Save();
        }

        public bool DeleteProfile(string name)
        {
            BladeProfile p = FindProfile(name);
            if (p == null || p.IsBuiltIn) return false;
            Settings.Profiles.Remove(p);
            Save();
            return true;
        }

        public static string GetStartupShortcutPath()
        {
            string startupDir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            if (string.IsNullOrWhiteSpace(startupDir)) return "";
            return Path.Combine(startupDir, AppRegName + ".lnk");
        }

        public void SetStartWithWindows(bool enable, string exePath)
        {
            string lnkPath = GetStartupShortcutPath();
            if (enable)
            {
                if (!string.IsNullOrWhiteSpace(lnkPath) && !string.IsNullOrWhiteSpace(exePath))
                {
                    CreateStartupShortcut(lnkPath, exePath);
                }
                // Remove any legacy Run registry entry so Windows launches cleanly once via Startup folder
                RemoveLegacyRunEntry();
            }
            else
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(lnkPath) && File.Exists(lnkPath))
                        File.Delete(lnkPath);
                }
                catch { }
                RemoveLegacyRunEntry();
            }

            Settings.StartWithWindows = enable;
            Save();
        }

        public static bool IsStartupEnabledInRegistry()
        {
            try
            {
                string lnkPath = GetStartupShortcutPath();
                if (!string.IsNullOrWhiteSpace(lnkPath) && File.Exists(lnkPath))
                    return true;
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(AppRegName);
                    return val != null && !string.IsNullOrWhiteSpace(val.ToString());
                }
            }
            catch { return false; }
        }

        private static void RemoveLegacyRunEntry()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key != null) key.DeleteValue(AppRegName, false);
                }
            }
            catch { }
        }

        private static void CreateStartupShortcut(string shortcutPath, string exePath)
        {
            IStartupShellLinkW link = null;
            try
            {
                string dir = Path.GetDirectoryName(exePath) ?? "";
                string ico = Path.Combine(dir, "BladeControl.ico");
                link = (IStartupShellLinkW)new StartupShellLink();
                link.SetPath(exePath);
                link.SetArguments("--minimized");
                if (!string.IsNullOrEmpty(dir)) link.SetWorkingDirectory(dir);
                link.SetIconLocation(File.Exists(ico) ? ico : exePath, 0);
                link.SetDescription("BladeControl Hardware Control Suite");
                ((IPersistFile)link).Save(shortcutPath, false);
            }
            catch { }
            finally
            {
                if (link != null) { try { Marshal.ReleaseComObject(link); } catch { } }
            }
        }

        public static List<CustomColorSwatch> CreateDefaultCustomSwatches()
        {
            List<CustomColorSwatch> list = new List<CustomColorSwatch>();
            list.Add(new CustomColorSwatch { Name = "Neon Lime", R = 140, G = 255, B = 32 });
            list.Add(new CustomColorSwatch { Name = "Sunset Gold", R = 255, G = 165, B = 0 });
            list.Add(new CustomColorSwatch { Name = "Magenta", R = 255, G = 20, B = 147 });
            return list;
        }

        public static List<FanCurvePoint> CreateDefaultFanCurve()
        {
            List<FanCurvePoint> list = new List<FanCurvePoint>();
            list.Add(new FanCurvePoint(40, 2100));
            list.Add(new FanCurvePoint(55, 2700));
            list.Add(new FanCurvePoint(68, 3500));
            list.Add(new FanCurvePoint(78, 4400));
            list.Add(new FanCurvePoint(86, 5100));
            list.Add(new FanCurvePoint(92, 5300));
            return list;
        }

        private static AppSettings CreateDefaultSettings()
        {
            AppSettings s = new AppSettings();
            s.ActiveProfileName = "Balanced Daily";
            s.StartWithWindows = IsStartupEnabledInRegistry();
            s.MinimizeToTray = true;
            s.AutoSwitchOnPowerChange = false;
            s.AcAutoProfileName = "Max Performance Gaming";
            s.BatteryAutoProfileName = "Silent Mobility";
            s.AutoRefreshRateSwitch = false;
            s.AcRefreshRateHz = 240;
            s.BatteryRefreshRateHz = 60;
            s.PollingIntervalMs = 1500;
            s.UiLightMode = false;
            s.UiGlassTransparency = true;
            s.UiColorTheme = AppColorTheme.RazerGreen;
            s.DisplayColorProfile = DisplayColorProfile.IpsNativeReference;
            s.CustomFanCurveEnabled = false;
            s.CurveTracksGpuTemp = true;
            s.CustomFanCurve = CreateDefaultFanCurve();
            s.AudioSurroundMode = SurroundEngineMode.ThxSpatial;
            s.AudioDolbyPreset = DolbyAudioPreset.Dynamic;
            s.AudioSurroundVirtualizer = true;
            s.AudioRoomSize = SpatialRoomSize.Studio;
            s.AudioDynamicRange = DynamicRangeMode.Off;
            s.AudioSpatialWidthPct = 55;
            s.AudioThxMode = ThxSpatialMode.Music;
            s.AudioThxBassBoostPct = 10;
            s.AudioThxVoiceClarityPct = 25;
            s.AudioThxStageWidth = ThxStageWidth.Normal;
            s.AudioOverdriveEnabled = false;
            s.AudioOverdriveMode = SmartAmpOverdriveMode.Off;
            s.AudioOverdriveGainPct = 75;
            s.AudioOverdriveBassPunchPct = 65;
            s.AudioOverdriveSubwooferPct = 70;
            s.AudioOverdriveAntiDistort = true;
            s.AudioEqEnabled = true;
            s.AudioEqPreset = ThxEqPreset.Music;
            s.AudioEqBands10 = new double[] { 0.5, 4.0, -1.5, -3.0, 0.5, 2.0, 3.0, 3.5, 5.0, 5.5 };
            s.CustomRgbSwatches = CreateDefaultCustomSwatches();
            s.AutoCheckUpdates = true;
            s.UpdateChannel = "Stable";
            s.UpdateManifestUrl = UpdateService.DefaultManifestUrl;
            s.Profiles = new List<BladeProfile>
            {
                new BladeProfile
                {
                    Name = "Silent Mobility",
                    Description = "Whisper-quiet battery mode: low refresh rate, Turbo Disabled, cool fans, raw stereo audio.",
                    IsBuiltIn = true, PerformanceMode = BladePerformanceMode.Silent,
                    CpuBoost = BoostLevel.Low, GpuBoost = BoostLevel.Low, FanMode = FanControlMode.Auto, ManualFanRpm = 2200,
                    TargetRefreshRateHz = 60, ScreenBrightnessPct = 55, KeyboardBrightnessPct = 30,
                    ChromaMode = ChromaEffectMode.Static, ChromaR = 68, ChromaG = 214, ChromaB = 44,
                    LogoMode = LogoLedMode.Off, TurboMode = TurboBoostMode.Disabled, MaxCpuStatePct = 85,
                    GpuPowerLimitWatts = 70, GpuMaxCoreClockMHz = 1200, BhoEnabled = true, BhoThresholdPct = 80,
                    WindowsPowerPlanHint = "Power saver", SurroundMode = SurroundEngineMode.StereoOff,
                    DolbyPreset = DolbyAudioPreset.Voice, ThxMode = ThxSpatialMode.Off,
                    OverdriveEnabled = false, OverdriveMode = SmartAmpOverdriveMode.Off
                },
                new BladeProfile
                {
                    Name = "Balanced Daily",
                    Description = "Everyday native setup: max smooth refresh rate, balanced thermals, native spatial audio & Balanced Smart Amp.",
                    IsBuiltIn = true, PerformanceMode = BladePerformanceMode.Balanced,
                    CpuBoost = BoostLevel.Medium, GpuBoost = BoostLevel.Medium, FanMode = FanControlMode.Auto, ManualFanRpm = 3200,
                    TargetRefreshRateHz = 240, ScreenBrightnessPct = 80, KeyboardBrightnessPct = 70,
                    ChromaMode = ChromaEffectMode.Static, ChromaR = 68, ChromaG = 214, ChromaB = 44,
                    LogoMode = LogoLedMode.Static, TurboMode = TurboBoostMode.EfficientAggressive, MaxCpuStatePct = 100,
                    GpuPowerLimitWatts = 95, GpuMaxCoreClockMHz = 0, BhoEnabled = true, BhoThresholdPct = 80,
                    WindowsPowerPlanHint = "Balanced", SurroundMode = SurroundEngineMode.ThxSpatial,
                    DolbyPreset = DolbyAudioPreset.Dynamic, ThxMode = ThxSpatialMode.Environmental,
                    OverdriveEnabled = true, OverdriveMode = SmartAmpOverdriveMode.BalancedLoudness
                },
                new BladeProfile
                {
                    Name = "Creator Studio",
                    Description = "Sustained CPU+GPU workstation loads (3D/Video/AI): High boost, custom fan curve, native Music spatial + Subwoofer Bass.",
                    IsBuiltIn = true, PerformanceMode = BladePerformanceMode.Creator,
                    CpuBoost = BoostLevel.High, GpuBoost = BoostLevel.High, FanMode = FanControlMode.CustomCurve, ManualFanRpm = 4200,
                    TargetRefreshRateHz = 240, ScreenBrightnessPct = 90, KeyboardBrightnessPct = 80,
                    ChromaMode = ChromaEffectMode.Breathing, ChromaR = 0, ChromaG = 229, ChromaB = 255,
                    LogoMode = LogoLedMode.Static, TurboMode = TurboBoostMode.Aggressive, MaxCpuStatePct = 100,
                    GpuPowerLimitWatts = 105, GpuMaxCoreClockMHz = 0, BhoEnabled = true, BhoThresholdPct = 80,
                    WindowsPowerPlanHint = "High performance", SurroundMode = SurroundEngineMode.ThxSpatial,
                    DolbyPreset = DolbyAudioPreset.Music, ThxMode = ThxSpatialMode.Music,
                    OverdriveEnabled = true, OverdriveMode = SmartAmpOverdriveMode.MovieMusicBoost
                },
                new BladeProfile
                {
                    Name = "Max Performance Gaming",
                    Description = "Unleashed GPU TDP + max refresh rate + Competitive spatial audio + Max Smart Amp Subwoofer punch.",
                    IsBuiltIn = true, PerformanceMode = BladePerformanceMode.Custom,
                    CpuBoost = BoostLevel.Boost, GpuBoost = BoostLevel.High, FanMode = FanControlMode.Manual, ManualFanRpm = 4900,
                    TargetRefreshRateHz = 240, ScreenBrightnessPct = 100, KeyboardBrightnessPct = 100,
                    ChromaMode = ChromaEffectMode.WaveRight, ChromaR = 68, ChromaG = 214, ChromaB = 44,
                    LogoMode = LogoLedMode.Breathing, TurboMode = TurboBoostMode.Aggressive, MaxCpuStatePct = 100,
                    GpuPowerLimitWatts = 115, GpuMaxCoreClockMHz = 0, BhoEnabled = false, BhoThresholdPct = 80,
                    WindowsPowerPlanHint = "High performance", SurroundMode = SurroundEngineMode.ThxSpatial,
                    DolbyPreset = DolbyAudioPreset.Game, ThxMode = ThxSpatialMode.Competitive,
                    OverdriveEnabled = true, OverdriveMode = SmartAmpOverdriveMode.MaxSmartAmp
                }
            };
            return s;
        }
    }
}
