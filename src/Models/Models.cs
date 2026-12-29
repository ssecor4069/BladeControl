using System;
using System.Collections.Generic;

namespace BladeControl.Models
{
    public enum BladePerformanceMode
    {
        Balanced = 0,
        Gaming = 1,
        Creator = 2,
        Custom = 4,
        Silent = 5
    }

    public enum BoostLevel
    {
        Low = 0,
        Medium = 1,
        High = 2,
        Boost = 3
    }

    public enum FanControlMode
    {
        Auto = 0,
        Manual = 1,
        CustomCurve = 2
    }

    public enum ChromaEffectMode
    {
        Off = 0,
        Static = 1,
        Breathing = 2,
        Spectrum = 3,
        WaveLeft = 4,
        WaveRight = 5,
        Reactive = 6,
        Starlight = 7
    }

    public enum LogoLedMode
    {
        Off = 0,
        Static = 1,
        Breathing = 2
    }

    public enum TurboBoostMode
    {
        Disabled = 0,
        Enabled = 1,
        Aggressive = 2,
        EfficientEnabled = 3,
        EfficientAggressive = 4
    }

    public enum SurroundEngineMode
    {
        StereoOff = 0,
        DolbyAtmosSpeakers = 1,
        DolbyAtmosHeadphones = 2,
        ThxSpatial = 3,
        WindowsSonic = 4,
        DtsSpatial = 5
    }

    public enum DolbyAudioPreset
    {
        Dynamic = 0,
        Game = 1,
        Movie = 2,
        Music = 3,
        Voice = 4,
        Custom = 5
    }

    public enum ThxSpatialMode
    {
        Off = 0,
        Competitive = 1,
        Environmental = 2,
        Music = 3,
        Movie = 4,
        Voice = 5
    }

    public enum ThxEqPreset
    {
        Default = 0,
        Flat = 1,
        Game = 2,
        Movie = 3,
        Music = 4,
        Voice = 5,
        BassBoost = 6,
        Custom = 7
    }

    public enum ThxStageWidth
    {
        Close = 0,
        Normal = 1,
        Wide = 2
    }

    public enum SpatialRoomSize
    {
        SmallBooth = 0,
        Studio = 1,
        Theater = 2,
        Arena = 3
    }

    public enum DynamicRangeMode
    {
        Off = 0,
        Light = 1,
        NightMode = 2
    }

    public enum SmartAmpOverdriveMode
    {
        Off = 0,
        BalancedLoudness = 1,
        MovieMusicBoost = 2,
        MaxSmartAmp = 3,
        Custom = 4
    }

    public enum BatteryCalibrationStage
    {
        Idle = 0,
        ChargingTo100 = 1,
        DischargingToLow = 2,
        RechargingTo100 = 3,
        Completed = 4
    }

    public enum DisplayPanelType
    {
        IpsLcd = 0,
        Oled = 1,
        MiniLedIps = 2
    }

    public enum DisplayColorProfile
    {
        IpsNativeReference = 0,
        IpsSrgbAccurate = 1,
        IpsDciP3Vivid = 2,
        IpsAdobeRgbCreator = 3,
        IpsWarmEyeCare = 4,
        OledTrueBlackReference = 5,
        OledSrgbClamped = 6,
        OledDciP3Cinema = 7,
        OledHdrVividPunch = 8,
        OledBurnInSafeWarm = 9
    }

    public enum GpuRoutingMode
    {
        HybridOptimus = 0,
        IntegratedEco = 1,
        DiscretePerformance = 2
    }

    public enum AppColorTheme
    {
        RazerGreen = 0,
        CyberCyan = 1,
        Ultraviolet = 2,
        CrimsonRed = 3,
        SunsetGold = 4,
        ArcticBlue = 5,
        NeonMagenta = 6,
        StealthSilver = 7
    }

    public class CustomColorSwatch
    {
        public string Name { get; set; }
        public byte R { get; set; }
        public byte G { get; set; }
        public byte B { get; set; }
    }

