using System;
using System.Collections.Generic;
using System.Management;
using Microsoft.Win32;

namespace BladeControl.Hardware
{
    public class BladeLaptopCapabilities
    {
        public bool IsRazerLaptop { get; set; }
        public string ModelDisplayName { get; set; }
        public string ShortBadgeName { get; set; }
        public string ModelSku { get; set; }
        public string BiosVersion { get; set; }
        public string DetectionSource { get; set; }
        public ushort UsbPid { get; set; }
        public string ChassisClass { get; set; }
        public string CoolingType { get; set; }
        public int FanCount { get; set; }
        public int MinFanRpm { get; set; }
        public int MaxFanRpm { get; set; }
        public bool SupportsBho { get; set; }
        public bool SupportsCustomBoost { get; set; }
        public bool SupportsCustomFanRpm { get; set; }
        public bool SupportsPerformanceModes { get; set; }
        public bool SupportsPerKeyRgb { get; set; }
        public bool SupportsLidLogo { get; set; }
        public bool SupportsDiscreteGpu { get; set; }
        public byte PreferredTransactionId { get; set; }
    }

    public static class BladeHardwareDetector
    {
        public class BladeModelSpec
        {
            public ushort Pid;
            public string Name;
            public string ShortName;
            public string SkuPrefix;
            public string Chassis;
            public string Cooling;
            public int FanCount;
            public int MinRpm;
            public int MaxRpm;
            public bool Bho;
            public bool PerKeyRgb;
            public bool LidLogo;
            public bool DiscreteGpu;
            public byte Tid;
        }

        private static readonly List<BladeModelSpec> Catalog = new List<BladeModelSpec>();

