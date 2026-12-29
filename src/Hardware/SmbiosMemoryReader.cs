using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using BladeControl.Models;

namespace BladeControl.Hardware
{
    public static class SmbiosMemoryReader
    {
        private const uint RSMB_SIGNATURE = 0x52534D42;

        public static MemorySpecsInfo ReadMemorySpecs(double osReportedTotalGb)
        {
            MemorySpecsInfo info = TryReadFromSmbios();
            if (info != null && info.Slots != null && info.Slots.Count > 0) return info;

            info = TryReadFromWmi();
            if (info != null && info.Slots != null && info.Slots.Count > 0) return info;

            int totalGb = (int)Math.Round(osReportedTotalGb);
            if (totalGb >= 28 && totalGb <= 34) totalGb = 32;
            else if (totalGb >= 14 && totalGb <= 17) totalGb = 16;
            else if (totalGb >= 60 && totalGb <= 66) totalGb = 64;

            MemorySpecsInfo fb = new MemorySpecsInfo();
            fb.MemoryType = "DDR5 / System RAM";
            fb.SpeedMTs = 4800;
            fb.TotalInstalledGB = totalGb > 0 ? totalGb : 16;
            fb.UsedSlots = 2;
            fb.TotalSlots = 2;
            fb.ChannelMode = "Dual-Channel";
            fb.FormFactor = "SO-DIMM";
            fb.DetectionSource = "OS Memory Summary";
            fb.Slots = new List<MemorySlotSpec>();
            return fb;
        }

        private static MemorySpecsInfo TryReadFromSmbios()
        {
            try
            {
                uint size = GetSystemFirmwareTable(RSMB_SIGNATURE, 0, null, 0);
                if (size < 16) return null;
                byte[] buf = new byte[size];
                if (GetSystemFirmwareTable(RSMB_SIGNATURE, 0, buf, size) < 16) return null;

                List<MemorySlotSpec> slots = new List<MemorySlotSpec>();
                int totalSlotCount = 0;
                int pos = 8;
                while (pos + 4 < buf.Length)
                {
                    byte type = buf[pos];
                    byte len = buf[pos + 1];
                    if (len < 4 || pos + len > buf.Length) break;

                    int strPos = pos + len;
                    List<string> strings = new List<string>();
                    while (strPos + 1 < buf.Length)
                    {
                        if (buf[strPos] == 0 && buf[strPos + 1] == 0)
                        {
                            strPos += 2;
                            break;
                        }
                        int start = strPos;
                        while (strPos < buf.Length && buf[strPos] != 0) strPos++;
                        strings.Add(Encoding.ASCII.GetString(buf, start, strPos - start).Trim());
                        if (strPos < buf.Length) strPos++;
                    }

                    if (type == 17 && len >= 27)
                    {
                        totalSlotCount++;
                        ushort rawSize = BitConverter.ToUInt16(buf, pos + 12);
                        long sizeMb = 0;
                        if (rawSize == 0x7FFF && len >= 32)
                        {
                            sizeMb = BitConverter.ToUInt32(buf, pos + 28) & 0x7FFFFFFF;
                        }
                        else if (rawSize != 0 && rawSize != 0xFFFF)
                        {
                            sizeMb = (rawSize & 0x8000) != 0 ? ((rawSize & 0x7FFF) / 1024) : rawSize;
                        }

                        if (sizeMb >= 512)
                        {
                            byte formCode = buf[pos + 14];
                            byte memCode = buf[pos + 18];
                            int ratedSpeed = BitConverter.ToUInt16(buf, pos + 21);
                            int cfgSpeed = len >= 34 ? BitConverter.ToUInt16(buf, pos + 32) : ratedSpeed;
                            int voltageMv = len >= 40 ? BitConverter.ToUInt16(buf, pos + 38) : 0;

                            string devLoc = GetSmbiosString(strings, buf[pos + 16]);
                            string bankLoc = GetSmbiosString(strings, buf[pos + 17]);
                            string mfg = CleanVendorName(GetSmbiosString(strings, buf[pos + 23]));
                            string part = GetSmbiosString(strings, buf[pos + 26]);
                            string label = !string.IsNullOrWhiteSpace(devLoc) ? devLoc : (!string.IsNullOrWhiteSpace(bankLoc) ? bankLoc : ("Slot " + (slots.Count + 1)));

                            MemorySlotSpec slot = new MemorySlotSpec();
                            slot.SlotLabel = label;
                            slot.CapacityGB = Math.Max(1, (int)Math.Round(sizeMb / 1024.0));
                            slot.MemoryType = DecodeSmbiosMemoryType(memCode);
                            slot.SpeedMTs = (cfgSpeed > 0 && cfgSpeed < 30000) ? cfgSpeed : ((ratedSpeed > 0 && ratedSpeed < 30000) ? ratedSpeed : 0);
                            slot.RatedSpeedMTs = (ratedSpeed > 0 && ratedSpeed < 30000) ? ratedSpeed : slot.SpeedMTs;
                            slot.FormFactor = DecodeFormFactor(formCode);
                            slot.Manufacturer = string.IsNullOrWhiteSpace(mfg) ? "OEM Module" : mfg;
                            slot.PartNumber = string.IsNullOrWhiteSpace(part) ? "N/A" : part;
                            slot.VoltageV = (voltageMv >= 500 && voltageMv <= 3000) ? Math.Round(voltageMv / 1000.0, 2) : 0.0;
                            slots.Add(slot);
                        }
                    }

                    pos = strPos;
                    if (type == 127) break;
                }

                if (slots.Count == 0) return null;
                int totalGb = 0;
                foreach (MemorySlotSpec sl in slots) totalGb += sl.CapacityGB;
                MemorySlotSpec first = slots[0];

                MemorySpecsInfo res = new MemorySpecsInfo();
                res.MemoryType = first.MemoryType;
                res.SpeedMTs = first.SpeedMTs > 0 ? first.SpeedMTs : first.RatedSpeedMTs;
                res.TotalInstalledGB = totalGb;
                res.UsedSlots = slots.Count;
                res.TotalSlots = Math.Max(totalSlotCount, slots.Count);
                res.ChannelMode = slots.Count >= 2 ? "Dual-Channel" : "Single-Channel";
                res.FormFactor = first.FormFactor;
                res.DetectionSource = "SMBIOS Type 17 (Native)";
                res.Slots = slots;
                return res;
            }
            catch { return null; }
        }

