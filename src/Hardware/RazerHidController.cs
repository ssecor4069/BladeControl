using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using BladeControl.Models;

namespace BladeControl.Hardware
{
    public enum RgbTransportPreference
    {
        Auto = 0,
        DirectUsbHid = 1,
        RazerChromaSdk = 2
    }

    public class RazerHidController : IDisposable
    {
        public const ushort RAZER_VID = 0x1532;
        public const ushort BLADE_15_2022_ADV_PID = 0x028A;
        private const int DIGCF_PRESENT = 0x02;
        private const int DIGCF_DEVICEINTERFACE = 0x10;
        private const uint GENERIC_READ = 0x80000000;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_READ = 0x01;
        private const uint FILE_SHARE_WRITE = 0x02;
        private const uint OPEN_EXISTING = 3;
        private const int HIDP_STATUS_SUCCESS = 0x110000;

        private class HidEndpoint
        {
            public SafeFileHandle Handle;
            public string Path;
            public ushort Pid;
            public string ModelName;
            public ushort UsagePage;
            public ushort Usage;
            public bool RespondedToProbe;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        private readonly object _hidLock = new object();
        private readonly Action<string, string, bool> _logger;
        private readonly List<HidEndpoint> _endpoints = new List<HidEndpoint>();
        private readonly RazerChromaSdkClient _chromaSdk;
        private HidEndpoint _primaryEndpoint;
        private bool _connected;
        private ushort _connectedPid;
        private string _connectedName = "Razer Blade";
        private string _devicePath = "";
        private BladeLaptopCapabilities _capabilities;
        private byte _activeTransactionId = 0x1F;
        private RgbTransportPreference _rgbTransportPref = RgbTransportPreference.Auto;
        private string _lastRgbStatus = "Ready — Select color and click Apply Chroma Lighting.";
        private BladePerformanceMode _currentMode = BladePerformanceMode.Balanced;
        private BoostLevel _cpuBoost = BoostLevel.Medium;
        private BoostLevel _gpuBoost = BoostLevel.Medium;
        private bool _manualFanActive;
        private int _targetManualRpm = 3500;
        private int _lastFan1Rpm = 2400;
        private int _lastFan2Rpm = 2400;
        private int _lastFan3Rpm = 2400;
        private bool _bhoEnabled;
        private int _bhoThreshold = 80;
        private string _lastBhoStatus = "Ready — Click 100% Full Charge or a BHO cap to write to Razer EC.";
        private int _kbdBrightnessPct = 75;
        private bool _gamingModeEnabled;
        private bool _fnMediaPrimary;
        private ChromaEffectMode _lastChromaMode = ChromaEffectMode.Static;
        private byte _lastR = 68;
        private byte _lastG = 214;
        private byte _lastB = 44;
        private bool _perKeyActive;
        private byte[, ,] _lastPerKeyMatrix;

        public bool IsConnected { get { return _connected; } }
        public bool IsChromaSdkConnected { get { return _chromaSdk.IsConnected; } }
        public BladeLaptopCapabilities Capabilities
        {
            get
            {
                if (_capabilities == null) _capabilities = BladeHardwareDetector.Detect(_connectedPid);
                return _capabilities;
            }
        }
        public ushort ConnectedPid { get { return _connectedPid; } }
        public string ConnectedDeviceName { get { return _connectedName; } }
        public string DevicePath { get { return _devicePath; } }
        public string LastRgbStatus { get { return _lastRgbStatus; } }
        public int OpenInterfaceCount { get { return _endpoints.Count; } }
        public RgbTransportPreference RgbTransport
        {
            get { return _rgbTransportPref; }
            set
            {
                _rgbTransportPref = value;
                if (value == RgbTransportPreference.DirectUsbHid) _chromaSdk.Disconnect();
            }
        }
        public BladePerformanceMode CurrentPerformanceMode { get { return _currentMode; } }
        public BoostLevel CurrentCpuBoost { get { return _cpuBoost; } }
        public BoostLevel CurrentGpuBoost { get { return _gpuBoost; } }
        public bool IsManualFanActive { get { return _manualFanActive; } }
        public int TargetManualRpm { get { return _targetManualRpm; } }
        public bool IsBhoEnabled { get { return _bhoEnabled; } }
        public int BhoThresholdPct { get { return _bhoThreshold; } }
        public string LastBhoStatus { get { return _lastBhoStatus; } }
        public int KeyboardBrightnessPct { get { return _kbdBrightnessPct; } }
        public bool IsGamingModeEnabled { get { return _gamingModeEnabled; } }
        public bool IsFnMediaPrimary { get { return _fnMediaPrimary; } }

        public RazerHidController(Action<string, string, bool> logger)
        {
            _logger = logger;
            _chromaSdk = new RazerChromaSdkClient(logger);
            TryConnect();
        }

        private void Log(string msg, bool warn)
        {
            if (_logger != null) _logger("RAZER-HID", msg, warn);
        }

