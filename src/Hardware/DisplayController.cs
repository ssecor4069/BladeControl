using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using BladeControl.Models;

namespace BladeControl.Hardware
{
    public class DisplayController
    {
        private const int ENUM_CURRENT_SETTINGS = -1;
        private const int DM_PELSWIDTH = 0x80000;
        private const int DM_PELSHEIGHT = 0x100000;
        private const int DM_DISPLAYFREQUENCY = 0x400000;
        private const int CDS_UPDATEREGISTRY = 0x1;
        private const int CDS_TEST = 0x2;
        private const int DISP_CHANGE_SUCCESSFUL = 0;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;
            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;
            public int dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;
            public int dmICMMethod;
            public int dmICMIntent;
            public int dmMediaType;
            public int dmDitherType;
            public int dmReserved1;
            public int dmReserved2;
            public int dmPanningWidth;
            public int dmPanningHeight;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GAMMA_RAMP
        {
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ushort[] Red;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ushort[] Green;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ushort[] Blue;
        }

        private readonly Action<string, string, bool> _logger;
        private DisplayPanelInfo _panelInfo;
        private DisplayColorProfile _activeColorProfile;
        private bool _supportsInternalBrightness;
        private int _cachedBrightnessPct = 75;
        private DateTime _lastBrightnessQueryUtc = DateTime.MinValue;
        private List<DisplayModeInfo> _dualModePresets;

        public DisplayPanelInfo PanelInfo
        {
            get
            {
                if (_panelInfo == null) _panelInfo = DetectPanelCapabilities();
                return _panelInfo;
            }
        }
        public DisplayColorProfile ActiveColorProfile { get { return _activeColorProfile; } }
        public bool SupportsInternalBrightness { get { return _supportsInternalBrightness; } }
        public bool SupportsDualModePanel { get { return _dualModePresets != null && _dualModePresets.Count >= 2; } }
        public List<DisplayModeInfo> DualModePresets { get { return _dualModePresets ?? new List<DisplayModeInfo>(); } }

        public DisplayController(Action<string, string, bool> logger)
        {
            _logger = logger;
            _panelInfo = DetectPanelCapabilities();
            _activeColorProfile = _panelInfo.RecommendedProfile;
            _supportsInternalBrightness = ProbeInternalBrightnessSupport();
            _dualModePresets = DetectDualModePresets();
        }

        private void Log(string msg, bool warn)
        {
            if (_logger != null) _logger("DISPLAY", msg, warn);
        }

        public DisplayModeInfo GetCurrentDisplayMode()
        {
            DEVMODE dm = new DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            if (EnumDisplaySettingsEx(null, ENUM_CURRENT_SETTINGS, ref dm, 0))
            {
                DisplayModeInfo m = new DisplayModeInfo();
                m.Width = dm.dmPelsWidth;
                m.Height = dm.dmPelsHeight;
                m.RefreshRateHz = dm.dmDisplayFrequency;
                m.BitsPerPixel = dm.dmBitsPerPel;
                return m;
            }
            DisplayModeInfo fallback = new DisplayModeInfo();
            fallback.Width = 2560;
            fallback.Height = 1440;
            fallback.RefreshRateHz = 240;
            fallback.BitsPerPixel = 32;
            return fallback;
        }

        public List<int> GetSupportedRefreshRatesForCurrentResolution()
        {
            DisplayModeInfo cur = GetCurrentDisplayMode();
            HashSet<int> rates = new HashSet<int>();
            DEVMODE dm = new DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            int i = 0;
            while (EnumDisplaySettingsEx(null, i++, ref dm, 0))
            {
                if (dm.dmPelsWidth == cur.Width && dm.dmPelsHeight == cur.Height &&
                    dm.dmBitsPerPel == cur.BitsPerPixel && dm.dmDisplayFrequency >= 48)
                {
                    rates.Add(dm.dmDisplayFrequency);
                }
            }
            List<int> list = new List<int>(rates);
            list.Sort();
            if (list.Count == 0)
            {
                list.Add(60);
                list.Add(240);
            }
            return list;
        }

