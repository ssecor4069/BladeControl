using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using BladeControl.Models;

namespace BladeControl.Hardware
{
    public class PowerPlanInfo
    {
        public string Guid { get; set; }
        public string Name { get; set; }
        public bool IsActive { get; set; }
        public override string ToString() { return IsActive ? (Name + " (Active)") : Name; }
    }

    public class PowerTweakService
    {
        private const string SUB_PROCESSOR = "54533251-82be-4824-96c1-47b60b740d00";
        private const string PROCTHROTTLEMIN = "893dee8e-2bef-41e0-89c6-b55d0929964c";
        private const string PROCTHROTTLEMAX = "bc5038f7-23e0-4960-96da-33abaf5935ec";
        private const string PERFBOOSTMODE = "be337238-0d82-4146-a960-4f3749d470c7";
        private const string SYSCOOLPOL = "94d3a615-a899-4ac5-ae2b-e4d8f634367f";
        private const string SUB_PCIEXPRESS = "501a4d13-42af-4429-9fd1-a8218c268e20";
        private const string ASPM = "ee12f906-d277-404b-b6da-e5fa1a576df5";

        private static readonly Guid GUID_SUB_PROCESSOR = new Guid(SUB_PROCESSOR);
        private static readonly Guid GUID_PROCTHROTTLEMIN = new Guid(PROCTHROTTLEMIN);
        private static readonly Guid GUID_PROCTHROTTLEMAX = new Guid(PROCTHROTTLEMAX);
        private static readonly Guid GUID_PERFBOOSTMODE = new Guid(PERFBOOSTMODE);
        private static readonly Guid GUID_SYSCOOLPOL = new Guid(SYSCOOLPOL);
        private static readonly Guid GUID_SUB_PCIEXPRESS = new Guid(SUB_PCIEXPRESS);
        private static readonly Guid GUID_ASPM = new Guid(ASPM);