        static BladeHardwareDetector()
        {
            // Razer Book 13 (iGPU-only ultrabook, Per-Key RGB, no lit lid snake logo)
            Add(0x026A, "Razer Book 13", "RAZER BOOK 13", "RZ09-0357", "13-inch Ultrabook", "Vapor Chamber", 2, 2000, 5000, true, true, false, false, 0x1F);

            // Razer Blade Stealth 13 Series (2016-2020)
            Add(0x0259, "Razer Blade Stealth 13 (Late 2020)", "BLADE STEALTH 13", "RZ09-0327", "13-inch Ultrabook", "Heatpipe Dual-Fan", 2, 2000, 5000, true, false, true, true, 0x1F);
            Add(0x0252, "Razer Blade Stealth 13 (Early 2020)", "BLADE STEALTH 13", "RZ09-0310", "13-inch Ultrabook", "Heatpipe Dual-Fan", 2, 2000, 5000, true, false, true, true, 0x1F);
            Add(0x024A, "Razer Blade Stealth 13 (Late 2019)", "BLADE STEALTH 13", "RZ09-0310", "13-inch Ultrabook", "Heatpipe Dual-Fan", 2, 2000, 5000, false, false, true, true, 0x1F);
            Add(0x0239, "Razer Blade Stealth 13 (2019)", "BLADE STEALTH 13", "RZ09-0281", "13-inch Ultrabook", "Heatpipe Dual-Fan", 2, 2000, 5000, false, false, true, false, 0x1F);
            Add(0x0232, "Razer Blade Stealth 13 (Late 2017/2018)", "BLADE STEALTH 13", "RZ09-0239", "13-inch Ultrabook", "Heatpipe Dual-Fan", 2, 2000, 4800, false, true, true, false, 0x1F);
            Add(0x022D, "Razer Blade Stealth 13 (Mid 2017)", "BLADE STEALTH 13", "RZ09-0196", "13-inch Ultrabook", "Heatpipe Dual-Fan", 2, 2000, 4800, false, true, true, false, 0x1F);
            Add(0x0205, "Razer Blade Stealth (Late 2016)", "BLADE STEALTH", "RZ09-0196", "13-inch Ultrabook", "Heatpipe Dual-Fan", 2, 2000, 4800, false, true, true, false, 0x1F);
            Add(0x011D, "Razer Blade Stealth (Early 2016)", "BLADE STEALTH", "RZ09-0168", "13-inch Ultrabook", "Heatpipe Dual-Fan", 2, 2000, 4800, false, true, true, false, 0x1F);

            // Razer Blade 14 Series (2016-2025+)
            Add(0x02C6, "Razer Blade 14 (2025)", "BLADE 14 (2025)", "RZ09-0530", "14-inch Compact", "Vapor Chamber", 2, 2000, 5500, true, true, true, true, 0x1F);
            Add(0x02B8, "Razer Blade 14 (2024)", "BLADE 14 (2024)", "RZ09-0508", "14-inch Compact", "Vapor Chamber", 2, 2000, 5500, true, true, true, true, 0x1F);
            Add(0x029D, "Razer Blade 14 (2023)", "BLADE 14 (2023)", "RZ09-0482", "14-inch Compact", "Vapor Chamber", 2, 2000, 5500, true, true, true, true, 0x1F);
            Add(0x028C, "Razer Blade 14 (2022)", "BLADE 14 (2022)", "RZ09-0427", "14-inch Compact", "Vapor Chamber", 2, 2000, 5500, true, true, true, true, 0x1F);
            Add(0x0270, "Razer Blade 14 (2021)", "BLADE 14 (2021)", "RZ09-0370", "14-inch Compact", "Vapor Chamber", 2, 2000, 5500, true, true, true, true, 0x1F);
            Add(0x0220, "Razer Blade 14 (2017)", "BLADE 14 (2017)", "RZ09-0195", "14-inch Compact", "Heatpipe Dual-Fan", 2, 2000, 5200, false, true, true, true, 0x1F);
            Add(0x020F, "Razer Blade 14 (2016)", "BLADE 14 (2016)", "RZ09-0165", "14-inch Compact", "Heatpipe Dual-Fan", 2, 2000, 5200, false, true, true, true, 0x1F);

            // Razer Blade 15 Series (2018-2023: Advanced = Per-Key RGB + Vapor Chamber; Base = Single-Zone RGB + Heatpipe)
            Add(0x029E, "Razer Blade 15 (2023)", "BLADE 15 (2023)", "RZ09-0485", "15-inch", "Vapor Chamber", 2, 2000, 5300, true, true, true, true, 0x1F);
            Add(0x028A, "Razer Blade 15 Advanced (2022)", "BLADE 15 (2022)", "RZ09-0421", "15-inch", "Vapor Chamber", 2, 2000, 5300, true, true, true, true, 0x1F);
            Add(0x026D, "Razer Blade 15 Advanced (2021)", "BLADE 15 (2021)", "RZ09-0409", "15-inch", "Vapor Chamber", 2, 2000, 5300, true, true, true, true, 0x1F);
            Add(0x026F, "Razer Blade 15 Advanced (Early 2021)", "BLADE 15 (2021)", "RZ09-0367", "15-inch", "Vapor Chamber", 2, 2000, 5300, true, true, true, true, 0x1F);
            Add(0x0276, "Razer Blade 15 Base (2021)", "BLADE 15 BASE", "RZ09-0369", "15-inch", "Heatpipe Dual-Fan", 2, 2000, 5000, true, false, true, true, 0x1F);
            Add(0x025D, "Razer Blade 15 Studio Edition (2020)", "BLADE 15 STUDIO", "RZ09-0330", "15-inch", "Vapor Chamber", 2, 2000, 5300, true, true, false, true, 0x1F);
            Add(0x0253, "Razer Blade 15 Advanced (2020)", "BLADE 15 (2020)", "RZ09-0330", "15-inch", "Vapor Chamber", 2, 2000, 5300, true, true, true, true, 0x1F);
            Add(0x0255, "Razer Blade 15 Base (2020)", "BLADE 15 BASE", "RZ09-0328", "15-inch", "Heatpipe Dual-Fan", 2, 2000, 5000, true, false, true, true, 0x1F);
            Add(0x023A, "Razer Blade 15 Advanced (2019)", "BLADE 15 (2019)", "RZ09-0301", "15-inch", "Vapor Chamber", 2, 2000, 5300, false, true, true, true, 0x1F);
            Add(0x0246, "Razer Blade 15 Base (2019)", "BLADE 15 BASE", "RZ09-0300", "15-inch", "Heatpipe Dual-Fan", 2, 2000, 5000, false, false, true, true, 0x1F);
            Add(0x0233, "Razer Blade 15 Advanced (2018)", "BLADE 15 (2018)", "RZ09-0238", "15-inch", "Vapor Chamber", 2, 2000, 5300, false, true, true, true, 0x1F);
            Add(0x0240, "Razer Blade 15 Base (2018)", "BLADE 15 BASE", "RZ09-0270", "15-inch", "Heatpipe Dual-Fan", 2, 2000, 5000, false, false, true, true, 0x1F);

            // Razer Blade 16 Series (2023-2025+)
            Add(0x02C0, "Razer Blade 16 (2025)", "BLADE 16 (2025)", "RZ09-0528", "16-inch", "Vapor Chamber", 2, 2000, 5300, true, true, true, true, 0x1F);
            Add(0x02B0, "Razer Blade 16 (2024)", "BLADE 16 (2024)", "RZ09-0510", "16-inch", "Vapor Chamber", 2, 2000, 5300, true, true, true, true, 0x1F);
            Add(0x029F, "Razer Blade 16 (2023)", "BLADE 16 (2023)", "RZ09-0483", "16-inch", "Vapor Chamber", 2, 2000, 5300, true, true, true, true, 0x1F);

            // Razer Blade 17 / Pro 17 Series (2016-2022)
            Add(0x028B, "Razer Blade 17 (2022)", "BLADE 17 (2022)", "RZ09-0423", "17-inch", "Vapor Chamber", 2, 2000, 5300, true, true, true, true, 0x1F);
            Add(0x0279, "Razer Blade 17 (Mid 2021)", "BLADE 17 (2021)", "RZ09-0406", "17-inch", "Vapor Chamber", 2, 2000, 5300, true, true, true, true, 0x1F);
            Add(0x026E, "Razer Blade Pro 17 (Early 2021)", "BLADE 17 (2021)", "RZ09-0368", "17-inch", "Vapor Chamber", 2, 2000, 5300, true, true, true, true, 0x1F);
            Add(0x0256, "Razer Blade Pro 17 (2020)", "BLADE 17 (2020)", "RZ09-0329", "17-inch", "Vapor Chamber", 2, 2000, 5300, true, true, true, true, 0x1F);
            Add(0x024C, "Razer Blade Pro 17 (2019)", "BLADE 17 (2019)", "RZ09-0287", "17-inch", "Vapor Chamber", 2, 2000, 5300, false, true, true, true, 0x1F);
            Add(0x0225, "Razer Blade Pro 17 (2017)", "BLADE PRO 17", "RZ09-0220", "17-inch", "Vapor Chamber", 2, 2000, 5200, false, true, true, true, 0x1F);
            Add(0x0210, "Razer Blade Pro 17 (2016)", "BLADE PRO 17", "RZ09-0166", "17-inch", "Vapor Chamber", 2, 2000, 5200, false, true, true, true, 0x1F);

            // Razer Blade 18 Series (2023-2025+: Tri-Fan Vapor Chamber)
            Add(0x02C1, "Razer Blade 18 (2025)", "BLADE 18 (2025)", "RZ09-0529", "18-inch Flagship", "Tri-Fan Vapor Chamber", 3, 2000, 5200, true, true, true, true, 0x1F);
            Add(0x02B1, "Razer Blade 18 (2024)", "BLADE 18 (2024)", "RZ09-0509", "18-inch Flagship", "Tri-Fan Vapor Chamber", 3, 2000, 5200, true, true, true, true, 0x1F);
            Add(0x02A0, "Razer Blade 18 (2023)", "BLADE 18 (2023)", "RZ09-0484", "18-inch Flagship", "Tri-Fan Vapor Chamber", 3, 2000, 5200, true, true, true, true, 0x1F);
        }

