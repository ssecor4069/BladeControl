using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BladeControl.Hardware;
using BladeControl.Models;
using BladeControl.Services;

namespace BladeControl.UI
{
    public partial class MainWindow : Window
    {
        private readonly ProfileManager _profiles;
        private readonly RazerHidController _razer;
        private readonly NvmlGpuService _gpu;
        private readonly DisplayController _display;
        private readonly SystemMonitorService _sysMon;
        private readonly PowerTweakService _power;
        private readonly AudioController _audio;
        private readonly FanCurveEngine _fanCurve;
        private readonly BatteryCalibrationService _battCal;
        private readonly SystemToolsService _sysTools;
        private readonly UpdateService _updater;

        private readonly List<DiagnosticLogEntry> _logs = new List<DiagnosticLogEntry>();
        private readonly Dictionary<string, UIElement> _pageCache = new Dictionary<string, UIElement>();
        private readonly Dictionary<string, Button> _navButtons = new Dictionary<string, Button>();

        private DispatcherTimer _pollTimer;
        private DispatcherTimer _toastTimer;
        private int _pollBusy;
        private bool _exiting;
        private bool _inTrayMode;
        private bool? _lastPluggedIn;
        private bool _cachedSynapseRunning;
        private DateTime _lastSynapseCheckUtc = DateTime.MinValue;
        private TelemetrySnapshot _lastSnap;
        private string _activePageKey = "Dashboard";

        private ContentControl _pageHost;
        private Border _toastBorder;
        private TextBlock _toastText;
        private TextBlock _chipGpuVal;
        private TextBlock _chipCpuVal;
        private TextBlock _chipPanelVal;
        private TextBlock _chipBattVal;
        private TextBlock _sidebarEcStatusVal;
        private Border _sidebarEcDot;
        private Button _topBtnMaxHz;
        private Button _topBtnMinHz;
        private Button _topBtnMaxCool;
        private Button _topBtnGpuMode;
        private int _detectedMinHz = 60;
        private int _detectedMaxHz = 240;
        private System.Windows.Forms.NotifyIcon _trayIcon;

        public MainWindow()
        {
            _profiles = new ProfileManager();
            Theme.ApplyTheme(_profiles.Settings.UiLightMode, _profiles.Settings.UiGlassTransparency, _profiles.Settings.UiColorTheme);

            _razer = new RazerHidController(AddLog);
            _gpu = new NvmlGpuService(AddLog);
            _display = new DisplayController(AddLog);
            _sysMon = new SystemMonitorService(AddLog);
            _power = new PowerTweakService(AddLog);
            _audio = new AudioController(AddLog);
            _fanCurve = new FanCurveEngine(AddLog);
            _battCal = new BatteryCalibrationService(AddLog, ShowTrayNotification);
            _sysTools = new SystemToolsService(AddLog);
            _updater = new UpdateService(AddLog);

            _audio.LoadFromSettings(_profiles.Settings);
            _audio.ApplyHardwareApoProfile();
            _gpu.LoadSavedRoutingMode(_profiles.Settings.GpuRoutingMode);
            if (_profiles.Settings.DisplayColorProfile != _display.ActiveColorProfile)
                _display.ApplyColorProfile(_profiles.Settings.DisplayColorProfile);

            List<int> hzList = _display.GetSupportedRefreshRatesForCurrentResolution();
            int minHz = hzList.Count > 0 ? hzList[0] : 60;
            int maxHz = hzList.Count > 0 ? hzList[hzList.Count - 1] : 240;
            _detectedMinHz = minHz;
            _detectedMaxHz = maxHz;
            _profiles.SynchronizeWithHardware(_razer.Capabilities, _audio.Capabilities,
                minHz, maxHz, _gpu.MinPowerLimitW, _gpu.MaxPowerLimitW, _gpu.DefaultPowerLimitW);

            Title = "BladeControl v" + UpdateService.CurrentVersion + " — " + _razer.Capabilities.ModelDisplayName;
            Width = 1180;
            Height = 780;
            MinWidth = 980;
            MinHeight = 640;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = Theme.MainFont;

            TryLoadWindowIcon();
            BuildShellLayout();
            InitializeTrayIcon();

            SourceInitialized += delegate { Theme.ApplyWindowBackdrop(this); };

            _pollTimer = new DispatcherTimer();
            _pollTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(500, _profiles.Settings.PollingIntervalMs));
            _pollTimer.Tick += delegate { TriggerTelemetryPoll(); };
            _pollTimer.Start();

            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
            _toastTimer.Tick += delegate
            {
                _toastTimer.Stop();
                if (_toastBorder != null) _toastBorder.Visibility = Visibility.Collapsed;
            };

            SelectPage("Dashboard");
            TriggerTelemetryPoll();
        }

        private void TryLoadWindowIcon()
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

