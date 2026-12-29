using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using BladeControl.Models;

namespace BladeControl.Hardware
{
    public class SystemMonitorService : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public int BatteryLifeTime;
            public int BatteryFullLifeTime;
        }

        private readonly Action<string, string, bool> _logger;
        private PerformanceCounter _cpuCounter;
        private PerformanceCounter _freqPctCounter;
        private readonly List<PerformanceCounter> _thermalZoneCounters = new List<PerformanceCounter>();
        private string _cpuName = "Intel Core Processor";
        private string _cpuArch = "x64";
        private string _systemModel = "Razer Blade";
        private int _coreCount = Math.Max(2, Environment.ProcessorCount / 2);
        private int _threadCount = Environment.ProcessorCount;
        private double _baseMaxClockGHz = 2.8;
        private MemorySpecsInfo _memorySpecs;
        private bool _batteryWmiQueried;
        private double _designCapacityWh = 80.0;
        private double _fullChargedCapacityWh = 78.4;
        private double _smoothedDischargeWatts = 15.0;
        private bool _disposed;
        private DateTime _lhmSkipUntilUtc = DateTime.MinValue;
        private DateTime _ohmSkipUntilUtc = DateTime.MinValue;
        private DateTime _acpiSkipUntilUtc = DateTime.MinValue;
        private DateTime _cimSkipUntilUtc = DateTime.MinValue;
        private DateTime _lastBatteryRateQueryUtc = DateTime.MinValue;
        private double _cachedBattVoltageV;
        private double _cachedBattRemWh;
        private double _cachedBattRateW;

        public string SystemModel { get { return _systemModel; } }

        public SystemMonitorService(Action<string, string, bool> logger)
        {
            _logger = logger;
            InitializeStaticInfo();
            InitializeCounters();
        }

        private void InitializeStaticInfo()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    if (key != null)
                    {
                        object n = key.GetValue("ProcessorNameString");
                        if (n != null && !string.IsNullOrWhiteSpace(n.ToString())) _cpuName = n.ToString().Trim();
                        object mhz = key.GetValue("~MHz");
                        if (mhz != null)
                        {
                            double m = Convert.ToDouble(mhz);
                            if (m > 500) _baseMaxClockGHz = Math.Round(m / 1000.0, 2);
                        }
                        object id = key.GetValue("Identifier");
                        if (id != null) _cpuArch = id.ToString().Trim();
                    }
                }
            }
            catch { }

            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor"))
                using (ManagementObjectCollection results = s.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            if (mo["Name"] != null) _cpuName = mo["Name"].ToString().Trim();
                            if (mo["NumberOfCores"] != null) _coreCount = Convert.ToInt32(mo["NumberOfCores"]);
                            if (mo["NumberOfLogicalProcessors"] != null) _threadCount = Convert.ToInt32(mo["NumberOfLogicalProcessors"]);
                            if (mo["MaxClockSpeed"] != null) _baseMaxClockGHz = Math.Round(Convert.ToDouble(mo["MaxClockSpeed"]) / 1000.0, 2);
                        }
                        break;
                    }
                }
            }
            catch { }

            double totalGb = 16.0;
            try
            {
                MEMORYSTATUSEX ms = new MEMORYSTATUSEX();
                ms.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref ms)) totalGb = ms.ullTotalPhys / 1073741824.0;
            }
            catch { }
            _memorySpecs = SmbiosMemoryReader.ReadMemorySpecs(totalGb);

            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Manufacturer, Model FROM Win32_ComputerSystem"))
                using (ManagementObjectCollection results = s.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            string mfg = mo["Manufacturer"] != null ? mo["Manufacturer"].ToString().Trim() : "";
                            string mdl = mo["Model"] != null ? mo["Model"].ToString().Trim() : "";
                            if (!string.IsNullOrWhiteSpace(mdl))
                                _systemModel = string.IsNullOrWhiteSpace(mfg) ? mdl : (mfg + " " + mdl);
                        }
                        break;
                    }
                }
            }
            catch { }
        }

        private void InitializeCounters()
        {
            try
            {
                _cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
                _cpuCounter.NextValue();
            }
            catch { _cpuCounter = null; }

            try
            {
                _freqPctCounter = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total");
                _freqPctCounter.NextValue();
            }
            catch { _freqPctCounter = null; }

            try
            {
                PerformanceCounterCategory cat = new PerformanceCounterCategory("Thermal Zone Information");
                foreach (string inst in cat.GetInstanceNames())
                {
                    try
                    {
                        PerformanceCounter pc = new PerformanceCounter("Thermal Zone Information", "Temperature", inst);
                        pc.NextValue();
                        _thermalZoneCounters.Add(pc);
                    }
                    catch { }
                }
            }
            catch { }
        }

        public CpuTelemetry ReadCpuTelemetry()
        {
            CpuTelemetry c = new CpuTelemetry();
            c.Name = _cpuName;
            c.Architecture = _cpuArch;
            c.CoreCount = _coreCount;
            c.ThreadCount = _threadCount;
            c.MaxClockGHz = _baseMaxClockGHz;
            c.MemorySpecs = _memorySpecs;

            try { c.UsagePct = _cpuCounter != null ? Math.Round(_cpuCounter.NextValue(), 1) : 0.0; }
            catch { c.UsagePct = 0.0; }

            try
            {
                if (_freqPctCounter != null)
                {
                    double pct = _freqPctCounter.NextValue();
                    c.CurrentClockGHz = pct > 1 ? Math.Round(_baseMaxClockGHz * (pct / 100.0), 2) : _baseMaxClockGHz;
                }
                else c.CurrentClockGHz = _baseMaxClockGHz;
            }
            catch { c.CurrentClockGHz = _baseMaxClockGHz; }

            MEMORYSTATUSEX ms = new MEMORYSTATUSEX();
            ms.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            if (GlobalMemoryStatusEx(ref ms))
            {
                double total = ms.ullTotalPhys / 1073741824.0;
                double avail = ms.ullAvailPhys / 1073741824.0;
                double pfTot = ms.ullTotalPageFile / 1073741824.0;
                double pfAvail = ms.ullAvailPageFile / 1073741824.0;
                c.RamTotalGB = Math.Round(total, 1);
                c.RamAvailableGB = Math.Round(avail, 1);
                c.RamUsedGB = Math.Round(Math.Max(0, total - avail), 1);
                c.RamCommitLimitGB = Math.Round(pfTot, 1);
                c.RamCommittedGB = Math.Round(Math.Max(0, pfTot - pfAvail), 1);
                c.RamUsagePct = ms.dwMemoryLoad;
            }

            double temp;
            string src;
            if (TryReadCpuTemperature(out temp, out src))
            {
                c.TemperatureC = temp;
                c.TempAvailable = true;
                c.TempSource = src;
            }
            else
            {
                c.TempAvailable = false;
                c.TemperatureC = Math.Round(42.0 + c.UsagePct * 0.44, 1);
                c.TempSource = "Estimated (Run as Admin for ACPI)";
            }

            return c;
        }

        private bool TryReadCpuTemperature(out double maxTempC, out string source)
        {
            maxTempC = 0;
            source = "";
            DateTime now = DateTime.UtcNow;

            if (now >= _lhmSkipUntilUtc)
            {
                if (TryReadHardwareMonitorWmi(@"\\.\root\LibreHardwareMonitor", out maxTempC))
                {
                    source = "LibreHardwareMonitor DTS";
                    return true;
                }
                _lhmSkipUntilUtc = now.AddSeconds(60);
            }
            if (now >= _ohmSkipUntilUtc)
            {
                if (TryReadHardwareMonitorWmi(@"\\.\root\OpenHardwareMonitor", out maxTempC))
                {
                    source = "OpenHardwareMonitor DTS";
                    return true;
                }
                _ohmSkipUntilUtc = now.AddSeconds(60);
            }
            if (_thermalZoneCounters.Count > 0)
            {
                double best = 0;
                foreach (PerformanceCounter pc in _thermalZoneCounters)
                {
                    try
                    {
                        double k = pc.NextValue();
                        double c = k - 273.15;
                        if (c >= 20 && c <= 115 && c > best) best = c;
                    }
                    catch { }
                }
                if (best > 20)
                {
                    maxTempC = Math.Round(best, 1);
                    source = "Windows Thermal Zone";
                    return true;
                }
            }
            if (now >= _acpiSkipUntilUtc)
            {
                if (TryReadAcpiTemperature(out maxTempC))
                {
                    source = "ACPI Thermal Zone";
                    return true;
                }
                _acpiSkipUntilUtc = now.AddSeconds(60);
            }
            if (now >= _cimSkipUntilUtc)
            {
                try
                {
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(
                        "SELECT Temperature, HighPrecisionTemperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation"))
                    using (ManagementObjectCollection results = s.Get())
                    {
                        double best = 0;
                        foreach (ManagementObject mo in results)
                        {
                            using (mo)
                            {
                                double c = 0;
                                if (mo["HighPrecisionTemperature"] != null)
                                {
                                    double hp = Convert.ToDouble(mo["HighPrecisionTemperature"]);
                                    if (hp > 2000) c = (hp / 10.0) - 273.15;
                                }
                                if (c < 20 && mo["Temperature"] != null)
                                {
                                    double t = Convert.ToDouble(mo["Temperature"]);
                                    if (t > 200) c = t - 273.15;
                                }
                                if (c >= 20 && c <= 115 && c > best) best = c;
                            }
                        }
                        if (best > 20)
                        {
                            maxTempC = Math.Round(best, 1);
                            source = "CIM Thermal Zone";
                            return true;
                        }
                    }
                }
                catch { }
                _cimSkipUntilUtc = now.AddSeconds(60);
            }

            return false;
        }

        private static bool TryReadHardwareMonitorWmi(string scopePath, out double tempC)
        {
            tempC = 0;
            try
            {
                ManagementScope scope = new ManagementScope(scopePath);
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope,
                    new SelectQuery("SELECT Name, Value, SensorType FROM Sensor WHERE SensorType='Temperature'")))
                using (ManagementObjectCollection results = s.Get())
                {
                    double best = 0;
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            string name = mo["Name"] != null ? mo["Name"].ToString() : "";
                            if (name.IndexOf("CPU Package", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                name.IndexOf("Core Max", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                name.IndexOf("Core Average", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                double v = Convert.ToDouble(mo["Value"]);
                                if (v >= 20 && v <= 115 && v > best) best = v;
                            }
                        }
                    }
                    if (best > 20) { tempC = Math.Round(best, 1); return true; }
                }
            }
            catch { }
            return false;
        }

        private static bool TryReadAcpiTemperature(out double maxTempC)
        {
            maxTempC = 0;
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\WMI");
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new SelectQuery("MSAcpi_ThermalZoneTemperature")))
                using (ManagementObjectCollection results = s.Get())
                {
                    double best = 0;
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            if (mo["CurrentTemperature"] != null)
                            {
                                double c = (Convert.ToDouble(mo["CurrentTemperature"]) / 10.0) - 273.15;
                                if (c >= 15 && c <= 115 && c > best) best = c;
                            }
                        }
                    }
                    if (best > 0) { maxTempC = Math.Round(best, 1); return true; }
                }
            }
            catch { }
            return false;
        }

        public void RefreshBatteryCapacities()
        {
            _batteryWmiQueried = false;
            QueryBatteryStaticCapacities();
            _batteryWmiQueried = true;
        }

        public BatteryTelemetry ReadBatteryTelemetry()
        {
            BatteryTelemetry b = new BatteryTelemetry();
            SYSTEM_POWER_STATUS sps;
            if (GetSystemPowerStatus(out sps))
            {
                bool explicitlyNoBattery = (sps.BatteryFlag == 128);
                bool unknownStatus = (sps.BatteryFlag == 255);
                b.Present = !explicitlyNoBattery && (unknownStatus ? HasWmiBatteryInstalled() : true);
                b.IsPluggedIn = sps.ACLineStatus == 1;
                b.ChargePct = sps.BatteryLifePercent <= 100 ? sps.BatteryLifePercent : (b.Present ? 100 : 100);
                b.EstimatedMinutesRemaining = sps.BatteryLifeTime >= 0 ? sps.BatteryLifeTime / 60 : -1;

                if (!b.Present) b.ChargeStatusText = "AC Direct (No Battery)";
                else if ((sps.BatteryFlag & 8) != 0 && !unknownStatus) b.ChargeStatusText = "Charging";
                else if (b.IsPluggedIn) b.ChargeStatusText = b.ChargePct >= 99 ? "Full / AC Power" : "Plugged In (BHO Hold)";
                else b.ChargeStatusText = "Discharging";
            }
            else
            {
                b.Present = HasWmiBatteryInstalled();
                b.IsPluggedIn = true;
                b.ChargePct = 100;
                b.ChargeStatusText = b.Present ? "Full / AC Power" : "AC Direct (No Battery)";
            }

            if (b.Present)
            {
                if (!_batteryWmiQueried)
                {
                    QueryBatteryStaticCapacities();
                    _batteryWmiQueried = true;
                }
                b.DesignCapacityWh = _designCapacityWh;
                b.FullChargedCapacityWh = _fullChargedCapacityWh;
                b.HealthPct = _designCapacityWh > 0
                    ? Math.Min(100.0, Math.Round((_fullChargedCapacityWh / _designCapacityWh) * 100.0, 1))
                    : 100.0;
                b.RemainingCapacityWh = Math.Round(_fullChargedCapacityWh * (b.ChargePct / 100.0), 2);
                QueryLiveBatteryRate(b);
                ComputeBatteryLifeEstimate(b);
            }
            else
            {
                b.DesignCapacityWh = 80.0;
                b.FullChargedCapacityWh = 80.0;
                b.RemainingCapacityWh = 80.0;
                b.HealthPct = 100.0;
                b.VoltageV = 15.4;
                b.RateWatts = 0.0;
                b.EstimatedLifeDisplay = "AC Direct";
                b.EstimatedLifeDetail = "No battery installed";
            }
            return b;
        }

        private bool? _cachedWmiBatteryPresent;

        private bool HasWmiBatteryInstalled()
        {
            if (_cachedWmiBatteryPresent.HasValue) return _cachedWmiBatteryPresent.Value;
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT BatteryStatus FROM Win32_Battery"))
                using (ManagementObjectCollection results = s.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            _cachedWmiBatteryPresent = true;
                            return true;
                        }
                    }
                }
            }
            catch { }
            _cachedWmiBatteryPresent = false;
            return false;
        }

        private void QueryBatteryStaticCapacities()
        {
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\WMI");
                using (ManagementObjectSearcher s1 = new ManagementObjectSearcher(scope, new SelectQuery("BatteryStaticData")))
                using (ManagementObjectCollection r1 = s1.Get())
                {
                    foreach (ManagementObject mo in r1)
                    {
                        using (mo)
                        {
                            if (mo["DesignedCapacity"] != null)
                            {
                                double wh = Convert.ToDouble(mo["DesignedCapacity"]) / 1000.0;
                                if (wh > 10 && wh < 250) _designCapacityWh = Math.Round(wh, 2);
                            }
                        }
                        break;
                    }
                }
                using (ManagementObjectSearcher s2 = new ManagementObjectSearcher(scope, new SelectQuery("BatteryFullChargedCapacity")))
                using (ManagementObjectCollection r2 = s2.Get())
                {
                    foreach (ManagementObject mo in r2)
                    {
                        using (mo)
                        {
                            if (mo["FullChargedCapacity"] != null)
                            {
                                double wh = Convert.ToDouble(mo["FullChargedCapacity"]) / 1000.0;
                                if (wh > 5 && wh < 250) _fullChargedCapacityWh = Math.Round(wh, 2);
                            }
                        }
                        break;
                    }
                }
            }
            catch { }
        }

        private void QueryLiveBatteryRate(BatteryTelemetry b)
        {
            DateTime now = DateTime.UtcNow;
            if ((now - _lastBatteryRateQueryUtc).TotalSeconds < 3.0 && _lastBatteryRateQueryUtc != DateTime.MinValue)
            {
                if (_cachedBattVoltageV > 0) b.VoltageV = _cachedBattVoltageV;
                if (_cachedBattRemWh > 0) b.RemainingCapacityWh = _cachedBattRemWh;
                b.RateWatts = _cachedBattRateW;
                return;
            }
            _lastBatteryRateQueryUtc = now;
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\WMI");
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new SelectQuery("BatteryStatus")))
                using (ManagementObjectCollection results = s.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            if (mo["Voltage"] != null)
                            {
                                b.VoltageV = Math.Round(Convert.ToDouble(mo["Voltage"]) / 1000.0, 2);
                                _cachedBattVoltageV = b.VoltageV;
                            }
                            if (mo["RemainingCapacity"] != null)
                            {
                                double rem = Convert.ToDouble(mo["RemainingCapacity"]) / 1000.0;
                                if (rem > 0 && rem < 250)
                                {
                                    b.RemainingCapacityWh = Math.Round(rem, 2);
                                    _cachedBattRemWh = b.RemainingCapacityWh;
                                }
                            }
                            double chargeRate = mo["ChargeRate"] != null ? Convert.ToDouble(mo["ChargeRate"]) : 0;
                            double disRate = mo["DischargeRate"] != null ? Convert.ToDouble(mo["DischargeRate"]) : 0;
                            if (chargeRate > 0 && chargeRate < 300000) b.RateWatts = Math.Round(chargeRate / 1000.0, 1);
                            else if (disRate > 0 && disRate < 300000) b.RateWatts = -Math.Round(disRate / 1000.0, 1);
                            _cachedBattRateW = b.RateWatts;
                        }
                        break;
                    }
                }
            }
            catch { }
        }

        private void ComputeBatteryLifeEstimate(BatteryTelemetry b)
        {
            if (b.IsPluggedIn)
            {
                if (b.RateWatts > 1.0 && b.ChargePct < 99)
                {
                    double remToFull = Math.Max(0.0, b.FullChargedCapacityWh - b.RemainingCapacityWh);
                    int mins = (int)Math.Round((remToFull / b.RateWatts) * 60.0);
                    b.EstimatedLifeDisplay = string.Format("{0}h {1:D2}m to full", mins / 60, mins % 60);
                    b.EstimatedLifeDetail = string.Format("Charging at +{0:F1} W", b.RateWatts);
                }
                else
                {
                    b.EstimatedLifeDisplay = b.ChargePct >= 99 ? "Fully Charged" : "AC Hold";
                    b.EstimatedLifeDetail = b.ChargeStatusText;
                }
                return;
            }

            if (b.RateWatts < -1.0)
            {
                double absW = Math.Abs(b.RateWatts);
                if (absW >= 2.0 && absW <= 180.0)
                    _smoothedDischargeWatts = _smoothedDischargeWatts * 0.7 + absW * 0.3;
            }

            int estMin = b.EstimatedMinutesRemaining;
            if (estMin <= 0 && _smoothedDischargeWatts > 1.0)
                estMin = (int)Math.Round((b.RemainingCapacityWh / _smoothedDischargeWatts) * 60.0);

            if (estMin > 0)
            {
                b.EstimatedMinutesRemaining = estMin;
                b.EstimatedLifeDisplay = string.Format("{0}h {1:D2}m left", estMin / 60, estMin % 60);
                b.EstimatedLifeDetail = string.Format("Drawing ~{0:F1} W ({1:F1} Wh left)", _smoothedDischargeWatts, b.RemainingCapacityWh);
            }
            else
            {
                b.EstimatedLifeDisplay = "Calculating...";
                b.EstimatedLifeDetail = "Sampling discharge rate";
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_cpuCounter != null) { _cpuCounter.Dispose(); _cpuCounter = null; }
            if (_freqPctCounter != null) { _freqPctCounter.Dispose(); _freqPctCounter = null; }
            foreach (PerformanceCounter pc in _thermalZoneCounters) pc.Dispose();
            _thermalZoneCounters.Clear();
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);
    }
}
