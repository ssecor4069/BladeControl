using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace BladeControl.Services
{
    public class StorageDriveStatus
    {
        public string DriveLetter { get; set; }
        public string VolumeLabel { get; set; }
        public string FileSystem { get; set; }
        public string MediaType { get; set; }
        public double TotalGB { get; set; }
        public double FreeGB { get; set; }
        public double UsedPct { get; set; }
        public bool IsSystemDrive { get; set; }
    }

    public class DiskCleanScanResult
    {
        public long UserTempBytes { get; set; }
        public int UserTempFiles { get; set; }
        public long WinTempBytes { get; set; }
        public int WinTempFiles { get; set; }
        public long ShaderCacheBytes { get; set; }
        public int ShaderCacheFiles { get; set; }
        public long WinUpdateBytes { get; set; }
        public int WinUpdateFiles { get; set; }
        public long RecycleBinBytes { get; set; }
        public long RecycleBinItems { get; set; }
        public long TotalBytes
        {
            get { return UserTempBytes + WinTempBytes + ShaderCacheBytes + WinUpdateBytes + RecycleBinBytes; }
        }
    }

    public class DiskCleanReport
    {
        public int FilesDeleted { get; set; }
        public long BytesFreed { get; set; }
        public bool RecycleBinEmptied { get; set; }
        public string SummaryText { get; set; }
    }

    public class RamCleanResult
    {
        public double TotalGB { get; set; }
        public double UsedBeforeGB { get; set; }
        public double UsedAfterGB { get; set; }
        public double AvailableBeforeGB { get; set; }
        public double AvailableAfterGB { get; set; }
        public double FreedMB { get; set; }
        public int ProcessesTrimmed { get; set; }
        public bool StandbyFlushed { get; set; }
        public string SummaryText { get; set; }
    }

    public class SystemToolsService
    {
        private const uint SHERB_NOCONFIRMATION = 0x1;
        private const uint SHERB_NOPROGRESSUI = 0x2;
        private const uint SHERB_NOSOUND = 0x4;
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        private const uint PROCESS_SET_QUOTA = 0x0100;
        private const uint TOKEN_ADJUST_PRIVILEGES = 0x20;
        private const uint TOKEN_QUERY = 0x08;
        private const uint SE_PRIVILEGE_ENABLED = 0x02;

        [StructLayout(LayoutKind.Sequential)]
        private struct SHQUERYRBINFO
        {
            public int cbSize;
            public long i64Size;
            public long i64NumItems;
        }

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
        private struct LUID
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TOKEN_PRIVILEGES
        {
            public uint PrivilegeCount;
            public LUID Luid;
            public uint Attributes;
        }

        private readonly Action<string, string, bool> _logger;

        public SystemToolsService(Action<string, string, bool> logger)
        {
            _logger = logger;
        }

        private void Log(string msg, bool warn)
        {
            if (_logger != null) _logger("TOOLS", msg, warn);
        }

        public List<StorageDriveStatus> GetFixedDrives()
        {
            List<StorageDriveStatus> list = new List<StorageDriveStatus>();
            string primaryMedia = DetectPrimaryStorageMediaLabel();
            string sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
            try
            {
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                    double total = Math.Round(d.TotalSize / 1073741824.0, 1);
                    double free = Math.Round(d.AvailableFreeSpace / 1073741824.0, 1);
                    double usedPct = total > 0 ? Math.Round(((total - free) / total) * 100.0, 1) : 0;
                    StorageDriveStatus st = new StorageDriveStatus();
                    st.DriveLetter = d.Name.TrimEnd('\\');
                    st.VolumeLabel = string.IsNullOrWhiteSpace(d.VolumeLabel) ? "Local Disk" : d.VolumeLabel;
                    st.FileSystem = d.DriveFormat;
                    st.MediaType = primaryMedia;
                    st.TotalGB = total;
                    st.FreeGB = free;
                    st.UsedPct = usedPct;
                    st.IsSystemDrive = string.Equals(d.Name, sysRoot, StringComparison.OrdinalIgnoreCase);
                    list.Add(st);
                }
            }
            catch (Exception ex)
            {
                Log("Drive enumeration notice: " + ex.Message, false);
            }
            return list;
        }

        private static string DetectPrimaryStorageMediaLabel()
        {
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope,
                    new SelectQuery("SELECT FriendlyName, MediaType, BusType FROM MSFT_PhysicalDisk")))
                using (ManagementObjectCollection results = s.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            int bus = mo["BusType"] != null ? Convert.ToInt32(mo["BusType"]) : 0;
                            int mt = mo["MediaType"] != null ? Convert.ToInt32(mo["MediaType"]) : 0;
                            string fn = mo["FriendlyName"] != null ? mo["FriendlyName"].ToString().Trim() : "";
                            if (bus == 17) return string.IsNullOrEmpty(fn) ? "NVMe SSD" : ("NVMe SSD (" + fn + ")");
                            if (mt == 4) return string.IsNullOrEmpty(fn) ? "SSD" : ("SSD (" + fn + ")");
                            if (mt == 3) return string.IsNullOrEmpty(fn) ? "HDD" : ("HDD (" + fn + ")");
                        }
                    }
                }
            }
            catch { }

            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Model, InterfaceType FROM Win32_DiskDrive"))
                using (ManagementObjectCollection results = s.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            string mdl = mo["Model"] != null ? mo["Model"].ToString().Trim() : "";
                            if (mdl.IndexOf("NVMe", StringComparison.OrdinalIgnoreCase) >= 0) return "NVMe SSD (" + mdl + ")";
                            if (mdl.IndexOf("SSD", StringComparison.OrdinalIgnoreCase) >= 0) return "SSD (" + mdl + ")";
                            if (!string.IsNullOrWhiteSpace(mdl)) return "Solid State Drive (" + mdl + ")";
                        }
                    }
                }
            }
            catch { }
            return "NVMe / SSD Drive";
        }

        public DiskCleanScanResult ScanCleanableDiskSpace()
        {
            DiskCleanScanResult res = new DiskCleanScanResult();
            long b; int f;
            ScanDirectorySafe(Path.GetTempPath(), out b, out f);
            res.UserTempBytes = b; res.UserTempFiles = f;

            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            ScanDirectorySafe(Path.Combine(winDir, "Temp"), out b, out f);
            res.WinTempBytes = b; res.WinTempFiles = f;

            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] shaderDirs = new string[]
            {
                Path.Combine(localApp, "D3DSCache"),
                Path.Combine(localApp, @"NVIDIA\DXCache"),
                Path.Combine(localApp, @"NVIDIA\GLCache")
            };
            foreach (string sd in shaderDirs)
            {
                ScanDirectorySafe(sd, out b, out f);
                res.ShaderCacheBytes += b;
                res.ShaderCacheFiles += f;
            }

            ScanDirectorySafe(Path.Combine(winDir, @"SoftwareDistribution\Download"), out b, out f);
            res.WinUpdateBytes = b; res.WinUpdateFiles = f;

            long rbBytes, rbItems;
            QueryRecycleBinSafe(out rbBytes, out rbItems);
            res.RecycleBinBytes = rbBytes;
            res.RecycleBinItems = rbItems;

            Log(string.Format("Disk scan complete: {0} reclaimable across temp, caches, and Recycle Bin.", FormatBytes(res.TotalBytes)), false);
            return res;
        }

        public DiskCleanReport CleanDisk(bool cleanUserTemp, bool cleanWinTemp, bool cleanShaderCache,
            bool cleanWinUpdate, bool emptyRecycleBin, Action<int, string> onProgress)
        {
            DiskCleanReport rep = new DiskCleanReport();
            int files = 0;
            long bytes = 0;

            if (cleanUserTemp)
            {
                Report(onProgress, 20, "Cleaning User Temp folder...");
                CleanDirectorySafe(Path.GetTempPath(), ref files, ref bytes);
            }
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (cleanWinTemp)
            {
                Report(onProgress, 42, "Cleaning Windows Temp folder...");
                CleanDirectorySafe(Path.Combine(winDir, "Temp"), ref files, ref bytes);
            }
            if (cleanShaderCache)
            {
                Report(onProgress, 64, "Cleaning DirectX & NVIDIA Shader Caches...");
                string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                CleanDirectorySafe(Path.Combine(localApp, "D3DSCache"), ref files, ref bytes);
                CleanDirectorySafe(Path.Combine(localApp, @"NVIDIA\DXCache"), ref files, ref bytes);
                CleanDirectorySafe(Path.Combine(localApp, @"NVIDIA\GLCache"), ref files, ref bytes);
            }
            if (cleanWinUpdate)
            {
                Report(onProgress, 80, "Cleaning Windows Update Download Cache...");
                CleanDirectorySafe(Path.Combine(winDir, @"SoftwareDistribution\Download"), ref files, ref bytes);
            }
            if (emptyRecycleBin)
            {
                Report(onProgress, 92, "Emptying Windows Recycle Bin...");
                long rbB, rbI;
                QueryRecycleBinSafe(out rbB, out rbI);
                if (SHEmptyRecycleBin(IntPtr.Zero, null, SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND) == 0)
                {
                    rep.RecycleBinEmptied = true;
                    bytes += rbB;
                    files += (int)Math.Min((long)int.MaxValue, rbI);
                }
            }

            rep.FilesDeleted = files;
            rep.BytesFreed = bytes;
            rep.SummaryText = string.Format("Disk Cleanup Complete: Freed {0} ({1} item(s) removed).", FormatBytes(bytes), files);
            Report(onProgress, 100, rep.SummaryText);
            Log(rep.SummaryText, false);
            return rep;
        }

        public void OpenWindowsDiskCleanup()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("cleanmgr.exe");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex) { Log("Could not launch cleanmgr.exe: " + ex.Message, true); }
        }

        public bool RunSsdTrim(string driveLetter, Action<string> onStatus)
        {
            string drv = string.IsNullOrWhiteSpace(driveLetter) ? "C:" : driveLetter.Trim().TrimEnd('\\');
            if (!drv.EndsWith(":")) drv += ":";
            if (onStatus != null) onStatus("Running native Windows SSD TRIM on " + drv + " ...");
            Log("Starting native SSD TRIM (defrag " + drv + " /L /U)...", false);

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("defrag.exe", drv + " /L /U");
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                StringBuilder sb = new StringBuilder();
                using (Process p = Process.Start(psi))
                {
                    string so = p.StandardOutput.ReadToEnd();
                    string se = p.StandardError.ReadToEnd();
                    p.WaitForExit(120000);
                    if (!string.IsNullOrWhiteSpace(so)) sb.AppendLine(so.Trim());
                    if (!string.IsNullOrWhiteSpace(se)) sb.AppendLine(se.Trim());

                    if (p.ExitCode == 0)
                    {
                        string okMsg = string.Format("SSD TRIM succeeded on {0} ({1:HH:mm:ss}) — NVMe/SSD unused blocks reclaimed cleanly.", drv, DateTime.Now);
                        if (onStatus != null) onStatus(okMsg);
                        Log(okMsg, false);
                        return true;
                    }
                    string raw = sb.ToString().Trim();
                    bool needAdmin = raw.IndexOf("privileges", StringComparison.OrdinalIgnoreCase) >= 0
                        || raw.IndexOf("administrator", StringComparison.OrdinalIgnoreCase) >= 0
                        || raw.IndexOf("0x89000024", StringComparison.OrdinalIgnoreCase) >= 0;
                    string errMsg = needAdmin
                        ? string.Format("SSD TRIM on {0} requires Administrator rights (right-click BladeControl -> Run as administrator).", drv)
                        : string.Format("SSD TRIM on {0} finished with code {1}: {2}", drv, p.ExitCode, string.IsNullOrEmpty(raw) ? "Check Optimize Drives." : FirstLine(raw));
                    if (onStatus != null) onStatus(errMsg);
                    Log(errMsg, true);
                    return false;
                }
            }
            catch (Exception ex)
            {
                string msg = "SSD TRIM notice on " + drv + ": " + ex.Message;
                if (onStatus != null) onStatus(msg);
                Log(msg, true);
                return false;
            }
        }

        public RamCleanResult CleanRam(bool purgeStandbyList)
        {
            RamCleanResult res = new RamCleanResult();
            double tot, usedBefore, availBefore;
            ReadMemoryGb(out tot, out usedBefore, out availBefore);
            res.TotalGB = tot;
            res.UsedBeforeGB = usedBefore;
            res.AvailableBeforeGB = availBefore;

            int trimmed = 0;
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id <= 4) continue;
                    IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_SET_QUOTA, false, p.Id);
                    if (h != IntPtr.Zero)
                    {
                        try
                        {
                            if (EmptyWorkingSet(h)) trimmed++;
                        }
                        finally { CloseHandle(h); }
                    }
                }
                catch { }
                finally { p.Dispose(); }
            }

            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced);
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced);
            try { EmptyWorkingSet(Process.GetCurrentProcess().Handle); } catch { }

            bool standby = false;
            if (purgeStandbyList) standby = TryPurgeStandbyMemoryList();

            double tot2, usedAfter, availAfter;
            ReadMemoryGb(out tot2, out usedAfter, out availAfter);
            res.UsedAfterGB = usedAfter;
            res.AvailableAfterGB = availAfter;
            res.ProcessesTrimmed = trimmed;
            res.StandbyFlushed = standby;
            res.FreedMB = Math.Max(0.0, Math.Round((availAfter - availBefore) * 1024.0, 0));
            res.SummaryText = string.Format("RAM Cleaned: Freed {0:F0} MB | Used {1:F2} GB -> {2:F2} GB | Trimmed {3} process(es){4}",
                res.FreedMB, res.UsedBeforeGB, res.UsedAfterGB, res.ProcessesTrimmed, standby ? " + Standby List Purged" : "");
            Log(res.SummaryText, false);
            return res;
        }

        private static void ReadMemoryGb(out double totalGb, out double usedGb, out double availGb)
        {
            totalGb = 0; usedGb = 0; availGb = 0;
            MEMORYSTATUSEX ms = new MEMORYSTATUSEX();
            ms.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            if (GlobalMemoryStatusEx(ref ms))
            {
                totalGb = Math.Round(ms.ullTotalPhys / 1073741824.0, 2);
                availGb = Math.Round(ms.ullAvailPhys / 1073741824.0, 2);
                usedGb = Math.Max(0.0, Math.Round(totalGb - availGb, 2));
            }
        }

        private static bool TryPurgeStandbyMemoryList()
        {
            try
            {
                EnablePrivilege("SeProfileSingleProcessPrivilege");
                int cmd = 4; // MemoryPurgeStandbyList
                int size = Marshal.SizeOf(typeof(int));
                IntPtr ptr = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.WriteInt32(ptr, cmd);
                    return NtSetSystemInformation(80, ptr, size) == 0;
                }
                finally { Marshal.FreeHGlobal(ptr); }
            }
            catch { return false; }
        }

        private static bool EnablePrivilege(string privName)
        {
            IntPtr hToken = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(Process.GetCurrentProcess().Handle, TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out hToken))
                    return false;
                LUID luid;
                if (!LookupPrivilegeValue(null, privName, out luid)) return false;
                TOKEN_PRIVILEGES tp = new TOKEN_PRIVILEGES();
                tp.PrivilegeCount = 1;
                tp.Luid = luid;
                tp.Attributes = SE_PRIVILEGE_ENABLED;
                return AdjustTokenPrivileges(hToken, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
            }
            finally
            {
                if (hToken != IntPtr.Zero) CloseHandle(hToken);
            }
        }

        private static void ScanDirectorySafe(string path, out long totalBytes, out int totalFiles)
        {
            totalBytes = 0; totalFiles = 0;
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;
            Stack<string> stack = new Stack<string>();
            stack.Push(path);
            while (stack.Count > 0)
            {
                string cur = stack.Pop();
                try
                {
                    foreach (string f in Directory.GetFiles(cur))
                    {
                        try { totalBytes += new FileInfo(f).Length; totalFiles++; } catch { }
                    }
                    foreach (string d in Directory.GetDirectories(cur)) stack.Push(d);
                }
                catch { }
            }
        }

        private static void CleanDirectorySafe(string path, ref int deletedFiles, ref long bytesFreed)
        {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;
            try
            {
                foreach (string f in Directory.GetFiles(path))
                {
                    try
                    {
                        FileInfo fi = new FileInfo(f);
                        long len = fi.Length;
                        fi.IsReadOnly = false;
                        fi.Delete();
                        deletedFiles++;
                        bytesFreed += len;
                    }
                    catch { }
                }
                foreach (string d in Directory.GetDirectories(path))
                {
                    CleanDirectorySafe(d, ref deletedFiles, ref bytesFreed);
                    try
                    {
                        if (Directory.GetFiles(d).Length == 0 && Directory.GetDirectories(d).Length == 0)
                            Directory.Delete(d, false);
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static void QueryRecycleBinSafe(out long bytes, out long items)
        {
            bytes = 0; items = 0;
            try
            {
                SHQUERYRBINFO info = new SHQUERYRBINFO();
                info.cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO));
                if (SHQueryRecycleBin(null, ref info) == 0)
                {
                    bytes = info.i64Size;
                    items = info.i64NumItems;
                }
            }
            catch { }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes <= 0) return "0 MB";
            double mb = bytes / 1048576.0;
            if (mb >= 1024.0) return string.Format("{0:F2} GB", mb / 1024.0);
            if (mb >= 1.0) return string.Format("{0:F1} MB", mb);
            return string.Format("{0:F0} KB", bytes / 1024.0);
        }

        private static string FirstLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int idx = s.IndexOfAny(new char[] { '\r', '\n' });
            return idx >= 0 ? s.Substring(0, idx) : s;
        }

        private static void Report(Action<int, string> onProgress, int pct, string msg)
        {
            if (onProgress != null) onProgress(pct, msg);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHQueryRecycleBin(string pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, uint dwFlags);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr hObject);
        [DllImport("psapi.dll", SetLastError = true)] private static extern bool EmptyWorkingSet(IntPtr hProcess);
        [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);
        [DllImport("advapi32.dll", CharSet = CharSet.Auto, SetLastError = true)] private static extern bool LookupPrivilegeValue(string lpSystemName, string lpName, out LUID lpLuid);
        [DllImport("advapi32.dll", SetLastError = true)] private static extern bool AdjustTokenPrivileges(IntPtr TokenHandle, bool DisableAllPrivileges, ref TOKEN_PRIVILEGES NewState, uint BufferLength, IntPtr PreviousState, IntPtr ReturnLength);
        [DllImport("ntdll.dll")] private static extern int NtSetSystemInformation(int SystemInformationClass, IntPtr SystemInformation, int SystemInformationLength);
    }
}