    public class FanCurvePoint
    {
        public int TemperatureC { get; set; }
        public int TargetRpm { get; set; }

        public FanCurvePoint() { }

        public FanCurvePoint(int tempC, int rpm)
        {
            TemperatureC = tempC;
            TargetRpm = rpm;
        }
    }

    public class AudioCapabilitiesInfo
    {
        public string CodecName { get; set; }
        public string ActiveApoName { get; set; }
        public string FormatSummary { get; set; }
        public int Channels { get; set; }
        public int SampleRateHz { get; set; }
        public int BitsPerSample { get; set; }
        public bool SysFxEnhancementsEnabled { get; set; }
        public bool SupportsWindowsSonic { get; set; }
        public bool SupportsThxSpatial { get; set; }
        public bool SupportsDolbyAtmos { get; set; }
        public bool SupportsDtsSpatial { get; set; }
        public SurroundEngineMode RecommendedEngine { get; set; }
        public string SummaryLine { get; set; }
    }

    public class AudioOutputDeviceInfo
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public bool IsDefault { get; set; }
        public override string ToString() { return Name ?? Id ?? ""; }
    }

    public class AudioSessionItem
    {
        public int ProcessId { get; set; }
        public string AppName { get; set; }
        public int VolumePct { get; set; }
        public bool IsMuted { get; set; }
    }

    public class AudioTelemetry
    {
        public bool Available { get; set; }
        public string ActiveDeviceName { get; set; }
        public string ActiveDeviceId { get; set; }
        public int MasterVolumePct { get; set; }
        public bool IsMuted { get; set; }
        public double PeakLevel { get; set; }
        public bool SysFxEnhancementsEnabled { get; set; }
        public bool DolbyDetected { get; set; }
        public bool ThxDetected { get; set; }
        public bool DtsDetected { get; set; }
        public AudioCapabilitiesInfo Capabilities { get; set; }
        public SurroundEngineMode SurroundMode { get; set; }
        public DolbyAudioPreset DolbyPreset { get; set; }
        public bool SurroundVirtualizer { get; set; }
        public bool DialogueEnhancer { get; set; }
        public bool VolumeLeveler { get; set; }
        public SpatialRoomSize RoomSize { get; set; }
        public DynamicRangeMode DynamicRange { get; set; }
        public int SpatialWidthPct { get; set; }
        public bool HeadphoneOptimization { get; set; }
        public bool EffectsBypass { get; set; }
        public ThxSpatialMode ThxMode { get; set; }
        public int ThxBassBoostPct { get; set; }
        public int ThxVoiceClarityPct { get; set; }
        public bool ThxSoundNormalization { get; set; }
        public ThxStageWidth ThxStageWidth { get; set; }
        public bool OverdriveEnabled { get; set; }
        public SmartAmpOverdriveMode OverdriveMode { get; set; }
        public int OverdriveGainPct { get; set; }
        public int OverdriveBassPunchPct { get; set; }
        public int OverdriveSubwooferPct { get; set; }
        public bool OverdriveAntiDistort { get; set; }
        public double HiResBassDb { get; set; }
        public double HiResMidDb { get; set; }
        public double HiResTrebleDb { get; set; }
        public bool EqEnabled { get; set; }
        public ThxEqPreset EqPreset { get; set; }
        public double[] EqBands10 { get; set; }
        public string SmartAmpDrcFeature { get; set; }
        public string HardwareApoSyncStatus { get; set; }
    }

    public class BatteryTelemetry
    {
        public bool Present { get; set; }
        public bool IsPluggedIn { get; set; }
        public int ChargePct { get; set; }
        public string ChargeStatusText { get; set; }
        public int EstimatedMinutesRemaining { get; set; }
        public string EstimatedLifeDisplay { get; set; }
        public string EstimatedLifeDetail { get; set; }
        public double RemainingCapacityWh { get; set; }
        public double DesignCapacityWh { get; set; }
        public double FullChargedCapacityWh { get; set; }
        public double HealthPct { get; set; }
        public double VoltageV { get; set; }
        public double RateWatts { get; set; }
    }

    public class MemorySlotSpec
    {
        public string SlotLabel { get; set; }
        public int CapacityGB { get; set; }
        public string MemoryType { get; set; }
        public int SpeedMTs { get; set; }
        public int RatedSpeedMTs { get; set; }
        public string FormFactor { get; set; }
        public string Manufacturer { get; set; }
        public string PartNumber { get; set; }
        public double VoltageV { get; set; }
    }

    public class MemorySpecsInfo
    {
        public string MemoryType { get; set; }
        public int SpeedMTs { get; set; }
        public int TotalInstalledGB { get; set; }
        public int UsedSlots { get; set; }
        public int TotalSlots { get; set; }
        public string ChannelMode { get; set; }
        public string FormFactor { get; set; }
        public string DetectionSource { get; set; }
        public List<MemorySlotSpec> Slots { get; set; }
    }

    public class CpuTelemetry
    {
        public string Name { get; set; }
        public string Architecture { get; set; }
        public int CoreCount { get; set; }
        public int ThreadCount { get; set; }
        public double UsagePct { get; set; }
        public double CurrentClockGHz { get; set; }
        public double MaxClockGHz { get; set; }
        public double TemperatureC { get; set; }
        public bool TempAvailable { get; set; }
        public string TempSource { get; set; }
        public double RamUsedGB { get; set; }
        public double RamAvailableGB { get; set; }
        public double RamTotalGB { get; set; }
        public double RamCommittedGB { get; set; }
        public double RamCommitLimitGB { get; set; }
        public double RamUsagePct { get; set; }
        public MemorySpecsInfo MemorySpecs { get; set; }
    }

    public class GpuTelemetry
    {
        public bool Available { get; set; }
        public string Source { get; set; }
        public string Name { get; set; }
        public string DiscreteGpuName { get; set; }
        public string IntegratedGpuName { get; set; }
        public string IntegratedDriverVersion { get; set; }
        public string IntegratedDriverDate { get; set; }
        public int IntegratedTemperatureC { get; set; }
        public string IntegratedTempSource { get; set; }
        public string DiscreteDriverDate { get; set; }
        public string PrimaryDisplayAdapter { get; set; }
        public bool IsDedicatedMuxActive { get; set; }
        public GpuRoutingMode SelectedRoutingMode { get; set; }
        public string DiscretePowerStateText { get; set; }
        public bool HasIntegratedGpu { get; set; }
        public bool IsUsingIntegratedGpu { get; set; }
        public string ActiveGpuMode { get; set; }
        public string ActiveTempSource { get; set; }
        public int DiscreteTemperatureC { get; set; }
        public string DriverVersion { get; set; }
        public int TemperatureC { get; set; }
        public int UtilizationGpuPct { get; set; }
        public int UtilizationMemPct { get; set; }
        public int CoreClockMHz { get; set; }
        public int MemClockMHz { get; set; }
        public double PowerWatts { get; set; }
        public double PowerLimitWatts { get; set; }
        public double MinPowerLimitWatts { get; set; }
        public double MaxPowerLimitWatts { get; set; }
        public double DefaultPowerLimitWatts { get; set; }
        public long VramUsedMB { get; set; }
        public long VramTotalMB { get; set; }
        public string PState { get; set; }
        public int PcieGen { get; set; }
        public int PcieWidth { get; set; }
        public string ThrottleReason { get; set; }
        public int MemTemperatureC { get; set; }
        public int VoltageMv { get; set; }
        public int FanRpm { get; set; }
    }

    public class DisplayModeInfo
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public int RefreshRateHz { get; set; }
        public int BitsPerPixel { get; set; }
        public string Label
        {
            get { return string.Format("{0}x{1} @ {2} Hz", Width, Height, RefreshRateHz); }
        }
    }

    public class DisplayPanelInfo
    {
        public DisplayPanelType PanelType { get; set; }
        public bool IsOled { get; set; }
        public string MonitorId { get; set; }
        public string PanelModel { get; set; }
        public string Manufacturer { get; set; }
        public double DiagonalInches { get; set; }
        public int ColorBitDepth { get; set; }
        public string DetectionReason { get; set; }
        public DisplayColorProfile RecommendedProfile { get; set; }
        public string SummaryLine
        {
            get
            {
                string typeText = PanelType == DisplayPanelType.Oled ? "OLED" :
                    (PanelType == DisplayPanelType.MiniLedIps ? "Mini-LED IPS" : "IPS LCD");
                return string.Format("{0} · {1} {2} ({3:F1}\" · {4}-bit)",
                    typeText, Manufacturer, PanelModel, DiagonalInches, ColorBitDepth);
            }
        }
    }

    public class RazerHardwareStatus
    {
        public bool Connected { get; set; }
        public bool IsTargetModel { get; set; }
        public string DeviceName { get; set; }
        public string ModelSku { get; set; }
        public ushort VendorId { get; set; }
        public ushort ProductId { get; set; }
        public string DevicePath { get; set; }
        public string StatusSummary { get; set; }
        public int Fan1Rpm { get; set; }
        public int Fan2Rpm { get; set; }
        public int Fan3Rpm { get; set; }
        public int FanCount { get; set; }
        public BladePerformanceMode PerformanceMode { get; set; }
        public BoostLevel CpuBoost { get; set; }
        public BoostLevel GpuBoost { get; set; }
        public bool BhoEnabled { get; set; }
        public int BhoThresholdPct { get; set; }
        public int KeyboardBrightnessPct { get; set; }
        public bool GamingModeEnabled { get; set; }
        public bool FnMediaKeysPrimary { get; set; }
        public bool SynapseRunning { get; set; }
    }

    public class TelemetrySnapshot
    {
        public DateTime Timestamp { get; set; }
        public CpuTelemetry Cpu { get; set; }
        public GpuTelemetry Gpu { get; set; }
        public BatteryTelemetry Battery { get; set; }
        public RazerHardwareStatus Razer { get; set; }
        public DisplayModeInfo CurrentDisplay { get; set; }
        public AudioTelemetry Audio { get; set; }
        public int ScreenBrightnessPct { get; set; }
        public string ActivePowerPlanName { get; set; }
        public string SystemModel { get; set; }
    }

    public class UpdateManifestInfo
    {
        public string Version { get; set; }
        public string ReleaseDate { get; set; }
        public string Channel { get; set; }
        public string DownloadUrl { get; set; }
        public string Sha256 { get; set; }
        public string ReleaseNotes { get; set; }
        public bool IsNewer { get; set; }
        public string StatusMessage { get; set; }
    }

    public class DiagnosticLogEntry
    {
        public DateTime Timestamp { get; set; }
        public string Category { get; set; }
        public string Message { get; set; }
        public bool IsWarning { get; set; }
        public string Formatted
        {
            get
            {
                return string.Format("[{0:HH:mm:ss}] [{1}] {2}{3}",
                    Timestamp, Category, IsWarning ? "WARN: " : "", Message);
            }
        }
    }

    public class BladeProfile
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public bool IsBuiltIn { get; set; }
        public BladePerformanceMode PerformanceMode { get; set; }
        public BoostLevel CpuBoost { get; set; }
        public BoostLevel GpuBoost { get; set; }
        public FanControlMode FanMode { get; set; }
        public int ManualFanRpm { get; set; }
        public int TargetRefreshRateHz { get; set; }
        public int ScreenBrightnessPct { get; set; }
        public int KeyboardBrightnessPct { get; set; }
        public ChromaEffectMode ChromaMode { get; set; }
        public byte ChromaR { get; set; }
        public byte ChromaG { get; set; }
        public byte ChromaB { get; set; }
        public LogoLedMode LogoMode { get; set; }
        public bool GamingModeEnabled { get; set; }
        public bool FnMediaKeysPrimary { get; set; }
        public TurboBoostMode TurboMode { get; set; }
        public int MaxCpuStatePct { get; set; }
        public int GpuPowerLimitWatts { get; set; }
        public int GpuMaxCoreClockMHz { get; set; }
        public bool BhoEnabled { get; set; }
        public int BhoThresholdPct { get; set; }
        public string WindowsPowerPlanHint { get; set; }
        public SurroundEngineMode SurroundMode { get; set; }
        public DolbyAudioPreset DolbyPreset { get; set; }
        public ThxSpatialMode ThxMode { get; set; }
        public bool OverdriveEnabled { get; set; }
        public SmartAmpOverdriveMode OverdriveMode { get; set; }
    }

    public class AppSettings
    {
        public string ActiveProfileName { get; set; }
        public bool StartWithWindows { get; set; }
        public bool MinimizeToTray { get; set; }
        public bool AutoSwitchOnPowerChange { get; set; }
        public string AcAutoProfileName { get; set; }
        public string BatteryAutoProfileName { get; set; }
        public bool AutoRefreshRateSwitch { get; set; }
        public int AcRefreshRateHz { get; set; }
        public int BatteryRefreshRateHz { get; set; }
        public int PollingIntervalMs { get; set; }
        public bool CustomFanCurveEnabled { get; set; }
        public bool CurveTracksGpuTemp { get; set; }
        public List<FanCurvePoint> CustomFanCurve { get; set; }
        public List<BladeProfile> Profiles { get; set; }
        public SurroundEngineMode AudioSurroundMode { get; set; }
        public DolbyAudioPreset AudioDolbyPreset { get; set; }
        public bool AudioSurroundVirtualizer { get; set; }
        public bool AudioDialogueEnhancer { get; set; }
        public bool AudioVolumeLeveler { get; set; }
        public SpatialRoomSize AudioRoomSize { get; set; }
        public DynamicRangeMode AudioDynamicRange { get; set; }
        public int AudioSpatialWidthPct { get; set; }
        public bool AudioHeadphoneOpt { get; set; }
        public ThxSpatialMode AudioThxMode { get; set; }
        public int AudioThxBassBoostPct { get; set; }
        public int AudioThxVoiceClarityPct { get; set; }
        public bool AudioThxSoundNormalization { get; set; }
        public ThxStageWidth AudioThxStageWidth { get; set; }
        public bool AudioOverdriveEnabled { get; set; }
        public SmartAmpOverdriveMode AudioOverdriveMode { get; set; }
        public int AudioOverdriveGainPct { get; set; }
        public int AudioOverdriveBassPunchPct { get; set; }
        public int AudioOverdriveSubwooferPct { get; set; }
        public bool AudioOverdriveAntiDistort { get; set; }
        public double AudioHiResBassDb { get; set; }
        public double AudioHiResMidDb { get; set; }
        public double AudioHiResTrebleDb { get; set; }
        public bool? AudioEqEnabled { get; set; }
        public ThxEqPreset AudioEqPreset { get; set; }
        public double[] AudioEqBands10 { get; set; }
        public List<CustomColorSwatch> CustomRgbSwatches { get; set; }
        public bool PerKeyRgbEnabled { get; set; }
        public string PerKeyRgbHexGrid { get; set; }
        public DisplayColorProfile DisplayColorProfile { get; set; }
        public GpuRoutingMode GpuRoutingMode { get; set; }
        public bool UiLightMode { get; set; }
        public bool UiGlassTransparency { get; set; }
        public AppColorTheme UiColorTheme { get; set; }
        public bool AutoCheckUpdates { get; set; }
        public string UpdateChannel { get; set; }
        public string UpdateManifestUrl { get; set; }
        public string LastUpdateCheckUtc { get; set; }
    }
}