        public List<DisplayModeInfo> GetAllSupportedModes()
        {
            List<DisplayModeInfo> list = new List<DisplayModeInfo>();
            HashSet<string> seen = new HashSet<string>();
            DEVMODE dm = new DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            int i = 0;
            while (EnumDisplaySettingsEx(null, i++, ref dm, 0))
            {
                if (dm.dmBitsPerPel != 32 || dm.dmPelsWidth < 1280 || dm.dmDisplayFrequency < 59) continue;
                string key = dm.dmPelsWidth + "x" + dm.dmPelsHeight + "@" + dm.dmDisplayFrequency;
                if (seen.Add(key))
                {
                    DisplayModeInfo m = new DisplayModeInfo();
                    m.Width = dm.dmPelsWidth;
                    m.Height = dm.dmPelsHeight;
                    m.RefreshRateHz = dm.dmDisplayFrequency;
                    m.BitsPerPixel = dm.dmBitsPerPel;
                    list.Add(m);
                }
            }
            list.Sort(delegate(DisplayModeInfo a, DisplayModeInfo b)
            {
                int cmp = b.Width.CompareTo(a.Width);
                return cmp != 0 ? cmp : b.RefreshRateHz.CompareTo(a.RefreshRateHz);
            });
            return list;
        }

        public bool SetRefreshRate(int targetHz)
        {
            DEVMODE dm = new DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            if (!EnumDisplaySettingsEx(null, ENUM_CURRENT_SETTINGS, ref dm, 0))
            {
                Log("Unable to read current display mode.", true);
                return false;
            }
            if (dm.dmDisplayFrequency == targetHz) return true;

            List<int> supported = GetSupportedRefreshRatesForCurrentResolution();
            if (!supported.Contains(targetHz))
            {
                int best = supported[0];
                int bestDiff = Math.Abs(best - targetHz);
                foreach (int r in supported)
                {
                    int d = Math.Abs(r - targetHz);
                    if (d < bestDiff) { best = r; bestDiff = d; }
                }
                if (bestDiff > 2)
                {
                    Log(string.Format("Requested {0} Hz is not listed by current panel; active rate remains {1} Hz.", targetHz, dm.dmDisplayFrequency), true);
                    return false;
                }
                targetHz = best;
            }

            dm.dmDisplayFrequency = targetHz;
            dm.dmFields = DM_DISPLAYFREQUENCY;
            int testRc = ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
            if (testRc != DISP_CHANGE_SUCCESSFUL)
            {
                Log(string.Format("Display driver rejected {0} Hz mode (code {1}).", targetHz, testRc), true);
                return false;
            }
            int rc = ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
            bool ok = rc == DISP_CHANGE_SUCCESSFUL;
            Log(string.Format("Display refresh rate -> {0} Hz ({1})", targetHz, ok ? "Applied" : ("Error " + rc)), !ok);
            return ok;
        }

        public bool SetDisplayMode(int width, int height, int refreshHz)
        {
            DEVMODE dm = new DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            if (!EnumDisplaySettingsEx(null, ENUM_CURRENT_SETTINGS, ref dm, 0))
            {
                Log("Unable to read current display mode.", true);
                return false;
            }
            if (dm.dmPelsWidth == width && dm.dmPelsHeight == height && dm.dmDisplayFrequency == refreshHz) return true;

            dm.dmPelsWidth = width;
            dm.dmPelsHeight = height;
            dm.dmDisplayFrequency = refreshHz;
            dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY;
            int testRc = ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
            if (testRc != DISP_CHANGE_SUCCESSFUL)
            {
                Log(string.Format("Display driver rejected {0}x{1} @ {2} Hz (code {3}).", width, height, refreshHz, testRc), true);
                return false;
            }
            int rc = ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
            bool ok = rc == DISP_CHANGE_SUCCESSFUL;
            Log(string.Format("Display mode -> {0}x{1} @ {2} Hz ({3})", width, height, refreshHz, ok ? "Applied" : ("Error " + rc)), !ok);
            return ok;
        }

        private List<DisplayModeInfo> DetectDualModePresets()
        {
            // Detects Dual-Mode Mini-LED / Dual-Resolution Razer panels (e.g. Blade 16 UHD+ 3840x2400@120Hz <-> FHD+ 1920x1200@240Hz)
            List<DisplayModeInfo> result = new List<DisplayModeInfo>();
            try
            {
                List<DisplayModeInfo> all = GetAllSupportedModes();
                if (all.Count < 2) return result;

                DisplayModeInfo highestRes = all[0];
                DisplayModeInfo highestHz = all[0];
                foreach (DisplayModeInfo m in all)
                {
                    if (m.Width > highestRes.Width || (m.Width == highestRes.Width && m.RefreshRateHz > highestRes.RefreshRateHz))
                        highestRes = m;
                    if (m.RefreshRateHz > highestHz.RefreshRateHz || (m.RefreshRateHz == highestHz.RefreshRateHz && m.Width > highestHz.Width))
                        highestHz = m;
                }

                // True dual-mode: higher refresh rate unlocks at an exact lower native resolution (e.g., 2x Hz at half resolution)
                if (highestRes.Width > highestHz.Width && highestHz.RefreshRateHz >= highestRes.RefreshRateHz + 60)
                {
                    result.Add(highestRes);
                    result.Add(highestHz);
                }
            }
            catch { }
            return result;
        }