        private static void Add(ushort pid, string name, string shortName, string sku, string chassis, string cooling,
            int fanCount, int minRpm, int maxRpm, bool bho, bool perKeyRgb, bool lidLogo, bool discreteGpu, byte tid)
        {
            BladeModelSpec s = new BladeModelSpec();
            s.Pid = pid;
            s.Name = name;
            s.ShortName = shortName;
            s.SkuPrefix = sku;
            s.Chassis = chassis;
            s.Cooling = cooling;
            s.FanCount = fanCount;
            s.MinRpm = minRpm;
            s.MaxRpm = maxRpm;
            s.Bho = bho;
            s.PerKeyRgb = perKeyRgb;
            s.LidLogo = lidLogo;
            s.DiscreteGpu = discreteGpu;
            s.Tid = tid;
            Catalog.Add(s);
        }

        public static int CatalogCount { get { return Catalog.Count; } }

        public static BladeModelSpec LookupByPid(ushort pid)
        {
            foreach (BladeModelSpec s in Catalog)
            {
                if (s.Pid == pid) return s;
            }
            return null;
        }

        public static BladeModelSpec LookupBySkuOrName(string sku, string productName)
        {
            string combined = ((sku ?? "") + " " + (productName ?? "")).ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(combined)) return null;

            foreach (BladeModelSpec s in Catalog)
            {
                if (!string.IsNullOrEmpty(s.SkuPrefix) && combined.IndexOf(s.SkuPrefix, StringComparison.OrdinalIgnoreCase) >= 0)
                    return s;
            }
            if (combined.IndexOf("BOOK", StringComparison.OrdinalIgnoreCase) >= 0) return LookupByPid(0x026A);
            if (combined.IndexOf("BLADE 18", StringComparison.OrdinalIgnoreCase) >= 0) return LookupByPid(0x02B1);
            if (combined.IndexOf("BLADE 16", StringComparison.OrdinalIgnoreCase) >= 0) return LookupByPid(0x02B0);
            if (combined.IndexOf("BLADE 17", StringComparison.OrdinalIgnoreCase) >= 0) return LookupByPid(0x028B);
            if (combined.IndexOf("BLADE 14", StringComparison.OrdinalIgnoreCase) >= 0) return LookupByPid(0x02B8);
            if (combined.IndexOf("STEALTH", StringComparison.OrdinalIgnoreCase) >= 0) return LookupByPid(0x0259);
            if (combined.IndexOf("BLADE 15", StringComparison.OrdinalIgnoreCase) >= 0 &&
                combined.IndexOf("BASE", StringComparison.OrdinalIgnoreCase) >= 0) return LookupByPid(0x0276);
            if (combined.IndexOf("BLADE 15", StringComparison.OrdinalIgnoreCase) >= 0) return LookupByPid(0x028A);
            return null;
        }