        private readonly Action<string, string, bool> _logger;
        private static readonly Regex PowerPlanLineRx = new Regex(@"GUID:\s*([0-9a-fA-F-]+)\s+\((.+?)\)(\s*\*)?", RegexOptions.Compiled);
        private static readonly Regex AcSettingIndexRx = new Regex(@"Current AC Power Setting Index:\s*0x([0-9a-fA-F]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private string _cachedActivePlanName = "Balanced";
        private DateTime _lastPlanQueryUtc = DateTime.MinValue;

        public PowerTweakService(Action<string, string, bool> logger)
        {
            _logger = logger;
        }

        private void Log(string msg, bool warn)
        {
            if (_logger != null) _logger("POWER", msg, warn);
        }

        public List<PowerPlanInfo> GetPowerPlans()
        {
            List<PowerPlanInfo> list = new List<PowerPlanInfo>();
            string outText = RunPowerCfg("/list");
            if (string.IsNullOrEmpty(outText)) return list;

            foreach (string line in outText.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                Match m = PowerPlanLineRx.Match(line);
                if (m.Success)
                {
                    PowerPlanInfo p = new PowerPlanInfo();
                    p.Guid = m.Groups[1].Value.Trim();
                    p.Name = m.Groups[2].Value.Trim();
                    p.IsActive = m.Groups[3].Success && m.Groups[3].Value.Contains("*");
                    list.Add(p);
                }
            }
            return list;
        }

        public string GetActivePowerPlanName()
        {
            if ((DateTime.UtcNow - _lastPlanQueryUtc).TotalSeconds < 10.0 && !string.IsNullOrEmpty(_cachedActivePlanName))
                return _cachedActivePlanName;

            string nativeName = TryGetActivePowerPlanNameNative();
            if (!string.IsNullOrWhiteSpace(nativeName))
            {
                _cachedActivePlanName = nativeName;
                _lastPlanQueryUtc = DateTime.UtcNow;
                return _cachedActivePlanName;
            }

            foreach (PowerPlanInfo p in GetPowerPlans())
            {
                if (p.IsActive)
                {
                    _cachedActivePlanName = p.Name;
                    _lastPlanQueryUtc = DateTime.UtcNow;
                    return _cachedActivePlanName;
                }
            }
            _lastPlanQueryUtc = DateTime.UtcNow;
            return _cachedActivePlanName;
        }

        private static string TryGetActivePowerPlanNameNative()
        {
            IntPtr schemePtr = IntPtr.Zero;
            try
            {
                if (PowerGetActiveScheme(IntPtr.Zero, out schemePtr) != 0 || schemePtr == IntPtr.Zero)
                    return null;
                Guid activeGuid = (Guid)Marshal.PtrToStructure(schemePtr, typeof(Guid));
                uint bufSize = 0;
                uint rc = PowerReadFriendlyName(IntPtr.Zero, ref activeGuid, IntPtr.Zero, IntPtr.Zero, null, ref bufSize);
                if ((rc == 0 || rc == 234) && bufSize >= 2 && bufSize <= 2048)
                {
                    byte[] buf = new byte[bufSize];
                    if (PowerReadFriendlyName(IntPtr.Zero, ref activeGuid, IntPtr.Zero, IntPtr.Zero, buf, ref bufSize) == 0)
                    {
                        string name = Encoding.Unicode.GetString(buf, 0, (int)bufSize).TrimEnd('\0', ' ');
                        if (!string.IsNullOrWhiteSpace(name)) return name;
                    }
                }
            }
            catch { }
            finally
            {
                if (schemePtr != IntPtr.Zero) LocalFree(schemePtr);
            }
            return null;
        }

        public bool ActivatePowerPlan(string guid)
        {
            if (string.IsNullOrWhiteSpace(guid)) return false;
            Guid targetGuid;
            if (Guid.TryParse(guid.Trim(), out targetGuid) && PowerSetActiveScheme(IntPtr.Zero, ref targetGuid) == 0)
            {
                _lastPlanQueryUtc = DateTime.MinValue;
                Log("Activated Windows Power Plan (native): " + guid, false);
                return true;
            }
            RunPowerCfg("/setactive " + guid);
            _lastPlanQueryUtc = DateTime.MinValue;
            Log("Activated Windows Power Plan: " + guid, false);
            return true;
        }

        public bool ActivatePowerPlanByHint(string nameHint)
        {
            if (string.IsNullOrWhiteSpace(nameHint)) return false;
            foreach (PowerPlanInfo p in GetPowerPlans())
            {
                if (p.Name.IndexOf(nameHint, StringComparison.OrdinalIgnoreCase) >= 0)
                    return ActivatePowerPlan(p.Guid);
            }
            return false;
        }

        public bool UnlockUltimatePerformancePlan()
        {
            string outText = RunPowerCfg("/duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61") ?? "";
            bool ok = outText.IndexOf("GUID", StringComparison.OrdinalIgnoreCase) >= 0;
            Log(ok ? "Unlocked Ultimate Performance power scheme." : "Ultimate Performance scheme command sent.", !ok);
            return ok;
        }

        public TurboBoostMode ReadCurrentTurboBoostMode()
        {
            int val = ReadActiveSettingIndexNative(GUID_SUB_PROCESSOR, GUID_PERFBOOSTMODE, false, -1);
            if (val < 0)
                val = QueryCurrentAcSettingIndex(SUB_PROCESSOR, PERFBOOSTMODE, (int)TurboBoostMode.EfficientAggressive);
            if (Enum.IsDefined(typeof(TurboBoostMode), val)) return (TurboBoostMode)val;
            return TurboBoostMode.EfficientAggressive;
        }

        public void ReadCurrentProcessorStates(out int minPctAc, out int maxPctAc)
        {
            minPctAc = Clamp(ReadActiveSettingIndexNative(GUID_SUB_PROCESSOR, GUID_PROCTHROTTLEMIN, false, 5), 5, 100);
            maxPctAc = Clamp(ReadActiveSettingIndexNative(GUID_SUB_PROCESSOR, GUID_PROCTHROTTLEMAX, false, 100), 25, 100);
        }

        public void ReadCurrentProcessorStatesDc(out int minPctDc, out int maxPctDc)
        {
            minPctDc = Clamp(ReadActiveSettingIndexNative(GUID_SUB_PROCESSOR, GUID_PROCTHROTTLEMIN, true, 5), 5, 100);
            maxPctDc = Clamp(ReadActiveSettingIndexNative(GUID_SUB_PROCESSOR, GUID_PROCTHROTTLEMAX, true, 85), 25, 100);
        }

        public bool ReadCurrentCoolingPolicyAc()
        {
            return ReadActiveSettingIndexNative(GUID_SUB_PROCESSOR, GUID_SYSCOOLPOL, false, 1) != 0;
        }

        public bool ReadCurrentCoolingPolicyDc()
        {
            return ReadActiveSettingIndexNative(GUID_SUB_PROCESSOR, GUID_SYSCOOLPOL, true, 0) != 0;
        }

        public int ReadCurrentPcieAspmAc()
        {
            return Clamp(ReadActiveSettingIndexNative(GUID_SUB_PCIEXPRESS, GUID_ASPM, false, 0), 0, 2);
        }

        private static bool TryGetActiveSchemeGuid(out Guid activeGuid)
        {
            activeGuid = Guid.Empty;
            IntPtr schemePtr = IntPtr.Zero;
            try
            {
                if (PowerGetActiveScheme(IntPtr.Zero, out schemePtr) == 0 && schemePtr != IntPtr.Zero)
                {
                    activeGuid = (Guid)Marshal.PtrToStructure(schemePtr, typeof(Guid));
                    return activeGuid != Guid.Empty;
                }
            }
            catch { }
            finally
            {
                if (schemePtr != IntPtr.Zero) LocalFree(schemePtr);
            }
            return false;
        }

        private static int ReadActiveSettingIndexNative(Guid subGroup, Guid setting, bool readDc, int fallback)
        {
            Guid active;
            if (!TryGetActiveSchemeGuid(out active)) return fallback;
            try
            {
                uint val;
                uint rc = readDc
                    ? PowerReadDCValueIndex(IntPtr.Zero, ref active, ref subGroup, ref setting, out val)
                    : PowerReadACValueIndex(IntPtr.Zero, ref active, ref subGroup, ref setting, out val);
                if (rc == 0) return (int)val;
            }
            catch { }
            return fallback;
        }

        private static bool WriteActiveSettingNative(Guid subGroup, Guid setting, uint acValue, bool writeDc, uint dcValue)
        {
            Guid active;
            if (!TryGetActiveSchemeGuid(out active)) return false;
            try
            {
                uint r1 = PowerWriteACValueIndex(IntPtr.Zero, ref active, ref subGroup, ref setting, acValue);
                uint r2 = writeDc ? PowerWriteDCValueIndex(IntPtr.Zero, ref active, ref subGroup, ref setting, dcValue) : 0u;
                uint r3 = PowerSetActiveScheme(IntPtr.Zero, ref active);
                return r1 == 0 && r2 == 0 && r3 == 0;
            }
            catch { return false; }
        }

        private static int QueryCurrentAcSettingIndex(string subGroupGuid, string settingGuid, int fallback)
        {
            try
            {
                string outText = RunPowerCfg(string.Format("/q SCHEME_CURRENT {0} {1}", subGroupGuid, settingGuid));
                if (string.IsNullOrEmpty(outText)) return fallback;
                Match m = AcSettingIndexRx.Match(outText);
                if (m.Success) return Convert.ToInt32(m.Groups[1].Value, 16);
            }
            catch { }
            return fallback;
        }

        public void SetTurboBoostMode(TurboBoostMode mode, bool applyBothAcAndDc)
        {
            uint val = (uint)mode;
            if (WriteActiveSettingNative(GUID_SUB_PROCESSOR, GUID_PERFBOOSTMODE, val, applyBothAcAndDc, val))
            {
                Log("CPU Processor Boost Mode -> " + mode + " (native powrprof)", false);
                return;
            }
            RunPowerCfg(string.Format("/attributes {0} {1} -ATTRIB_HIDE", SUB_PROCESSOR, PERFBOOSTMODE));
            RunPowerCfg(string.Format("/setacvalueindex SCHEME_CURRENT {0} {1} {2}", SUB_PROCESSOR, PERFBOOSTMODE, val));
            if (applyBothAcAndDc)
                RunPowerCfg(string.Format("/setdcvalueindex SCHEME_CURRENT {0} {1} {2}", SUB_PROCESSOR, PERFBOOSTMODE, val));
            RunPowerCfg("/setactive SCHEME_CURRENT");
            Log("CPU Processor Boost Mode -> " + mode, false);
        }

        public void SetProcessorStates(int minPctAc, int maxPctAc, int minPctDc, int maxPctDc)
        {
            minPctAc = Clamp(minPctAc, 5, 100);
            maxPctAc = Clamp(maxPctAc, 20, 100);
            minPctDc = Clamp(minPctDc, 5, 100);
            maxPctDc = Clamp(maxPctDc, 20, 100);
            Guid active;
            if (TryGetActiveSchemeGuid(out active))
            {
                try
                {
                    Guid sub = GUID_SUB_PROCESSOR, minG = GUID_PROCTHROTTLEMIN, maxG = GUID_PROCTHROTTLEMAX;
                    uint r1 = PowerWriteACValueIndex(IntPtr.Zero, ref active, ref sub, ref minG, (uint)minPctAc);
                    uint r2 = PowerWriteACValueIndex(IntPtr.Zero, ref active, ref sub, ref maxG, (uint)maxPctAc);
                    uint r3 = PowerWriteDCValueIndex(IntPtr.Zero, ref active, ref sub, ref minG, (uint)minPctDc);
                    uint r4 = PowerWriteDCValueIndex(IntPtr.Zero, ref active, ref sub, ref maxG, (uint)maxPctDc);
                    uint r5 = PowerSetActiveScheme(IntPtr.Zero, ref active);
                    if (r1 == 0 && r2 == 0 && r3 == 0 && r4 == 0 && r5 == 0)
                    {
                        Log(string.Format("CPU States -> AC [{0}%-{1}%], Battery [{2}%-{3}%] (native powrprof)", minPctAc, maxPctAc, minPctDc, maxPctDc), false);
                        return;
                    }
                }
                catch { }
            }
            RunPowerCfg(string.Format("/setacvalueindex SCHEME_CURRENT {0} {1} {2}", SUB_PROCESSOR, PROCTHROTTLEMIN, minPctAc));
            RunPowerCfg(string.Format("/setacvalueindex SCHEME_CURRENT {0} {1} {2}", SUB_PROCESSOR, PROCTHROTTLEMAX, maxPctAc));
            RunPowerCfg(string.Format("/setdcvalueindex SCHEME_CURRENT {0} {1} {2}", SUB_PROCESSOR, PROCTHROTTLEMIN, minPctDc));
            RunPowerCfg(string.Format("/setdcvalueindex SCHEME_CURRENT {0} {1} {2}", SUB_PROCESSOR, PROCTHROTTLEMAX, maxPctDc));
            RunPowerCfg("/setactive SCHEME_CURRENT");
            Log(string.Format("CPU States -> AC [{0}%-{1}%], Battery [{2}%-{3}%]", minPctAc, maxPctAc, minPctDc, maxPctDc), false);
        }

        public void SetCoolingPolicy(bool activeCoolingOnAc, bool activeCoolingOnDc)
        {
            uint ac = activeCoolingOnAc ? 1u : 0u;
            uint dc = activeCoolingOnDc ? 1u : 0u;
            if (WriteActiveSettingNative(GUID_SUB_PROCESSOR, GUID_SYSCOOLPOL, ac, true, dc))
            {
                Log(string.Format("Cooling Policy -> AC: {0}, Battery: {1} (native powrprof)",
                    activeCoolingOnAc ? "Active" : "Passive", activeCoolingOnDc ? "Active" : "Passive"), false);
                return;
            }
            RunPowerCfg(string.Format("/setacvalueindex SCHEME_CURRENT {0} {1} {2}", SUB_PROCESSOR, SYSCOOLPOL, ac));
            RunPowerCfg(string.Format("/setdcvalueindex SCHEME_CURRENT {0} {1} {2}", SUB_PROCESSOR, SYSCOOLPOL, dc));
            RunPowerCfg("/setactive SCHEME_CURRENT");
            Log(string.Format("Cooling Policy -> AC: {0}, Battery: {1}",
                activeCoolingOnAc ? "Active" : "Passive", activeCoolingOnDc ? "Active" : "Passive"), false);
        }

        public void SetPcieLinkStatePowerManagement(int acLevel, int dcLevel)
        {
            acLevel = Clamp(acLevel, 0, 2);
            dcLevel = Clamp(dcLevel, 0, 2);
            if (WriteActiveSettingNative(GUID_SUB_PCIEXPRESS, GUID_ASPM, (uint)acLevel, true, (uint)dcLevel))
            {
                Log(string.Format("PCIe Link State Power Mgmt -> AC: {0}, Battery: {1} (native powrprof)", acLevel, dcLevel), false);
                return;
            }
            RunPowerCfg(string.Format("/setacvalueindex SCHEME_CURRENT {0} {1} {2}", SUB_PCIEXPRESS, ASPM, acLevel));
            RunPowerCfg(string.Format("/setdcvalueindex SCHEME_CURRENT {0} {1} {2}", SUB_PCIEXPRESS, ASPM, dcLevel));
            RunPowerCfg("/setactive SCHEME_CURRENT");
            Log(string.Format("PCIe Link State Power Mgmt -> AC: {0}, Battery: {1}", acLevel, dcLevel), false);
        }

        private static int Clamp(int v, int min, int max)
        {
            return v < min ? min : (v > max ? max : v);
        }

        private static string RunPowerCfg(string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("powercfg.exe", args);
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(3000);
                    return output;
                }
            }
            catch { return null; }
        }