        public bool TryConnect()
        {
            lock (_hidLock)
            {
                CloseAllHandlesInternal();
                _connected = false;
                _connectedPid = 0;
                if (_capabilities == null) _capabilities = BladeHardwareDetector.Detect(0);
                _connectedName = _capabilities.ModelDisplayName;
                _devicePath = "";
                _primaryEndpoint = null;

                Guid hidGuid;
                HidD_GetHidGuid(out hidGuid);
                IntPtr devInfo = SetupDiGetClassDevs(ref hidGuid, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
                if (devInfo == IntPtr.Zero || devInfo.ToInt64() == -1)
                {
                    Log("SetupDiGetClassDevs failed; running in preview mode.", true);
                    return false;
                }

                try
                {
                    SP_DEVICE_INTERFACE_DATA ifData = new SP_DEVICE_INTERFACE_DATA();
                    ifData.cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
                    uint idx = 0;
                    while (SetupDiEnumDeviceInterfaces(devInfo, IntPtr.Zero, ref hidGuid, idx++, ref ifData))
                    {
                        uint reqSize = 0;
                        SetupDiGetDeviceInterfaceDetail(devInfo, ref ifData, IntPtr.Zero, 0, out reqSize, IntPtr.Zero);
                        if (reqSize == 0) continue;

                        IntPtr detailBuf = Marshal.AllocHGlobal((int)reqSize);
                        try
                        {
                            Marshal.WriteInt32(detailBuf, IntPtr.Size == 8 ? 8 : (4 + Marshal.SystemDefaultCharSize));
                            if (!SetupDiGetDeviceInterfaceDetail(devInfo, ref ifData, detailBuf, reqSize, out reqSize, IntPtr.Zero))
                                continue;

                            string path = Marshal.PtrToStringAuto(new IntPtr(detailBuf.ToInt64() + 4));
                            if (string.IsNullOrEmpty(path) || path.IndexOf("vid_1532", StringComparison.OrdinalIgnoreCase) < 0)
                                continue;

                            SafeFileHandle handle = CreateFile(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                                IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                            if (handle.IsInvalid)
                            {
                                handle.Dispose();
                                handle = CreateFile(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE,
                                    IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                            }
                            if (handle.IsInvalid)
                            {
                                handle.Dispose();
                                continue;
                            }

                            bool keep = false;
                            HIDD_ATTRIBUTES attrs = new HIDD_ATTRIBUTES();
                            attrs.Size = Marshal.SizeOf(typeof(HIDD_ATTRIBUTES));
                            if (HidD_GetAttributes(handle, ref attrs) && attrs.VendorID == RAZER_VID)
                            {
                                IntPtr ppData;
                                if (HidD_GetPreparsedData(handle, out ppData))
                                {
                                    try
                                    {
                                        HIDP_CAPS caps;
                                        if (HidP_GetCaps(ppData, out caps) == HIDP_STATUS_SUCCESS && caps.FeatureReportByteLength == 91)
                                        {
                                            BladeHardwareDetector.BladeModelSpec spec = BladeHardwareDetector.LookupByPid(attrs.ProductID);
                                            HidEndpoint ep = new HidEndpoint();
                                            ep.Handle = handle;
                                            ep.Path = path;
                                            ep.Pid = attrs.ProductID;
                                            ep.ModelName = spec != null ? spec.Name : string.Format("Razer Blade HID (PID 0x{0:X4})", attrs.ProductID);
                                            ep.UsagePage = caps.UsagePage;
                                            ep.Usage = caps.Usage;
                                            _endpoints.Add(ep);
                                            keep = true;
                                        }
                                    }
                                    finally { HidD_FreePreparsedData(ppData); }
                                }
                            }
                            if (!keep) handle.Dispose();
                        }
                        finally { Marshal.FreeHGlobal(detailBuf); }
                    }

                    _endpoints.Sort(delegate(HidEndpoint a, HidEndpoint b)
                    {
                        return ScoreEndpoint(b).CompareTo(ScoreEndpoint(a));
                    });

                    byte[] probeTids = new byte[] { 0x1F, 0x3F, 0x9F };
                    foreach (HidEndpoint ep in _endpoints)
                    {
                        bool matched = false;
                        foreach (byte tid in probeTids)
                        {
                            byte[] resp = SendRawOnHandle(ep.Handle, tid, 0x00, 0x81, new byte[2]);
                            if (resp != null && resp[1] == 0x02)
                            {
                                ep.RespondedToProbe = true;
                                _activeTransactionId = tid;
                                Log(string.Format("Verified HID endpoint (TID 0x{0:X2}, FW {1}.{2}): {3}", tid, resp[9], resp[10], ShortPath(ep.Path)), false);
                                matched = true;
                                break;
                            }
                        }
                        if (matched) break;
                    }

                    foreach (HidEndpoint ep in _endpoints)
                    {
                        if (ep.RespondedToProbe) { _primaryEndpoint = ep; break; }
                    }
                    if (_primaryEndpoint == null && _endpoints.Count > 0)
                        _primaryEndpoint = _endpoints[0];

                    if (_primaryEndpoint != null)
                    {
                        _connected = true;
                        _connectedPid = _primaryEndpoint.Pid;
                        _capabilities = BladeHardwareDetector.Detect(_connectedPid);
                        _connectedName = _capabilities.ModelDisplayName;
                        _devicePath = _primaryEndpoint.Path;
                        Log(string.Format("Auto-detected {0} [{1}, 0x1532:0x{2:X4}] ({3} HID interface(s), {4})",
                            _connectedName, _capabilities.ModelSku, _connectedPid, _endpoints.Count, _capabilities.CoolingType), false);
                        ReadInitialHardwareState();
                        return true;
                    }
                    else
                    {
                        Log(string.Format("Auto-detected host: {0} ({1}). No Razer 91-byte HID interface open yet.",
                            _capabilities.ModelDisplayName, _capabilities.DetectionSource), false);
                        return false;
                    }
                }
                finally
                {
                    SetupDiDestroyDeviceInfoList(devInfo);
                }
            }
        }

        private static int ScoreEndpoint(HidEndpoint ep)
        {
            int score = BladeHardwareDetector.LookupByPid(ep.Pid) != null ? 200 : 60;
            if (ep.UsagePage == 0xFF00) score += 50;
            if (ep.Path != null)
            {
                if (ep.Path.IndexOf("mi_02", StringComparison.OrdinalIgnoreCase) >= 0) score += 35;
                else if (ep.Path.IndexOf("mi_03", StringComparison.OrdinalIgnoreCase) >= 0) score += 30;
                else if (ep.Path.IndexOf("mi_01", StringComparison.OrdinalIgnoreCase) >= 0) score += 20;
                else if (ep.Path.IndexOf("mi_00", StringComparison.OrdinalIgnoreCase) >= 0) score += 15;
            }
            return score;
        }

        private static string ShortPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            int idx = path.IndexOf("vid_", StringComparison.OrdinalIgnoreCase);
            return idx >= 0 ? path.Substring(idx) : path;
        }

        private void ReadInitialHardwareState()
        {
            try
            {
                int f1 = ReadFanRpm(1);
                if (f1 > 0) _lastFan1Rpm = f1;
                int f2 = ReadFanRpm(2);
                if (f2 > 0) _lastFan2Rpm = f2;
                int f3 = ReadFanRpm(3);
                if (f3 > 0)
                {
                    _lastFan3Rpm = f3;
                    if (_capabilities != null && _capabilities.FanCount < 3)
                    {
                        _capabilities.FanCount = 3;
                        _capabilities.CoolingType = "Tri-Fan Vapor Chamber";
                    }
                }
                if (_capabilities != null && (f1 >= 0 || f2 >= 0))
                    _capabilities.SupportsCustomFanRpm = true;

                byte[] modeResp = SendRazerCommand(0x0D, 0x82, new byte[] { 0x00, 0x01, 0x00, 0x00 });
                if (modeResp != null && modeResp[1] == 0x02)
                {
                    if (_capabilities != null) _capabilities.SupportsPerformanceModes = true;
                    if (Enum.IsDefined(typeof(BladePerformanceMode), (int)modeResp[11]))
                        _currentMode = (BladePerformanceMode)modeResp[11];
                }

                bool bhoEn;
                int bhoThr;
                if (ReadBatteryHealthOptimizer(out bhoEn, out bhoThr))
                {
                    if (_capabilities != null) _capabilities.SupportsBho = true;
                    _bhoEnabled = bhoEn;
                    _bhoThreshold = bhoThr;
                    _lastBhoStatus = bhoEn
                        ? string.Format("EC Readback: BHO Active — Charging Capped at {0}%", bhoThr)
                        : "EC Readback: BHO OFF — 100% Full Charge Unlocked";
                    Log(_lastBhoStatus, false);
                }

                byte[] logoResp = SendRazerCommandBroadcast(0x03, 0x80, new byte[] { 0x01, 0x04, 0x00 });
                if (logoResp != null && logoResp[1] == 0x02 && _capabilities != null)
                {
                    _capabilities.SupportsLidLogo = true;
                }

                byte[] brResp = SendRazerCommandBroadcast(0x0E, 0x84, new byte[] { 0x01, 0x00 });
                if (brResp != null && brResp[1] == 0x02)
                {
                    _kbdBrightnessPct = Math.Max(0, Math.Min(100, (int)Math.Round(brResp[10] * 100.0 / 255.0)));
                }

                byte[] gmResp = SendRazerCommandBroadcast(0x03, 0x80, new byte[] { 0x01, 0x02, 0x00 });
                if (gmResp != null && gmResp[1] == 0x02)
                {
                    _gamingModeEnabled = gmResp[11] != 0;
                }

                byte[] fnResp = SendRazerCommandBroadcast(0x02, 0x86, new byte[] { 0x00, 0x00 });
                if (fnResp != null && fnResp[1] == 0x02)
                {
                    // 0x01 = F1-F12 primary, 0x00 = Media keys primary
                    _fnMediaPrimary = fnResp[9] == 0x00;
                }
            }
            catch (Exception ex)
            {
                Log("Initial state query notice: " + ex.Message, false);
            }
        }

        public RazerHardwareStatus GetStatus(bool synapseRunning, int gpuTempC, double cpuLoadPct)
        {
            BladeLaptopCapabilities caps = Capabilities;
            RazerHardwareStatus st = new RazerHardwareStatus();
            st.Connected = _connected;
            st.IsTargetModel = caps.IsRazerLaptop;
            st.VendorId = RAZER_VID;
            st.ProductId = _connected ? _connectedPid : caps.UsbPid;
            st.DeviceName = caps.ModelDisplayName;
            st.ModelSku = string.Format("{0} ({1})", caps.ModelSku, caps.CoolingType);
            st.DevicePath = string.IsNullOrEmpty(_devicePath) ? "Not Attached" : _devicePath;
            st.StatusSummary = _connected
                ? string.Format("{0} (0x1532:0x{1:X4})", caps.ShortBadgeName, _connectedPid)
                : (_chromaSdk.IsConnected ? "Chroma SDK Active" : caps.ShortBadgeName + " (Preview)");
            st.PerformanceMode = _currentMode;
            st.CpuBoost = _cpuBoost;
            st.GpuBoost = _gpuBoost;
            st.BhoEnabled = _bhoEnabled;
            st.BhoThresholdPct = _bhoThreshold;
            st.KeyboardBrightnessPct = _kbdBrightnessPct;
            st.GamingModeEnabled = _gamingModeEnabled;
            st.FnMediaKeysPrimary = _fnMediaPrimary;
            st.SynapseRunning = synapseRunning;

            if (_connected)
            {
                int r1 = ReadFanRpm(1);
                int r2 = ReadFanRpm(2);
                if (r1 >= 0) _lastFan1Rpm = r1;
                if (r2 >= 0) _lastFan2Rpm = r2;
                if (caps.FanCount >= 3)
                {
                    int r3 = ReadFanRpm(3);
                    if (r3 >= 0) _lastFan3Rpm = r3;
                }
            }
            else if (_manualFanActive)
            {
                _lastFan1Rpm = _targetManualRpm;
                _lastFan2Rpm = Math.Max(caps.MinFanRpm, _targetManualRpm - 100);
                _lastFan3Rpm = Math.Max(caps.MinFanRpm, _targetManualRpm - 100);
            }
            else
            {
                double thermal = Math.Max(gpuTempC, 38.0 + cpuLoadPct * 0.45);
                double baseRpm = 2100.0 + Math.Max(0.0, thermal - 45.0) * 65.0;
                if (_currentMode == BladePerformanceMode.Silent) baseRpm *= 0.78;
                else if (_currentMode == BladePerformanceMode.Gaming) baseRpm *= 1.12;
                int rounded = ((int)Math.Round(baseRpm / 100.0)) * 100;
                _lastFan1Rpm = Math.Min(caps.MaxFanRpm, Math.Max(caps.MinFanRpm, rounded));
                _lastFan2Rpm = Math.Min(caps.MaxFanRpm, Math.Max(caps.MinFanRpm, _lastFan1Rpm - 100));
                _lastFan3Rpm = Math.Min(caps.MaxFanRpm, Math.Max(caps.MinFanRpm, _lastFan1Rpm - 100));
            }

            st.Fan1Rpm = _lastFan1Rpm;
            st.Fan2Rpm = _lastFan2Rpm;
            st.Fan3Rpm = caps.FanCount >= 3 ? _lastFan3Rpm : 0;
            st.FanCount = Math.Max(2, caps.FanCount);
            return st;
        }

        public bool SetPerformanceMode(BladePerformanceMode mode)
        {
            _currentMode = mode;
            if (!_connected) TryConnect();
            if (!_connected)
            {
                Log("Set Performance Mode -> " + mode + " (preview)", false);
                return true;
            }
            byte fanFlag = _manualFanActive ? (byte)0x01 : (byte)0x00;
            int fans = Math.Max(2, Capabilities.FanCount);
            bool ack = false;
            for (byte z = 1; z <= (byte)fans; z++)
            {
                byte[] resp = SendRazerCommand(0x0D, 0x02, new byte[] { 0x00, z, (byte)mode, fanFlag });
                if (resp != null && resp[1] == 0x02) ack = true;
            }
            Log(string.Format("Set Performance Mode -> {0} ({1}-Fan, HID {2})", mode, fans, ack ? "ACK" : "SENT"), !ack);
            return ack;
        }

        public bool SetBoostLevels(BoostLevel cpuBoost, BoostLevel gpuBoost)
        {
            _cpuBoost = cpuBoost;
            if (Capabilities.SupportsDiscreteGpu) _gpuBoost = gpuBoost;
            _currentMode = BladePerformanceMode.Custom;
            if (!_connected) TryConnect();
            if (!_connected)
            {
                Log(string.Format("Set Custom Boost -> CPU: {0}{1} (preview)", cpuBoost, Capabilities.SupportsDiscreteGpu ? (", GPU: " + gpuBoost) : ""), false);
                return true;
            }
            byte fanFlag = _manualFanActive ? (byte)0x01 : (byte)0x00;
            SendRazerCommand(0x0D, 0x02, new byte[] { 0x00, 0x01, (byte)BladePerformanceMode.Custom, fanFlag });
            byte[] r1 = SendRazerCommand(0x0D, 0x07, new byte[] { 0x00, 0x01, (byte)cpuBoost });
            byte[] r2 = Capabilities.SupportsDiscreteGpu
                ? SendRazerCommand(0x0D, 0x07, new byte[] { 0x00, 0x02, (byte)gpuBoost })
                : null;
            bool ack = (r1 != null && r1[1] == 0x02) || (r2 != null && r2[1] == 0x02);
            Log(string.Format("Set Custom Boost -> CPU: {0}{1} (HID {2})", cpuBoost, Capabilities.SupportsDiscreteGpu ? (", GPU: " + gpuBoost) : "", ack ? "ACK" : "FAIL"), !ack);
            return ack;
        }

        public bool SetAutoFans()
        {
            _manualFanActive = false;
            if (!_connected) TryConnect();
            if (!_connected)
            {
                Log("Set Fans -> Auto EC Curve (preview)", false);
                return true;
            }
            int fans = Math.Max(2, Capabilities.FanCount);
            for (byte z = 1; z <= (byte)fans; z++)
                SendRazerCommand(0x0D, 0x02, new byte[] { 0x00, z, (byte)_currentMode, 0x00 });
            Log(string.Format("Set Fans -> Automatic EC control ({0} fan zones)", fans), false);
            return true;
        }

        public bool SetManualFanRpm(int rpm)
        {
            int minRpm = Capabilities.MinFanRpm;
            int maxRpm = Capabilities.MaxFanRpm;
            rpm = Math.Max(minRpm, Math.Min(maxRpm, rpm));
            rpm = ((rpm + 50) / 100) * 100;
            _manualFanActive = true;
            _targetManualRpm = rpm;

            if (!_connected) TryConnect();
            if (!_connected)
            {
                _lastFan1Rpm = rpm;
                _lastFan2Rpm = Math.Max(minRpm, rpm - 100);
                _lastFan3Rpm = Math.Max(minRpm, rpm - 100);
                Log(string.Format("Set Manual Fan RPM -> {0} RPM (preview)", rpm), false);
                return true;
            }

            byte rpmByte = (byte)(rpm / 100);
            int fans = Math.Max(2, Capabilities.FanCount);
            bool ack = false;
            for (byte z = 1; z <= (byte)fans; z++)
                SendRazerCommand(0x0D, 0x02, new byte[] { 0x00, z, (byte)_currentMode, 0x01 });
            for (byte z = 1; z <= (byte)fans; z++)
            {
                byte[] r = SendRazerCommand(0x0D, 0x01, new byte[] { 0x00, z, rpmByte });
                if (r != null && r[1] == 0x02) ack = true;
            }
            Log(string.Format("Set Manual Fan RPM -> {0} RPM across {1} fans (0x{2:X2}) (HID {3})", rpm, fans, rpmByte, ack ? "ACK" : "FAIL"), !ack);
            return ack;
        }

        public int ReadFanRpm(byte fanZone)
        {
            if (!_connected) return -1;
            byte[] resp = SendRazerCommand(0x0D, 0x81, new byte[] { 0x00, fanZone, 0x00 });
            if (resp != null && resp[1] == 0x02)
                return resp[11] * 100;
            return -1;
        }

        public bool ReadBatteryHealthOptimizer(out bool enabled, out int thresholdPct)
        {
            enabled = _bhoEnabled;
            thresholdPct = _bhoThreshold;
            if (!_connected) return false;

            byte[][] probes = new byte[][] { new byte[2], new byte[1] };
            foreach (byte[] p in probes)
            {
                byte[] resp = SendRazerCommandBroadcast(0x07, 0x92, p);
                if (resp != null && resp[1] == 0x02)
                {
                    byte b0 = resp[9];
                    byte b1 = resp[10];
                    byte raw = b1 != 0 ? b1 : b0;
                    enabled = (raw & 0x80) != 0;
                    int thr = raw & 0x7F;
                    if (thr < 50 || thr > 80) thr = (_bhoThreshold >= 50 && _bhoThreshold <= 80) ? _bhoThreshold : 80;
                    thresholdPct = thr;
                    _bhoEnabled = enabled;
                    _bhoThreshold = thresholdPct;
                    return true;
                }
            }
            return false;
        }

        public bool SetBatteryHealthOptimizer(bool enabled, int thresholdPct)
        {
            if (!Capabilities.SupportsBho)
            {
                _lastBhoStatus = "Battery Health Optimizer is not supported on detected " + Capabilities.ModelDisplayName + " EC.";
                Log(_lastBhoStatus, false);
                return false;
            }
            if (thresholdPct >= 100)
            {
                enabled = false;
                thresholdPct = (_bhoThreshold >= 50 && _bhoThreshold <= 80) ? _bhoThreshold : 80;
            }
            else
            {
                if (thresholdPct < 50) thresholdPct = 50;
                if (thresholdPct > 80) thresholdPct = 80;
                thresholdPct = ((thresholdPct + 2) / 5) * 5;
            }

            _bhoEnabled = enabled;
            _bhoThreshold = thresholdPct;

            if (!_connected) TryConnect();
            if (!_connected)
            {
                _lastBhoStatus = enabled
                    ? string.Format("Preview Mode: BHO target {0}% (Run as Admin / Reconnect HID to write EC)", thresholdPct)
                    : "Preview Mode: 100% Full Charge target (Run as Admin / Reconnect HID to write EC)";
                Log(string.Format("Set Battery Health Optimizer -> {0} ({1}%) (preview)",
                    enabled ? "ON" : "OFF (100% Full Charge)", enabled ? thresholdPct : 100), false);
                return true;
            }

            byte valOff = (byte)(thresholdPct & 0x7F);
            byte valOn = (byte)(0x80 | valOff);
            byte[][] payloads = enabled
                ? new byte[][]
                {
                    new byte[] { 0x00, valOn },
                    new byte[] { valOn },
                    new byte[] { valOn, 0x00 }
                }
                : new byte[][]
                {
                    new byte[] { 0x00, valOff },
                    new byte[] { valOff },
                    new byte[] { 0x00, 0x00 },
                    new byte[] { 0x00 },
                    new byte[] { valOff, 0x00 },
                    new byte[] { 0x00, 100 },
                    new byte[] { 100 }
                };

            bool ack = false;
            byte ackByte = enabled ? valOn : valOff;
            foreach (byte[] payload in payloads)
            {
                byte[] resp = SendRazerCommandBroadcast(0x07, 0x12, payload);
                if (resp != null && resp[1] == 0x02)
                {
                    ack = true;
                    ackByte = payload[payload.Length - 1];
                    Thread.Sleep(25);
                    bool rbEn;
                    int rbThr;
                    if (ReadBatteryHealthOptimizer(out rbEn, out rbThr) && rbEn == enabled)
                    {
                        _lastBhoStatus = enabled
                            ? string.Format("EC Confirmed: BHO Capped at {0}% (HID 0x{1:X2} ACK + Verified)", rbThr, ackByte)
                            : string.Format("EC Confirmed: 100% Full Charge UNLOCKED (BHO OFF, HID 0x{0:X2} Verified)", ackByte);
                        Log(_lastBhoStatus, false);
                        return true;
                    }
                }
            }

            if (ack)
            {
                _lastBhoStatus = enabled
                    ? string.Format("EC ACKed: BHO Capped at {0}% (HID 0x{1:X2})", thresholdPct, ackByte)
                    : string.Format("EC ACKed: 100% Full Charge Unlocked (HID 0x{0:X2})", ackByte);
            }
            else
            {
                _lastBhoStatus = "EC Command Sent (No ACK — Close Razer Synapse & Run BladeControl as Administrator)";
            }
            Log(_lastBhoStatus, !ack);
            return ack;
        }

        public bool SetKeyboardBrightness(int percent)
        {
            percent = Math.Max(0, Math.Min(100, percent));
            _kbdBrightnessPct = percent;

            if (_rgbTransportPref == RgbTransportPreference.RazerChromaSdk ||
                (_rgbTransportPref == RgbTransportPreference.Auto && _chromaSdk.IsConnected))
            {
                if (_perKeyActive && _lastPerKeyMatrix != null)
                    _chromaSdk.ApplyCustomMatrix(_lastPerKeyMatrix, _kbdBrightnessPct);
                else
                    _chromaSdk.ApplyLighting(_lastChromaMode, _lastR, _lastG, _lastB, _kbdBrightnessPct);
            }

            if (!_connected) TryConnect();
            if (!_connected)
            {
                Log(string.Format("Set Keyboard Brightness -> {0}%", percent), false);
                return _chromaSdk.IsConnected;
            }

            byte val = (byte)((percent * 255) / 100);
            byte[] r1 = SendRazerCommandBroadcast(0x0E, 0x04, new byte[] { 0x01, val });
            bool ack = r1 != null && r1[1] == 0x02;
            if (!ack)
            {
                byte[] r2 = SendRazerCommandBroadcast(0x0F, 0x04, new byte[] { 0x01, 0x05, val });
                ack = r2 != null && r2[1] == 0x02;
            }
            if (!ack)
            {
                byte[] r3 = SendRazerCommandBroadcast(0x03, 0x03, new byte[] { 0x01, 0x05, val });
                ack = r3 != null && r3[1] == 0x02;
            }
            Log(string.Format("Set Keyboard Brightness -> {0}% (0x{1:X2}, HID {2})", percent, val, ack ? "ACK" : "SENT"), !ack);
            return ack || _chromaSdk.IsConnected;
        }

        public bool SetChromaEffect(ChromaEffectMode effect, byte r, byte g, byte b)
        {
            _perKeyActive = false;
            _lastChromaMode = effect;
            _lastR = r;
            _lastG = g;
            _lastB = b;

            bool trySdk = _rgbTransportPref == RgbTransportPreference.RazerChromaSdk
                || (_rgbTransportPref == RgbTransportPreference.Auto && (_chromaSdk.IsConnected || _chromaSdk.IsSdkServiceAvailable()));

            if (trySdk && _chromaSdk.ApplyLighting(effect, r, g, b, _kbdBrightnessPct))
            {
                if (_connected && _kbdBrightnessPct > 0)
                {
                    byte bv = (byte)((_kbdBrightnessPct * 255) / 100);
                    SendRazerCommandBroadcast(0x0E, 0x04, new byte[] { 0x01, bv });
                }
                _lastRgbStatus = string.Format("Active via Razer Chroma SDK ({0} #{1:X2}{2:X2}{3:X2})", effect, r, g, b);
                Log(_lastRgbStatus, false);
                return true;
            }

            if (_rgbTransportPref == RgbTransportPreference.RazerChromaSdk)
            {
                _lastRgbStatus = "Razer Chroma SDK service (localhost:54235) not running. Start Razer Synapse or switch to Direct USB HID.";
                Log(_lastRgbStatus, true);
                return false;
            }

            _chromaSdk.Disconnect();
            if (!_connected) TryConnect();
            if (!_connected)
            {
                _lastRgbStatus = "No Razer USB HID interface or Chroma SDK detected. Close Synapse or run BladeControl as Admin and click Reconnect.";
                Log(_lastRgbStatus, true);
                return false;
            }

            // Switch device to normal mode (0x00/0x04) and ensure visible brightness
            SendRazerCommandBroadcast(0x00, 0x04, new byte[] { 0x00, 0x00 });
            if (effect != ChromaEffectMode.Off)
            {
                int br = Math.Max(20, _kbdBrightnessPct);
                SendRazerCommandBroadcast(0x0E, 0x04, new byte[] { 0x01, (byte)((br * 255) / 100) });
            }

            byte[] stdResp = SendRazerCommandBroadcast(0x03, 0x0A, BuildStandardMatrixArgs(effect, r, g, b));
            bool stdAck = stdResp != null && stdResp[1] == 0x02;

            byte[] extResp = SendRazerCommandBroadcast(0x0F, 0x02, BuildExtendedMatrixArgs(0x01, effect, r, g, b));
            bool extAck = extResp != null && extResp[1] == 0x02;
            if (!extAck)
            {
                extResp = SendRazerCommandBroadcast(0x0F, 0x02, BuildExtendedMatrixArgs(0x00, effect, r, g, b));
                extAck = extResp != null && extResp[1] == 0x02;
            }

            string proto = stdAck ? "Blade Matrix 0x03/0x0A"
                : (extAck ? "Extended Matrix 0x0F/0x02" : "No ACK (Check if Synapse is locking HID)");
            _lastRgbStatus = string.Format("Direct USB HID [0x1532:0x{0:X4}] -> {1} ({2})", _connectedPid, effect, proto);
            Log(string.Format("Set Chroma Effect -> {0} RGB({1},{2},{3}) | {4}", effect, r, g, b, _lastRgbStatus), !(stdAck || extAck));
            return stdAck || extAck;
        }

        private static byte[] BuildStandardMatrixArgs(ChromaEffectMode effect, byte r, byte g, byte b)
        {
            switch (effect)
            {
                case ChromaEffectMode.Off: return new byte[] { 0x00 };
                case ChromaEffectMode.Static: return new byte[] { 0x06, r, g, b };
                case ChromaEffectMode.Breathing: return new byte[] { 0x03, 0x01, r, g, b };
                case ChromaEffectMode.Spectrum: return new byte[] { 0x04 };
                case ChromaEffectMode.WaveLeft: return new byte[] { 0x01, 0x02 };
                case ChromaEffectMode.WaveRight: return new byte[] { 0x01, 0x01 };
                case ChromaEffectMode.Reactive: return new byte[] { 0x02, 0x02, r, g, b };
                case ChromaEffectMode.Starlight: return new byte[] { 0x19, 0x01, 0x02, r, g, b };
                default: return new byte[] { 0x06, r, g, b };
            }
        }

        private static byte[] BuildExtendedMatrixArgs(byte varstore, ChromaEffectMode effect, byte r, byte g, byte b)
        {
            switch (effect)
            {
                case ChromaEffectMode.Off: return new byte[] { varstore, 0x05, 0x00, 0x00, 0x00, 0x00 };
                case ChromaEffectMode.Static: return new byte[] { varstore, 0x05, 0x01, 0x00, 0x00, 0x01, r, g, b };
                case ChromaEffectMode.Breathing: return new byte[] { varstore, 0x05, 0x02, 0x01, 0x00, 0x01, r, g, b };
                case ChromaEffectMode.Spectrum: return new byte[] { varstore, 0x05, 0x03, 0x00, 0x00, 0x00 };
                case ChromaEffectMode.WaveLeft: return new byte[] { varstore, 0x05, 0x04, 0x02, 0x28, 0x00 };
                case ChromaEffectMode.WaveRight: return new byte[] { varstore, 0x05, 0x04, 0x01, 0x28, 0x00 };
                case ChromaEffectMode.Reactive: return new byte[] { varstore, 0x05, 0x05, 0x00, 0x02, 0x01, r, g, b };
                case ChromaEffectMode.Starlight: return new byte[] { varstore, 0x05, 0x07, 0x00, 0x02, 0x01, r, g, b };
                default: return new byte[] { varstore, 0x05, 0x01, 0x00, 0x00, 0x01, r, g, b };
            }
        }

        public bool SetPerKeyMatrix(byte[, ,] rgb6x16)
        {
            if (rgb6x16 == null) return false;
            _perKeyActive = true;
            _lastPerKeyMatrix = (byte[, ,])rgb6x16.Clone();

            bool trySdk = _rgbTransportPref == RgbTransportPreference.RazerChromaSdk
                || (_rgbTransportPref == RgbTransportPreference.Auto && (_chromaSdk.IsConnected || _chromaSdk.IsSdkServiceAvailable()));

            if (trySdk && _chromaSdk.ApplyCustomMatrix(rgb6x16, _kbdBrightnessPct))
            {
                if (_connected && _kbdBrightnessPct > 0)
                {
                    SendRazerCommandBroadcast(0x0E, 0x04, new byte[] { 0x01, (byte)((_kbdBrightnessPct * 255) / 100) });
                }
                _lastRgbStatus = "Per-Key Studio Active via Razer Chroma SDK (6x16 Custom Matrix)";
                Log(_lastRgbStatus, false);
                return true;
            }

            _chromaSdk.Disconnect();
            if (!_connected) TryConnect();
            if (!_connected)
            {
                _lastRgbStatus = "Per-Key RGB Preview (Connect Razer HID / Elevate as Admin or start Chroma SDK)";
                return false;
            }

            SendRazerCommandBroadcast(0x00, 0x04, new byte[] { 0x00, 0x00 });
            int br = Math.Max(20, _kbdBrightnessPct);
            SendRazerCommandBroadcast(0x0E, 0x04, new byte[] { 0x01, (byte)((br * 255) / 100) });

            int extRowsOk = 0;
            for (int row = 0; row < 6; row++)
            {
                byte[] frame = new byte[53];
                frame[0] = 0x00;
                frame[1] = 0x05;
                frame[2] = (byte)row;
                frame[3] = 0x00;
                frame[4] = 15;
                for (int col = 0; col < 16; col++)
                {
                    frame[5 + col * 3 + 0] = rgb6x16[row, col, 0];
                    frame[5 + col * 3 + 1] = rgb6x16[row, col, 1];
                    frame[5 + col * 3 + 2] = rgb6x16[row, col, 2];
                }
                byte[] r = SendRazerCommandBroadcast(0x0F, 0x03, frame);
                if (r != null && r[1] == 0x02) extRowsOk++;
            }
            if (extRowsOk > 0)
            {
                SendRazerCommandBroadcast(0x0F, 0x02, new byte[] { 0x00, 0x05, 0x08, 0x00, 0x00 });
                _lastRgbStatus = string.Format("Per-Key HID [0x1532:0x{0:X4}] -> {1}/6 Rows (Extended 0x0F/0x03)", _connectedPid, extRowsOk);
                Log(_lastRgbStatus, false);
                return true;
            }

            int stdRowsOk = 0;
            for (int row = 0; row < 6; row++)
            {
                byte[] frame = new byte[52];
                frame[0] = 0xFF;
                frame[1] = (byte)row;
                frame[2] = 0x00;
                frame[3] = 15;
                for (int col = 0; col < 16; col++)
                {
                    frame[4 + col * 3 + 0] = rgb6x16[row, col, 0];
                    frame[4 + col * 3 + 1] = rgb6x16[row, col, 1];
                    frame[4 + col * 3 + 2] = rgb6x16[row, col, 2];
                }
                byte[] r = SendRazerCommandBroadcast(0x03, 0x0B, frame);
                if (r != null && r[1] == 0x02) stdRowsOk++;
            }
            SendRazerCommandBroadcast(0x03, 0x0A, new byte[] { 0x05, 0x00 });
            _lastRgbStatus = string.Format("Per-Key HID [0x1532:0x{0:X4}] -> {1}/6 Rows (Standard 0x03/0x0B)", _connectedPid, stdRowsOk);
            Log(_lastRgbStatus, stdRowsOk == 0);
            return stdRowsOk > 0;
        }

        public bool SetLogoLedMode(LogoLedMode mode)
        {
            if (!Capabilities.SupportsLidLogo)
            {
                Log("Lid Snake Logo LED not present on detected " + Capabilities.ModelDisplayName + ".", false);
                return false;
            }
            if (!_connected) TryConnect();
            if (!_connected)
            {
                Log("Set Lid Logo LED -> " + mode + " (preview)", false);
                return true;
            }
            byte state = mode == LogoLedMode.Off ? (byte)0x00 : (byte)0x01;
            byte stdEff = mode == LogoLedMode.Breathing ? (byte)0x02 : (byte)0x00;
            byte extEff = mode == LogoLedMode.Off ? (byte)0x00 : (mode == LogoLedMode.Breathing ? (byte)0x02 : (byte)0x01);

            // Standard 0x03 protocol (2016-2021 Blades)
            byte[] r1 = SendRazerCommandBroadcast(0x03, 0x00, new byte[] { 0x01, 0x04, state });
            byte[] r2 = SendRazerCommandBroadcast(0x03, 0x02, new byte[] { 0x01, 0x04, stdEff });

            // Extended Matrix 0x0F protocol (2022-2025+ Blade 14/15/16/18)
            byte[] r3 = SendRazerCommandBroadcast(0x0F, 0x02, new byte[] { 0x01, 0x04, extEff, 0x00, 0x00, 0x01, 0x00, 0xFF, 0x00 });
            byte[] r4 = SendRazerCommandBroadcast(0x0F, 0x04, new byte[] { 0x01, 0x04, (byte)(state == 1 ? 0xFF : 0x00) });

            bool ack = (r1 != null && r1[1] == 0x02) || (r2 != null && r2[1] == 0x02)
                || (r3 != null && r3[1] == 0x02) || (r4 != null && r4[1] == 0x02);
            Log(string.Format("Set Lid Logo LED -> {0} (HID 0x03+0x0F {1})", mode, ack ? "ACK" : "SENT"), !ack);
            return ack;
        }

        public bool SetGamingMode(bool enabled)
        {
            _gamingModeEnabled = enabled;
            if (!_connected) TryConnect();
            if (!_connected)
            {
                Log("Set Gaming Mode (Win-Key Lock) -> " + (enabled ? "ON" : "OFF") + " (preview)", false);
                return true;
            }
            byte state = enabled ? (byte)0x01 : (byte)0x00;
            // OpenRazer standard Gaming Mode EC command: class 0x03, cmd 0x00, varstore 0x01, GAME_LED 0x02
            byte[] r1 = SendRazerCommandBroadcast(0x03, 0x00, new byte[] { 0x01, 0x02, state });
            bool ack = r1 != null && r1[1] == 0x02;
            Log(string.Format("Set Gaming Mode (Win-Key Lock) -> {0} (HID 0x03/0x00 {1})", enabled ? "ON" : "OFF", ack ? "ACK" : "SENT"), !ack);
            return ack;
        }

        public bool SetFnRowMode(bool mediaKeysPrimary)
        {
            _fnMediaPrimary = mediaKeysPrimary;
            if (!_connected) TryConnect();
            if (!_connected)
            {
                Log("Set Fn-Row Primary -> " + (mediaKeysPrimary ? "Media Keys" : "F1-F12 Function Keys") + " (preview)", false);
                return true;
            }
            // OpenRazer Blade Fn-Row EC command: class 0x02, cmd 0x06 (0x01 = F1-F12 primary, 0x00 = Media keys primary)
            byte fnVal = mediaKeysPrimary ? (byte)0x00 : (byte)0x01;
            byte[] r1 = SendRazerCommandBroadcast(0x02, 0x06, new byte[] { fnVal, 0x00 });
            bool ack = r1 != null && r1[1] == 0x02;
            Log(string.Format("Set Fn-Row Primary -> {0} (HID 0x02/0x06 {1})", mediaKeysPrimary ? "Media Keys" : "F1-F12", ack ? "ACK" : "SENT"), !ack);
            return ack;
        }

        public void RunRgbFlashTest(Action<string> onStatus)
        {
            ChromaEffectMode prevMode = _lastChromaMode;
            byte pr = _lastR, pg = _lastG, pb = _lastB;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (onStatus != null) onStatus("RGB Flash Test: Red...");
                    SetChromaEffect(ChromaEffectMode.Static, 255, 0, 0);
                    Thread.Sleep(450);
                    if (onStatus != null) onStatus("RGB Flash Test: Green...");
                    SetChromaEffect(ChromaEffectMode.Static, 0, 255, 0);
                    Thread.Sleep(450);
                    if (onStatus != null) onStatus("RGB Flash Test: Blue...");
                    SetChromaEffect(ChromaEffectMode.Static, 0, 120, 255);
                    Thread.Sleep(450);
                    SetChromaEffect(prevMode, pr, pg, pb);
                    if (onStatus != null) onStatus("RGB Flash Test complete.");
                }
                catch { }
            });
        }