        public static BladeLaptopCapabilities Detect(ushort connectedHidPid)
        {
            string mfg = "";
            string product = "";
            string sku = "";
            string bios = "";
            string source = "Default";

            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS"))
                {
                    if (key != null)
                    {
                        mfg = GetRegStr(key, "SystemManufacturer");
                        product = GetRegStr(key, "SystemProductName");
                        sku = GetRegStr(key, "SystemSKU");
                        bios = GetRegStr(key, "BIOSVersion");
                        string bbMfg = GetRegStr(key, "BaseBoardManufacturer");
                        string bbProd = GetRegStr(key, "BaseBoardProduct");
                        if (IsGenericSystemName(product) && !string.IsNullOrWhiteSpace(bbProd) && !IsGenericSystemName(bbProd))
                        {
                            product = bbProd;
                            if (string.IsNullOrWhiteSpace(mfg) || IsGenericSystemName(mfg)) mfg = bbMfg;
                        }
                        if (!string.IsNullOrWhiteSpace(product) || !string.IsNullOrWhiteSpace(sku))
                            source = "SMBIOS Registry";
                    }
                }
            }
            catch { }

            if (string.IsNullOrWhiteSpace(product) || string.IsNullOrWhiteSpace(mfg))
            {
                try
                {
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Manufacturer, Model FROM Win32_ComputerSystem"))
                    using (ManagementObjectCollection results = s.Get())
                    {
                        foreach (ManagementObject mo in results)
                        {
                            using (mo)
                            {
                                if (string.IsNullOrWhiteSpace(mfg) && mo["Manufacturer"] != null) mfg = mo["Manufacturer"].ToString().Trim();
                                if (string.IsNullOrWhiteSpace(product) && mo["Model"] != null) product = mo["Model"].ToString().Trim();
                            }
                        }
                    }
                }
                catch { }
            }