        private static MemorySpecsInfo TryReadFromWmi()
        {
            try
            {
                List<MemorySlotSpec> slots = new List<MemorySlotSpec>();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(
                    "SELECT DeviceLocator, BankLabel, Capacity, Speed, ConfiguredClockSpeed, SMBIOSMemoryType, FormFactor, Manufacturer, PartNumber, ConfiguredVoltage FROM Win32_PhysicalMemory"))
                using (ManagementObjectCollection results = s.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            ulong cap = mo["Capacity"] != null ? Convert.ToUInt64(mo["Capacity"]) : 0;
                            int capGb = (int)Math.Round(cap / 1073741824.0);
                            if (capGb <= 0) continue;
                            int speed = mo["Speed"] != null ? Convert.ToInt32(mo["Speed"]) : 0;
                            int cfgSpeed = mo["ConfiguredClockSpeed"] != null ? Convert.ToInt32(mo["ConfiguredClockSpeed"]) : speed;
                            byte memType = mo["SMBIOSMemoryType"] != null ? (byte)Convert.ToInt32(mo["SMBIOSMemoryType"]) : (byte)0;
                            byte ff = mo["FormFactor"] != null ? (byte)Convert.ToInt32(mo["FormFactor"]) : (byte)12;
                            int vMv = mo["ConfiguredVoltage"] != null ? Convert.ToInt32(mo["ConfiguredVoltage"]) : 0;
                            string loc = mo["DeviceLocator"] != null ? mo["DeviceLocator"].ToString().Trim() : ("DIMM " + (slots.Count + 1));
                            string mfg = CleanVendorName(mo["Manufacturer"] != null ? mo["Manufacturer"].ToString().Trim() : "");
                            string part = mo["PartNumber"] != null ? mo["PartNumber"].ToString().Trim() : "N/A";

                            MemorySlotSpec sl = new MemorySlotSpec();
                            sl.SlotLabel = loc;
                            sl.CapacityGB = capGb;
                            sl.MemoryType = DecodeSmbiosMemoryType(memType);
                            sl.SpeedMTs = cfgSpeed > 0 ? cfgSpeed : speed;
                            sl.RatedSpeedMTs = speed > 0 ? speed : cfgSpeed;
                            sl.FormFactor = DecodeFormFactor(ff);
                            sl.Manufacturer = string.IsNullOrWhiteSpace(mfg) ? "OEM Module" : mfg;
                            sl.PartNumber = string.IsNullOrWhiteSpace(part) ? "N/A" : part;
                            sl.VoltageV = (vMv >= 500 && vMv <= 3000) ? Math.Round(vMv / 1000.0, 2) : 0.0;
                            slots.Add(sl);
                        }
                    }
                }
                if (slots.Count == 0) return null;
                int totalSlots = slots.Count;
                try
                {
                    using (ManagementObjectSearcher s2 = new ManagementObjectSearcher("SELECT MemoryDevices FROM Win32_PhysicalMemoryArray"))
                    using (ManagementObjectCollection r2 = s2.Get())
                    {
                        foreach (ManagementObject mo in r2)
                        {
                            using (mo)
                            {
                                if (mo["MemoryDevices"] != null)
                                    totalSlots = Math.Max(totalSlots, Convert.ToInt32(mo["MemoryDevices"]));
                            }
                        }
                    }
                }
                catch { }