        private byte[] SendRazerCommand(byte commandClass, byte commandId, byte[] args)
        {
            return SendRazerCommandBroadcast(commandClass, commandId, args);
        }

        private byte[] SendRazerCommandBroadcast(byte commandClass, byte commandId, byte[] args)
        {
            lock (_hidLock)
            {
                if (!_connected || _endpoints.Count == 0) return null;
                byte[] tids = _activeTransactionId == 0x1F
                    ? new byte[] { 0x1F, 0x3F, 0x9F }
                    : (_activeTransactionId == 0x3F ? new byte[] { 0x3F, 0x1F, 0x9F } : new byte[] { 0x9F, 0x1F, 0x3F });
                byte[] fallback = null;

                if (_primaryEndpoint != null && _primaryEndpoint.Handle != null && !_primaryEndpoint.Handle.IsInvalid)
                {
                    foreach (byte tid in tids)
                    {
                        byte[] resp = SendRawOnHandle(_primaryEndpoint.Handle, tid, commandClass, commandId, args);
                        if (resp != null && resp[1] == 0x02) return resp;
                        if (fallback == null) fallback = resp;
                    }
                }

                foreach (HidEndpoint ep in _endpoints)
                {
                    if (ep == _primaryEndpoint || ep.Handle == null || ep.Handle.IsInvalid) continue;
                    foreach (byte tid in tids)
                    {
                        byte[] resp = SendRawOnHandle(ep.Handle, tid, commandClass, commandId, args);
                        if (resp != null && resp[1] == 0x02) return resp;
                        if (fallback == null) fallback = resp;
                    }
                }
                return fallback;
            }
        }

