using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using BladeControl.Models;

namespace BladeControl.Hardware
{
    public class NvmlGpuService : IDisposable
    {
        private const int DISPLAY_DEVICE_ACTIVE = 0x1;
        private const int DISPLAY_DEVICE_PRIMARY_DEVICE = 0x4;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlUtilization
        {
            public uint Gpu;
            public uint Memory;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlMemory
        {
            public ulong Total;
            public ulong Free;
            public ulong Used;
        }

        private readonly Action<string, string, bool> _logger;
        private bool _nvmlInitialized;
        private IntPtr _deviceHandle = IntPtr.Zero;
        private bool _adlInitialized;
        private IntPtr _adlContext = IntPtr.Zero;
        private int _adlAdapterIndex = -1;
        private long _detectedRegistryVramMB = 8192;
        private DateTime _lastPdhVramTime = DateTime.MinValue;
        private long _cachedPdhVramUsedMB;
        private DateTime _lastPdhUtilTime = DateTime.MinValue;
        private int _cachedPdhGpuUtilPct;
        private string _driverVersion = "N/A";
        private string _discreteDriverDate = "";
        private string _gpuName = "NVIDIA Discrete GPU";
        private string _integratedGpuName = "";
        private string _integratedDriverVersion = "N/A";
        private string _integratedDriverDate = "";
        private bool _hasIntegratedGpu;
        private bool _hasDiscreteGpu;
        private GpuRoutingMode _selectedRoutingMode = GpuRoutingMode.HybridOptimus;
        private string _lastRoutingStatus = "Hybrid Optimus Active (iGPU Desktop + dGPU Auto 3D)";
        private double _lastMinPowerW = 60.0;
        private double _lastDefaultPowerW = 105.0;
        private double _lastMaxPowerW = 115.0;
        private int _configuredPowerLimitW = 105;
        private int _configuredMaxCoreClockMHz;

        public bool IsNvmlReady { get { return _nvmlInitialized && _deviceHandle != IntPtr.Zero; } }
        public bool HasIntegratedGpu { get { return _hasIntegratedGpu; } }
        public bool HasDiscreteGpu { get { return _hasDiscreteGpu || IsNvmlReady; } }
        public string IntegratedGpuName { get { return _integratedGpuName; } }
        public string IntegratedDriverVersion { get { return _integratedDriverVersion; } }
        public string DiscreteGpuName { get { return _gpuName; } }
        public GpuRoutingMode CurrentRoutingMode { get { return _selectedRoutingMode; } }
        public string LastRoutingStatus { get { return _lastRoutingStatus; } }
        public int ConfiguredPowerLimitW { get { return _configuredPowerLimitW; } }
        public int ConfiguredMaxCoreClockMHz { get { return _configuredMaxCoreClockMHz; } }
        public int MinPowerLimitW { get { return Math.Max(35, (int)Math.Round(_lastMinPowerW)); } }
        public int MaxPowerLimitW { get { return Math.Max(MinPowerLimitW + 10, (int)Math.Round(_lastMaxPowerW)); } }
        public int DefaultPowerLimitW { get { return Math.Max(MinPowerLimitW, Math.Min(MaxPowerLimitW, (int)Math.Round(_lastDefaultPowerW))); } }

        public NvmlGpuService(Action<string, string, bool> logger)
        {
            _logger = logger;
            DetectInstalledGpus();
            Initialize();
            if (!_nvmlInitialized) TryInitAmdAdl();
        }

        private void Log(string msg, bool warn)
        {
            if (_logger != null) _logger("NVML-GPU", msg, warn);
        }

        private void DetectInstalledGpus()
        {
            try
            {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls == null) return;
                    foreach (string sub in cls.GetSubKeyNames())
                    {
                        if (sub.Length != 4) continue;
                        using (RegistryKey sk = cls.OpenSubKey(sub))
                        {
                            if (sk == null) continue;
                            string desc = sk.GetValue("DriverDesc") as string;
                            if (string.IsNullOrWhiteSpace(desc)) continue;
                            desc = desc.Trim();
                            string ver = ((sk.GetValue("DriverVersion") as string) ?? "").Trim();
                            string dt = ((sk.GetValue("DriverDate") as string) ?? "").Trim();

                            if (desc.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                _gpuName = desc;
                                _hasDiscreteGpu = true;
                                if (!string.IsNullOrWhiteSpace(ver) && _driverVersion == "N/A") _driverVersion = ver;
                                if (!string.IsNullOrWhiteSpace(dt)) _discreteDriverDate = dt;
                                long vMb = ReadRegistryVramMB(sk);
                                if (vMb > 0) _detectedRegistryVramMB = vMb;
                            }
                            else if (desc.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     desc.IndexOf("Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     desc.IndexOf("AMD Radeon Graphics", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     desc.IndexOf("780M", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     desc.IndexOf("680M", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                _integratedGpuName = desc;
                                _hasIntegratedGpu = true;
                                if (!string.IsNullOrWhiteSpace(ver)) _integratedDriverVersion = ver;
                                if (!string.IsNullOrWhiteSpace(dt)) _integratedDriverDate = dt;
                            }
                            else if (!_hasDiscreteGpu && (desc.IndexOf("Radeon RX", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     desc.IndexOf("Radeon PRO", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     desc.IndexOf("Arc ", StringComparison.OrdinalIgnoreCase) >= 0))
                            {
                                _gpuName = desc;
                                _hasDiscreteGpu = true;
                                if (!string.IsNullOrWhiteSpace(ver)) _driverVersion = ver;
                                if (!string.IsNullOrWhiteSpace(dt)) _discreteDriverDate = dt;
                                long vMb = ReadRegistryVramMB(sk);
                                if (vMb > 0) _detectedRegistryVramMB = vMb;
                            }
                        }
                    }
                }
                if (_hasIntegratedGpu && _hasDiscreteGpu)
                    Log(string.Format("Hybrid Graphics detected: iGPU [{0}] + dGPU [{1}]", _integratedGpuName, _gpuName), false);
                else if (_hasDiscreteGpu)
                    Log(string.Format("Discrete GPU detected: [{0}]", _gpuName), false);
                else if (_hasIntegratedGpu)
                    Log(string.Format("Integrated GPU detected: [{0}]", _integratedGpuName), false);
            }
            catch { }
        }

        private bool IsPrimaryDisplayOnDiscreteGpu()
        {
            if (!_hasIntegratedGpu) return true;
            try
            {
                DISPLAY_DEVICE dd = new DISPLAY_DEVICE();
                dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
                uint idx = 0;
                while (EnumDisplayDevices(null, idx++, ref dd, 0))
                {
                    if ((dd.StateFlags & DISPLAY_DEVICE_ACTIVE) != 0 && (dd.StateFlags & DISPLAY_DEVICE_PRIMARY_DEVICE) != 0)
                    {
                        string s = dd.DeviceString ?? "";
                        if (s.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            s.IndexOf("Radeon RX", StringComparison.OrdinalIgnoreCase) >= 0)
                            return true;
                        if (s.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            s.IndexOf("Radeon(TM)", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            s.IndexOf("AMD Radeon Graphics", StringComparison.OrdinalIgnoreCase) >= 0)
                            return false;
                    }
                    dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
                }
            }
            catch { }
            return !_hasIntegratedGpu;
        }

        private void Initialize()
        {
            try
            {
                int rc = nvmlInit_v2();
                if (rc == 0)
                {
                    _nvmlInitialized = true;
                    uint count;
                    if (nvmlDeviceGetCount_v2(out count) == 0 && count > 0)
                    {
                        if (nvmlDeviceGetHandleByIndex_v2(0, out _deviceHandle) == 0)
                        {
                            StringBuilder sbName = new StringBuilder(128);
                            if (nvmlDeviceGetName(_deviceHandle, sbName, 128) == 0)
                            {
                                _gpuName = sbName.ToString();
                                _hasDiscreteGpu = true;
                            }
                            StringBuilder sbVer = new StringBuilder(80);
                            if (nvmlSystemGetDriverVersion(sbVer, 80) == 0)
                                _driverVersion = sbVer.ToString();

                            uint minMw, maxMw;
                            if (nvmlDeviceGetPowerManagementLimitConstraints(_deviceHandle, out minMw, out maxMw) == 0 && maxMw > minMw && minMw >= 25000)
                            {
                                _lastMinPowerW = Math.Round(minMw / 1000.0, 0);
                                _lastMaxPowerW = Math.Round(maxMw / 1000.0, 0);
                            }
                            uint defMw;
                            if (nvmlDeviceGetPowerManagementDefaultLimit(_deviceHandle, out defMw) == 0 && defMw >= 25000)
                            {
                                _lastDefaultPowerW = Math.Round(defMw / 1000.0, 0);
                                _configuredPowerLimitW = (int)_lastDefaultPowerW;
                            }
                            Log(string.Format("NVML initialized: {0} (Driver {1}, TDP {2}-{3}W, Default {4}W)",
                                _gpuName, _driverVersion, _lastMinPowerW, _lastMaxPowerW, _lastDefaultPowerW), false);
                        }
                    }
                }
                else
                {
                    Log("nvmlInit_v2 returned code " + rc + "; will use nvidia-smi fallback if available.", false);
                }
            }
            catch (DllNotFoundException)
            {
                Log("nvml.dll not found on host; GPU monitor running in fallback/standby mode.", false);
            }
            catch (Exception ex)
            {
                Log("NVML init notice: " + ex.Message, false);
            }
        }

        public GpuTelemetry ReadTelemetry()
        {
            return ReadTelemetry(0.0, null);
        }

        public GpuTelemetry ReadTelemetry(double cpuPackageTempC, string cpuTempSource)
        {
            GpuTelemetry t = new GpuTelemetry();
            t.Name = _gpuName;
            t.DiscreteGpuName = _gpuName;
            t.IntegratedGpuName = _integratedGpuName;
            t.IntegratedDriverVersion = _integratedDriverVersion;
            t.IntegratedDriverDate = _integratedDriverDate;
            t.DiscreteDriverDate = _discreteDriverDate;
            t.HasIntegratedGpu = _hasIntegratedGpu;
            t.SelectedRoutingMode = _selectedRoutingMode;
            t.DriverVersion = _driverVersion;
            t.MinPowerLimitWatts = _lastMinPowerW;
            t.MaxPowerLimitWatts = _lastMaxPowerW;
            t.DefaultPowerLimitWatts = _lastDefaultPowerW;
            t.PowerLimitWatts = _configuredPowerLimitW;
            t.PState = "P8";
            t.ThrottleReason = "None";

            bool ok = false;
            if (_nvmlInitialized && _deviceHandle != IntPtr.Zero)
            {
                try
                {
                    t.Available = true;
                    t.Source = "NVML Native";
                    uint temp;
                    if (nvmlDeviceGetTemperature(_deviceHandle, 0, out temp) == 0)
                    {
                        t.TemperatureC = (int)temp;
                        t.DiscreteTemperatureC = (int)temp;
                    }
                    NvmlUtilization util;
                    if (nvmlDeviceGetUtilizationRates(_deviceHandle, out util) == 0)
                    {
                        t.UtilizationGpuPct = (int)util.Gpu;
                        t.UtilizationMemPct = (int)util.Memory;
                    }
                    uint clk;
                    if (nvmlDeviceGetClockInfo(_deviceHandle, 0, out clk) == 0) t.CoreClockMHz = (int)clk;
                    if (nvmlDeviceGetClockInfo(_deviceHandle, 2, out clk) == 0) t.MemClockMHz = (int)clk;
                    uint mw;
                    if (nvmlDeviceGetPowerUsage(_deviceHandle, out mw) == 0) t.PowerWatts = Math.Round(mw / 1000.0, 1);
                    if (nvmlDeviceGetPowerManagementLimit(_deviceHandle, out mw) == 0) t.PowerLimitWatts = Math.Round(mw / 1000.0, 1);
                    uint minMw, maxMw;
                    if (nvmlDeviceGetPowerManagementLimitConstraints(_deviceHandle, out minMw, out maxMw) == 0)
                    {
                        t.MinPowerLimitWatts = Math.Round(minMw / 1000.0, 0);
                        t.MaxPowerLimitWatts = Math.Round(maxMw / 1000.0, 0);
                        _lastMinPowerW = t.MinPowerLimitWatts;
                        _lastMaxPowerW = t.MaxPowerLimitWatts;
                    }
                    uint defMw;
                    if (nvmlDeviceGetPowerManagementDefaultLimit(_deviceHandle, out defMw) == 0)
                    {
                        t.DefaultPowerLimitWatts = Math.Round(defMw / 1000.0, 0);
                        _lastDefaultPowerW = t.DefaultPowerLimitWatts;
                    }
                    NvmlMemory mem;
                    if (nvmlDeviceGetMemoryInfo(_deviceHandle, out mem) == 0)
                    {
                        t.VramTotalMB = (long)(mem.Total / 1048576UL);
                        t.VramUsedMB = (long)(mem.Used / 1048576UL);
                    }
                    uint pstate;
                    if (nvmlDeviceGetPerformanceState(_deviceHandle, out pstate) == 0) t.PState = "P" + pstate;
                    uint gen, width;
                    if (nvmlDeviceGetCurrPcieLinkGeneration(_deviceHandle, out gen) == 0) t.PcieGen = (int)gen;
                    if (nvmlDeviceGetCurrPcieLinkWidth(_deviceHandle, out width) == 0) t.PcieWidth = (int)width;
                    ulong reasons;
                    if (nvmlDeviceGetCurrentClocksThrottleReasons(_deviceHandle, out reasons) == 0)
                        t.ThrottleReason = FormatThrottleReasons(reasons);
                    ok = true;
                }
                catch (Exception ex)
                {
                    Log("NVML read error: " + ex.Message, false);
                }
            }

            if (!ok)
            {
                if (TryReadAmdAdl(t))
                {
                    t.DiscreteTemperatureC = t.TemperatureC;
                    t.DiscreteGpuName = _gpuName;
                    ok = true;
                }
                else if (TryReadNvidiaSmi(t))
                {
                    t.DiscreteTemperatureC = t.TemperatureC;
                    t.DiscreteGpuName = t.Name;
                    ok = true;
                }
                else
                {
                    long pdhVram = ReadPdhDedicatedVramUsedMB();
                    int pdhUtil = ReadPdhGpuUtilPct();
                    t.VramTotalMB = _detectedRegistryVramMB > 0 ? _detectedRegistryVramMB : 8192;
                    t.VramUsedMB = pdhVram;
                    t.UtilizationGpuPct = pdhUtil;
                    t.Available = pdhVram > 0 || pdhUtil > 0;
                    t.Source = t.Available ? "Windows GPU PDH" : (_hasIntegratedGpu ? "Optimus D3Cold Sleep" : "Standby");
                    t.PcieGen = 4;
                    t.PcieWidth = 16;
                    t.PState = t.Available ? "Active" : "D3Cold";
                    t.ThrottleReason = t.Available ? "Active (Windows WDDM)" : (_hasIntegratedGpu ? "dGPU Asleep (iGPU Active)" : "Idle");
                }
            }

            ResolveActiveGpuAndThermals(t, cpuPackageTempC, cpuTempSource);
            return t;
        }

        private void ResolveActiveGpuAndThermals(GpuTelemetry t, double cpuPackageTempC, string cpuTempSource)
        {
            bool primaryDiscrete = IsPrimaryDisplayOnDiscreteGpu();
            t.IsDedicatedMuxActive = primaryDiscrete && _hasIntegratedGpu;
            t.SelectedRoutingMode = _selectedRoutingMode;
            t.IntegratedTemperatureC = cpuPackageTempC > 15.0 ? (int)Math.Round(cpuPackageTempC) : 0;
            t.IntegratedTempSource = string.IsNullOrWhiteSpace(cpuTempSource) ? "SoC Package" : cpuTempSource;

            if (t.Available)
            {
                bool active3d = t.UtilizationGpuPct >= 5 || t.PowerWatts >= 15.0;
                t.DiscretePowerStateText = active3d
                    ? string.Format("Active ({0} · {1:F1}W · {2}%)", t.PState, t.PowerWatts, t.UtilizationGpuPct)
                    : string.Format("Standby Idle ({0} · {1:F1}W)", t.PState, t.PowerWatts);
            }
            else
            {
                t.DiscretePowerStateText = _hasIntegratedGpu ? "D3Cold Sleep (0.0W)" : "Standby";
            }

            if (primaryDiscrete)
            {
                t.IsUsingIntegratedGpu = false;
                t.ActiveGpuMode = _hasIntegratedGpu ? "Discrete GPU (Dedicated MUX)" : "Discrete GPU";
                string dName = string.IsNullOrWhiteSpace(t.DiscreteGpuName) ? _gpuName : t.DiscreteGpuName;
                t.PrimaryDisplayAdapter = dName + (_hasIntegratedGpu ? " (Dedicated MUX)" : "");
                t.Name = dName;
                if (t.Available && t.DiscreteTemperatureC > 0)
                {
                    t.TemperatureC = t.DiscreteTemperatureC;
                    t.ActiveTempSource = (t.Source != null && t.Source.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0)
                        ? "AMD ADL2 Edge Sensor"
                        : "dGPU NVML Die Sensor";
                }
                else if (cpuPackageTempC > 15.0)
                {
                    t.TemperatureC = (int)Math.Round(cpuPackageTempC);
                    t.ActiveTempSource = "System Thermal Fallback";
                }
                else
                {
                    t.ActiveTempSource = "dGPU Standby";
                }
                return;
            }

            t.PrimaryDisplayAdapter = string.IsNullOrWhiteSpace(_integratedGpuName)
                ? "Integrated GPU"
                : _integratedGpuName + " (Optimus Hybrid)";

            bool highPState = string.Equals(t.PState, "P0", StringComparison.OrdinalIgnoreCase)
                || string.Equals(t.PState, "P1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(t.PState, "P2", StringComparison.OrdinalIgnoreCase)
                || string.Equals(t.PState, "P3", StringComparison.OrdinalIgnoreCase);

            if (t.Available && (t.UtilizationGpuPct >= 5 || t.PowerWatts >= 15.0 || highPState))
            {
                t.IsUsingIntegratedGpu = false;
                t.ActiveGpuMode = _selectedRoutingMode == GpuRoutingMode.DiscretePerformance
                    ? "Discrete GPU (dGPU Priority Active)"
                    : "Discrete GPU (Optimus Active 3D)";
                t.Name = string.IsNullOrWhiteSpace(t.DiscreteGpuName) ? _gpuName : t.DiscreteGpuName;
                t.TemperatureC = t.DiscreteTemperatureC;
                t.ActiveTempSource = "dGPU NVML Die Sensor";
            }
            else
            {
                t.IsUsingIntegratedGpu = true;
                t.ActiveGpuMode = _selectedRoutingMode == GpuRoutingMode.IntegratedEco
                    ? "Integrated GPU (iGPU Eco Mode)"
                    : "Integrated GPU (iGPU)";
                t.Name = string.IsNullOrWhiteSpace(_integratedGpuName) ? "Integrated GPU" : _integratedGpuName;
                if (cpuPackageTempC > 15.0)
                {
                    t.TemperatureC = (int)Math.Round(cpuPackageTempC);
                    t.ActiveTempSource = "iGPU / SoC Die (" + t.IntegratedTempSource + ")";
                }
                else if (t.DiscreteTemperatureC > 0)
                {
                    t.TemperatureC = t.DiscreteTemperatureC;
                    t.ActiveTempSource = "dGPU Standby Sensor";
                }
                else
                {
                    t.ActiveTempSource = "iGPU Thermal Pending";
                }
            }
        }

        public void LoadSavedRoutingMode(GpuRoutingMode mode)
        {
            _selectedRoutingMode = mode;
            UpdateRoutingStatusText();
        }

        public bool SetGpuRoutingMode(GpuRoutingMode mode)
        {
            _selectedRoutingMode = mode;
            ApplyWindowsGraphicsGlobalPreference(mode);
            if (mode == GpuRoutingMode.IntegratedEco)
            {
                int ecoW = (int)Math.Max(45.0, _lastMinPowerW);
                SetPowerLimitWatts(ecoW);
                _lastRoutingStatus = "iGPU Eco Active — Windows Power-Saving Graphics + Minimum dGPU TDP (" + ecoW + "W)";
            }
            else if (mode == GpuRoutingMode.DiscretePerformance)
            {
                ResetAllGpuClocks();
                int maxW = (int)Math.Max(60.0, _lastMaxPowerW);
                SetPowerLimitWatts(maxW);
                _lastRoutingStatus = "Discrete GPU Priority Active — High-Performance Windows Graphics + Max " + maxW + "W TDP";
            }
            else
            {
                ResetAllGpuClocks();
                int defW = (int)Math.Max(60.0, _lastDefaultPowerW);
                SetPowerLimitWatts(defW);
                _lastRoutingStatus = "Hybrid Optimus Auto — iGPU for Desktop/Battery, dGPU Wakes on 3D (" + defW + "W)";
            }
            Log("GPU Routing Mode -> " + mode + " | " + _lastRoutingStatus, false);
            return true;
        }

        private void UpdateRoutingStatusText()
        {
            if (_selectedRoutingMode == GpuRoutingMode.IntegratedEco)
                _lastRoutingStatus = "iGPU Eco Active — Prioritizing Integrated Graphics & Low-Power Battery Life";
            else if (_selectedRoutingMode == GpuRoutingMode.DiscretePerformance)
                _lastRoutingStatus = "Discrete GPU Priority Active — High-Performance dGPU & Full Dynamic Boost";
            else
                _lastRoutingStatus = "Hybrid Optimus Auto — iGPU Desktop / Video + Automatic dGPU 3D Acceleration";
        }

        private static void ApplyWindowsGraphicsGlobalPreference(GpuRoutingMode mode)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"))
                {
                    if (key == null) return;
                    string raw = (key.GetValue("DirectXUserGlobalSettings") as string) ?? "";
                    string cleaned = RemoveSettingToken(raw, "GpuPreference");
                    string pref = mode == GpuRoutingMode.IntegratedEco ? "1" : (mode == GpuRoutingMode.DiscretePerformance ? "2" : "0");
                    string next = string.IsNullOrEmpty(cleaned)
                        ? "GpuPreference=" + pref + ";"
                        : cleaned.TrimEnd(';') + ";GpuPreference=" + pref + ";";
                    key.SetValue("DirectXUserGlobalSettings", next);
                }
            }
            catch { }
        }

        private static string RemoveSettingToken(string raw, string tokenName)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            StringBuilder sb = new StringBuilder();
            string prefix = tokenName + "=";
            foreach (string part in raw.Split(';'))
            {
                string trimmed = part.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;
                if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                sb.Append(trimmed).Append(';');
            }
            return sb.ToString();
        }

        public static void OpenWindowsGraphicsSettings()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("ms-settings:display-advancedgraphics");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch { }
        }