            if (string.IsNullOrWhiteSpace(sku))
            {
                try
                {
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Version, SKUNumber FROM Win32_ComputerSystemProduct"))
                    using (ManagementObjectCollection results = s.Get())
                    {
                        foreach (ManagementObject mo in results)
                        {
                            using (mo)
                            {
                                if (string.IsNullOrWhiteSpace(sku) && mo["SKUNumber"] != null) sku = mo["SKUNumber"].ToString().Trim();
                            }
                        }
                    }
                }
                catch { }
            }

            return DetectFromIdentity(connectedHidPid, mfg, product, sku, bios, source);
        }

        public static BladeLaptopCapabilities DetectFromIdentity(ushort connectedHidPid, string mfg, string product, string sku, string bios, string source)
        {
            mfg = mfg ?? "";
            product = product ?? "";
            sku = sku ?? "";
            bios = bios ?? "";
            source = string.IsNullOrWhiteSpace(source) ? "Identity" : source;

            BladeModelSpec spec = null;
            if (connectedHidPid != 0)
            {
                spec = LookupByPid(connectedHidPid);
                source = string.Format("USB HID (0x1532:0x{0:X4}) + SMBIOS", connectedHidPid);
            }
            if (spec == null)
            {
                spec = LookupBySkuOrName(sku, product);
            }

            bool isRazer = connectedHidPid != 0
                || mfg.IndexOf("Razer", StringComparison.OrdinalIgnoreCase) >= 0
                || product.IndexOf("Blade", StringComparison.OrdinalIgnoreCase) >= 0
                || product.IndexOf("Razer Book", StringComparison.OrdinalIgnoreCase) >= 0
                || sku.IndexOf("RZ09", StringComparison.OrdinalIgnoreCase) >= 0;

            bool isMercury = (product + " " + sku).IndexOf("Mercury", StringComparison.OrdinalIgnoreCase) >= 0
                || sku.EndsWith("M", StringComparison.OrdinalIgnoreCase);

            BladeLaptopCapabilities caps = new BladeLaptopCapabilities();
            caps.IsRazerLaptop = isRazer;
            caps.BiosVersion = string.IsNullOrWhiteSpace(bios) ? "N/A" : bios;
            caps.DetectionSource = source;

            if (spec != null)
            {
                caps.ModelDisplayName = spec.Name;
                caps.ShortBadgeName = spec.ShortName;
                caps.ModelSku = string.IsNullOrWhiteSpace(sku) ? spec.SkuPrefix : sku;
                caps.UsbPid = connectedHidPid != 0 ? connectedHidPid : spec.Pid;
                caps.ChassisClass = spec.Chassis;
                caps.CoolingType = spec.Cooling;
                caps.FanCount = spec.FanCount;
                caps.MinFanRpm = spec.MinRpm;
                caps.MaxFanRpm = spec.MaxRpm;
                caps.SupportsBho = spec.Bho;
                caps.SupportsCustomBoost = true;
                caps.SupportsCustomFanRpm = true;
                caps.SupportsPerformanceModes = true;
                caps.SupportsPerKeyRgb = spec.PerKeyRgb;
                caps.SupportsLidLogo = spec.LidLogo && !isMercury;
                caps.SupportsDiscreteGpu = spec.DiscreteGpu;
                caps.PreferredTransactionId = spec.Tid;
            }
            else if (isRazer)
            {
                // Future-proof heuristic for brand-new / unlisted 2026+ Razer Blade or Book models
                string combined = (product + " " + sku).ToUpperInvariant();
                bool is18 = combined.Contains("18");
                bool is14 = combined.Contains("14");
                bool isBook = combined.Contains("BOOK");
                bool isBase = combined.Contains("BASE");

                string disp = string.IsNullOrWhiteSpace(product)
                    ? string.Format("Razer Blade (PID 0x{0:X4})", connectedHidPid)
                    : (product.IndexOf("Razer", StringComparison.OrdinalIgnoreCase) >= 0 ? product : "Razer " + product);
                caps.ModelDisplayName = disp;
                caps.ShortBadgeName = BuildShortBadge(disp);
                caps.ModelSku = string.IsNullOrWhiteSpace(sku) ? "RZ09-Series" : sku;
                caps.UsbPid = connectedHidPid;
                caps.ChassisClass = is18 ? "18-inch Flagship" : (is14 ? "14-inch Compact" : (isBook ? "13-inch Ultrabook" : "Blade Laptop"));
                caps.CoolingType = is18 ? "Tri-Fan Vapor Chamber" : (isBase ? "Heatpipe Dual-Fan" : "Vapor Chamber");
                caps.FanCount = is18 ? 3 : 2;
                caps.MinFanRpm = 2000;
                caps.MaxFanRpm = is14 ? 5500 : (is18 ? 5200 : 5300);
                caps.SupportsBho = true;
                caps.SupportsCustomBoost = true;
                caps.SupportsCustomFanRpm = true;
                caps.SupportsPerformanceModes = true;
                caps.SupportsPerKeyRgb = !isBase;
                caps.SupportsLidLogo = !isBook && !isMercury;
                caps.SupportsDiscreteGpu = !isBook;
                caps.PreferredTransactionId = 0x1F;
            }
            else
            {
                string disp = string.IsNullOrWhiteSpace(product)
                    ? "Razer Blade Series"
                    : (string.IsNullOrWhiteSpace(mfg) ? product : (mfg + " " + product).Trim());
                caps.ModelDisplayName = disp;
                caps.ShortBadgeName = BuildShortBadge(disp);
                caps.ModelSku = string.IsNullOrWhiteSpace(sku) ? "Preview Profile" : sku;
                caps.UsbPid = connectedHidPid;
                caps.ChassisClass = "Razer Blade Preview";
                caps.CoolingType = "Vapor Chamber";
                caps.FanCount = 2;
                caps.MinFanRpm = 2000;
                caps.MaxFanRpm = 5300;
                caps.SupportsBho = true;
                caps.SupportsCustomBoost = true;
                caps.SupportsCustomFanRpm = true;
                caps.SupportsPerformanceModes = true;
                caps.SupportsPerKeyRgb = true;
                caps.SupportsLidLogo = true;
                caps.SupportsDiscreteGpu = true;
                caps.PreferredTransactionId = 0x1F;
            }

            return caps;
        }

        public static string FormatShortGpuTag(string fullGpuName)
        {
            if (string.IsNullOrWhiteSpace(fullGpuName)) return "GPU";
            string s = fullGpuName.Replace("NVIDIA GeForce ", "").Replace(" Laptop GPU", "")
                .Replace("(R)", "").Replace("(TM)", "").Trim();
            return s.Length > 22 ? s.Substring(0, 22) : s;
        }

        private static string BuildShortBadge(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "BLADE";
            string s = name.ToUpperInvariant().Replace("RAZER ", "").Trim();
            return s.Length > 18 ? s.Substring(0, 18) : s;
        }

        private static bool IsGenericSystemName(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return true;
            string u = s.Trim().ToUpperInvariant();
            return u == "SYSTEM PRODUCT NAME" || u == "TO BE FILLED BY O.E.M." ||
                   u == "DEFAULT STRING" || u == "SYSTEM MANUFACTURER" ||
                   u == "ALL SERIES" || u == "SKU" || u == "NONE" || u == "N/A";
        }

        private static string GetRegStr(RegistryKey key, string valueName)
        {
            try
            {
                object v = key.GetValue(valueName);
                if (v is string[])
                {
                    string[] arr = (string[])v;
                    return arr.Length > 0 ? (arr[0] ?? "").Trim() : "";
                }
                return v != null ? v.ToString().Trim() : "";
            }
            catch { return ""; }
        }
    }
}