        [DllImport("powrprof.dll")]
        private static extern uint PowerGetActiveScheme(IntPtr UserRootPowerKey, out IntPtr ActivePolicyGuid);

        [DllImport("powrprof.dll")]
        private static extern uint PowerSetActiveScheme(IntPtr UserRootPowerKey, ref Guid SchemeGuid);

        [DllImport("powrprof.dll")]
        private static extern uint PowerReadACValueIndex(IntPtr RootPowerKey, ref Guid SchemeGuid, ref Guid SubGroupOfPowerSettingsGuid, ref Guid PowerSettingGuid, out uint AcValueIndex);

        [DllImport("powrprof.dll")]
        private static extern uint PowerReadDCValueIndex(IntPtr RootPowerKey, ref Guid SchemeGuid, ref Guid SubGroupOfPowerSettingsGuid, ref Guid PowerSettingGuid, out uint DcValueIndex);

        [DllImport("powrprof.dll")]
        private static extern uint PowerWriteACValueIndex(IntPtr RootPowerKey, ref Guid SchemeGuid, ref Guid SubGroupOfPowerSettingsGuid, ref Guid PowerSettingGuid, uint AcValueIndex);

        [DllImport("powrprof.dll")]
        private static extern uint PowerWriteDCValueIndex(IntPtr RootPowerKey, ref Guid SchemeGuid, ref Guid SubGroupOfPowerSettingsGuid, ref Guid PowerSettingGuid, uint DcValueIndex);

        [DllImport("powrprof.dll")]
        private static extern uint PowerReadFriendlyName(IntPtr RootPowerKey, ref Guid SchemeGuid, IntPtr SubGroupOfPowerSettingsGuid, IntPtr PowerSettingGuid, byte[] Buffer, ref uint BufferSize);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);
    }
}
