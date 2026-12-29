using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace BladeControlSetup
{
    public class SetupWindow : Window
    {
        private class InstallerHardwareProfile
        {
            public string HostModel;
            public string CpuAndRamSummary;
            public string GpuSummary;
            public string DisplaySummary;
            public string AudioSummary;
            public string TailoredDescription;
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

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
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
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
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

        private static readonly Brush BgDark = new SolidColorBrush(Color.FromRgb(10, 13, 12));
        private static readonly Brush BgCard = new SolidColorBrush(Color.FromRgb(18, 24, 21));
        private static readonly Brush BgSubCard = new SolidColorBrush(Color.FromRgb(13, 18, 16));
        private static readonly Brush BorderBr = new SolidColorBrush(Color.FromRgb(34, 46, 40));
        private static readonly Brush RazerGreen = new SolidColorBrush(Color.FromRgb(68, 214, 44));
        private static readonly Brush TextMain = new SolidColorBrush(Color.FromRgb(236, 244, 239));
        private static readonly Brush TextSub = new SolidColorBrush(Color.FromRgb(143, 164, 152));
        private static readonly ControlTemplate FlatSetupButtonTemplate = BuildFlatButtonTemplate();

        private TextBox _pathBox;
        private CheckBox _deskCheck;
        private CheckBox _startCheck;
        private CheckBox _autoStartCheck;
        private CheckBox _launchCheck;
        private CheckBox _purgeSettingsCheck;
        private ProgressBar _progressBar;
        private TextBlock _statusText;
        private Button _primaryBtn;
        private Button _secondaryBtn;
        private bool _completed;
        private readonly bool _uninstallMode;
        private readonly InstallerHardwareProfile _hw;

        public SetupWindow(bool uninstallMode)
        {
            _uninstallMode = uninstallMode;
            _hw = DetectLaptopCapabilitiesForInstaller();
            Title = _uninstallMode
                ? "Uninstall BladeControl"
                : string.Format("BladeControl Setup v{0}", SetupProgram.AppVersion);
            Width = 660;
            MinHeight = _uninstallMode ? 270 : 540;
            MaxHeight = 760;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = BgDark;
            FontFamily = new FontFamily("Segoe UI");
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TryLoadIcon();
            BuildUi();
        }

        private void TryLoadIcon()
        {
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                using (System.Drawing.Icon ico = System.Drawing.Icon.ExtractAssociatedIcon(exePath))
                {
                    if (ico != null)
                    {
                        using (MemoryStream ms = new MemoryStream())
                        {
                            ico.Save(ms);
                            ms.Position = 0;
                            Icon = BitmapFrame.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                        }
                    }
                }
            }
            catch { }
        }

        private void BuildUi()
        {
            DockPanel root = new DockPanel { Margin = new Thickness(20) };

            // Header
            StackPanel header = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            StackPanel titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(new Border
            {
                Width = 6,
                Height = 36,
                CornerRadius = new CornerRadius(3),
                Background = RazerGreen,
                Margin = new Thickness(0, 0, 12, 0)
            });
            StackPanel titleTexts = new StackPanel();
            titleTexts.Children.Add(new TextBlock
            {
                Text = _uninstallMode ? "UNINSTALL BLADECONTROL" : ("BLADECONTROL SETUP v" + SetupProgram.AppVersion),
                Foreground = TextMain,
                FontSize = 18,
                FontWeight = FontWeights.Bold
            });
            titleTexts.Children.Add(new TextBlock
            {
                Text = "Detected System: " + _hw.HostModel,
                Foreground = RazerGreen,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold
            });
            titleRow.Children.Add(titleTexts);
            header.Children.Add(titleRow);
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            // Footer buttons
            DockPanel footer = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            StackPanel btnStack = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            bool isUpgrade = !_uninstallMode && !string.IsNullOrWhiteSpace(SetupProgram.GetExistingInstallDir());
            string installedVer = SetupProgram.GetInstalledVersion();
            string primaryLabel;
            if (_uninstallMode) primaryLabel = "Uninstall Now";
            else if (!isUpgrade) primaryLabel = "Install v" + SetupProgram.AppVersion;
            else if (!string.IsNullOrEmpty(installedVer)) primaryLabel = string.Format("Upgrade v{0} → v{1}", installedVer, SetupProgram.AppVersion);
            else primaryLabel = "Upgrade to v" + SetupProgram.AppVersion;

            _secondaryBtn = MakeButton("Cancel", false, delegate { Close(); });
            _primaryBtn = MakeButton(primaryLabel, true, OnPrimaryClick);
            btnStack.Children.Add(_secondaryBtn);
            btnStack.Children.Add(_primaryBtn);
            DockPanel.SetDock(btnStack, Dock.Right);
            footer.Children.Add(btnStack);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            // Body card
            Border card = new Border
            {
                Background = BgCard,
                BorderBrush = BorderBr,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(18, 16, 18, 16)
            };
            StackPanel body = new StackPanel();

            if (_uninstallMode)
            {
                body.Children.Add(new TextBlock
                {
                    Text = "This will cleanly remove BladeControl, its shortcuts, and Windows startup entries from your " + _hw.HostModel + ".",
                    Foreground = TextSub,
                    FontSize = 12.5,
                    LineHeight = 18,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 12)
                });
                _purgeSettingsCheck = MakeCheck("Also delete saved profiles, fan curves & settings (%APPDATA%\\BladeControl)", false);
                body.Children.Add(_purgeSettingsCheck);
            }
            else
            {
                Border hwCard = new Border
                {
                    Background = BgSubCard,
                    BorderBrush = BorderBr,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(14, 11, 14, 11),
                    Margin = new Thickness(0, 0, 0, 12)
                };
                StackPanel hwSp = new StackPanel();
                hwSp.Children.Add(new TextBlock
                {
                    Text = "AUTO-DETECTED HARDWARE CAPABILITIES",
                    Foreground = RazerGreen,
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(0, 0, 0, 8)
                });
                Grid specGrid = new Grid();
                specGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(122) });
                specGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                AddSpecRow(specGrid, 0, "Processor & RAM", _hw.CpuAndRamSummary);
                AddSpecRow(specGrid, 1, "Graphics", _hw.GpuSummary);
                AddSpecRow(specGrid, 2, "Display Panel", _hw.DisplaySummary);
                AddSpecRow(specGrid, 3, "Native Audio", _hw.AudioSummary);
                hwSp.Children.Add(specGrid);
                hwCard.Child = hwSp;
                body.Children.Add(hwCard);

                body.Children.Add(new TextBlock
                {
                    Text = _hw.TailoredDescription,
                    Foreground = TextSub,
                    FontSize = 11.5,
                    LineHeight = 17,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(2, 0, 2, 14)
                });

                body.Children.Add(new TextBlock
                {
                    Text = "Installation Folder",
                    Foreground = TextMain,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 0, 0, 5)
                });

                Grid pathGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
                pathGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                pathGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                _pathBox = new TextBox
                {
                    Text = SetupProgram.GetExistingInstallDir() ?? SetupProgram.GetDefaultInstallDir(),
                    Background = BgDark,
                    Foreground = TextMain,
                    BorderBrush = BorderBr,
                    Padding = new Thickness(10, 7, 10, 7),
                    VerticalContentAlignment = VerticalAlignment.Center,
                    FontSize = 12
                };
                Grid.SetColumn(_pathBox, 0);
                pathGrid.Children.Add(_pathBox);

                Button browseBtn = MakeButton("Browse...", false, delegate
                {
                    using (System.Windows.Forms.FolderBrowserDialog dlg = new System.Windows.Forms.FolderBrowserDialog())
                    {
                        dlg.Description = "Choose installation folder for BladeControl";
                        dlg.SelectedPath = _pathBox.Text;
                        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                        {
                            string picked = dlg.SelectedPath.TrimEnd('\\', '/');
                            string leaf = Path.GetFileName(picked);
                            _pathBox.Text = string.Equals(leaf, SetupProgram.AppName, StringComparison.OrdinalIgnoreCase)
                                ? picked
                                : Path.Combine(picked, SetupProgram.AppName);
                        }
                    }
                });
                browseBtn.Margin = new Thickness(8, 0, 0, 0);
                Grid.SetColumn(browseBtn, 1);
                pathGrid.Children.Add(browseBtn);
                body.Children.Add(pathGrid);

                StackPanel optStack = new StackPanel { Margin = new Thickness(2, 0, 2, 4) };
                _deskCheck = MakeCheck("Create Desktop shortcut", true);
                _startCheck = MakeCheck("Create Start Menu shortcuts", true);
                _autoStartCheck = MakeCheck("Start BladeControl automatically with Windows (minimized to tray)", true);
                _launchCheck = MakeCheck("Launch BladeControl after installation finishes", true);
                optStack.Children.Add(_deskCheck);
                optStack.Children.Add(_startCheck);
                optStack.Children.Add(_autoStartCheck);
                optStack.Children.Add(_launchCheck);
                body.Children.Add(optStack);
            }

            _statusText = new TextBlock
            {
                Text = _uninstallMode ? "Ready to uninstall." : "Ready to install natively on Windows.",
                Foreground = TextSub,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 10, 2, 6)
            };
            body.Children.Add(_statusText);

            _progressBar = new ProgressBar
            {
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Height = 8,
                Background = BgDark,
                BorderBrush = BorderBr,
                Foreground = RazerGreen,
                Visibility = Visibility.Hidden
            };
            body.Children.Add(_progressBar);

            card.Child = body;
            root.Children.Add(card);
            Content = root;
        }

        private void OnPrimaryClick(object sender, RoutedEventArgs e)
        {
            if (_completed)
            {
                if (!_uninstallMode && _launchCheck != null && _launchCheck.IsChecked == true)
                {
                    string exe = Path.Combine(_pathBox.Text.Trim(), "BladeControl.exe");
                    if (File.Exists(exe))
                    {
                        try { Process.Start(exe); } catch { }
                    }
                }
                Close();
                return;
            }

            _primaryBtn.IsEnabled = false;
            _primaryBtn.Content = _uninstallMode ? "Uninstalling..." : "Installing...";
            _secondaryBtn.Visibility = Visibility.Collapsed;
            if (_progressBar != null) _progressBar.Visibility = Visibility.Visible;

            string dir = _uninstallMode ? "" : _pathBox.Text.Trim();
            bool desk = !_uninstallMode && _deskCheck.IsChecked == true;
            bool start = !_uninstallMode && _startCheck.IsChecked == true;
            bool autoStart = !_uninstallMode && _autoStartCheck.IsChecked == true;
            bool purgeSettings = _uninstallMode && _purgeSettingsCheck != null && _purgeSettingsCheck.IsChecked == true;

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Action<int, string> prog = delegate(int pct, string msg)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _progressBar.Value = pct;
                            _statusText.Text = msg;
                        }));
                    };

                    if (_uninstallMode) SetupProgram.PerformUninstall(prog, purgeSettings);
                    else SetupProgram.PerformInstall(dir, desk, start, autoStart, prog);

                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _completed = true;
                        _statusText.Foreground = RazerGreen;
                        _secondaryBtn.Visibility = Visibility.Collapsed;
                        _primaryBtn.Content = "Finish";
                        _primaryBtn.IsEnabled = true;
                    }));
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _statusText.Text = "Error: " + ex.Message;
                        _statusText.Foreground = new SolidColorBrush(Color.FromRgb(255, 77, 90));
                        _primaryBtn.Content = _uninstallMode ? "Retry Uninstall" : "Retry Install";
                        _primaryBtn.IsEnabled = true;
                        _secondaryBtn.Visibility = Visibility.Visible;
                        _secondaryBtn.IsEnabled = true;
                    }));
                }
            });
        }

        private static void AddSpecRow(Grid grid, int rowIdx, string label, string value)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            TextBlock lbl = new TextBlock
            {
                Text = label,
                Foreground = TextSub,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 2, 10, 2),
                VerticalAlignment = VerticalAlignment.Top
            };
            TextBlock val = new TextBlock
            {
                Text = value ?? "",
                Foreground = TextMain,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 2),
                VerticalAlignment = VerticalAlignment.Top
            };
            Grid.SetRow(lbl, rowIdx); Grid.SetColumn(lbl, 0);
            Grid.SetRow(val, rowIdx); Grid.SetColumn(val, 1);
            grid.Children.Add(lbl);
            grid.Children.Add(val);
        }

        private static InstallerHardwareProfile DetectLaptopCapabilitiesForInstaller()
        {
            InstallerHardwareProfile hw = new InstallerHardwareProfile();
            hw.HostModel = DetectHostModelForInstaller();

            string cpu = "Multi-Core Processor";
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", false))
                {
                    if (k != null)
                    {
                        object n = k.GetValue("ProcessorNameString");
                        if (n != null && !string.IsNullOrWhiteSpace(n.ToString())) cpu = n.ToString().Trim();
                    }
                }
            }
            catch { }

            int ramGb = 0;
            try
            {
                MEMORYSTATUSEX ms = new MEMORYSTATUSEX();
                ms.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref ms)) ramGb = (int)Math.Round(ms.ullTotalPhys / 1073741824.0);
            }
            catch { }
            hw.CpuAndRamSummary = ramGb > 0 ? string.Format("{0} · {1} GB RAM", cpu, ramGb) : cpu;

            string dGpu = "", iGpu = "";
            try
            {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}", false))
                {
                    if (cls != null)
                    {
                        foreach (string sub in cls.GetSubKeyNames())
                        {
                            if (sub.Length != 4) continue;
                            using (RegistryKey sk = cls.OpenSubKey(sub, false))
                            {
                                if (sk == null) continue;
                                string desc = ((sk.GetValue("DriverDesc") as string) ?? "").Trim();
                                if (string.IsNullOrEmpty(desc)) continue;
                                if (desc.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0) dGpu = desc;
                                else if (desc.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         desc.IndexOf("Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         desc.IndexOf("AMD Radeon Graphics", StringComparison.OrdinalIgnoreCase) >= 0) iGpu = desc;
                                else if (string.IsNullOrEmpty(dGpu) && desc.IndexOf("Radeon RX", StringComparison.OrdinalIgnoreCase) >= 0) dGpu = desc;
                            }
                        }
                    }
                }
            }
            catch { }

            bool hybrid = !string.IsNullOrEmpty(iGpu) && !string.IsNullOrEmpty(dGpu);
            if (hybrid) hw.GpuSummary = string.Format("Hybrid: {0} (iGPU) + {1} (dGPU)", ShortenGpuName(iGpu), ShortenGpuName(dGpu));
            else if (!string.IsNullOrEmpty(dGpu)) hw.GpuSummary = dGpu;
            else if (!string.IsNullOrEmpty(iGpu)) hw.GpuSummary = iGpu;
            else hw.GpuSummary = "Auto-Detected Graphics Adapter";

            int w = 0, h = 0, minHz = 60, maxHz = 60;
            try
            {
                DEVMODE cur = new DEVMODE();
                cur.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                if (EnumDisplaySettingsEx(null, -1, ref cur, 0))
                {
                    w = cur.dmPelsWidth; h = cur.dmPelsHeight;
                    minHz = cur.dmDisplayFrequency; maxHz = cur.dmDisplayFrequency;
                    DEVMODE dm = new DEVMODE();
                    dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                    int i = 0;
                    while (EnumDisplaySettingsEx(null, i++, ref dm, 0))
                    {
                        if (dm.dmPelsWidth == w && dm.dmPelsHeight == h && dm.dmBitsPerPel == cur.dmBitsPerPel && dm.dmDisplayFrequency >= 48)
                        {
                            if (dm.dmDisplayFrequency < minHz) minHz = dm.dmDisplayFrequency;
                            if (dm.dmDisplayFrequency > maxHz) maxHz = dm.dmDisplayFrequency;
                        }
                    }
                }
            }
            catch { }

            bool isOled = false;
            string panelType = "IPS LCD";
            string panelModel = "";
            try
            {
                using (RegistryKey disp = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\DISPLAY", false))
                {
                    if (disp != null)
                    {
                        bool found = false;
                        foreach (string mon in disp.GetSubKeyNames())
                        {
                            if (found) break;
                            using (RegistryKey mk = disp.OpenSubKey(mon, false))
                            {
                                if (mk == null) continue;
                                foreach (string inst in mk.GetSubKeyNames())
                                {
                                    using (RegistryKey dp = mk.OpenSubKey(inst + @"\Device Parameters", false))
                                    {
                                        if (dp == null) continue;
                                        byte[] edid = dp.GetValue("EDID") as byte[];
                                        if (edid == null || edid.Length < 128) continue;
                                        int[] offs = new int[] { 54, 72, 90, 108 };
                                        foreach (int off in offs)
                                        {
                                            if (off + 18 <= edid.Length && edid[off] == 0 && edid[off + 1] == 0 && edid[off + 2] == 0 &&
                                                (edid[off + 3] == 0xFC || edid[off + 3] == 0xFE))
                                            {
                                                string s = Encoding.ASCII.GetString(edid, off + 5, 13).Trim('\0', '\r', '\n', ' ');
                                                if (!string.IsNullOrWhiteSpace(s) && string.IsNullOrWhiteSpace(panelModel)) panelModel = s;
                                            }
                                        }
                                        string comb = (mon + " " + panelModel).ToUpperInvariant();
                                        isOled = comb.IndexOf("OLED", StringComparison.OrdinalIgnoreCase) >= 0
                                            || comb.IndexOf("AMOLED", StringComparison.OrdinalIgnoreCase) >= 0
                                            || comb.IndexOf("ATNA", StringComparison.OrdinalIgnoreCase) >= 0
                                            || mon.StartsWith("SDC41", StringComparison.OrdinalIgnoreCase)
                                            || mon.StartsWith("SDC42", StringComparison.OrdinalIgnoreCase);
                                        bool isMiniLed = comb.IndexOf("MINILED", StringComparison.OrdinalIgnoreCase) >= 0
                                            || comb.IndexOf("B160QAN02", StringComparison.OrdinalIgnoreCase) >= 0;
                                        panelType = isOled ? "OLED" : (isMiniLed ? "Mini-LED IPS" : "IPS LCD");
                                        if (string.IsNullOrWhiteSpace(panelModel)) panelModel = mon;
                                        found = true;
                                        break;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            string hzText = maxHz > minHz ? string.Format("{0}Hz / {1}Hz", minHz, maxHz) : (maxHz + "Hz");
            string resText = (w > 0 && h > 0) ? string.Format("{0}x{1} @ {2}", w, h, hzText) : hzText;
            hw.DisplaySummary = !string.IsNullOrWhiteSpace(panelModel)
                ? string.Format("{0} · {1} ({2})", resText, panelType, panelModel)
                : string.Format("{0} · {1}", resText, panelType);

            bool hasThx = Directory.Exists(@"C:\Program Files\THX") || Directory.Exists(@"C:\ProgramData\THX") || RegKeyExists(@"SOFTWARE\THX\THXSpatialAudio");
            bool hasDolby = Directory.Exists(@"C:\Program Files\Dolby") || RegKeyExists(@"SOFTWARE\Dolby");
            bool hasDts = Directory.Exists(@"C:\Program Files\DTS") || RegKeyExists(@"SOFTWARE\DTS");
            string drc = "";
            if (hasThx)
            {
                try
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\THX\THXSpatialAudio", false))
                    {
                        if (k != null && k.GetValue("DRCFeature") != null) drc = k.GetValue("DRCFeature").ToString().Trim();
                    }
                }
                catch { }
            }

            List<string> audList = new List<string>();
            if (hasThx) audList.Add(string.IsNullOrEmpty(drc) ? "THX Spatial Audio APO" : ("THX Spatial Audio APO (" + drc + " Smart Amp)"));
            if (hasDolby) audList.Add("Dolby Atmos");
            if (hasDts) audList.Add("DTS:X Spatial");
            audList.Add("Windows Sonic");
            hw.AudioSummary = string.Join(" · ", audList.ToArray());

            string gpuDesc = hybrid ? ("iGPU/dGPU mode switching & " + ShortenGpuName(dGpu) + " tuning")
                : (!string.IsNullOrEmpty(dGpu) ? (ShortenGpuName(dGpu) + " power & clock tuning") : "live GPU thermal telemetry");
            string dispDesc = string.Format("{0} display switching & {1}-calibrated color profiles", hzText, isOled ? "OLED" : "IPS");
            string audDesc = hasThx ? "THX Spatial Audio, 10-Band OEM Equalizer & MaxAudio Volume Boost"
                : (hasDolby ? "Dolby Atmos Spatial & Native Audio Control" : "Windows Sonic Spatial & Native WASAPI Mixer");
            hw.TailoredDescription = string.Format(
                "Auto-configured for your hardware: live thermal telemetry & fan curves, {0}, {1}, {2}, Battery Health Optimizer, Per-Key Chroma Studio, and System Tools.",
                gpuDesc, dispDesc, audDesc);
            return hw;
        }

        private static bool RegKeyExists(string path)
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(path, false)) return k != null;
            }
            catch { return false; }
        }

        private static string ShortenGpuName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "";
            return name.Replace("NVIDIA GeForce ", "").Replace(" Laptop GPU", "").Replace("(R)", "").Replace("(TM)", "").Trim();
        }

        private static string DetectHostModelForInstaller()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS", false))
                {
                    if (k != null)
                    {
                        string prod = k.GetValue("SystemProductName") != null ? k.GetValue("SystemProductName").ToString().Trim() : "";
                        string sku = k.GetValue("SystemSKU") != null ? k.GetValue("SystemSKU").ToString().Trim() : "";
                        if (!string.IsNullOrWhiteSpace(prod) && !string.IsNullOrWhiteSpace(sku))
                            return string.Format("{0} ({1})", prod, sku);
                        if (!string.IsNullOrWhiteSpace(prod)) return prod;
                    }
                }
            }
            catch { }
            return "Universal Razer Blade Family";
        }

        private static CheckBox MakeCheck(string label, bool isChecked)
        {
            return new CheckBox
            {
                Content = new TextBlock { Text = label, Foreground = TextMain, FontSize = 12, TextWrapping = TextWrapping.Wrap },
                IsChecked = isChecked,
                Foreground = TextMain,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 4)
            };
        }

        private static ControlTemplate BuildFlatButtonTemplate()
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            border.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
            border.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = RelativeSource.TemplatedParent });
            border.SetBinding(Border.BorderThicknessProperty, new Binding("BorderThickness") { RelativeSource = RelativeSource.TemplatedParent });
            border.SetBinding(Border.PaddingProperty, new Binding("Padding") { RelativeSource = RelativeSource.TemplatedParent });

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);
            tpl.VisualTree = border;

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.88));
            tpl.Triggers.Add(hover);

            Trigger dis = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            dis.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45));
            tpl.Triggers.Add(dis);
            return tpl;
        }

        private static Button MakeButton(string text, bool primary, RoutedEventHandler onClick)
        {
            Button btn = new Button
            {
                Content = text,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(14, 7, 14, 7),
                Margin = new Thickness(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                Foreground = primary ? BgDark : TextMain,
                Background = primary ? RazerGreen : BgCard,
                BorderBrush = primary ? RazerGreen : BorderBr,
                BorderThickness = new Thickness(1),
                Template = FlatSetupButtonTemplate
            };
            if (onClick != null) btn.Click += onClick;
            return btn;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool EnumDisplaySettingsEx(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode, int dwFlags);
    }
}