        public static void OpenNvidiaControlPanel()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe",
                    @"shell:AppsFolder\NVIDIACorp.NVIDIAControlPanel_56jybvy8sckqj!NVIDIACorp.NVIDIAControlPanel");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch
            {
                try
                {
                    ProcessStartInfo psi2 = new ProcessStartInfo("nvcplui.exe");
                    psi2.UseShellExecute = true;
                    Process.Start(psi2);
                }
                catch { OpenWindowsGraphicsSettings(); }
            }
        }

        public static string FormatRoutingModeShort(GpuRoutingMode mode)
        {
            if (mode == GpuRoutingMode.IntegratedEco) return "iGPU Eco";
            if (mode == GpuRoutingMode.DiscretePerformance) return "dGPU Max";
            return "Hybrid";
        }

        private bool TryReadNvidiaSmi(GpuTelemetry t)
        {
            string smi = FindNvidiaSmi();
            if (string.IsNullOrEmpty(smi)) return false;
            string output = RunProcess(smi,
                "--query-gpu=name,driver_version,temperature.gpu,utilization.gpu,utilization.memory,clocks.current.graphics,clocks.current.memory,power.draw,power.limit,memory.used,memory.total,pstate --format=csv,noheader,nounits",
                1500);
            if (string.IsNullOrWhiteSpace(output)) return false;
            string[] cols = output.Trim().Split(',');
            if (cols.Length < 12) return false;
            t.Available = true;
            t.Source = "nvidia-smi";
            t.Name = cols[0].Trim();
            t.DriverVersion = cols[1].Trim();
            t.TemperatureC = ParseInt(cols[2]);
            t.UtilizationGpuPct = ParseInt(cols[3]);
            t.UtilizationMemPct = ParseInt(cols[4]);
            t.CoreClockMHz = ParseInt(cols[5]);
            t.MemClockMHz = ParseInt(cols[6]);
            t.PowerWatts = ParseDouble(cols[7]);
            t.PowerLimitWatts = ParseDouble(cols[8]);
            t.VramUsedMB = ParseInt(cols[9]);
            t.VramTotalMB = ParseInt(cols[10]);
            t.PState = cols[11].Trim();
            return true;
        }

        public bool SetPowerLimitWatts(int watts)
        {
            int minW = Math.Max(35, MinPowerLimitW);
            int maxW = Math.Min(250, MaxPowerLimitW);
            if (watts < minW) watts = minW;
            if (watts > maxW) watts = maxW;
            _configuredPowerLimitW = watts;

            if (_nvmlInitialized && _deviceHandle != IntPtr.Zero)
            {
                if (nvmlDeviceSetPowerManagementLimit(_deviceHandle, (uint)(watts * 1000)) == 0)
                {
                    Log(string.Format("Applied GPU Power Limit: {0} W via NVML.", watts), false);
                    return true;
                }
            }

            string smi = FindNvidiaSmi();
            if (!string.IsNullOrEmpty(smi))
            {
                string outText = RunProcess(smi, "-pl " + watts, 3000) ?? "";
                bool fail = outText.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0
                    || outText.IndexOf("permission", StringComparison.OrdinalIgnoreCase) >= 0;
                Log(string.Format("GPU Power Limit -> {0} W ({1})", watts, fail ? "Requires Admin or VBIOS locked" : "Applied"), fail);
                return !fail;
            }
            Log(string.Format("GPU Power Limit preference saved: {0} W.", watts), false);
            return false;
        }

        public bool SetCoreClockCap(int maxMHz)
        {
            _configuredMaxCoreClockMHz = maxMHz;

            // Primary fast native path via nvml.dll (<1ms, zero process spawn)
            if (_nvmlInitialized && _deviceHandle != IntPtr.Zero)
            {
                try
                {
                    int rc = maxMHz > 0
                        ? nvmlDeviceSetGpuLockedClocks(_deviceHandle, 210u, (uint)maxMHz)
                        : nvmlDeviceResetGpuLockedClocks(_deviceHandle);
                    if (rc == 0)
                    {
                        Log(string.Format("GPU Core Clock Cap -> {0} (Applied via native NVML)", maxMHz > 0 ? (maxMHz + " MHz") : "Reset to Stock"), false);
                        return true;
                    }
                }
                catch { }
            }

            string smi = FindNvidiaSmi();
            if (string.IsNullOrEmpty(smi))
            {
                Log("GPU Core Clock Cap saved (" + (maxMHz > 0 ? (maxMHz + " MHz") : "Stock Boost") + ").", false);
                return false;
            }
            string args = maxMHz > 0 ? string.Format("-lgc 210,{0}", maxMHz) : "-rgc";
            string outText = RunProcess(smi, args, 3000) ?? "";
            bool fail = outText.IndexOf("permission", StringComparison.OrdinalIgnoreCase) >= 0
                || outText.IndexOf("not supported", StringComparison.OrdinalIgnoreCase) >= 0;
            Log(string.Format("GPU Core Clock Cap -> {0} ({1})",
                maxMHz > 0 ? (maxMHz + " MHz") : "Reset to Stock",
                fail ? "Run as Administrator" : "Applied"), fail);
            return !fail;
        }

        public void ResetAllGpuClocks()
        {
            _configuredMaxCoreClockMHz = 0;
            bool nvmlOk = false;
            if (_nvmlInitialized && _deviceHandle != IntPtr.Zero)
            {
                try { nvmlOk = nvmlDeviceResetGpuLockedClocks(_deviceHandle) == 0; }
                catch { }
            }
            if (!nvmlOk)
            {
                string smi = FindNvidiaSmi();
                if (!string.IsNullOrEmpty(smi))
                {
                    RunProcess(smi, "-rgc", 2500);
                    RunProcess(smi, "-rmc", 2500);
                }
            }
            Log("Reset GPU core & memory clock locks to factory defaults.", false);
        }

        private static string FormatThrottleReasons(ulong mask)
        {
            if (mask == 0 || mask == 1) return "None (Idle)";
            StringBuilder sb = new StringBuilder();
            if ((mask & 4UL) != 0) AppendReason(sb, "Power Cap");
            if ((mask & 8UL) != 0) AppendReason(sb, "HW Slowdown");
            if ((mask & 32UL) != 0) AppendReason(sb, "SW Thermal");
            if ((mask & 64UL) != 0) AppendReason(sb, "HW Thermal");
            if ((mask & 128UL) != 0) AppendReason(sb, "Power Brake");
            return sb.Length > 0 ? sb.ToString() : "Boost Active";
        }

        private static void AppendReason(StringBuilder sb, string label)
        {
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(label);
        }

        private static string FindNvidiaSmi()
        {
            string sys = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "nvidia-smi.exe");
            if (File.Exists(sys)) return sys;
            string pf = @"C:\Program Files\NVIDIA Corporation\NVSMI\nvidia-smi.exe";
            if (File.Exists(pf)) return pf;
            return null;
        }

        private static string RunProcess(string exe, string args, int timeoutMs)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit(timeoutMs);
                    return string.IsNullOrWhiteSpace(stdout) ? stderr : stdout;
                }
            }
            catch { return null; }
        }

        private static int ParseInt(string s)
        {
            double v;
            if (double.TryParse((s ?? "").Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out v))
                return (int)Math.Round(v);
            return 0;
        }

        private static double ParseDouble(string s)
        {
            double v;
            if (double.TryParse((s ?? "").Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out v))
                return Math.Round(v, 1);
            return 0.0;
        }

        public void Dispose()
        {
            if (_nvmlInitialized)
            {
                try { nvmlShutdown(); } catch { }
                _nvmlInitialized = false;
                _deviceHandle = IntPtr.Zero;
            }
            if (_adlInitialized && _adlContext != IntPtr.Zero)
            {
                try { ADL2_Main_Control_Destroy(_adlContext); } catch { }
                _adlInitialized = false;
                _adlContext = IntPtr.Zero;
                _adlAdapterIndex = -1;
            }
        }

        private static long ReadRegistryVramMB(RegistryKey sk)
        {
            try
            {
                object qw = sk.GetValue("HardwareInformation.qwMemorySize");
                if (qw is long && (long)qw > 0) return (long)qw / 1048576L;
                if (qw is ulong && (ulong)qw > 0) return (long)((ulong)qw / 1048576UL);
                if (qw is byte[] && ((byte[])qw).Length >= 8)
                {
                    ulong v = BitConverter.ToUInt64((byte[])qw, 0);
                    if (v > 0) return (long)(v / 1048576UL);
                }
                object dw = sk.GetValue("HardwareInformation.MemorySize");
                if (dw is int && (int)dw > 0) return (long)(uint)(int)dw / 1048576L;
                if (dw is byte[] && ((byte[])dw).Length >= 4)
                {
                    uint v = BitConverter.ToUInt32((byte[])dw, 0);
                    if (v > 0) return (long)(v / 1048576U);
                }
            }
            catch { }
            return 0;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr ADL_MAIN_MALLOC_CALLBACK(int size);

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLSingleSensorData
        {
            public int supported;
            public int value;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLPMLogDataOutput
        {
            public int size;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ADLSingleSensorData[] sensors;
        }

        private static IntPtr AdlMalloc(int size) { return Marshal.AllocHGlobal(size); }
        private static readonly ADL_MAIN_MALLOC_CALLBACK AdlMallocCallback = new ADL_MAIN_MALLOC_CALLBACK(AdlMalloc);

        private void TryInitAmdAdl()
        {
            if (_adlInitialized) return;
            try
            {
                IntPtr ctx;
                if (ADL2_Main_Control_Create(AdlMallocCallback, 1, out ctx) != 0 || ctx == IntPtr.Zero) return;
                int count = 0;
                if (ADL2_Adapter_NumberOfAdapters_Get(ctx, out count) != 0 || count <= 0)
                {
                    ADL2_Main_Control_Destroy(ctx);
                    return;
                }
                int chosen = -1;
                for (int i = 0; i < count; i++)
                {
                    ADLPMLogDataOutput pm = new ADLPMLogDataOutput();
                    pm.sensors = new ADLSingleSensorData[256];
                    if (ADL2_New_QueryPMLogData_Get(ctx, i, ref pm) == 0 &&
                        (pm.sensors[8].supported != 0 || pm.sensors[1].supported != 0 || pm.sensors[27].supported != 0))
                    {
                        chosen = i;
                        break;
                    }
                }
                if (chosen >= 0)
                {
                    _adlContext = ctx;
                    _adlAdapterIndex = chosen;
                    _adlInitialized = true;
                    Log("AMD ADL2 Overdrive8 PMLog telemetry initialized (adapter #" + chosen + " · " + _gpuName + ")", false);
                }
                else
                {
                    ADL2_Main_Control_Destroy(ctx);
                }
            }
            catch { }
        }

        private bool TryReadAmdAdl(GpuTelemetry t)
        {
            if (!_adlInitialized) TryInitAmdAdl();
            if (!_adlInitialized || _adlContext == IntPtr.Zero || _adlAdapterIndex < 0) return false;
            try
            {
                ADLPMLogDataOutput pm = new ADLPMLogDataOutput();
                pm.sensors = new ADLSingleSensorData[256];
                if (ADL2_New_QueryPMLogData_Get(_adlContext, _adlAdapterIndex, ref pm) != 0) return false;

                t.Available = true;
                t.Source = "AMD ADL2 OD8";
                if (pm.sensors[1].supported != 0) t.CoreClockMHz = pm.sensors[1].value;
                if (pm.sensors[2].supported != 0) t.MemClockMHz = pm.sensors[2].value;
                if (pm.sensors[8].supported != 0) t.TemperatureC = pm.sensors[8].value;
                if (pm.sensors[9].supported != 0) t.MemTemperatureC = pm.sensors[9].value;
                if (pm.sensors[14].supported != 0) t.FanRpm = pm.sensors[14].value;
                if (pm.sensors[19].supported != 0) t.UtilizationGpuPct = Math.Max(0, Math.Min(100, pm.sensors[19].value));
                if (pm.sensors[20].supported != 0) t.UtilizationMemPct = Math.Max(0, Math.Min(100, pm.sensors[20].value));
                if (pm.sensors[21].supported != 0) t.VoltageMv = pm.sensors[21].value;
                if (pm.sensors[27].supported != 0) t.PowerWatts = pm.sensors[27].value;
                t.PcieGen = (pm.sensors[40].supported != 0 && pm.sensors[40].value > 0) ? pm.sensors[40].value : 4;
                t.PcieWidth = (pm.sensors[41].supported != 0 && pm.sensors[41].value > 0) ? pm.sensors[41].value : 16;

                t.VramTotalMB = _detectedRegistryVramMB > 0 ? _detectedRegistryVramMB : 16384;
                t.VramUsedMB = ReadPdhDedicatedVramUsedMB();
                t.PState = t.CoreClockMHz >= 1500 ? "P0 Boost" : (t.CoreClockMHz >= 400 ? "P1 Active" : "P8 Idle");
                t.ThrottleReason = t.MemTemperatureC > 0
                    ? string.Format("Active · Mem {0}°C · {1} mV · Fan {2} RPM", t.MemTemperatureC, t.VoltageMv, t.FanRpm)
                    : string.Format("Active · {0} mV · Fan {1} RPM", t.VoltageMv, t.FanRpm);
                return true;
            }
            catch { return false; }
        }

        private long ReadPdhDedicatedVramUsedMB()
        {
            if ((DateTime.UtcNow - _lastPdhVramTime).TotalSeconds < 2.0 && _cachedPdhVramUsedMB > 0)
                return _cachedPdhVramUsedMB;
            _lastPdhVramTime = DateTime.UtcNow;
            try
            {
                if (!PerformanceCounterCategory.Exists("GPU Adapter Memory")) return _cachedPdhVramUsedMB;
                PerformanceCounterCategory cat = new PerformanceCounterCategory("GPU Adapter Memory");
                string[] insts = cat.GetInstanceNames();
                long maxUsedBytes = 0;
                foreach (string inst in insts)
                {
                    try
                    {
                        using (PerformanceCounter pc = new PerformanceCounter("GPU Adapter Memory", "Dedicated Usage", inst, true))
                        {
                            long val = (long)pc.NextValue();
                            if (val > maxUsedBytes) maxUsedBytes = val;
                        }
                    }
                    catch { }
                }
                if (maxUsedBytes > 0) _cachedPdhVramUsedMB = maxUsedBytes / 1048576L;
            }
            catch { }
            return _cachedPdhVramUsedMB;
        }

        private int ReadPdhGpuUtilPct()
        {
            if ((DateTime.UtcNow - _lastPdhUtilTime).TotalSeconds < 2.0)
                return _cachedPdhGpuUtilPct;
            _lastPdhUtilTime = DateTime.UtcNow;
            try
            {
                if (!PerformanceCounterCategory.Exists("GPU Engine")) return _cachedPdhGpuUtilPct;
                PerformanceCounterCategory cat = new PerformanceCounterCategory("GPU Engine");
                string[] insts = cat.GetInstanceNames();
                double sum = 0.0;
                foreach (string inst in insts)
                {
                    if (inst.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    try
                    {
                        using (PerformanceCounter pc = new PerformanceCounter("GPU Engine", "Utilization Percentage", inst, true))
                        {
                            sum += pc.NextValue();
                        }
                    }
                    catch { }
                }
                _cachedPdhGpuUtilPct = Math.Max(0, Math.Min(100, (int)Math.Round(sum)));
            }
            catch { }
            return _cachedPdhGpuUtilPct;
        }

        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL2_Main_Control_Create(ADL_MAIN_MALLOC_CALLBACK callback, int enumConnectedAdapters, out IntPtr context);
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL2_Main_Control_Destroy(IntPtr context);
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr context, out int numAdapters);
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL2_New_QueryPMLogData_Get(IntPtr context, int adapterIndex, ref ADLPMLogDataOutput output);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);
        [DllImport("nvml.dll")] private static extern int nvmlInit_v2();
        [DllImport("nvml.dll")] private static extern int nvmlShutdown();
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetCount_v2(out uint deviceCount);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);
        [DllImport("nvml.dll")] private static extern int nvmlSystemGetDriverVersion(StringBuilder version, uint length);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetTemperature(IntPtr device, uint sensorType, out uint temp);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out NvmlUtilization utilization);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetClockInfo(IntPtr device, uint clockType, out uint clockMHz);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint powerMw);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetPowerManagementLimit(IntPtr device, out uint limitMw);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceSetPowerManagementLimit(IntPtr device, uint limitMw);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetPowerManagementDefaultLimit(IntPtr device, out uint defaultLimitMw);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetPowerManagementLimitConstraints(IntPtr device, out uint minLimitMw, out uint maxLimitMw);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out NvmlMemory memory);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetPerformanceState(IntPtr device, out uint pState);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetCurrPcieLinkGeneration(IntPtr device, out uint currLinkGen);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetCurrPcieLinkWidth(IntPtr device, out uint currLinkWidth);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr device, out ulong clocksThrottleReasons);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceSetGpuLockedClocks(IntPtr device, uint minGpuClockMHz, uint maxGpuClockMHz);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceResetGpuLockedClocks(IntPtr device);
    }
}