        private void BuildShellLayout()
        {
            Background = Theme.BgWindow;
            Grid root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(232) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left Sidebar
            Border sideBorder = new Border
            {
                Background = Theme.BgSidebar,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(12, 16, 12, 12)
            };
            DockPanel sideDock = new DockPanel();

            StackPanel brand = new StackPanel { Margin = new Thickness(4, 0, 4, 16) };
            Grid brandRow = new Grid();
            brandRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            brandRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Border brandBar = new Border
            {
                Width = 4,
                Height = 28,
                CornerRadius = new CornerRadius(2),
                Background = Theme.Accent,
                Margin = new Thickness(0, 1, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            StackPanel brandText = new StackPanel();
            brandText.Children.Add(new TextBlock
            {
                Text = "BLADECONTROL v" + UpdateService.CurrentVersion,
                Foreground = Theme.TextMain,
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            string shortGpu = BladeHardwareDetector.FormatShortGpuTag(_gpu.HasDiscreteGpu ? _gpu.DiscreteGpuName : (_gpu.IntegratedGpuName ?? "Graphics"));
            brandText.Children.Add(new TextBlock
            {
                Text = _razer.Capabilities.ShortBadgeName + " · " + shortGpu,
                Foreground = Theme.Accent,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(brandBar, 0);
            Grid.SetColumn(brandText, 1);
            brandRow.Children.Add(brandBar);
            brandRow.Children.Add(brandText);
            brand.Children.Add(brandRow);
            DockPanel.SetDock(brand, Dock.Top);
            sideDock.Children.Add(brand);

            // Commercial RAZER EC LINK Status Footer
            Border ecCard = new Border
            {
                Background = Theme.BgInput,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 10, 0, 2)
            };
            StackPanel ecStack = new StackPanel();
            StackPanel ecHdr = new StackPanel { Orientation = Orientation.Horizontal };
            _sidebarEcDot = new Border
            {
                Width = 7,
                Height = 7,
                CornerRadius = new CornerRadius(3.5),
                Background = _razer.IsConnected ? Theme.Accent : Theme.WarnBrush,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            ecHdr.Children.Add(_sidebarEcDot);
            ecHdr.Children.Add(new TextBlock
            {
                Text = "RAZER EC LINK",
                Foreground = Theme.TextSub,
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            });
            ecStack.Children.Add(ecHdr);
            _sidebarEcStatusVal = new TextBlock
            {
                Text = _razer.Capabilities.ShortBadgeName + (_razer.IsConnected ? " (HID)" : " (Preview)"),
                Foreground = _razer.IsConnected ? Theme.Accent : Theme.WarnBrush,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 4, 0, 0)
            };
            ecStack.Children.Add(_sidebarEcStatusVal);
            ecCard.Child = ecStack;
            DockPanel.SetDock(ecCard, Dock.Bottom);
            sideDock.Children.Add(ecCard);

            // Compact Live Theme & Glass Quick Switcher (1-click access from every tab)
            Border themeCard = new Border
            {
                Background = Theme.BgInput,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 8, 0, 0)
            };
            StackPanel themeStack = new StackPanel();
            DockPanel themeHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            TextBlock themeNameLbl = new TextBlock
            {
                Text = Theme.FormatColorThemeName(Theme.ActiveColorTheme),
                Foreground = Theme.Accent,
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(themeNameLbl, Dock.Right);
            themeHdr.Children.Add(themeNameLbl);
            themeHdr.Children.Add(new TextBlock
            {
                Text = "THEME",
                Foreground = Theme.TextSub,
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            });
            themeStack.Children.Add(themeHdr);

            WrapPanel swatchRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 7) };
            foreach (AppColorTheme th in Enum.GetValues(typeof(AppColorTheme)))
            {
                AppColorTheme cap = th;
                bool isAct = Theme.ActiveColorTheme == cap;
                Color c = Theme.GetColorThemeSwatch(cap, Theme.IsLightMode);
                SolidColorBrush swBr = new SolidColorBrush(c);
                swBr.Freeze();
                Button swBtn = new Button
                {
                    Width = 18,
                    Height = 18,
                    Margin = new Thickness(0, 0, 5, 4),
                    Background = swBr,
                    BorderBrush = isAct ? (Theme.IsLightMode ? Brushes.Black : Brushes.White) : Theme.BorderBrush,
                    BorderThickness = new Thickness(isAct ? 2 : 1),
                    Cursor = Cursors.Hand,
                    Template = Theme.SharedRoundSwatchTemplate,
                    ToolTip = "Theme: " + Theme.FormatColorThemeName(cap)
                };
                swBtn.Click += delegate
                {
                    ToggleAppearance(Theme.IsLightMode, Theme.IsGlassEnabled, cap);
                    ShowToast("Theme -> " + Theme.FormatColorThemeName(cap));
                };
                swatchRow.Children.Add(swBtn);
            }
            themeStack.Children.Add(swatchRow);

            Grid modeRow = new Grid();
            modeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            modeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            modeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Button modeToggleBtn = Theme.CreateActionButton(Theme.IsLightMode ? "Light" : "Dark", false, delegate
            {
                bool nextLight = !Theme.IsLightMode;
                ToggleAppearance(nextLight, Theme.IsGlassEnabled, Theme.ActiveColorTheme);
                ShowToast("Appearance -> " + (nextLight ? "Light Mode" : "Dark Mode"));
            });
            modeToggleBtn.MinHeight = 24;
            modeToggleBtn.Padding = new Thickness(6, 2, 6, 2);
            modeToggleBtn.FontSize = 10.5;
            modeToggleBtn.Margin = new Thickness(0);
            modeToggleBtn.ToolTip = "Toggle Dark / Light surface theme";
            Theme.StylePillButton(modeToggleBtn, Theme.IsLightMode);

            Button glassToggleBtn = Theme.CreateActionButton(Theme.IsGlassEnabled ? "Glass: ON" : "Glass: OFF", false, delegate
            {
                bool nextGlass = !Theme.IsGlassEnabled;
                ToggleAppearance(Theme.IsLightMode, nextGlass, Theme.ActiveColorTheme);
                ShowToast("Acrylic Glass -> " + (nextGlass ? "ON" : "OFF"));
            });
            glassToggleBtn.MinHeight = 24;
            glassToggleBtn.Padding = new Thickness(6, 2, 6, 2);
            glassToggleBtn.FontSize = 10.5;
            glassToggleBtn.Margin = new Thickness(0);
            glassToggleBtn.ToolTip = "Toggle Windows 11 Acrylic Glass translucency";
            Theme.StylePillButton(glassToggleBtn, Theme.IsGlassEnabled);

            Grid.SetColumn(modeToggleBtn, 0);
            Grid.SetColumn(glassToggleBtn, 2);
            modeRow.Children.Add(modeToggleBtn);
            modeRow.Children.Add(glassToggleBtn);
            themeStack.Children.Add(modeRow);
            themeCard.Child = themeStack;
            DockPanel.SetDock(themeCard, Dock.Bottom);
            sideDock.Children.Add(themeCard);

            ScrollViewer navScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            StackPanel navStack = new StackPanel();
            _navButtons.Clear();
            string gpuSub = (_gpu.HasDiscreteGpu ? shortGpu : "Integrated GPU") + " Tweaks";
            string dispSub = (_detectedMaxHz > 0 ? (_detectedMaxHz + "Hz Panel") : "Display Panel") + (_display.SupportsInternalBrightness ? " & Brightness" : " & Color LUT");
            string audioSub = _audio.Capabilities.SupportsThxSpatial ? "THX Spatial & Native Audio"
                : (_audio.HasRealtekApo ? "Realtek 10-Band EQ & APO"
                : (_audio.HasMicrosoftHomeTheaterApo ? "Home Theater FX & Spatial"
                : (_audio.Capabilities.SupportsDolbyAtmos ? "Dolby Atmos & Native Audio" : "Native Windows Audio & EQ")));
            bool hasBatteryNav = _sysMon.ReadBatteryTelemetry().Present || _razer.IsConnected || _razer.Capabilities.IsRazerLaptop;
            string battSub = hasBatteryNav ? "BHO Charge Limit & Power" : "Power Plans & Efficiency";
            string chromaSub = _razer.Capabilities.SupportsLidLogo ? "Keyboard RGB & Lid Logo" : "Keyboard RGB Lighting";
            AddNavItem(navStack, "Dashboard", "", "Overview & Live Charts");
            AddNavItem(navStack, "Performance", "", "Fans, Curves & CPU Boost");
            AddNavItem(navStack, "GPU", "", gpuSub);
            AddNavItem(navStack, "Display", "", dispSub);
            AddNavItem(navStack, "Audio", "", audioSub);
            AddNavItem(navStack, "Battery", "", battSub);
            AddNavItem(navStack, "Tools", "", "Disk Cleaner, SSD Trim & RAM");
            AddNavItem(navStack, "Chroma", "", chromaSub);
            AddNavItem(navStack, "Profiles", "", "Profiles & App Settings");
            navScroll.Content = navStack;
            sideDock.Children.Add(navScroll);

            sideBorder.Child = sideDock;
            Grid.SetColumn(sideBorder, 0);
            root.Children.Add(sideBorder);

            // Right Content Area
            Grid rightGrid = new Grid();
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Border topBar = new Border
            {
                Background = Theme.BgSidebar,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(16, 9, 16, 9)
            };
            DockPanel topDock = new DockPanel();
            StackPanel quickToggles = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };

            int curHz = _display.GetCurrentDisplayMode().RefreshRateHz;
            _topBtnMaxHz = null;
            _topBtnMinHz = null;
            _topBtnMaxCool = null;
            _topBtnGpuMode = null;

            if (_detectedMaxHz > 0)
            {
                int capMax = _detectedMaxHz;
                _topBtnMaxHz = Theme.CreateActionButton(capMax + " Hz", curHz == capMax, delegate
                {
                    ApplyQuickRefreshRate(capMax);
                });
                _topBtnMaxHz.MinHeight = 27;
                _topBtnMaxHz.Padding = new Thickness(10, 4, 10, 4);
                _topBtnMaxHz.FontSize = 11;
                _topBtnMaxHz.Margin = new Thickness(0, 0, 6, 0);
                _topBtnMaxHz.ToolTip = "Switch primary display to " + capMax + " Hz";
                quickToggles.Children.Add(_topBtnMaxHz);
            }

            if (_detectedMinHz > 0 && _detectedMinHz != _detectedMaxHz)
            {
                int capMin = _detectedMinHz;
                _topBtnMinHz = Theme.CreateActionButton(capMin + " Hz", curHz == capMin, delegate
                {
                    ApplyQuickRefreshRate(capMin);
                });
                _topBtnMinHz.MinHeight = 27;
                _topBtnMinHz.Padding = new Thickness(10, 4, 10, 4);
                _topBtnMinHz.FontSize = 11;
                _topBtnMinHz.Margin = new Thickness(0, 0, 6, 0);
                _topBtnMinHz.ToolTip = "Switch primary display to " + capMin + " Hz (battery saver)";
                quickToggles.Children.Add(_topBtnMinHz);
            }

            if (_razer.Capabilities.SupportsCustomFanRpm)
            {
                bool maxCoolOn = _razer.IsManualFanActive && _razer.TargetManualRpm >= _razer.Capabilities.MaxFanRpm - 100;
                _topBtnMaxCool = Theme.CreateActionButton("Max Cool", maxCoolOn, delegate
                {
                    int maxRpm = _razer.Capabilities.MaxFanRpm;
                    bool isCurrentlyMax = _razer.IsManualFanActive && _razer.TargetManualRpm >= maxRpm - 100;
                    _profiles.Settings.CustomFanCurveEnabled = false;
                    _profiles.Save();
                    if (_curveToggle != null) _curveToggle.SetCheckedSilent(false);
                    _fanCurve.Reset();
                    if (isCurrentlyMax)
                    {
                        _razer.SetAutoFans();
                        HighlightFanPreset("Auto");
                        SyncTopQuickToggles();
                        ShowToast("Max Cool disengaged: Fans returned to Auto EC.");
                    }
                    else
                    {
                        _razer.SetManualFanRpm(maxRpm);
                        _suppressPerfUiEvents = true;
                        try
                        {
                            if (_manualFanDial != null && maxRpm >= _manualFanDial.Minimum && maxRpm <= _manualFanDial.Maximum)
                                _manualFanDial.SetValueSilent(maxRpm);
                            if (_manualFanLabel != null) _manualFanLabel.Text = "Manual Fan Speed Target: " + maxRpm + " RPM";
                        }
                        finally { _suppressPerfUiEvents = false; }
                        HighlightFanPreset("Max");
                        SyncTopQuickToggles();
                        ShowToast(string.Format("Max Cool engaged: Fans set to {0} RPM.", maxRpm));
                    }
                });
                _topBtnMaxCool.MinHeight = 27;
                _topBtnMaxCool.Padding = new Thickness(10, 4, 10, 4);
                _topBtnMaxCool.FontSize = 11;
                _topBtnMaxCool.Margin = new Thickness(0, 0, 6, 0);
                _topBtnMaxCool.ToolTip = string.Format("Toggle Max Cool ({0} RPM) vs Auto EC fans", _razer.Capabilities.MaxFanRpm);
                quickToggles.Children.Add(_topBtnMaxCool);
            }

            if (_gpu.HasDiscreteGpu && _gpu.HasIntegratedGpu)
            {
                _topBtnGpuMode = Theme.CreateActionButton(
                    "GPU: " + NvmlGpuService.FormatRoutingModeShort(_gpu.CurrentRoutingMode),
                    _gpu.CurrentRoutingMode != GpuRoutingMode.HybridOptimus,
                    delegate
                    {
                        GpuRoutingMode next = _gpu.CurrentRoutingMode == GpuRoutingMode.HybridOptimus
                            ? GpuRoutingMode.IntegratedEco
                            : (_gpu.CurrentRoutingMode == GpuRoutingMode.IntegratedEco
                                ? GpuRoutingMode.DiscretePerformance
                                : GpuRoutingMode.HybridOptimus);
                        ApplyGpuRoutingModeFromUi(next);
                    });
                _topBtnGpuMode.MinHeight = 27;
                _topBtnGpuMode.Padding = new Thickness(10, 4, 10, 4);
                _topBtnGpuMode.FontSize = 11;
                _topBtnGpuMode.Margin = new Thickness(0, 0, 0, 0);
                _topBtnGpuMode.ToolTip = "Cycle GPU Routing Mode (Hybrid / iGPU Eco / dGPU Max)";
                quickToggles.Children.Add(_topBtnGpuMode);
            }

            DockPanel.SetDock(quickToggles, Dock.Right);
            topDock.Children.Add(quickToggles);

            WrapPanel chips = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            chips.Children.Add(CreateStatusChip("GPU", out _chipGpuVal, Theme.Accent));
            chips.Children.Add(CreateStatusChip("CPU", out _chipCpuVal, Theme.InfoBrush));
            chips.Children.Add(CreateStatusChip("PANEL", out _chipPanelVal, Theme.PurpleBrush));
            chips.Children.Add(CreateStatusChip("BATT", out _chipBattVal, Theme.WarnBrush));
            topDock.Children.Add(chips);
            topBar.Child = topDock;
            Grid.SetRow(topBar, 0);
            rightGrid.Children.Add(topBar);

            Grid hostWrap = new Grid();
            ScrollViewer pageScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(24, 18, 24, 24)
            };
            _pageHost = new ContentControl();
            pageScroll.Content = _pageHost;
            hostWrap.Children.Add(pageScroll);

            StackPanel toastRow = new StackPanel { Orientation = Orientation.Horizontal };
            toastRow.Children.Add(new Border
            {
                Width = 4,
                CornerRadius = new CornerRadius(2),
                Background = Theme.Accent,
                Margin = new Thickness(0, 0, 10, 0)
            });
            _toastText = new TextBlock { Foreground = Theme.TextMain, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            toastRow.Children.Add(_toastText);
            _toastBorder = new Border
            {
                Background = Theme.BgCard,
                BorderBrush = Theme.Accent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 9, 16, 9),
                Margin = new Thickness(0, 0, 24, 18),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Effect = Theme.CreateSoftShadow(),
                Visibility = Visibility.Collapsed,
                Child = toastRow
            };
            hostWrap.Children.Add(_toastBorder);

            Grid.SetRow(hostWrap, 1);
            rightGrid.Children.Add(hostWrap);

            Grid.SetColumn(rightGrid, 1);
            root.Children.Add(rightGrid);
            Content = root;
        }

        private void AddNavItem(StackPanel parent, string key, string iconGlyph, string subtitle)
        {
            StackPanel sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(new TextBlock { Text = key, FontSize = 13, FontWeight = FontWeights.SemiBold });
            sp.Children.Add(new TextBlock { Text = subtitle, FontSize = 10, Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis });

            Button btn = new Button
            {
                Content = sp,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(12, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 5),
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
                Foreground = Theme.TextSub,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Template = Theme.SharedButtonTemplate
            };
            string k = key;
            btn.Click += delegate { SelectPage(k); };
            _navButtons[key] = btn;
            parent.Children.Add(btn);
        }

        private static Border CreateStatusChip(string label, out TextBlock valueText, Brush dotBrush)
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new Border
            {
                Width = 6,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = dotBrush,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            sp.Children.Add(new TextBlock
            {
                Text = label + " ",
                Foreground = Theme.TextSub,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            valueText = new TextBlock
            {
                Text = "--",
                Foreground = Theme.TextMain,
                FontSize = 11,
                FontFamily = Theme.MonoFont,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            sp.Children.Add(valueText);
            return new Border
            {
                Background = Theme.BgInput,
                BorderBrush = Theme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                MinHeight = 27,
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = sp
            };
        }

        private void SelectPage(string key)
        {
            _activePageKey = key;
            foreach (KeyValuePair<string, Button> kv in _navButtons)
            {
                bool active = kv.Key == key;
                kv.Value.Background = active ? Theme.AccentSoft : Brushes.Transparent;
                kv.Value.BorderBrush = active ? Theme.Accent : Brushes.Transparent;
                kv.Value.Foreground = active ? Theme.Accent : Theme.TextSub;
            }
            _pageHost.Content = GetOrCreatePage(key);
            if (_lastSnap != null) UpdatePageMetrics(_lastSnap);
        }

        private UIElement GetOrCreatePage(string key)
        {
            UIElement page;
            if (_pageCache.TryGetValue(key, out page)) return page;
            switch (key)
            {
                case "Dashboard": page = BuildDashboardPage(); break;
                case "Performance": page = BuildPerformancePage(); break;
                case "GPU": page = BuildGpuPage(); break;
                case "Display": page = BuildDisplayPage(); break;
                case "Audio": page = BuildAudioPage(); break;
                case "Battery": page = BuildBatteryPage(); break;
                case "Tools": page = BuildToolsPage(); break;
                case "Chroma": page = BuildChromaPage(); break;
                case "Profiles": page = BuildProfilesPage(); break;
                default: page = BuildDashboardPage(); break;
            }
            _pageCache[key] = page;
            return page;
        }

        private void ToggleAppearance(bool lightMode, bool glassEnabled, AppColorTheme colorTheme)
        {
            _profiles.Settings.UiLightMode = lightMode;
            _profiles.Settings.UiGlassTransparency = glassEnabled;
            _profiles.Settings.UiColorTheme = colorTheme;
            _profiles.Save();
            Theme.ApplyTheme(lightMode, glassEnabled, colorTheme);
            ClearCachedPagesAndReferences();
            BuildShellLayout();
            Theme.ApplyWindowBackdrop(this);
            SelectPage(_activePageKey);
        }

        private void ClearCachedPagesAndReferences()
        {
            _pageCache.Clear();
            ClearPageFieldReferences();
        }

        private bool IsSynapseRunningCached()
        {
            DateTime now = DateTime.UtcNow;
            if ((now - _lastSynapseCheckUtc).TotalSeconds < 10.0) return _cachedSynapseRunning;
            _lastSynapseCheckUtc = now;
            _cachedSynapseRunning = IsAnyProcessRunning("Razer Synapse 3") || IsAnyProcessRunning("RazerCentralService");
            return _cachedSynapseRunning;
        }

        private static bool IsAnyProcessRunning(string processName)
        {
            Process[] procs = null;
            try
            {
                procs = Process.GetProcessesByName(processName);
                return procs != null && procs.Length > 0;
            }
            catch { return false; }
            finally
            {
                if (procs != null)
                {
                    foreach (Process p in procs)
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
            }
        }

        private void TriggerTelemetryPoll()
        {
            if (_exiting) return;
            if (Interlocked.CompareExchange(ref _pollBusy, 1, 0) != 0) return;
            bool backgroundOnly = _inTrayMode;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    TelemetrySnapshot snap = new TelemetrySnapshot();
                    snap.Timestamp = DateTime.Now;
                    snap.SystemModel = _sysMon.SystemModel;
                    snap.Cpu = _sysMon.ReadCpuTelemetry();
                    snap.Gpu = _gpu.ReadTelemetry(snap.Cpu.TemperatureC, snap.Cpu.TempSource);
                    snap.Battery = _sysMon.ReadBatteryTelemetry();
                    bool synapseRunning = IsSynapseRunningCached();
                    snap.Razer = _razer.GetStatus(synapseRunning, snap.Gpu.TemperatureC, snap.Cpu.UsagePct);

                    if (!backgroundOnly)
                    {
                        snap.CurrentDisplay = _display.GetCurrentDisplayMode();
                        snap.Audio = _audio.ReadTelemetry();
                        snap.ScreenBrightnessPct = _display.GetScreenBrightness();
                        snap.ActivePowerPlanName = _power.GetActivePowerPlanName();
                    }

                    _fanCurve.Tick(snap, _profiles.Settings, _razer);
                    _battCal.Tick(snap.Battery, _razer, _display, _sysMon);

                    if (!_exiting)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (!_exiting) ApplyTelemetryToUi(snap, backgroundOnly);
                        }));
                    }
                }
                catch { }
                finally { Interlocked.Exchange(ref _pollBusy, 0); }
            });
        }

        private void ApplyTelemetryToUi(TelemetrySnapshot snap, bool backgroundOnly)
        {
            _lastSnap = snap;
            if (_lastPluggedIn.HasValue && _lastPluggedIn.Value != snap.Battery.IsPluggedIn)
                HandlePowerSourceChanged(snap.Battery.IsPluggedIn);
            _lastPluggedIn = snap.Battery.IsPluggedIn;

            if (backgroundOnly) return;

            if (_sidebarEcStatusVal != null)
            {
                _sidebarEcStatusVal.Text = snap.Razer.StatusSummary;
                _sidebarEcStatusVal.Foreground = snap.Razer.Connected ? Theme.Accent : Theme.WarnBrush;
            }
            if (_sidebarEcDot != null)
                _sidebarEcDot.Background = snap.Razer.Connected ? Theme.Accent : Theme.WarnBrush;
            if (_chipGpuVal != null)
            {
                string gpuTag = snap.Gpu.IsUsingIntegratedGpu ? "iGPU" : "dGPU";
                _chipGpuVal.Text = string.Format("{0} {1}C · {2:F0}W", gpuTag, snap.Gpu.TemperatureC, snap.Gpu.PowerWatts);
            }
            if (_chipCpuVal != null)
                _chipCpuVal.Text = string.Format("{0:F0}C · {1:F0}% · {2:F1}GHz", snap.Cpu.TemperatureC, snap.Cpu.UsagePct, snap.Cpu.CurrentClockGHz);
            if (_chipPanelVal != null)
                _chipPanelVal.Text = snap.CurrentDisplay != null ? (snap.CurrentDisplay.RefreshRateHz + "Hz") : "--";
            if (_chipBattVal != null)
                _chipBattVal.Text = snap.Battery.Present
                    ? string.Format("{0}% ({1})", snap.Battery.ChargePct, snap.Battery.IsPluggedIn ? "AC" : "DC")
                    : "AC Direct";
            SyncTopQuickToggles(snap.CurrentDisplay != null ? snap.CurrentDisplay.RefreshRateHz : (int?)null);

            UpdatePageMetrics(snap);
        }

        private void HandlePowerSourceChanged(bool onAcPower)
        {
            if (_profiles.Settings.AutoRefreshRateSwitch)
            {
                int hz = onAcPower ? _profiles.Settings.AcRefreshRateHz : _profiles.Settings.BatteryRefreshRateHz;
                _display.SetRefreshRate(hz);
            }
            if (_profiles.Settings.AutoSwitchOnPowerChange)
            {
                string profName = onAcPower ? _profiles.Settings.AcAutoProfileName : _profiles.Settings.BatteryAutoProfileName;
                BladeProfile p = _profiles.FindProfile(profName);
                if (p != null) ApplyProfile(p);
            }
        }

        private void ThrottleLiveWrite(ref DispatcherTimer timer, ref DateTime lastWriteUtc, int intervalMs, Action writeAction)
        {
            if (writeAction == null) return;
            DateTime now = DateTime.UtcNow;
            if ((now - lastWriteUtc).TotalMilliseconds >= intervalMs)
            {
                if (timer != null) timer.Stop();
                lastWriteUtc = now;
                writeAction();
                return;
            }
            if (timer == null)
            {
                timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(intervalMs) };
            }
            if (!timer.IsEnabled)
            {
                timer.Interval = TimeSpan.FromMilliseconds(Math.Max(15, intervalMs - (int)(now - lastWriteUtc).TotalMilliseconds));
                timer.Start();
            }
        }

        private void ApplyProfile(BladeProfile p)
        {
            if (p == null) return;
            _profiles.Settings.ActiveProfileName = p.Name;
            _razer.SetPerformanceMode(p.PerformanceMode);
            if (p.PerformanceMode == BladePerformanceMode.Custom)
                _razer.SetBoostLevels(p.CpuBoost, _gpu.HasDiscreteGpu ? p.GpuBoost : BoostLevel.Medium);

            _profiles.Settings.CustomFanCurveEnabled = p.FanMode == FanControlMode.CustomCurve;
            if (p.FanMode == FanControlMode.Auto) _razer.SetAutoFans();
            else if (p.FanMode == FanControlMode.Manual) _razer.SetManualFanRpm(p.ManualFanRpm);
            else if (p.FanMode == FanControlMode.CustomCurve)
            {
                _fanCurve.Reset();
                if (_lastSnap != null) _fanCurve.Tick(_lastSnap, _profiles.Settings, _razer);
            }

            _display.SetRefreshRate(p.TargetRefreshRateHz);
            if (_display.SupportsInternalBrightness)
                _display.SetScreenBrightness(p.ScreenBrightnessPct);
            _razer.SetKeyboardBrightness(p.KeyboardBrightnessPct);
            _selChromaMode = p.ChromaMode; _selR = p.ChromaR; _selG = p.ChromaG; _selB = p.ChromaB;
            _razer.SetChromaEffect(p.ChromaMode, p.ChromaR, p.ChromaG, p.ChromaB);
            if (_razer.Capabilities.SupportsLidLogo)
            {
                _selLogoMode = p.LogoMode;
                _razer.SetLogoLedMode(p.LogoMode);
            }
            _razer.SetGamingMode(p.GamingModeEnabled);
            _razer.SetFnRowMode(p.FnMediaKeysPrimary);
            _selTurboMode = p.TurboMode;
            _power.SetTurboBoostMode(p.TurboMode, true);
            _power.SetProcessorStates(5, p.MaxCpuStatePct, 5, Math.Min(85, p.MaxCpuStatePct));
            _power.ActivatePowerPlanByHint(p.WindowsPowerPlanHint);
            if (_gpu.HasDiscreteGpu)
            {
                _gpu.SetPowerLimitWatts(p.GpuPowerLimitWatts);
                _gpu.SetCoreClockCap(p.GpuMaxCoreClockMHz);
            }
            if (_razer.Capabilities.SupportsBho)
                _razer.SetBatteryHealthOptimizer(p.BhoEnabled, p.BhoThresholdPct);
            if (_audio.Capabilities.SupportsThxSpatial)
            {
                _audio.ApplyThxMode(p.ThxMode);
                _audio.SetSurroundMode(p.SurroundMode);
            }
            else if (_audio.IsEngineSupported(p.SurroundMode))
            {
                _audio.SetSurroundMode(p.SurroundMode);
            }
            if (!p.OverdriveEnabled)
                _audio.SetOverdriveDetails(false, 0, _audio.OverdriveBassPunchPct, _audio.OverdriveSubwooferPct, _audio.OverdriveAntiDistort);
            else
                _audio.ApplyOverdriveMode(p.OverdriveMode);
            SyncAllPageControlHighlights(p);
            _profiles.Save();
            ShowToast("Applied profile: " + p.Name);
        }

        private void SyncAllPageControlHighlights(BladeProfile p)
        {
            _suppressPerfUiEvents = true;
            try
            {
                HighlightPerfModeButtons(_razer.CurrentPerformanceMode);
                if (_cpuBoostCombo != null) _cpuBoostCombo.SelectedItem = _razer.CurrentCpuBoost;
                if (_gpuBoostCombo != null) _gpuBoostCombo.SelectedItem = _razer.CurrentGpuBoost;
                if (_turboBoostCombo != null) _turboBoostCombo.SelectedItem = _selTurboMode;
                foreach (KeyValuePair<BoostLevel, Button> kv in _cpuBoostBtns) Theme.StylePillButton(kv.Value, kv.Key == _razer.CurrentCpuBoost);
                foreach (KeyValuePair<BoostLevel, Button> kv in _gpuBoostBtns) Theme.StylePillButton(kv.Value, kv.Key == _razer.CurrentGpuBoost);
                if (_curveToggle != null) _curveToggle.SetCheckedSilent(_profiles.Settings.CustomFanCurveEnabled);
                if (_manualFanDial != null && _razer.TargetManualRpm >= _manualFanDial.Minimum && _razer.TargetManualRpm <= _manualFanDial.Maximum)
                    _manualFanDial.SetValueSilent(_razer.TargetManualRpm);
                if (_manualFanLabel != null) _manualFanLabel.Text = "Manual Fan Speed Target: " + _razer.TargetManualRpm + " RPM";
                if (_cpuMaxAcDial != null) _cpuMaxAcDial.SetValueSilent(Math.Max(_cpuMaxAcDial.Minimum, Math.Min(_cpuMaxAcDial.Maximum, p.MaxCpuStatePct)));
                if (_cpuMaxAcLabel != null) _cpuMaxAcLabel.Text = "Max Processor State (Plugged In AC): " + p.MaxCpuStatePct + "%";
                int dcTarget = Math.Min(85, p.MaxCpuStatePct);
                if (_cpuMaxDcDial != null) _cpuMaxDcDial.SetValueSilent(Math.Max(_cpuMaxDcDial.Minimum, Math.Min(_cpuMaxDcDial.Maximum, dcTarget)));
                if (_cpuMaxDcLabel != null) _cpuMaxDcLabel.Text = "Max Processor State (On Battery): " + dcTarget + "%";
                HighlightFanPreset(_profiles.Settings.CustomFanCurveEnabled ? "Curve" : (_razer.IsManualFanActive ? "Custom" : "Auto"));
                if (_gpuTdpDial != null && p.GpuPowerLimitWatts >= _gpuTdpDial.Minimum && p.GpuPowerLimitWatts <= _gpuTdpDial.Maximum)
                {
                    _gpuTdpDial.SetValueSilent(p.GpuPowerLimitWatts);
                    if (_gpuTdpLabel != null) _gpuTdpLabel.Text = string.Format("Dynamic Boost Power Limit Target: {0} W (Range: {1}W - {2}W)", p.GpuPowerLimitWatts, (int)_gpuTdpDial.Minimum, (int)_gpuTdpDial.Maximum);
                }
                if (_gpuClockCapDial != null)
                {
                    int clkVal = _gpu.ConfiguredMaxCoreClockMHz > 0 ? _gpu.ConfiguredMaxCoreClockMHz : 900;
                    _gpuClockCapDial.SetValueSilent(Math.Max(_gpuClockCapDial.Minimum, Math.Min(_gpuClockCapDial.Maximum, clkVal)));
                    if (_gpuClockCapLabel != null)
                        _gpuClockCapLabel.Text = clkVal <= 900 ? "Core Clock Frequency Cap (Efficiency / Cool Gaming): Stock Boost (Unlocked)" : ("Core Clock Frequency Cap: " + clkVal + " MHz");
                }
                foreach (KeyValuePair<int, Button> kv in _gpuClockBtns) Theme.StylePillButton(kv.Value, kv.Key == _gpu.ConfiguredMaxCoreClockMHz);
            }
            finally { _suppressPerfUiEvents = false; }

            DisplayModeInfo curDisp = _display.GetCurrentDisplayMode();
            int curHz = curDisp.RefreshRateHz;
            if (_dispCurrentBig != null) _dispCurrentBig.Text = string.Format("{0} x {1} @ {2} Hz", curDisp.Width, curDisp.Height, curHz);
            if (_chipPanelVal != null) _chipPanelVal.Text = curHz + "Hz";
            foreach (KeyValuePair<int, Button> kv in _dispHzBtns) Theme.StylePillButton(kv.Value, kv.Key == curHz);
            if (_display.SupportsInternalBrightness && _dispBrightDial != null)
            {
                _suppressDispBrightSync = true;
                try
                {
                    _dispBrightDial.SetValueSilent(Math.Max(_dispBrightDial.Minimum, Math.Min(_dispBrightDial.Maximum, p.ScreenBrightnessPct)));
                    if (_dispBrightLabel != null) _dispBrightLabel.Text = "Internal Panel Brightness: " + p.ScreenBrightnessPct + "%";
                }
                finally { _suppressDispBrightSync = false; }
            }

            int activeBho = _razer.IsBhoEnabled ? _razer.BhoThresholdPct : 100;
            if (_bhoEnableToggle != null) _bhoEnableToggle.SetCheckedSilent(_razer.IsBhoEnabled);
            _suppressBhoSlider = true;
            try { if (_bhoThresholdDial != null) _bhoThresholdDial.SetValueSilent(activeBho); }
            finally { _suppressBhoSlider = false; }
            if (_bhoThresholdLabel != null) _bhoThresholdLabel.Text = FormatBhoThresholdText(_razer.IsBhoEnabled, activeBho);
            if (_bhoFullChargeBtn != null)
            {
                _bhoFullChargeBtn.Content = !_razer.IsBhoEnabled ? "Allow 100% Full Charge: ON" : "Allow 100% Full Charge: OFF";
                Theme.StylePillButton(_bhoFullChargeBtn, !_razer.IsBhoEnabled);
            }
            if (_bhoStatusText != null) _bhoStatusText.Text = _razer.LastBhoStatus;
            foreach (KeyValuePair<int, Button> kv in _bhoBtns) Theme.StylePillButton(kv.Value, kv.Key == activeBho);

            if (_winPowerPlanCombo != null)
            {
                string actPlan = _power.GetActivePowerPlanName();
                _suppressPowerPlanEvents = true;
                try { if (!string.IsNullOrEmpty(actPlan)) _winPowerPlanCombo.SelectedItem = actPlan; }
                finally { _suppressPowerPlanEvents = false; }
            }

            foreach (KeyValuePair<TurboBoostMode, Button> kv in _turboBtns) Theme.StylePillButton(kv.Value, kv.Key == _selTurboMode);
            foreach (KeyValuePair<ChromaEffectMode, Button> kv in _chromaEffectBtns) Theme.StylePillButton(kv.Value, kv.Key == _selChromaMode);
            foreach (KeyValuePair<LogoLedMode, Button> kv in _logoModeBtns) Theme.StylePillButton(kv.Value, kv.Key == _selLogoMode);
            if (_kbdBrightDial != null) _kbdBrightDial.SetValueSilent(_razer.KeyboardBrightnessPct);
            if (_kbdBrightLabel != null) _kbdBrightLabel.Text = "Keyboard Backlight Brightness: " + _razer.KeyboardBrightnessPct + "%";
            if (_colorPicker != null) OnChromaColorSelected(_selR, _selG, _selB, true, false);
            if (_chromaStatusText != null) _chromaStatusText.Text = "RGB Transport: " + _razer.LastRgbStatus;
            if (_kbdGamingModeToggle != null) _kbdGamingModeToggle.SetCheckedSilent(_razer.IsGamingModeEnabled);
            if (_kbdFnRowToggle != null) _kbdFnRowToggle.SetCheckedSilent(_razer.IsFnMediaPrimary);
            SyncTopQuickToggles(curHz);
            RefreshAudioUiState();
        }

        private void ApplyQuickRefreshRate(int hz)
        {
            if (_display.SetRefreshRate(hz))
            {
                DisplayModeInfo cur = _display.GetCurrentDisplayMode();
                if (_dispCurrentBig != null) _dispCurrentBig.Text = string.Format("{0} x {1} @ {2} Hz", cur.Width, cur.Height, cur.RefreshRateHz);
                if (_chipPanelVal != null) _chipPanelVal.Text = cur.RefreshRateHz + "Hz";
                foreach (KeyValuePair<int, Button> kv in _dispHzBtns)
                    Theme.StylePillButton(kv.Value, kv.Key == cur.RefreshRateHz);
                SyncTopQuickToggles(cur.RefreshRateHz);
                ShowToast(string.Format("Display switched to {0} Hz.", cur.RefreshRateHz));
            }
            else
            {
                ShowToast(string.Format("Display {0} Hz mode unavailable on current monitor.", hz));
            }
        }

        private void ApplyGpuRoutingModeFromUi(GpuRoutingMode mode)
        {
            _gpu.SetGpuRoutingMode(mode);
            _profiles.Settings.GpuRoutingMode = mode;
            _profiles.Save();
            foreach (KeyValuePair<GpuRoutingMode, Button> kv in _gpuRoutingBtns)
                Theme.StylePillButton(kv.Value, kv.Key == mode);
            if (_gpuRoutingText != null) _gpuRoutingText.Text = _gpu.LastRoutingStatus;
            _suppressPerfUiEvents = true;
            try
            {
                if (_gpuTdpDial != null && _gpu.ConfiguredPowerLimitW >= _gpuTdpDial.Minimum && _gpu.ConfiguredPowerLimitW <= _gpuTdpDial.Maximum)
                    _gpuTdpDial.SetValueSilent(_gpu.ConfiguredPowerLimitW);
            }
            finally { _suppressPerfUiEvents = false; }
            foreach (KeyValuePair<int, Button> kv in _gpuClockBtns)
                Theme.StylePillButton(kv.Value, kv.Key == _gpu.ConfiguredMaxCoreClockMHz);
            SyncTopQuickToggles();
            ShowToast("GPU Routing -> " + NvmlGpuService.FormatRoutingModeShort(mode));
        }

        private void SyncTopQuickToggles(int? currentHzOverride = null)
        {
            int curHz = currentHzOverride.HasValue ? currentHzOverride.Value : _display.GetCurrentDisplayMode().RefreshRateHz;
            if (_topBtnMaxHz != null) Theme.StylePillButton(_topBtnMaxHz, curHz == _detectedMaxHz);
            if (_topBtnMinHz != null) Theme.StylePillButton(_topBtnMinHz, curHz == _detectedMinHz);
            if (_topBtnMaxCool != null)
            {
                bool isMaxCool = _razer.IsManualFanActive && _razer.TargetManualRpm >= _razer.Capabilities.MaxFanRpm - 100 && !_profiles.Settings.CustomFanCurveEnabled;
                Theme.StylePillButton(_topBtnMaxCool, isMaxCool);
            }
            if (_topBtnGpuMode != null)
            {
                _topBtnGpuMode.Content = "GPU: " + NvmlGpuService.FormatRoutingModeShort(_gpu.CurrentRoutingMode);
                Theme.StylePillButton(_topBtnGpuMode, _gpu.CurrentRoutingMode != GpuRoutingMode.HybridOptimus);
            }
        }

        private void ShowToast(string message)
        {
            if (_toastBorder == null || _toastText == null) return;
            _toastText.Text = message;
            _toastBorder.Visibility = Visibility.Visible;
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        private void ShowTrayNotification(string title, string message)
        {
            try
            {
                if (_trayIcon != null)
                    _trayIcon.ShowBalloonTip(4000, title, message, System.Windows.Forms.ToolTipIcon.Info);
            }
            catch { }
        }

        private void AddLog(string category, string message, bool isWarning)
        {
            DiagnosticLogEntry entry = new DiagnosticLogEntry
            {
                Timestamp = DateTime.Now,
                Category = category,
                Message = message,
                IsWarning = isWarning
            };
            lock (_logs)
            {
                _logs.Add(entry);
                if (_logs.Count > 250) _logs.RemoveAt(0);
            }
        }

        private void InitializeTrayIcon()
        {
            try
            {
                _trayIcon = new System.Windows.Forms.NotifyIcon();
                _trayIcon.Text = "BladeControl";
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                _trayIcon.Icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                _trayIcon.Visible = true;
                _trayIcon.DoubleClick += delegate { RestoreFromTray(); };

                System.Windows.Forms.ContextMenuStrip menu = new System.Windows.Forms.ContextMenuStrip();
                menu.Items.Add("Open BladeControl", null, delegate { RestoreFromTray(); });
                menu.Items.Add("-");
                foreach (BladeProfile p in _profiles.Settings.Profiles)
                {
                    BladeProfile cap = p;
                    menu.Items.Add("Profile: " + cap.Name, null, delegate { Dispatcher.BeginInvoke(new Action(delegate { ApplyProfile(cap); })); });
                }
                menu.Items.Add("-");
                menu.Items.Add("Exit BladeControl", null, delegate { Dispatcher.BeginInvoke(new Action(ExitApplication)); });
                _trayIcon.ContextMenuStrip = menu;
            }
            catch { }
        }

        public void EnterBackgroundTrayMode()
        {
            _inTrayMode = true;
            if (_pollTimer != null)
            {
                int bgMs = _profiles.Settings.CustomFanCurveEnabled || _battCal.IsRunning ? 1500 : 3000;
                _pollTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(bgMs, _profiles.Settings.PollingIntervalMs));
            }
            if (_pageHost != null) _pageHost.Content = null;
            ClearCachedPagesAndReferences();
            TrimOwnMemory();
        }

        private void RestoreFromTray()
        {
            _inTrayMode = false;
            if (_pollTimer != null)
                _pollTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(500, _profiles.Settings.PollingIntervalMs));
            SelectPage(_activePageKey);
            ShowInTaskbar = true;
            Show();
            WindowState = WindowState.Normal;
            Activate();
            TriggerTelemetryPoll();
        }

        private void ExitApplication()
        {
            if (_exiting) return;
            _exiting = true;
            if (_pollTimer != null) _pollTimer.Stop();
            if (_toastTimer != null) _toastTimer.Stop();
            if (_brightDebounce != null) _brightDebounce.Stop();
            if (_fanSliderDebounce != null) _fanSliderDebounce.Stop();
            if (_cpuSliderDebounce != null) _cpuSliderDebounce.Stop();
            if (_gpuSliderDebounce != null) _gpuSliderDebounce.Stop();
            if (_chromaColorDebounce != null) _chromaColorDebounce.Stop();
            if (_kbdBrightDebounce != null) _kbdBrightDebounce.Stop();
            if (_perKeyPushDebounce != null) _perKeyPushDebounce.Stop();
            if (_perKeySaveDebounce != null) _perKeySaveDebounce.Stop();
            if (_bhoSliderDebounce != null) _bhoSliderDebounce.Stop();
            if (_audioSaveDebounce != null) _audioSaveDebounce.Stop();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                if (_trayIcon.ContextMenuStrip != null) _trayIcon.ContextMenuStrip.Dispose();
                if (_trayIcon.Icon != null) _trayIcon.Icon.Dispose();
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            ClearCachedPagesAndReferences();
            _battCal.Dispose();
            _razer.Dispose();
            _gpu.Dispose();
            _sysMon.Dispose();
            _audio.Dispose();
            if (Application.Current != null) Application.Current.Shutdown();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_exiting && _profiles.Settings.MinimizeToTray)
            {
                e.Cancel = true;
                Hide();
                EnterBackgroundTrayMode();
                return;
            }
            base.OnClosing(e);
            if (!_exiting) ExitApplication();
        }

        private static void TrimOwnMemory()
        {
            try
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
                SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, new IntPtr(-1), new IntPtr(-1));
            }
            catch { }
        }

        [DllImport("kernel32.dll")]
        private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);
    }
}