        private static byte[] SendRawOnHandle(SafeFileHandle handle, byte transactionId, byte commandClass, byte commandId, byte[] args)
        {
            if (handle == null || handle.IsInvalid) return null;
            byte[] buf = new byte[91];
            buf[0] = 0x00;
            buf[1] = 0x00;
            buf[2] = transactionId;
            buf[3] = 0x00;
            buf[4] = 0x00;
            buf[5] = 0x00;
            buf[6] = args != null ? (byte)Math.Min(args.Length, 80) : (byte)0;
            buf[7] = commandClass;
            buf[8] = commandId;
            if (args != null && args.Length > 0)
            {
                Array.Copy(args, 0, buf, 9, Math.Min(args.Length, 80));
            }
            byte crc = 0;
            for (int i = 3; i <= 88; i++) crc ^= buf[i];
            buf[89] = crc;
            buf[90] = 0x00;

            if (!HidD_SetFeature(handle, buf, buf.Length)) return null;
            Thread.Sleep(18);
            byte[] resp = new byte[91];
            resp[0] = 0x00;
            if (!HidD_GetFeature(handle, resp, resp.Length)) return null;
            return resp;
        }

        private void CloseAllHandlesInternal()
        {
            foreach (HidEndpoint ep in _endpoints)
            {
                if (ep.Handle != null && !ep.Handle.IsInvalid) ep.Handle.Dispose();
                ep.Handle = null;
            }
            _endpoints.Clear();
            _primaryEndpoint = null;
        }