        private bool ProbeInternalBrightnessSupport()
        {
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\WMI");
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new SelectQuery("WmiMonitorBrightness")))
                using (ManagementObjectCollection results = s.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            if (mo["CurrentBrightness"] != null)
                            {
                                _cachedBrightnessPct = Convert.ToInt32(mo["CurrentBrightness"]);
                                _lastBrightnessQueryUtc = DateTime.UtcNow;
                                return true;
                            }
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        public int GetScreenBrightness()
        {
            if (!_supportsInternalBrightness) return _cachedBrightnessPct;
            if ((DateTime.UtcNow - _lastBrightnessQueryUtc).TotalSeconds < 4.0) return _cachedBrightnessPct;
            _lastBrightnessQueryUtc = DateTime.UtcNow;
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\WMI");
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new SelectQuery("WmiMonitorBrightness")))
                using (ManagementObjectCollection results = s.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            if (mo["CurrentBrightness"] != null)
                            {
                                _cachedBrightnessPct = Convert.ToInt32(mo["CurrentBrightness"]);
                                return _cachedBrightnessPct;
                            }
                        }
                    }
                }
            }
            catch { }
            return _cachedBrightnessPct;
        }

        public bool SetScreenBrightness(int percent)
        {
            if (!_supportsInternalBrightness) return false;
            percent = Math.Max(0, Math.Min(100, percent));
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\WMI");
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new SelectQuery("WmiMonitorBrightnessMethods")))
                using (ManagementObjectCollection results = s.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            mo.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)percent });
                            _cachedBrightnessPct = percent;
                            _lastBrightnessQueryUtc = DateTime.UtcNow;
                            Log(string.Format("Internal panel brightness -> {0}%", percent), false);
                            return true;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log("Panel brightness unavailable on external monitor: " + ex.Message, false);
            }
            return false;
        }

        public DisplayPanelInfo DetectPanelCapabilities()
        {
            DisplayPanelInfo info = new DisplayPanelInfo();
            info.PanelType = DisplayPanelType.IpsLcd;
            info.IsOled = false;
            info.MonitorId = "Generic";
            info.PanelModel = "Internal Panel";
            info.Manufacturer = "OEM";
            info.DiagonalInches = 15.6;
            info.ColorBitDepth = 8;
            info.DetectionReason = "Default IPS fallback";
            info.RecommendedProfile = DisplayColorProfile.IpsNativeReference;

            try
            {
                using (RegistryKey disp = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\DISPLAY"))
                {
                    if (disp == null) return info;
                    foreach (string monId in disp.GetSubKeyNames())
                    {
                        using (RegistryKey monKey = disp.OpenSubKey(monId))
                        {
                            if (monKey == null) continue;
                            foreach (string inst in monKey.GetSubKeyNames())
                            {
                                using (RegistryKey dp = monKey.OpenSubKey(inst + @"\Device Parameters"))
                                {
                                    if (dp == null) continue;
                                    byte[] edid = dp.GetValue("EDID") as byte[];
                                    if (edid == null || edid.Length < 128) continue;

                                    info.MonitorId = monId;
                                    info.Manufacturer = MapEdidManufacturer(monId);
                                    double wCm = edid[21];
                                    double hCm = edid[22];
                                    if (wCm > 0 && hCm > 0)
                                        info.DiagonalInches = Math.Round(Math.Sqrt(wCm * wCm + hCm * hCm) / 2.54, 1);

                                    if ((edid[20] & 0x80) != 0)
                                    {
                                        int bpcCode = (edid[20] >> 4) & 0x07;
                                        if (bpcCode == 1) info.ColorBitDepth = 6;
                                        else if (bpcCode == 2) info.ColorBitDepth = 8;
                                        else if (bpcCode == 3) info.ColorBitDepth = 10;
                                        else if (bpcCode == 4) info.ColorBitDepth = 12;
                                    }

                                    string model = "";
                                    int[] offsets = new int[] { 54, 72, 90, 108 };
                                    foreach (int off in offsets)
                                    {
                                        if (off + 18 <= edid.Length && edid[off] == 0 && edid[off + 1] == 0 && edid[off + 2] == 0 &&
                                            (edid[off + 3] == 0xFC || edid[off + 3] == 0xFE))
                                        {
                                            string txt = Encoding.ASCII.GetString(edid, off + 5, 13).Trim('\0', '\r', '\n', ' ');
                                            if (!string.IsNullOrWhiteSpace(txt) && string.IsNullOrWhiteSpace(model))
                                                model = txt;
                                        }
                                    }
                                    if (!string.IsNullOrWhiteSpace(model)) info.PanelModel = model;

                                    string combined = (monId + " " + model).ToUpperInvariant();
                                    bool isOled = combined.IndexOf("OLED", StringComparison.OrdinalIgnoreCase) >= 0
                                        || combined.IndexOf("AMOLED", StringComparison.OrdinalIgnoreCase) >= 0
                                        || combined.IndexOf("ATNA", StringComparison.OrdinalIgnoreCase) >= 0
                                        || monId.StartsWith("SDC41", StringComparison.OrdinalIgnoreCase)
                                        || monId.StartsWith("SDC42", StringComparison.OrdinalIgnoreCase)
                                        || monId.StartsWith("SDC43", StringComparison.OrdinalIgnoreCase)
                                        || combined.IndexOf("AMS", StringComparison.OrdinalIgnoreCase) >= 0
                                        || combined.IndexOf("AMB", StringComparison.OrdinalIgnoreCase) >= 0;

                                    bool isMiniLed = combined.IndexOf("B160QAN02", StringComparison.OrdinalIgnoreCase) >= 0
                                        || combined.IndexOf("B160ZAN", StringComparison.OrdinalIgnoreCase) >= 0
                                        || combined.IndexOf("AUO809A", StringComparison.OrdinalIgnoreCase) >= 0
                                        || combined.IndexOf("AUO819", StringComparison.OrdinalIgnoreCase) >= 0
                                        || combined.IndexOf("NE160QDM", StringComparison.OrdinalIgnoreCase) >= 0
                                        || combined.IndexOf("NE180QDM", StringComparison.OrdinalIgnoreCase) >= 0
                                        || combined.IndexOf("MINILED", StringComparison.OrdinalIgnoreCase) >= 0;

                                    if (isOled)
                                    {
                                        info.PanelType = DisplayPanelType.Oled;
                                        info.IsOled = true;
                                        info.RecommendedProfile = DisplayColorProfile.OledTrueBlackReference;
                                        info.DetectionReason = "EDID OLED Panel Detected (" + monId + " / " + info.PanelModel + ")";
                                    }
                                    else if (isMiniLed)
                                    {
                                        info.PanelType = DisplayPanelType.MiniLedIps;
                                        info.IsOled = false;
                                        info.RecommendedProfile = DisplayColorProfile.IpsDciP3Vivid;
                                        info.DetectionReason = "EDID Mini-LED IPS Panel Detected (" + monId + " / " + info.PanelModel + ")";
                                    }
                                    else
                                    {
                                        info.PanelType = DisplayPanelType.IpsLcd;
                                        info.IsOled = false;
                                        info.RecommendedProfile = DisplayColorProfile.IpsNativeReference;
                                        info.DetectionReason = "EDID IPS LCD Panel Detected (" + monId + " / " + info.PanelModel + ")";
                                    }
                                    Log("Auto-detected Display Panel: " + info.SummaryLine, false);
                                    return info;
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return info;
        }

        private static string MapEdidManufacturer(string monId)
        {
            if (string.IsNullOrEmpty(monId) || monId.Length < 3) return "OEM";
            string code = monId.Substring(0, 3).ToUpperInvariant();
            switch (code)
            {
                case "SHP": return "Sharp IGZO";
                case "SDC": return "Samsung Display";
                case "BOE": return "BOE";
                case "LGD": return "LG Display";
                case "AUO": return "AU Optronics";
                case "CSO": return "CSOT";
                case "CMN": return "Innolux";
                case "NCP": return "Sharp";
                default: return code;
            }
        }

        public bool ApplyColorProfile(DisplayColorProfile profile)
        {
            _activeColorProfile = profile;
            double gamma = 1.0, rGain = 1.0, gGain = 1.0, bGain = 1.0, shadowLift = 0.0, sCurve = 0.0;

            switch (profile)
            {
                case DisplayColorProfile.IpsNativeReference:
                    gamma = 1.0; rGain = 1.0; gGain = 1.0; bGain = 1.0; break;
                case DisplayColorProfile.IpsSrgbAccurate:
                    gamma = 1.02; rGain = 1.0; gGain = 0.985; bGain = 0.965; break;
                case DisplayColorProfile.IpsDciP3Vivid:
                    gamma = 0.98; rGain = 1.0; gGain = 0.99; bGain = 1.0; sCurve = 0.055; break;
                case DisplayColorProfile.IpsAdobeRgbCreator:
                    gamma = 1.01; rGain = 0.995; gGain = 0.995; bGain = 0.98; shadowLift = 0.006; break;
                case DisplayColorProfile.IpsWarmEyeCare:
                    gamma = 1.02; rGain = 1.0; gGain = 0.93; bGain = 0.80; break;
                case DisplayColorProfile.OledTrueBlackReference:
                    gamma = 1.01; rGain = 1.0; gGain = 0.99; bGain = 0.975; shadowLift = 0.016; break;
                case DisplayColorProfile.OledSrgbClamped:
                    gamma = 1.03; rGain = 0.955; gGain = 0.98; bGain = 0.965; shadowLift = 0.010; break;
                case DisplayColorProfile.OledDciP3Cinema:
                    gamma = 1.04; rGain = 1.0; gGain = 0.985; bGain = 0.98; sCurve = 0.045; shadowLift = 0.008; break;
                case DisplayColorProfile.OledHdrVividPunch:
                    gamma = 0.94; rGain = 1.0; gGain = 1.0; bGain = 0.99; shadowLift = 0.018; sCurve = 0.040; break;
                case DisplayColorProfile.OledBurnInSafeWarm:
                    gamma = 1.02; rGain = 0.91; gGain = 0.88; bGain = 0.78; break;
            }

            GAMMA_RAMP ramp = new GAMMA_RAMP();
            ramp.Red = new ushort[256];
            ramp.Green = new ushort[256];
            ramp.Blue = new ushort[256];

            for (int i = 0; i < 256; i++)
            {
                double x = i / 255.0;
                double v = Math.Pow(x, gamma);
                if (shadowLift > 0 && x > 0 && x < 0.18)
                {
                    v += shadowLift * Math.Sin((x / 0.18) * Math.PI);
                }
                if (sCurve > 0)
                {
                    v += sCurve * 0.25 * Math.Sin((x - 0.5) * Math.PI * 2.0);
                }
                ramp.Red[i] = ToRampUShort(v * rGain);
                ramp.Green[i] = ToRampUShort(v * gGain);
                ramp.Blue[i] = ToRampUShort(v * bGain);
            }

            bool applied = false;
            int monitorsApplied = 0;
            try
            {
                DISPLAY_DEVICE dd = new DISPLAY_DEVICE();
                dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
                uint idx = 0;
                while (EnumDisplayDevices(null, idx++, ref dd, 0))
                {
                    if ((dd.StateFlags & DISPLAY_DEVICE_ATTACHED_TO_DESKTOP) != 0 && !string.IsNullOrWhiteSpace(dd.DeviceName))
                    {
                        IntPtr monDc = CreateDC("DISPLAY", dd.DeviceName, null, IntPtr.Zero);
                        if (monDc != IntPtr.Zero)
                        {
                            try
                            {
                                if (SetDeviceGammaRamp(monDc, ref ramp))
                                {
                                    applied = true;
                                    monitorsApplied++;
                                }
                            }
                            finally { DeleteDC(monDc); }
                        }
                    }
                    dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
                }
            }
            catch { }

            if (!applied)
            {
                IntPtr hdc = GetDC(IntPtr.Zero);
                if (hdc != IntPtr.Zero)
                {
                    try { applied = SetDeviceGammaRamp(hdc, ref ramp); }
                    finally { ReleaseDC(IntPtr.Zero, hdc); }
                }
            }
            Log(string.Format("Display Color Profile -> {0} ({1})",
                FormatColorProfileLabel(profile),
                applied ? (monitorsApplied > 0 ? string.Format("Applied to {0} Hardware Display LUT(s)", monitorsApplied) : "Applied to Hardware LUT") : "Preview / Driver Restricted"), !applied);
            return applied;
        }

        private static ushort ToRampUShort(double val)
        {
            if (val < 0.0) val = 0.0;
            if (val > 1.0) val = 1.0;
            return (ushort)Math.Round(val * 65535.0);
        }

        public static DisplayColorProfile[] GetProfilesForPanel(bool isOled)
        {
            if (isOled)
            {
                return new DisplayColorProfile[]
                {
                    DisplayColorProfile.OledTrueBlackReference,
                    DisplayColorProfile.OledSrgbClamped,
                    DisplayColorProfile.OledDciP3Cinema,
                    DisplayColorProfile.OledHdrVividPunch,
                    DisplayColorProfile.OledBurnInSafeWarm
                };
            }
            return new DisplayColorProfile[]
            {
                DisplayColorProfile.IpsNativeReference,
                DisplayColorProfile.IpsSrgbAccurate,
                DisplayColorProfile.IpsDciP3Vivid,
                DisplayColorProfile.IpsAdobeRgbCreator,
                DisplayColorProfile.IpsWarmEyeCare
            };
        }

        public static string FormatColorProfileLabel(DisplayColorProfile p)
        {
            switch (p)
            {
                case DisplayColorProfile.IpsNativeReference: return "IPS Native Reference";
                case DisplayColorProfile.IpsSrgbAccurate: return "IPS sRGB Accurate";
                case DisplayColorProfile.IpsDciP3Vivid: return "IPS DCI-P3 Vivid";
                case DisplayColorProfile.IpsAdobeRgbCreator: return "IPS AdobeRGB Creator";
                case DisplayColorProfile.IpsWarmEyeCare: return "IPS Warm Eye-Care";
                case DisplayColorProfile.OledTrueBlackReference: return "OLED True Black Ref";
                case DisplayColorProfile.OledSrgbClamped: return "OLED sRGB Natural";
                case DisplayColorProfile.OledDciP3Cinema: return "OLED DCI-P3 Cinema";
                case DisplayColorProfile.OledHdrVividPunch: return "OLED HDR Vivid";
                case DisplayColorProfile.OledBurnInSafeWarm: return "OLED Burn-In Safe";
                default: return p.ToString();
            }
        }

        public static string GetColorProfileDescription(DisplayColorProfile p)
        {
            switch (p)
            {
                case DisplayColorProfile.IpsNativeReference: return "Factory linear 1.00 unity gamma ramp (6500K D65).";
                case DisplayColorProfile.IpsSrgbAccurate: return "Calibrated D65 sRGB accuracy for web, photo editing, and balanced IPS whites.";
                case DisplayColorProfile.IpsDciP3Vivid: return "Enhanced micro-contrast curve for vibrant IPS gaming & cinema visuals.";
                case DisplayColorProfile.IpsAdobeRgbCreator: return "Neutral creator calibration with subtle shadow lift for print & grading.";
                case DisplayColorProfile.IpsWarmEyeCare: return "Warm 5000K low-blue-light ramp for comfortable night viewing.";
                case DisplayColorProfile.OledTrueBlackReference: return "Preserves true 0.000-nit OLED blacks while eliminating near-black shadow crush.";
                case DisplayColorProfile.OledSrgbClamped: return "Tames wide-gamut OLED oversaturation for accurate skin tones and sRGB work.";
                case DisplayColorProfile.OledDciP3Cinema: return "Rich filmic contrast and deep shadow tracking for OLED movies.";
                case DisplayColorProfile.OledHdrVividPunch: return "Lifted dark-scene visibility for competitive OLED gaming with pure black floor.";
                case DisplayColorProfile.OledBurnInSafeWarm: return "Reduces blue OLED subpixel drive & caps peak white gain to extend panel lifespan.";
                default: return "";
            }
        }

        private const int DISPLAY_DEVICE_ATTACHED_TO_DESKTOP = 0x1;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll", CharSet = CharSet.Auto)] private static extern IntPtr CreateDC(string lpszDriver, string lpszDevice, string lpszOutput, IntPtr lpInitData);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern bool SetDeviceGammaRamp(IntPtr hDC, ref GAMMA_RAMP lpRamp);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern bool EnumDisplaySettingsEx(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode, int dwFlags);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern int ChangeDisplaySettingsEx(string lpszDeviceName, ref DEVMODE lpDevMode, IntPtr hwnd, int dwflags, IntPtr lParam);
    }
}
