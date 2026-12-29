using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using Microsoft.Win32;

namespace BladeControlSetup
{
    public static class SetupProgram
    {
        public const string AppName = "BladeControl";
        public const string UninstallRegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\BladeControl";
        public const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileExW(string lpExistingFileName, string lpNewFileName, int dwFlags);

        private const int MOVEFILE_DELAY_UNTIL_REBOOT = 0x4;

        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink
        {
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
            void Resolve(IntPtr hwnd, int fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        public static string AppVersion
        {
            get
            {
                try
                {
                    Version v = Assembly.GetExecutingAssembly().GetName().Version;
                    if (v != null)
                    {
                        if (v.Build == 0 && v.Revision == 0) return string.Format("{0}.{1}", v.Major, v.Minor);
                        if (v.Revision == 0) return string.Format("{0}.{1}.{2}", v.Major, v.Minor, v.Build);
                        return string.Format("{0}.{1}.{2}.{3}", v.Major, v.Minor, v.Build, v.Revision);
                    }
                }
                catch { }
                return "1.1.0";
            }
        }

        public static string GetInstalledVersion()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(UninstallRegPath, false))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("DisplayVersion");
                        if (v != null && !string.IsNullOrWhiteSpace(v.ToString()))
                            return v.ToString().Trim();
                    }
                }
            }
            catch { }
            return null;
        }

        [STAThread]
        public static int Main(string[] args)
        {
            bool uninstallMode = false;
            bool silentMode = false;
            bool relaunchAfterInstall = false;
            bool enableAutoStart = false;
            bool purgeSettings = false;
            string customDir = null;

            try
            {
                string exeName = Path.GetFileName(Process.GetCurrentProcess().MainModule.FileName);
                if (string.Equals(exeName, "Uninstall.exe", StringComparison.OrdinalIgnoreCase))
                    uninstallMode = true;
            }
            catch { }

            if (args != null)
            {
                foreach (string arg in args)
                {
                    if (string.Equals(arg, "/uninstall", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(arg, "--uninstall", StringComparison.OrdinalIgnoreCase))
                    {
                        uninstallMode = true;
                    }
                    else if (string.Equals(arg, "/silent", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(arg, "/S", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(arg, "--silent", StringComparison.OrdinalIgnoreCase))
                    {
                        silentMode = true;
                    }
                    else if (string.Equals(arg, "/relaunch", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(arg, "--relaunch", StringComparison.OrdinalIgnoreCase))
                    {
                        relaunchAfterInstall = true;
                    }
                    else if (string.Equals(arg, "/autostart", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(arg, "--autostart", StringComparison.OrdinalIgnoreCase))
                    {
                        enableAutoStart = true;
                    }
                    else if (string.Equals(arg, "/purge-settings", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(arg, "--purge-settings", StringComparison.OrdinalIgnoreCase))
                    {
                        purgeSettings = true;
                    }
                    else if (arg.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase))
                    {
                        customDir = arg.Substring(5).Trim('"');
                    }
                }
            }

            if (silentMode)
            {
                try
                {
                    if (uninstallMode)
                    {
                        PerformUninstall(null, purgeSettings);
                    }
                    else
                    {
                        string dir = string.IsNullOrWhiteSpace(customDir) ? (GetExistingInstallDir() ?? GetDefaultInstallDir()) : customDir;
                        bool keepAutoStart = enableAutoStart || IsAutoStartConfigured();
                        PerformInstall(dir, true, true, keepAutoStart, null);
                        if (relaunchAfterInstall)
                        {
                            string exe = Path.Combine(dir, "BladeControl.exe");
                            if (File.Exists(exe))
                            {
                                ProcessStartInfo psi = new ProcessStartInfo(exe);
                                psi.UseShellExecute = true;
                                Process.Start(psi);
                            }
                        }
                    }
                    return 0;
                }
                catch
                {
                    return 1;
                }
            }

            Application app = new Application();
            app.Run(new SetupWindow(uninstallMode));
            return 0;
        }

        public static string GetDefaultInstallDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);
        }

        public static string GetUserDataDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);
        }

        public static string GetStartupShortcutPath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), AppName + ".lnk");
        }

        public static string GetExistingInstallDir()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(UninstallRegPath, false))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("InstallLocation");
                        if (v != null && !string.IsNullOrWhiteSpace(v.ToString()))
                            return v.ToString();
                    }
                }
            }
            catch { }
            return null;
        }

        public static bool IsAutoStartConfigured()
        {
            try
            {
                if (File.Exists(GetStartupShortcutPath())) return true;
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegPath, false))
                {
                    if (key != null)
                    {
                        object v = key.GetValue(AppName);
                        if (v != null && !string.IsNullOrWhiteSpace(v.ToString())) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static void RegisterAutoStart(string exePath)
        {
            try
            {
                string installDir = Path.GetDirectoryName(exePath) ?? GetDefaultInstallDir();
                string icoPath = Path.Combine(installDir, "BladeControl.ico");
                CreateShortcut(
                    GetStartupShortcutPath(),
                    exePath,
                    "--minimized",
                    installDir,
                    File.Exists(icoPath) ? icoPath : exePath,
                    "BladeControl - Start minimized with Windows");
            }
            catch { }
        }

        public static void RemoveAutoStart()
        {
            try
            {
                string startupLnk = GetStartupShortcutPath();
                if (File.Exists(startupLnk)) File.Delete(startupLnk);
            }
            catch { }
            try
            {
                using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(RunRegPath, true))
                {
                    if (runKey != null) runKey.DeleteValue(AppName, false);
                }
            }
            catch { }
        }

        public static void PerformInstall(string installDir, bool createDesktop, bool createStartMenu, bool startWithWindows, Action<int, string> progress)
        {
            Report(progress, 10, "Stopping any running BladeControl instance...");
            StopRunningApp();

            Report(progress, 25, "Creating installation directory...");
            Directory.CreateDirectory(installDir);

            Report(progress, 45, "Installing BladeControl.exe...");
            string exePath = Path.Combine(installDir, "BladeControl.exe");
            ExtractResource("BladeControl.exe", exePath);

            Report(progress, 60, "Installing application icon and documentation...");
            string icoPath = Path.Combine(installDir, "BladeControl.ico");
            string readmePath = Path.Combine(installDir, "README.md");
            ExtractResource("BladeControl.ico", icoPath);
            ExtractResource("README.md", readmePath);

            Report(progress, 72, "Installing native Uninstaller...");
            string selfExe = Process.GetCurrentProcess().MainModule.FileName;
            string uninstallExe = Path.Combine(installDir, "Uninstall.exe");
            if (!string.Equals(Path.GetFullPath(selfExe), Path.GetFullPath(uninstallExe), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(selfExe, uninstallExe, true);
            }

            if (createDesktop)
            {
                Report(progress, 80, "Creating Desktop shortcut...");
                string deskLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "BladeControl.lnk");
                CreateShortcut(deskLnk, exePath, "", installDir, icoPath, "BladeControl - Universal Razer Blade Control Suite");
            }

            if (createStartMenu)
            {
                Report(progress, 86, "Creating Start Menu shortcuts...");
                string smDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName);
                Directory.CreateDirectory(smDir);
                CreateShortcut(Path.Combine(smDir, "BladeControl.lnk"), exePath, "", installDir, icoPath, "Launch BladeControl");
                CreateShortcut(Path.Combine(smDir, "Uninstall BladeControl.lnk"), uninstallExe, "/uninstall", installDir, icoPath, "Uninstall BladeControl");
            }

            if (startWithWindows)
            {
                Report(progress, 92, "Registering Windows auto-start...");
                RegisterAutoStart(exePath);
            }

            Report(progress, 96, "Registering in Windows Installed Apps...");
            int estSizeKb = 1024;
            try
            {
                FileInfo fi = new FileInfo(exePath);
                estSizeKb = (int)Math.Max(256L, (fi.Length * 2L) / 1024L);
            }
            catch { }

            using (RegistryKey uninstKey = Registry.CurrentUser.CreateSubKey(UninstallRegPath))
            {
                if (uninstKey != null)
                {
                    uninstKey.SetValue("DisplayName", "BladeControl (Razer Blade Control Suite)");
                    uninstKey.SetValue("DisplayVersion", AppVersion);
                    uninstKey.SetValue("Publisher", "Ssecor");
                    uninstKey.SetValue("InstallLocation", installDir);
                    uninstKey.SetValue("DisplayIcon", icoPath);
                    uninstKey.SetValue("UninstallString", string.Format("\"{0}\" /uninstall", uninstallExe));
                    uninstKey.SetValue("QuietUninstallString", string.Format("\"{0}\" /uninstall /silent", uninstallExe));
                    uninstKey.SetValue("EstimatedSize", estSizeKb, RegistryValueKind.DWord);
                    uninstKey.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    uninstKey.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                }
            }

            Report(progress, 100, "Installation complete!");
        }

        public static void PerformUninstall(Action<int, string> progress)
        {
            PerformUninstall(progress, false);
        }

        public static void PerformUninstall(Action<int, string> progress, bool purgeUserSettings)
        {
            Report(progress, 15, "Stopping BladeControl...");
            StopRunningApp();

            string installDir = GetExistingInstallDir();
            if (string.IsNullOrWhiteSpace(installDir)) installDir = GetDefaultInstallDir();

            Report(progress, 35, "Removing Windows startup & Installed Apps registration...");
            RemoveAutoStart();

            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(UninstallRegPath, false);
            }
            catch { }

            Report(progress, 55, "Removing Desktop and Start Menu shortcuts...");
            try
            {
                string deskLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "BladeControl.lnk");
                if (File.Exists(deskLnk)) File.Delete(deskLnk);
            }
            catch { }
            try
            {
                string smDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName);
                if (Directory.Exists(smDir)) Directory.Delete(smDir, true);
            }
            catch { }

            if (purgeUserSettings)
            {
                Report(progress, 72, "Removing saved profiles & settings (%APPDATA%\\BladeControl)...");
                try
                {
                    string userData = GetUserDataDir();
                    if (Directory.Exists(userData)) Directory.Delete(userData, true);
                }
                catch { }
            }

            Report(progress, 85, "Removing application files safely...");
            if (Directory.Exists(installDir))
            {
                string[] files = new string[] { "BladeControl.exe", "BladeControl.ico", "README.md" };
                foreach (string f in files)
                {
                    try
                    {
                        string p = Path.Combine(installDir, f);
                        if (File.Exists(p)) File.Delete(p);
                    }
                    catch { }
                }

                string uninstallExe = Path.Combine(installDir, "Uninstall.exe");
                try
                {
                    string selfExe = Process.GetCurrentProcess().MainModule.FileName;
                    if (!string.Equals(Path.GetFullPath(selfExe), Path.GetFullPath(uninstallExe), StringComparison.OrdinalIgnoreCase))
                    {
                        if (File.Exists(uninstallExe)) File.Delete(uninstallExe);
                        if (Directory.GetFileSystemEntries(installDir).Length == 0)
                            Directory.Delete(installDir, false);
                    }
                    else
                    {
                        // Standard Windows API to clean up the running uninstaller without spawning shells
                        MoveFileExW(uninstallExe, null, MOVEFILE_DELAY_UNTIL_REBOOT);
                        MoveFileExW(installDir, null, MOVEFILE_DELAY_UNTIL_REBOOT);
                    }
                }
                catch { }
            }

            Report(progress, 100, purgeUserSettings
                ? "BladeControl and its saved settings have been uninstalled."
                : "BladeControl has been uninstalled.");
        }

        private static void StopRunningApp()
        {
            foreach (Process p in Process.GetProcessesByName("BladeControl"))
            {
                try
                {
                    p.Kill();
                    p.WaitForExit(2000);
                }
                catch { }
                finally { p.Dispose(); }
            }
        }

        private static void ExtractResource(string resourceName, string outputPath)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            {
                if (s == null) throw new FileNotFoundException("Embedded payload missing: " + resourceName);
                using (FileStream fs = File.Create(outputPath))
                {
                    byte[] buf = new byte[65536];
                    int read;
                    while ((read = s.Read(buf, 0, buf.Length)) > 0)
                        fs.Write(buf, 0, read);
                }
            }
        }

        private static void CreateShortcut(string shortcutPath, string targetPath, string arguments, string workingDir, string iconPath, string description)
        {
            IShellLinkW link = null;
            try
            {
                link = (IShellLinkW)new ShellLink();
                link.SetPath(targetPath);
                link.SetArguments(arguments ?? "");
                link.SetWorkingDirectory(workingDir);
                if (!string.IsNullOrEmpty(iconPath))
                    link.SetIconLocation(iconPath, 0);
                link.SetDescription(description ?? "");
                IPersistFile file = (IPersistFile)link;
                file.Save(shortcutPath, false);
            }
            finally
            {
                if (link != null)
                {
                    try { Marshal.ReleaseComObject(link); } catch { }
                }
            }
        }

        private static void Report(Action<int, string> progress, int pct, string text)
        {
            if (progress != null) progress(pct, text);
        }
    }
}