        public void Dispose()
        {
            _chromaSdk.Dispose();
            lock (_hidLock)
            {
                CloseAllHandlesInternal();
                _connected = false;
            }
        }

        [DllImport("hid.dll", SetLastError = true)]
        private static extern void HidD_GetHidGuid(out Guid hidGuid);
        [DllImport("hid.dll", SetLastError = true)]
        private static extern bool HidD_GetAttributes(SafeFileHandle hidDeviceObject, ref HIDD_ATTRIBUTES attributes);
        [DllImport("hid.dll", SetLastError = true)]
        private static extern bool HidD_SetFeature(SafeFileHandle hidDeviceObject, byte[] lpReportBuffer, int reportBufferLength);
        [DllImport("hid.dll", SetLastError = true)]
        private static extern bool HidD_GetFeature(SafeFileHandle hidDeviceObject, byte[] lpReportBuffer, int reportBufferLength);
        [DllImport("hid.dll", SetLastError = true)]
        private static extern bool HidD_GetPreparsedData(SafeFileHandle hidDeviceObject, out IntPtr preparsedData);
        [DllImport("hid.dll", SetLastError = true)]
        private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);
        [DllImport("hid.dll", SetLastError = true)]
        private static extern int HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS capabilities);
        [DllImport("setupapi.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, string enumerator, IntPtr hwndParent, int flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, uint memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);
        [DllImport("setupapi.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData, uint deviceInterfaceDetailDataSize, out uint requiredSize, IntPtr deviceInfoData);
        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);
    }
}