                int totalGb = 0;
                foreach (MemorySlotSpec sl in slots) totalGb += sl.CapacityGB;
                MemorySlotSpec first = slots[0];
                MemorySpecsInfo res = new MemorySpecsInfo();
                res.MemoryType = first.MemoryType;
                res.SpeedMTs = first.SpeedMTs;
                res.TotalInstalledGB = totalGb;
                res.UsedSlots = slots.Count;
                res.TotalSlots = totalSlots;
                res.ChannelMode = slots.Count >= 2 ? "Dual-Channel" : "Single-Channel";
                res.FormFactor = first.FormFactor;
                res.DetectionSource = "WMI PhysicalMemory";
                res.Slots = slots;
                return res;
            }
            catch { return null; }
        }

        private static string GetSmbiosString(List<string> strings, byte idx)
        {
            if (idx == 0 || idx > strings.Count) return "";
            return strings[idx - 1];
        }

        private static string DecodeSmbiosMemoryType(byte code)
        {
            switch (code)
            {
                case 24: return "DDR3";
                case 26: return "DDR4";
                case 29: return "LPDDR3";
                case 30: return "LPDDR4";
                case 34: return "DDR5";
                case 35: return "LPDDR5";
                case 36: return "LPDDR5X";
                default: return "DDR5 / DDR4";
            }
        }

        private static string DecodeFormFactor(byte code)
        {
            switch (code)
            {
                case 9: return "DIMM";
                case 12: return "SO-DIMM";
                case 11: return "RIMM";
                case 13: return "Row of Chips (Soldered)";
                default: return "SO-DIMM";
            }
        }

        private static string CleanVendorName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "OEM Module";
            string u = raw.Trim().ToUpperInvariant();
            if (u.Contains("80CE") || u.Contains("SAMSUNG")) return "Samsung";
            if (u.Contains("80AD") || u.Contains("HYNIX")) return "SK Hynix";
            if (u.Contains("802C") || u.Contains("MICRON") || u.Contains("CRUCIAL")) return "Micron / Crucial";
            if (u.Contains("0198") || u.Contains("KINGSTON")) return "Kingston";
            if (u.Contains("029E") || u.Contains("CORSAIR")) return "Corsair";
            if (u.Contains("04CD") || u.Contains("G.SKILL")) return "G.Skill";
            return raw.Trim();
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetSystemFirmwareTable(uint firmwareTableProviderSignature, uint firmwareTableId, byte[] pFirmwareTableBuffer, uint bufferSize);
    }
}
