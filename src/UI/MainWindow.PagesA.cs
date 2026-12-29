using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BladeControl.Hardware;
using BladeControl.Models;
using BladeControl.Services;

namespace BladeControl.UI
{
    public partial class MainWindow
    {
        // Dashboard live elements (exact Snapshot 1 layout)
        private TextBlock _dashGpuVal, _dashGpuSub, _dashCpuVal, _dashCpuSub, _dashFanVal, _dashFanSub;
        private TextBlock _dashBattVal, _dashBattSub, _dashDispVal, _dashDispSub, _dashRamVal, _dashRamSub;
        private TextBlock _dashCpuSpecName, _dashCpuSpecDetails, _dashCpuSpecTemp;
        private TextBlock _dashRamSpecSummary, _dashRamSpecUsage, _dashRamSpecSource, _dashRamDimmDetails;
        private TextBlock _dashHwCpuVal, _dashHwGpuVal, _dashHwDispVal, _dashHwAudioVal;
        private ProgressBar _dashCpuTempBar, _dashRamUsageBar;
        private LiveChartControl _tempChart, _loadChart;
        private int _tempCpuIdx, _tempGpuIdx, _loadCpuIdx, _loadGpuIdx;
        private WrapPanel _dashProfilePanel;

        // Performance elements (exact Snapshot 1 layout)
        private readonly Dictionary<BladePerformanceMode, Button> _perfModeBtns = new Dictionary<BladePerformanceMode, Button>();
        private readonly Dictionary<BoostLevel, Button> _cpuBoostBtns = new Dictionary<BoostLevel, Button>();
        private readonly Dictionary<BoostLevel, Button> _gpuBoostBtns = new Dictionary<BoostLevel, Button>();
        private readonly Dictionary<string, Button> _fanPresetBtns = new Dictionary<string, Button>();
        private ComboBox _cpuBoostCombo, _gpuBoostCombo, _turboBoostCombo;
        private TextBlock _perfLiveFanText, _perfFanModeBadgeText;
        private ToggleSwitchControl _curveToggle, _curveGpuToggle;
        private FanCurveEditorControl _fanEditor;
        private RotaryDialControl _manualFanDial, _cpuMaxAcDial, _cpuMaxDcDial;
        private TextBlock _manualFanLabel, _cpuMaxAcLabel, _cpuMaxDcLabel;
        private readonly Dictionary<bool, Button> _perfCoolBtns = new Dictionary<bool, Button>();
        private readonly Dictionary<int, Button> _perfAspmBtns = new Dictionary<int, Button>();
        private bool _perfCoolingAcActive = true;
        private int _perfAspmMode;
        private System.Windows.Threading.DispatcherTimer _fanSliderDebounce;
        private System.Windows.Threading.DispatcherTimer _cpuSliderDebounce;
        private System.Windows.Threading.DispatcherTimer _gpuSliderDebounce;
        private System.Windows.Threading.DispatcherTimer _bhoSliderDebounce;
        private DateTime _lastFanWriteUtc = DateTime.MinValue;
        private DateTime _lastCpuWriteUtc = DateTime.MinValue;
        private DateTime _lastGpuWriteUtc = DateTime.MinValue;
        private DateTime _lastBrightWriteUtc = DateTime.MinValue;
        private DateTime _lastBhoWriteUtc = DateTime.MinValue;
        private bool _perfCoolingDcActive;
        private bool _suppressPerfUiEvents;
        private bool _suppressPowerPlanEvents;
        private bool _suppressBhoSlider;

        // GPU elements (exact Snapshot 1 layout)
        private TextBlock _gpuHeroTitle, _gpuHeroSub, _gpuHeroState;
        private TextBlock _gpuTempTileVal, _gpuTempTileSub, _gpuClockTileVal, _gpuClockTileSub;
        private TextBlock _gpuPowerTileVal, _gpuPowerTileSub, _gpuVramTileVal, _gpuVramTileSub;
        private ProgressBar _gpuVramBar;
        private LiveChartControl _gpuPowerChart;
        private int _gpuChartPowerIdx, _gpuChartTempIdx;
        private TextBlock _gpuRoutingText, _gpuTdpLabel, _gpuClockCapLabel;
        private readonly Dictionary<GpuRoutingMode, Button> _gpuRoutingBtns = new Dictionary<GpuRoutingMode, Button>();
        private readonly Dictionary<int, Button> _gpuClockBtns = new Dictionary<int, Button>();
        private RotaryDialControl _gpuTdpDial, _gpuClockCapDial;

        // Display elements (exact Snapshot 1 layout)
        private TextBlock _dispCurrentBig, _dispCurrentDetails, _dispColorDescLbl, _dispBrightLabel;
        private RotaryDialControl _dispBrightDial;
        private bool _suppressDispBrightSync;
        private System.Windows.Threading.DispatcherTimer _brightDebounce;
        private int _pendingBrightPct = 75;
        private WrapPanel _dispHzPanel;
        private readonly Dictionary<int, Button> _dispHzBtns = new Dictionary<int, Button>();
        private readonly Dictionary<DisplayColorProfile, Button> _colorProfBtns = new Dictionary<DisplayColorProfile, Button>();
        private ToggleSwitchControl _autoRefreshToggle;
        private ComboBox _acRefreshCombo, _dcRefreshCombo;

        // Battery & Power elements (exact Snapshot 1 layout)
        private TextBlock _battChargeTileVal, _battChargeTileSub, _battEtaTileVal, _battEtaTileSub;
        private TextBlock _battHealthTileVal, _battHealthTileSub, _battFlowTileVal, _battFlowTileSub;
        private ProgressBar _battChargeBar, _battHealthBar, _calProgressBar;
        private TextBlock _bhoStatusText, _bhoThresholdLabel, _calGuidanceText, _calTimerText, _calStageBadgeText;
        private Border[] _calStepPills;
        private ToggleSwitchControl _bhoEnableToggle, _battCalAssistToggle, _autoPowerSwitchToggle;
        private RotaryDialControl _bhoThresholdDial;
        private Button _bhoFullChargeBtn, _calToggleBtn, _calAdvanceBtn;
        private ComboBox _winPowerPlanCombo, _acAutoProfileCombo, _batAutoProfileCombo;
        private readonly Dictionary<int, Button> _bhoBtns = new Dictionary<int, Button>();
        private readonly Dictionary<TurboBoostMode, Button> _turboBtns = new Dictionary<TurboBoostMode, Button>();
        private TurboBoostMode _selTurboMode = TurboBoostMode.EfficientAggressive;

        private UIElement BuildDashboardPage()
        {
            StackPanel root = new StackPanel();
            BladeLaptopCapabilities caps = _razer.Capabilities;
            string gpuName = _gpu.HasDiscreteGpu ? _gpu.DiscreteGpuName : (_gpu.HasIntegratedGpu ? _gpu.IntegratedGpuName : "Integrated Graphics");
            string gpuShort = BladeHardwareDetector.FormatShortGpuTag(gpuName);
            string dispTag = _detectedMaxHz > 0 ? (_detectedMaxHz + "Hz Panel") : "Display Panel";
            root.Children.Add(Theme.CreateSectionHeader(
                caps.ModelDisplayName + " Command Center",
                string.Format("Auto-detected: {0} [{1}] · {2} · {3} · {4} ({5})",
                    caps.ModelDisplayName, caps.ModelSku, gpuShort, dispTag, caps.CoolingType, caps.DetectionSource)));

            Grid tiles = new Grid();
            for (int i = 0; i < 3; i++) tiles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tiles.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            tiles.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Border t1 = Theme.CreateMetricTile(gpuName + " GPU", out _dashGpuVal, out _dashGpuSub, Theme.Accent);
            Border t2 = Theme.CreateMetricTile("CPU Package", out _dashCpuVal, out _dashCpuSub, Theme.InfoBrush);
            Border t3 = Theme.CreateMetricTile(caps.CoolingType + " Fans", out _dashFanVal, out _dashFanSub, Theme.WarnBrush);
            Border t4 = Theme.CreateMetricTile("Battery & BHO", out _dashBattVal, out _dashBattSub, Theme.Accent);
            Border t5 = Theme.CreateMetricTile((_detectedMaxHz > 0 ? (_detectedMaxHz + "Hz ") : "") + "Display Panel", out _dashDispVal, out _dashDispSub, Theme.PurpleBrush);
            Border t6 = Theme.CreateMetricTile("System Memory (RAM)", out _dashRamVal, out _dashRamSub, Theme.InfoBrush);

            Grid.SetRow(t1, 0); Grid.SetColumn(t1, 0);
            Grid.SetRow(t2, 0); Grid.SetColumn(t2, 1);
            Grid.SetRow(t3, 0); Grid.SetColumn(t3, 2);
            Grid.SetRow(t4, 1); Grid.SetColumn(t4, 0);
            Grid.SetRow(t5, 1); Grid.SetColumn(t5, 1);
            Grid.SetRow(t6, 1); Grid.SetColumn(t6, 2);
            tiles.Children.Add(t1); tiles.Children.Add(t2); tiles.Children.Add(t3);
            tiles.Children.Add(t4); tiles.Children.Add(t5); tiles.Children.Add(t6);
            root.Children.Add(tiles);

            Grid charts = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            charts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            charts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Color themeAcc = Theme.GetColorThemeSwatch(Theme.ActiveColorTheme, Theme.IsLightMode);
            _tempChart = new LiveChartControl("Thermals (60s History)", 20, 100, "C", 60);
            _tempGpuIdx = _tempChart.AddSeries("GPU", "C", themeAcc);
            _tempCpuIdx = _tempChart.AddSeries("CPU", "C", Color.FromRgb(0, 229, 255));
            Grid.SetColumn(_tempChart, 0);
            charts.Children.Add(_tempChart);

            _loadChart = new LiveChartControl("GPU & CPU Utilization (60s)", 0, 100, "%", 60);
            _loadGpuIdx = _loadChart.AddSeries("GPU", "%", Color.FromRgb(255, 179, 0));
            _loadCpuIdx = _loadChart.AddSeries("CPU", "%", Color.FromRgb(179, 136, 255));
            Grid.SetColumn(_loadChart, 1);
            charts.Children.Add(_loadChart);
            root.Children.Add(charts);

            _dashProfilePanel = new WrapPanel();
            RebuildDashboardProfileButtons();
            root.Children.Add(Theme.CreateCard("One-Click Profiles",
                "Instantly coordinate EC performance mode, fan RPM, panel refresh rate, Turbo Boost, GPU TDP, Audio, and Chroma RGB.",
                _dashProfilePanel));

            // Exact Snapshot 1 2-column CPU Temperature & Memory (RAM) Specifications card
            Grid specGrid = new Grid();
            specGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            specGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            specGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel cpuSpecCol = new StackPanel();
            cpuSpecCol.Children.Add(new TextBlock
            {
                Text = "PROCESSOR & LIVE CPU TEMPERATURE",
                Foreground = Theme.InfoBrush,
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 4)
            });
            _dashCpuSpecName = new TextBlock { Text = "Reading processor...", Foreground = Theme.TextMain, FontSize = 12, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            _dashCpuSpecDetails = new TextBlock { Text = "Cores/Threads: --", Foreground = Theme.TextSub, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4) };
            _dashCpuSpecTemp = new TextBlock { Text = "CPU Temp: -- °C", Foreground = Theme.Accent, FontSize = 11.5, FontFamily = Theme.MonoFont, Margin = new Thickness(0, 0, 0, 6) };
            _dashCpuTempBar = Theme.CreateBar(Theme.Accent, 100);
            _dashCpuTempBar.Height = 6;
            cpuSpecCol.Children.Add(_dashCpuSpecName);
            cpuSpecCol.Children.Add(_dashCpuSpecDetails);
            cpuSpecCol.Children.Add(_dashCpuSpecTemp);
            cpuSpecCol.Children.Add(_dashCpuTempBar);

            StackPanel ramSpecCol = new StackPanel();
            ramSpecCol.Children.Add(new TextBlock
            {
                Text = "MEMORY (RAM) HARDWARE SPECS",
                Foreground = Theme.Accent,
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 4)
            });
            _dashRamSpecSummary = new TextBlock { Text = "Reading SMBIOS memory...", Foreground = Theme.TextMain, FontSize = 12, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            _dashRamSpecUsage = new TextBlock { Text = "In Use: -- | Available: --", Foreground = Theme.TextSub, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 3) };
            _dashRamDimmDetails = new TextBlock { Text = "", Foreground = Theme.InfoBrush, FontFamily = Theme.MonoFont, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3) };
            _dashRamSpecSource = new TextBlock { Text = "", Foreground = Theme.TextSub, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            _dashRamUsageBar = Theme.CreateBar(Theme.Accent, 100);
            _dashRamUsageBar.Height = 6;
            ramSpecCol.Children.Add(_dashRamSpecSummary);
            ramSpecCol.Children.Add(_dashRamSpecUsage);
            ramSpecCol.Children.Add(_dashRamDimmDetails);
            ramSpecCol.Children.Add(_dashRamSpecSource);
            ramSpecCol.Children.Add(_dashRamUsageBar);

            Grid.SetColumn(cpuSpecCol, 0);
            Grid.SetColumn(ramSpecCol, 2);
            specGrid.Children.Add(cpuSpecCol);
            specGrid.Children.Add(ramSpecCol);

            root.Children.Add(Theme.CreateCard("CPU Temperature & Memory (RAM) Specifications",
                "Live processor thermal readout alongside SMBIOS/WMI physical RAM speed, channel mode, and DIMM slot breakdown.",
                specGrid));

            // Full Detected Hardware Inventory Card (shows every auto-detected hardware component accurately)
            Grid hwGrid = new Grid();
            hwGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(132) });
            hwGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int r = 0; r < 6; r++) hwGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            string storageSummary = "Detecting storage drives...";
            try
            {
                List<string> parts = new List<string>();
                try
                {
                    using (System.Management.ManagementObjectSearcher ds = new System.Management.ManagementObjectSearcher("SELECT Model, Size FROM Win32_DiskDrive"))
                    using (System.Management.ManagementObjectCollection dres = ds.Get())
                    {
                        foreach (System.Management.ManagementObject mo in dres)
                        {
                            using (mo)
                            {
                                string model = mo["Model"] != null ? mo["Model"].ToString().Trim() : "";
                                double gb = mo["Size"] != null ? Convert.ToDouble(mo["Size"]) / 1073741824.0 : 0.0;
                                if (!string.IsNullOrWhiteSpace(model))
                                    parts.Add(string.Format("{0} ({1:F0} GB)", model, gb));
                            }
                        }
                    }
                }
                catch { }
                if (parts.Count == 0)
                {
                    List<StorageDriveStatus> drvList = _sysTools.GetFixedDrives();
                    if (drvList != null)
                    {
                        foreach (StorageDriveStatus d in drvList)
                            parts.Add(string.Format("{0} ({1:F0} GB {2})", d.DriveLetter, d.TotalGB, d.MediaType));
                    }
                }
                if (parts.Count > 0) storageSummary = string.Join("  ·  ", parts.ToArray());
            }
            catch { }

            string boardStr = string.Format("{0}{1}",
                caps.ModelDisplayName,
                !string.IsNullOrWhiteSpace(caps.BiosVersion) ? (" · BIOS " + caps.BiosVersion) : "");
            string gpuInitStr = gpuName + (!string.IsNullOrWhiteSpace(_gpu.IntegratedGpuName) && _gpu.HasDiscreteGpu ? (" + " + _gpu.IntegratedGpuName) : "");
            string dispInitStr = _display.PanelInfo != null ? _display.PanelInfo.SummaryLine : dispTag;
            string audInitStr = _audio.ActiveDeviceName + " · " + _audio.Capabilities.ActiveApoName;

            AddDashHwRow(hwGrid, 0, "System / Board", boardStr, Theme.TextMain);
            _dashHwCpuVal = AddDashHwRow(hwGrid, 1, "Processor (CPU)", "Detecting CPU...", Theme.InfoBrush);
            _dashHwGpuVal = AddDashHwRow(hwGrid, 2, "Graphics (GPU)", gpuInitStr, Theme.Accent);
            _dashHwDispVal = AddDashHwRow(hwGrid, 3, "Display Panel", dispInitStr, Theme.PurpleBrush);
            _dashHwAudioVal = AddDashHwRow(hwGrid, 4, "Audio Hardware", audInitStr, Theme.Accent);
            AddDashHwRow(hwGrid, 5, "Storage Drives", storageSummary, Theme.TextSub);

            root.Children.Add(Theme.CreateCard("Detected Hardware Inventory",
                "Live hardware profile auto-detected across SMBIOS, GPU ADL/NVML, EDID, WASAPI APO, and NVMe/SSD controllers.",
                hwGrid));
            return root;
        }

        private static TextBlock AddDashHwRow(Grid g, int row, string label, string value, Brush valBrush)
        {
            TextBlock lbl = new TextBlock
            {
                Text = label,
                Foreground = Theme.TextSub,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 3, 10, 3),
                VerticalAlignment = VerticalAlignment.Top
            };
            TextBlock val = new TextBlock
            {
                Text = value ?? "--",
                Foreground = valBrush,
                FontFamily = Theme.MonoFont,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 3)
            };
            Grid.SetRow(lbl, row); Grid.SetColumn(lbl, 0);
            Grid.SetRow(val, row); Grid.SetColumn(val, 1);
            g.Children.Add(lbl); g.Children.Add(val);
            return val;
        }

        private void RebuildDashboardProfileButtons()
        {
            if (_dashProfilePanel == null) return;
            _dashProfilePanel.Children.Clear();
            foreach (BladeProfile p in _profiles.Settings.Profiles)
            {
                BladeProfile cap = p;
                bool active = string.Equals(_profiles.Settings.ActiveProfileName, cap.Name, StringComparison.OrdinalIgnoreCase);
                string btnLbl = string.Format("{0} ({1}Hz)", cap.Name, cap.TargetRefreshRateHz);
                Button b = Theme.CreateActionButton(btnLbl, active, delegate
                {
                    ApplyProfile(cap);
                    RebuildDashboardProfileButtons();
                });
                Theme.StyleSolidPillButton(b, active);
                _dashProfilePanel.Children.Add(b);
            }
        }

        private UIElement BuildPerformancePage()
        {
            StackPanel root = new StackPanel();
            CpuTelemetry cpuInit = _sysMon.ReadCpuTelemetry();
            string cpuShort = string.IsNullOrWhiteSpace(cpuInit.Name) ? "Processor" : cpuInit.Name;
            root.Children.Add(Theme.CreateSectionHeader("Performance, Fans & CPU Tweaks",
                "Direct Razer Embedded Controller (EC) performance modes, manual/curve fan control, and " + cpuShort + " Turbo Boost tuning."));

            // Card 1: Razer EC Performance Profile
            StackPanel ecPanel = new StackPanel();
            _perfModeBtns.Clear();
            WrapPanel modeWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            BladePerformanceMode[] modes = new BladePerformanceMode[]
            {
                BladePerformanceMode.Silent, BladePerformanceMode.Balanced,
                BladePerformanceMode.Creator, BladePerformanceMode.Gaming, BladePerformanceMode.Custom
            };
            foreach (BladePerformanceMode m in modes)
            {
                BladePerformanceMode cap = m;
                Button b = Theme.CreateActionButton(cap.ToString(), false, delegate
                {
                    _razer.SetPerformanceMode(cap);
                    HighlightPerfModeButtons(cap);
                    ShowToast("EC Performance Mode -> " + cap);
                });
                Theme.StylePillButton(b, _razer.CurrentPerformanceMode == cap);
                _perfModeBtns[cap] = b;
                modeWrap.Children.Add(b);
            }
            ecPanel.Children.Add(modeWrap);

            bool hasDgpuBoost = _gpu.HasDiscreteGpu && _razer.Capabilities.SupportsDiscreteGpu;
            WrapPanel boostRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            boostRow.Children.Add(new TextBlock { Text = "Custom CPU Boost:", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) });
            _cpuBoostCombo = Theme.CreateDarkComboBox();
            _cpuBoostCombo.MinWidth = 140;
            foreach (BoostLevel lv in Enum.GetValues(typeof(BoostLevel))) _cpuBoostCombo.Items.Add(lv);
            _suppressPerfUiEvents = true;
            _cpuBoostCombo.SelectedItem = _razer.CurrentCpuBoost;
            _cpuBoostCombo.SelectionChanged += delegate
            {
                if (_suppressPerfUiEvents) return;
                ApplyCustomBoostFromCombosLive();
            };
            boostRow.Children.Add(_cpuBoostCombo);

            _gpuBoostCombo = null;
            if (hasDgpuBoost)
            {
                boostRow.Children.Add(new TextBlock { Text = "Custom GPU Boost:", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 6) });
                _gpuBoostCombo = Theme.CreateDarkComboBox();
                _gpuBoostCombo.MinWidth = 140;
                foreach (BoostLevel lv in Enum.GetValues(typeof(BoostLevel))) _gpuBoostCombo.Items.Add(lv);
                _gpuBoostCombo.SelectedItem = _razer.CurrentGpuBoost;
                _gpuBoostCombo.SelectionChanged += delegate
                {
                    if (_suppressPerfUiEvents) return;
                    ApplyCustomBoostFromCombosLive();
                };
                boostRow.Children.Add(_gpuBoostCombo);
            }
            _suppressPerfUiEvents = false;

            Button applyBoostBtn = Theme.CreateActionButton("Sync Boost Now", false, delegate
            {
                ApplyCustomBoostFromCombosLive();
            });
            applyBoostBtn.Margin = new Thickness(4, 0, 0, 6);
            boostRow.Children.Add(applyBoostBtn);
            ecPanel.Children.Add(boostRow);

            root.Children.Add(Theme.CreateCard("Razer EC Performance Profile",
                "Switches the laptop's embedded controller power/thermal budget (USB HID Class 0x0D).", ecPanel));

            // Card 2: Fan Control
            StackPanel fanPanel = new StackPanel();
            DockPanel fanLiveRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            _perfFanModeBadgeText = new TextBlock
            {
                Text = _profiles.Settings.CustomFanCurveEnabled ? "ACTIVE: CUSTOM CURVE" : (_razer.IsManualFanActive ? ("ACTIVE: MANUAL " + _razer.TargetManualRpm + " RPM") : "ACTIVE: AUTO EC CURVE"),
                Foreground = Theme.Accent,
                FontFamily = Theme.MonoFont,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold
            };
            Border fanBadge = new Border
            {
                Background = Theme.AccentSoft,
                BorderBrush = Theme.Accent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(10, 3, 10, 3),
                Child = _perfFanModeBadgeText
            };
            DockPanel.SetDock(fanBadge, Dock.Right);
            fanLiveRow.Children.Add(fanBadge);

            _perfLiveFanText = new TextBlock
            {
                Text = string.Format("Live {0} Fans: Fan 1 = -- RPM | Fan 2 = -- RPM | EC Mode = {1}", _razer.Capabilities.CoolingType, _razer.CurrentPerformanceMode),
                Foreground = Theme.Accent,
                FontFamily = Theme.MonoFont,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 14, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            fanLiveRow.Children.Add(_perfLiveFanText);
            fanPanel.Children.Add(fanLiveRow);

            _fanPresetBtns.Clear();
            WrapPanel fanBtnRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            Button autoBtn = Theme.CreateActionButton("Auto EC Curve", false, delegate
            {
                _profiles.Settings.CustomFanCurveEnabled = false;
                _profiles.Save();
                if (_curveToggle != null) _curveToggle.SetCheckedSilent(false);
                _fanCurve.Reset();
                _razer.SetAutoFans();
                HighlightFanPreset("Auto");
                SyncTopQuickToggles();
                ShowToast("Fans -> Automatic EC Curve");
            });
            Theme.StylePillButton(autoBtn, !_razer.IsManualFanActive && !_profiles.Settings.CustomFanCurveEnabled);
            int quietRpm = Math.Max(_razer.Capabilities.MinFanRpm, 2500);
            int gamingRpm = Math.Min(_razer.Capabilities.MaxFanRpm, 4200);
            int maxRpm = _razer.Capabilities.MaxFanRpm;
            Button quietBtn = Theme.CreateActionButton("Quiet (" + quietRpm + " RPM)", false, delegate { ApplyManualFanPreset(quietRpm, "Quiet"); });
            Button gameBtn = Theme.CreateActionButton("Gaming (" + gamingRpm + " RPM)", false, delegate { ApplyManualFanPreset(gamingRpm, "Gaming"); });
            Button maxBtn = Theme.CreateActionButton("Max Cool (" + maxRpm + " RPM)", false, delegate { ApplyManualFanPreset(maxRpm, "Max"); });
            _fanPresetBtns["Auto"] = autoBtn;
            _fanPresetBtns["Quiet"] = quietBtn;
            _fanPresetBtns["Gaming"] = gameBtn;
            _fanPresetBtns["Max"] = maxBtn;
            fanBtnRow.Children.Add(autoBtn);
            fanBtnRow.Children.Add(quietBtn);
            fanBtnRow.Children.Add(gameBtn);
            fanBtnRow.Children.Add(maxBtn);
            fanPanel.Children.Add(fanBtnRow);

            _manualFanLabel = new TextBlock { Text = "Manual Fan Speed Target: " + _razer.TargetManualRpm + " RPM", Foreground = Theme.TextMain, FontSize = 12, Margin = new Thickness(0, 0, 0, 6) };
            fanPanel.Children.Add(_manualFanLabel);

            WrapPanel rpmDeck = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center };
            _manualFanDial = new RotaryDialControl("Manual Fan", "EC Target RPM",
                _razer.Capabilities.MinFanRpm, _razer.Capabilities.MaxFanRpm, _razer.TargetManualRpm,
                Math.Min(_razer.Capabilities.MaxFanRpm, Math.Max(_razer.Capabilities.MinFanRpm, 3600)), 100, false,
                _razer.Capabilities.MinFanRpm + "", _razer.Capabilities.MaxFanRpm + "",
                delegate(double v) { return string.Format("{0:F0}", v); });
            _manualFanDial.ValueChanged += delegate(double v)
            {
                if (_suppressPerfUiEvents) return;
                int target = (int)Math.Round(v);
                _manualFanLabel.Text = "Manual Fan Speed Target: " + target + " RPM";
                if (_fanSliderDebounce == null)
                {
                    _fanSliderDebounce = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
                    _fanSliderDebounce.Tick += delegate
                    {
                        _fanSliderDebounce.Stop();
                        _lastFanWriteUtc = DateTime.UtcNow;
                        if (_manualFanDial != null) ApplyManualFanPreset((int)Math.Round(_manualFanDial.Value), "Custom");
                    };
                }
                ThrottleLiveWrite(ref _fanSliderDebounce, ref _lastFanWriteUtc, 45, delegate
                {
                    ApplyManualFanPreset(target, "Custom");
                });
            };
            _manualFanDial.ValueCommitted += delegate(double v)
            {
                if (_suppressPerfUiEvents) return;
                if (_fanSliderDebounce != null) _fanSliderDebounce.Stop();
                ApplyManualFanPreset((int)Math.Round(v), "Custom");
            };
            Button setRpmBtn = Theme.CreateActionButton("Apply RPM Now", false, delegate { ApplyManualFanPreset((int)Math.Round(_manualFanDial.Value), "Custom"); });
            setRpmBtn.VerticalAlignment = VerticalAlignment.Center;
            setRpmBtn.Margin = new Thickness(10, 0, 0, 0);
            rpmDeck.Children.Add(_manualFanDial);
            rpmDeck.Children.Add(setRpmBtn);
            fanPanel.Children.Add(rpmDeck);

            WrapPanel curveOpts = new WrapPanel { Margin = new Thickness(0, 2, 0, 8), VerticalAlignment = VerticalAlignment.Center };
            _curveToggle = new ToggleSwitchControl("Custom Fan Curve", "Thermal Hysteresis", _profiles.Settings.CustomFanCurveEnabled, "ON", "OFF", false);
            _curveToggle.Toggled += delegate(bool on)
            {
                _profiles.Settings.CustomFanCurveEnabled = on;
                _profiles.Save();
                if (on)
                {
                    _fanCurve.Reset();
                    HighlightFanPreset("Curve");
                    SyncTopQuickToggles();
                    if (_lastSnap != null) _fanCurve.Tick(_lastSnap, _profiles.Settings, _razer);
                    ShowToast("Custom Fan Curve enabled — tracking live temperature");
                }
                else
                {
                    _razer.SetAutoFans();
                    HighlightFanPreset("Auto");
                    SyncTopQuickToggles();
                    ShowToast("Custom Fan Curve disabled");
                }
            };
            curveOpts.Children.Add(_curveToggle);

            _curveGpuToggle = null;
            if (_gpu.HasDiscreteGpu)
            {
                _curveGpuToggle = new ToggleSwitchControl("Prioritize GPU Temp", "Thermal Source", _profiles.Settings.CurveTracksGpuTemp, "dGPU", "CPU+GPU", false);
                _curveGpuToggle.Toggled += delegate(bool on)
                {
                    _profiles.Settings.CurveTracksGpuTemp = on;
                    _profiles.Save();
                    if (_profiles.Settings.CustomFanCurveEnabled && _lastSnap != null)
                        _fanCurve.Tick(_lastSnap, _profiles.Settings, _razer);
                    ShowToast("Fan Curve Source -> " + (on ? "Dedicated GPU Priority" : "Balanced CPU/GPU"));
                };
                curveOpts.Children.Add(_curveGpuToggle);
            }

            Button resetCurveBtn = Theme.CreateActionButton("Reset Curve", false, delegate
            {
                int minR = _razer.Capabilities.MinFanRpm;
                int maxR = _razer.Capabilities.MaxFanRpm;
                _profiles.Settings.CustomFanCurve = new List<FanCurvePoint>
                {
                    new FanCurvePoint(40, Math.Max(minR, 2100)),
                    new FanCurvePoint(55, Math.Max(minR, 2700)),
                    new FanCurvePoint(68, Math.Min(maxR, 3500)),
                    new FanCurvePoint(78, Math.Min(maxR, 4400)),
                    new FanCurvePoint(86, Math.Min(maxR, 5100)),
                    new FanCurvePoint(92, maxR)
                };
                _profiles.Save();
                if (_fanEditor != null) _fanEditor.SetPoints(_profiles.Settings.CustomFanCurve);
                if (_profiles.Settings.CustomFanCurveEnabled)
                {
                    _fanCurve.Reset();
                    if (_lastSnap != null) _fanCurve.Tick(_lastSnap, _profiles.Settings, _razer);
                }
                ShowToast("Fan curve reset to detected chassis defaults.");
            });
            resetCurveBtn.VerticalAlignment = VerticalAlignment.Center;
            curveOpts.Children.Add(resetCurveBtn);
            fanPanel.Children.Add(curveOpts);

            _fanEditor = new FanCurveEditorControl(_profiles.Settings.CustomFanCurve, _razer.Capabilities.MinFanRpm, _razer.Capabilities.MaxFanRpm);
            _fanEditor.CurveChanged += delegate(List<FanCurvePoint> pts)
            {
                _profiles.Settings.CustomFanCurve = pts;
                _profiles.Save();
                if (_profiles.Settings.CustomFanCurveEnabled)
                {
                    _fanCurve.Reset();
                    if (_lastSnap != null) _fanCurve.Tick(_lastSnap, _profiles.Settings, _razer);
                }
            };
            fanPanel.Children.Add(_fanEditor);

            root.Children.Add(Theme.CreateCard(
                string.Format("{0} Fan Control", _razer.Capabilities.CoolingType),
                string.Format("Override EC fan speed ({0}-{1} RPM, {2}-Fan) or run an automated hysteresis thermal curve.",
                    _razer.Capabilities.MinFanRpm, _razer.Capabilities.MaxFanRpm, _razer.Capabilities.FanCount),
                fanPanel));

            // Card 3: Detected CPU & Windows Thermal Tweaks
            StackPanel cpuPanel = new StackPanel();
            _selTurboMode = _power.ReadCurrentTurboBoostMode();
            int curMinCpu, curMaxCpu, curMinCpuDc, curMaxCpuDc;
            _power.ReadCurrentProcessorStates(out curMinCpu, out curMaxCpu);
            _power.ReadCurrentProcessorStatesDc(out curMinCpuDc, out curMaxCpuDc);
            _perfCoolingAcActive = _power.ReadCurrentCoolingPolicyAc();
            _perfCoolingDcActive = _power.ReadCurrentCoolingPolicyDc();
            _perfAspmMode = _power.ReadCurrentPcieAspmAc();

            WrapPanel turboRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center };
            turboRow.Children.Add(new TextBlock { Text = "CPU Turbo Boost Mode:", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) });
            _turboBoostCombo = Theme.CreateDarkComboBox();
            _turboBoostCombo.MinWidth = 220;
            foreach (TurboBoostMode tm in Enum.GetValues(typeof(TurboBoostMode))) _turboBoostCombo.Items.Add(tm);
            _turboBoostCombo.SelectedItem = _selTurboMode;
            _turboBoostCombo.SelectionChanged += delegate
            {
                if (_turboBoostCombo.SelectedItem is TurboBoostMode)
                {
                    _selTurboMode = (TurboBoostMode)_turboBoostCombo.SelectedItem;
                    _power.SetTurboBoostMode(_selTurboMode, true);
                    ShowToast("CPU Turbo Boost -> " + _selTurboMode);
                }
            };
            turboRow.Children.Add(_turboBoostCombo);
            cpuPanel.Children.Add(turboRow);

            bool hasBattery = _sysMon.ReadBatteryTelemetry().Present || _razer.IsConnected || _razer.Capabilities.IsRazerLaptop;
            _cpuMaxAcLabel = new TextBlock { Text = "Max Processor State (Plugged In AC): " + curMaxCpu + "%", Foreground = Theme.TextMain, FontSize = 12, Margin = new Thickness(0, 0, 0, 4) };
            cpuPanel.Children.Add(_cpuMaxAcLabel);
            _cpuMaxDcLabel = null;
            if (hasBattery)
            {
                _cpuMaxDcLabel = new TextBlock { Text = "Max Processor State (On Battery): " + curMaxCpuDc + "%", Foreground = Theme.TextSub, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 6) };
                cpuPanel.Children.Add(_cpuMaxDcLabel);
            }
            WrapPanel cpuDialDeck = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
            _cpuMaxAcDial = new RotaryDialControl("CPU Max (AC)", "Plugged In Cap", 25, 100, curMaxCpu, 100, 5, false, "25%", "100%",
                delegate(double v) { return string.Format("{0:F0}%", v); });
            _cpuMaxAcDial.ValueChanged += delegate(double v)
            {
                if (_suppressPerfUiEvents) return;
                _cpuMaxAcLabel.Text = "Max Processor State (Plugged In AC): " + ((int)Math.Round(v)) + "%";
                ScheduleCpuStateLiveApply();
            };
            _cpuMaxAcDial.ValueCommitted += delegate { if (_suppressPerfUiEvents) return; if (_cpuSliderDebounce != null) _cpuSliderDebounce.Stop(); _lastCpuWriteUtc = DateTime.UtcNow; ApplyCpuStateSlidersLive(); };
            cpuDialDeck.Children.Add(_cpuMaxAcDial);

            _cpuMaxDcDial = null;
            if (hasBattery)
            {
                _cpuMaxDcDial = new RotaryDialControl("CPU Max (DC)", "Battery Cap", 25, 100, curMaxCpuDc, 85, 5, false, "25%", "100%",
                    delegate(double v) { return string.Format("{0:F0}%", v); });
                _cpuMaxDcDial.ValueChanged += delegate(double v)
                {
                    if (_suppressPerfUiEvents) return;
                    if (_cpuMaxDcLabel != null) _cpuMaxDcLabel.Text = "Max Processor State (On Battery): " + ((int)Math.Round(v)) + "%";
                    ScheduleCpuStateLiveApply();
                };
                _cpuMaxDcDial.ValueCommitted += delegate { if (_suppressPerfUiEvents) return; if (_cpuSliderDebounce != null) _cpuSliderDebounce.Stop(); _lastCpuWriteUtc = DateTime.UtcNow; ApplyCpuStateSlidersLive(); };
                cpuDialDeck.Children.Add(_cpuMaxDcDial);
            }
            cpuPanel.Children.Add(cpuDialDeck);

            WrapPanel coolRow = new WrapPanel { Margin = new Thickness(0, 12, 0, 6), VerticalAlignment = VerticalAlignment.Center };
            coolRow.Children.Add(new TextBlock { Text = "System Cooling Policy:", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) });
            _perfCoolBtns.Clear();
            Button coolActBtn = Theme.CreateActionButton("Active Cooling", false, delegate
            {
                _perfCoolingAcActive = true;
                _power.SetCoolingPolicy(true, _perfCoolingDcActive);
                foreach (KeyValuePair<bool, Button> kv in _perfCoolBtns) Theme.StylePillButton(kv.Value, kv.Key == true);
                ShowToast("System Cooling Policy -> Active");
            });
            Button coolPasBtn = Theme.CreateActionButton("Passive Quiet", false, delegate
            {
                _perfCoolingAcActive = false;
                _power.SetCoolingPolicy(false, false);
                foreach (KeyValuePair<bool, Button> kv in _perfCoolBtns) Theme.StylePillButton(kv.Value, kv.Key == false);
                ShowToast("System Cooling Policy -> Passive Quiet");
            });
            Theme.StylePillButton(coolActBtn, _perfCoolingAcActive);
            Theme.StylePillButton(coolPasBtn, !_perfCoolingAcActive);
            _perfCoolBtns[true] = coolActBtn;
            _perfCoolBtns[false] = coolPasBtn;
            coolRow.Children.Add(coolActBtn);
            coolRow.Children.Add(coolPasBtn);
            cpuPanel.Children.Add(coolRow);

            WrapPanel aspmRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            aspmRow.Children.Add(new TextBlock { Text = "PCIe Link Power (ASPM):", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) });
            _perfAspmBtns.Clear();
            string[] aspmLabels = new string[] { "Max GPU Bandwidth", "Moderate Power Save", "Max Power Save" };
            int aspmIdx = Math.Max(0, Math.Min(2, _perfAspmMode));
            for (int i = 0; i < 3; i++)
            {
                int cap = i;
                Button ab = Theme.CreateActionButton(aspmLabels[i], false, delegate
                {
                    _perfAspmMode = cap;
                    _power.SetPcieLinkStatePowerManagement(cap, Math.Min(2, cap + 1));
                    foreach (KeyValuePair<int, Button> kv in _perfAspmBtns) Theme.StylePillButton(kv.Value, kv.Key == cap);
                    ShowToast("PCIe ASPM -> " + aspmLabels[cap]);
                });
                Theme.StylePillButton(ab, cap == aspmIdx);
                _perfAspmBtns[cap] = ab;
                aspmRow.Children.Add(ab);
            }
            cpuPanel.Children.Add(aspmRow);

            root.Children.Add(Theme.CreateCard(cpuShort + " & Windows Thermal Tweaks",
                "Eliminate fan spikes on battery or maximize sustained gaming clocks via native Windows power controls.", cpuPanel));
            return root;
        }

        private void ApplyCustomBoostFromCombosLive()
        {
            BoostLevel cBoost = (_cpuBoostCombo != null && _cpuBoostCombo.SelectedItem is BoostLevel) ? (BoostLevel)_cpuBoostCombo.SelectedItem : _razer.CurrentCpuBoost;
            BoostLevel gBoost = (_gpuBoostCombo != null && _gpuBoostCombo.SelectedItem is BoostLevel) ? (BoostLevel)_gpuBoostCombo.SelectedItem : _razer.CurrentGpuBoost;
            _razer.SetBoostLevels(cBoost, gBoost);
            HighlightPerfModeButtons(BladePerformanceMode.Custom);
            ShowToast(_gpuBoostCombo != null ? string.Format("Custom Boost -> CPU {0} / GPU {1}", cBoost, gBoost) : ("Custom CPU Boost -> " + cBoost));
        }

        private void ScheduleCpuStateLiveApply()
        {
            if (_cpuSliderDebounce == null)
            {
                _cpuSliderDebounce = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
                _cpuSliderDebounce.Tick += delegate
                {
                    _cpuSliderDebounce.Stop();
                    _lastCpuWriteUtc = DateTime.UtcNow;
                    ApplyCpuStateSlidersLive();
                };
            }
            ThrottleLiveWrite(ref _cpuSliderDebounce, ref _lastCpuWriteUtc, 45, delegate { ApplyCpuStateSlidersLive(); });
        }

        private void ApplyCpuStateSlidersLive()
        {
            int acMax = _cpuMaxAcDial != null ? (int)Math.Round(_cpuMaxAcDial.Value) : 100;
            int dcMax = _cpuMaxDcDial != null ? (int)Math.Round(_cpuMaxDcDial.Value) : Math.Min(85, acMax);
            _power.SetProcessorStates(5, acMax, 5, dcMax);
            ShowToast(string.Format("CPU Max States -> AC {0}% / Bat {1}%", acMax, dcMax));
        }

        private void ApplyManualFanPreset(int rpm, string presetKey)
        {
            if (_fanSliderDebounce != null) _fanSliderDebounce.Stop();
            _profiles.Settings.CustomFanCurveEnabled = false;
            _profiles.Save();
            if (_curveToggle != null) _curveToggle.SetCheckedSilent(false);
            _razer.SetManualFanRpm(rpm);
            _suppressPerfUiEvents = true;
            try
            {
                if (_manualFanDial != null && !_manualFanDial.IsDragging && rpm >= _manualFanDial.Minimum && rpm <= _manualFanDial.Maximum)
                    _manualFanDial.SetValueSilent(rpm);
                if (_manualFanLabel != null) _manualFanLabel.Text = "Manual Fan Speed Target: " + rpm + " RPM";
            }
            finally { _suppressPerfUiEvents = false; }
            HighlightFanPreset(presetKey);
            SyncTopQuickToggles();
            ShowToast("Manual Fan RPM -> " + rpm + " RPM");
        }

        private void HighlightFanPreset(string activeKey)
        {
            foreach (KeyValuePair<string, Button> kv in _fanPresetBtns)
                Theme.StylePillButton(kv.Value, kv.Key == activeKey);
            if (_perfFanModeBadgeText != null)
            {
                _perfFanModeBadgeText.Text = activeKey == "Curve"
                    ? "ACTIVE: CUSTOM CURVE"
                    : (activeKey == "Auto" ? "ACTIVE: AUTO EC CURVE" : ("ACTIVE: MANUAL " + _razer.TargetManualRpm + " RPM"));
            }
        }

        private void HighlightPerfModeButtons(BladePerformanceMode active)
        {
            foreach (KeyValuePair<BladePerformanceMode, Button> kv in _perfModeBtns)
                Theme.StylePillButton(kv.Value, kv.Key == active);
        }

        private UIElement BuildGpuPage()
        {
            StackPanel root = new StackPanel();
            string gpuDisplayName = _gpu.HasDiscreteGpu ? _gpu.DiscreteGpuName : (_gpu.HasIntegratedGpu ? _gpu.IntegratedGpuName : "Integrated Graphics");
            bool isNvidiaTuningCapable = _gpu.IsNvmlReady ||
                (_gpu.HasDiscreteGpu && !string.IsNullOrEmpty(_gpu.DiscreteGpuName) &&
                 _gpu.DiscreteGpuName.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0);

            root.Children.Add(Theme.CreateSectionHeader(gpuDisplayName,
                isNvidiaTuningCapable
                    ? string.Format("Automatic iGPU vs. Discrete GPU active-mode detection, accurate die temperature routing, and {0}W-{1}W Dynamic Boost tuning.", _gpu.MinPowerLimitW, _gpu.MaxPowerLimitW)
                    : "Live detected graphics adapter telemetry, active display routing, VRAM monitoring, and Windows graphics controls."));

            // Hero GPU Status Card
            StackPanel heroSp = new StackPanel();
            _gpuHeroTitle = new TextBlock
            {
                Text = gpuDisplayName + (_gpu.HasDiscreteGpu ? "  [Discrete GPU]" : "  [Integrated GPU]"),
                Foreground = Theme.Accent,
                FontSize = 14.5,
                FontWeight = FontWeights.Bold
            };
            _gpuHeroSub = new TextBlock
            {
                Text = "Reading driver, PCIe link, and P-State...",
                Foreground = Theme.TextSub,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 4)
            };
            _gpuHeroState = new TextBlock
            {
                Text = "Graphics State: Active",
                Foreground = Theme.InfoBrush,
                FontFamily = Theme.MonoFont,
                FontSize = 11.5
            };
            heroSp.Children.Add(_gpuHeroTitle);
            heroSp.Children.Add(_gpuHeroSub);
            heroSp.Children.Add(_gpuHeroState);
            root.Children.Add(Theme.CreateCard(null, null, heroSp));

            // 4 Metric Tiles (GPU Temp, Core/Mem Clocks, Power Draw, Dedicated VRAM)
            Grid gpuTiles = new Grid();
            for (int i = 0; i < 4; i++) gpuTiles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Border gt1 = Theme.CreateMetricTile("GPU Temp", out _gpuTempTileVal, out _gpuTempTileSub, Theme.Accent);
            Border gt2 = Theme.CreateMetricTile("Core / Mem Clocks", out _gpuClockTileVal, out _gpuClockTileSub, Theme.InfoBrush);
            Border gt3 = Theme.CreateMetricTile("Power Draw", out _gpuPowerTileVal, out _gpuPowerTileSub, Theme.WarnBrush);
            Border gt4 = Theme.CreateMetricTile("Dedicated VRAM", out _gpuVramTileVal, out _gpuVramTileSub, Theme.PurpleBrush);
            Grid.SetColumn(gt1, 0); Grid.SetColumn(gt2, 1); Grid.SetColumn(gt3, 2); Grid.SetColumn(gt4, 3);
            gpuTiles.Children.Add(gt1); gpuTiles.Children.Add(gt2); gpuTiles.Children.Add(gt3); gpuTiles.Children.Add(gt4);
            root.Children.Add(gpuTiles);

            _gpuVramBar = Theme.CreateBar(Theme.PurpleBrush, 100);
            _gpuVramBar.Height = 6;
            _gpuVramBar.Margin = new Thickness(0, 0, 10, 12);
            root.Children.Add(_gpuVramBar);

            // Live GPU Power & Temperature Chart
            _gpuPowerChart = new LiveChartControl(BladeHardwareDetector.FormatShortGpuTag(gpuDisplayName) + " Power Draw (W) & Temperature (C)", 0, Math.Max(130, _gpu.MaxPowerLimitW + 15), "", 60);
            _gpuChartPowerIdx = _gpuPowerChart.AddSeries("Power", "W", Color.FromRgb(255, 179, 0));
            _gpuChartTempIdx = _gpuPowerChart.AddSeries("Temp", "C", Theme.GetColorThemeSwatch(Theme.ActiveColorTheme, Theme.IsLightMode));
            _gpuPowerChart.Margin = new Thickness(0, 0, 0, 12);
            root.Children.Add(_gpuPowerChart);

            // Dual-GPU Routing Card — ONLY rendered when BOTH iGPU and dGPU are detected
            _gpuRoutingBtns.Clear();
            _gpuRoutingText = null;
            if (_gpu.HasDiscreteGpu && _gpu.HasIntegratedGpu)
            {
                StackPanel routePanel = new StackPanel();
                WrapPanel routeWrap = new WrapPanel();
                foreach (GpuRoutingMode rm in Enum.GetValues(typeof(GpuRoutingMode)))
                {
                    GpuRoutingMode cap = rm;
                    Button btn = Theme.CreateActionButton(NvmlGpuService.FormatRoutingModeShort(cap), false, delegate { ApplyGpuRoutingModeFromUi(cap); });
                    Theme.StylePillButton(btn, _gpu.CurrentRoutingMode == cap);
                    _gpuRoutingBtns[cap] = btn;
                    routeWrap.Children.Add(btn);
                }
                if (isNvidiaTuningCapable)
                    routeWrap.Children.Add(Theme.CreateActionButton("NVIDIA Control Panel", false, delegate { NvmlGpuService.OpenNvidiaControlPanel(); }));
                routeWrap.Children.Add(Theme.CreateActionButton("Windows Graphics Settings", false, delegate { NvmlGpuService.OpenWindowsGraphicsSettings(); }));
                _gpuRoutingText = new TextBlock { Text = _gpu.LastRoutingStatus, Foreground = Theme.TextSub, FontSize = 11.5, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
                routePanel.Children.Add(routeWrap);
                routePanel.Children.Add(_gpuRoutingText);
                root.Children.Add(Theme.CreateCard("Hybrid Optimus / MUX GPU Routing", "Detected Dual-GPU laptop (" + _gpu.IntegratedGpuName + " + " + _gpu.DiscreteGpuName + ").", routePanel));
            }

            // NVIDIA Power & Clock Tuning — ONLY rendered when NVIDIA NVML/dGPU is detected!
            _gpuTdpDial = null;
            _gpuTdpLabel = null;
            _gpuClockCapDial = null;
            _gpuClockCapLabel = null;
            _gpuClockBtns.Clear();
            if (isNvidiaTuningCapable)
            {
                StackPanel tunePanel = new StackPanel();
                _gpuTdpLabel = new TextBlock
                {
                    Text = string.Format("Dynamic Boost Power Limit Target: {0} W (Range: {1}W - {2}W)",
                        _gpu.ConfiguredPowerLimitW, _gpu.MinPowerLimitW, _gpu.MaxPowerLimitW),
                    Foreground = Theme.TextMain,
                    FontSize = 12,
                    Margin = new Thickness(0, 0, 0, 3)
                };
                _gpuClockCapLabel = new TextBlock
                {
                    Text = _gpu.ConfiguredMaxCoreClockMHz > 0
                        ? ("Core Clock Frequency Cap: " + _gpu.ConfiguredMaxCoreClockMHz + " MHz")
                        : "Core Clock Frequency Cap (Efficiency / Cool Gaming): Stock Boost (Unlocked)",
                    Foreground = Theme.TextSub,
                    FontSize = 11.5,
                    Margin = new Thickness(0, 0, 0, 8)
                };
                tunePanel.Children.Add(_gpuTdpLabel);
                tunePanel.Children.Add(_gpuClockCapLabel);

                WrapPanel gpuDialDeck = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
                _gpuTdpDial = new RotaryDialControl("GPU TDP Limit", "Dynamic Boost",
                    _gpu.MinPowerLimitW, _gpu.MaxPowerLimitW, _gpu.ConfiguredPowerLimitW, _gpu.DefaultPowerLimitW, 5, false,
                    _gpu.MinPowerLimitW + "W", _gpu.MaxPowerLimitW + "W",
                    delegate(double v) { return string.Format("{0:F0}W", v); });
                _gpuTdpDial.ValueChanged += delegate(double v)
                {
                    if (_suppressPerfUiEvents) return;
                    _gpuTdpLabel.Text = string.Format("Dynamic Boost Power Limit Target: {0} W (Range: {1}W - {2}W)",
                        (int)Math.Round(v), (int)_gpuTdpDial.Minimum, (int)_gpuTdpDial.Maximum);
                    ScheduleGpuTuningLiveApply(true);
                };
                _gpuTdpDial.ValueCommitted += delegate(double v)
                {
                    if (_suppressPerfUiEvents) return;
                    if (_gpuSliderDebounce != null) _gpuSliderDebounce.Stop();
                    int w = (int)Math.Round(v);
                    _gpu.SetPowerLimitWatts(w);
                    ShowToast("GPU Power Limit -> " + w + " W");
                };

                _gpuClockCapDial = new RotaryDialControl("GPU Clock Cap", "Core Freq Limit",
                    900, 2100, _gpu.ConfiguredMaxCoreClockMHz > 0 ? _gpu.ConfiguredMaxCoreClockMHz : 900, 900, 50, false,
                    "Stock", "2100",
                    delegate(double v) { return v <= 900 ? "Stock" : string.Format("{0:F0}MHz", v); });
                _gpuClockCapDial.ValueChanged += delegate(double v)
                {
                    if (_suppressPerfUiEvents) return;
                    int mhz = (int)Math.Round(v);
                    _gpuClockCapLabel.Text = mhz <= 900
                        ? "Core Clock Frequency Cap (Efficiency / Cool Gaming): Stock Boost (Unlocked)"
                        : ("Core Clock Frequency Cap: " + mhz + " MHz");
                    ScheduleGpuTuningLiveApply(false);
                };
                _gpuClockCapDial.ValueCommitted += delegate { if (_suppressPerfUiEvents) return; if (_gpuSliderDebounce != null) _gpuSliderDebounce.Stop(); ApplyGpuClockCapFromSliderLive(); };
                gpuDialDeck.Children.Add(_gpuTdpDial);
                gpuDialDeck.Children.Add(_gpuClockCapDial);
                tunePanel.Children.Add(gpuDialDeck);

                WrapPanel tuneBtns = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                tuneBtns.Children.Add(Theme.CreateActionButton("Apply Power Limit", true, delegate
                {
                    int w = (int)Math.Round(_gpuTdpDial.Value);
                    _gpu.SetPowerLimitWatts(w);
                    ShowToast("GPU Power Limit -> " + w + " W");
                }));
                Button applyCapBtn = Theme.CreateActionButton("Apply Clock Cap", false, delegate
                {
                    if (_gpuSliderDebounce != null) _gpuSliderDebounce.Stop();
                    ApplyGpuClockCapFromSliderLive();
                });
                Button cool1500 = Theme.CreateActionButton("Cool Gaming Preset (1500 MHz)", false, delegate
                {
                    if (_gpuSliderDebounce != null) _gpuSliderDebounce.Stop();
                    _gpu.SetCoreClockCap(1500);
                    _suppressPerfUiEvents = true;
                    try
                    {
                        _gpuClockCapDial.SetValueSilent(1500);
                        _gpuClockCapLabel.Text = "Core Clock Frequency Cap: 1500 MHz";
                    }
                    finally { _suppressPerfUiEvents = false; }
                    foreach (KeyValuePair<int, Button> kv in _gpuClockBtns) Theme.StylePillButton(kv.Value, kv.Key == 1500);
                    ShowToast("GPU Clock Cap -> 1500 MHz");
                });
                Button resetStock = Theme.CreateActionButton("Reset GPU Stock Defaults", false, delegate
                {
                    if (_gpuSliderDebounce != null) _gpuSliderDebounce.Stop();
                    _gpu.ResetAllGpuClocks();
                    _gpu.SetPowerLimitWatts(_gpu.DefaultPowerLimitW);
                    _suppressPerfUiEvents = true;
                    try
                    {
                        _gpuTdpDial.SetValueSilent(_gpu.DefaultPowerLimitW);
                        _gpuTdpLabel.Text = string.Format("Dynamic Boost Power Limit Target: {0} W (Range: {1}W - {2}W)",
                            _gpu.DefaultPowerLimitW, (int)_gpuTdpDial.Minimum, (int)_gpuTdpDial.Maximum);
                        _gpuClockCapDial.SetValueSilent(900);
                        _gpuClockCapLabel.Text = "Core Clock Frequency Cap (Efficiency / Cool Gaming): Stock Boost (Unlocked)";
                    }
                    finally { _suppressPerfUiEvents = false; }
                    foreach (KeyValuePair<int, Button> kv in _gpuClockBtns) Theme.StylePillButton(kv.Value, kv.Key == 0);
                    ShowToast("GPU Power & Clocks reset to factory stock");
                });
                Theme.StylePillButton(cool1500, _gpu.ConfiguredMaxCoreClockMHz == 1500);
                Theme.StylePillButton(resetStock, _gpu.ConfiguredMaxCoreClockMHz == 0);
                _gpuClockBtns[1500] = cool1500;
                _gpuClockBtns[0] = resetStock;
                tuneBtns.Children.Add(applyCapBtn);
                tuneBtns.Children.Add(cool1500);
                tuneBtns.Children.Add(resetStock);
                tunePanel.Children.Add(tuneBtns);

                root.Children.Add(Theme.CreateCard(BladeHardwareDetector.FormatShortGpuTag(gpuDisplayName) + " Power & Clock Tuning",
                    "Lower GPU peak clocks or TDP for cooler temperatures during sustained loads. Uses native nvml.dll & nvidia-smi.", tunePanel));
            }
            else
            {
                WrapPanel nonNvRow = new WrapPanel();
                nonNvRow.Children.Add(Theme.CreateActionButton("Windows Graphics Settings", true, delegate { NvmlGpuService.OpenWindowsGraphicsSettings(); }));
                StackPanel nonNvSp = new StackPanel();
                nonNvSp.Children.Add(new TextBlock
                {
                    Text = "Detected " + gpuDisplayName + " — NVIDIA NVML TDP & clock-lock controls are automatically hidden on non-NVIDIA graphics hardware.",
                    Foreground = Theme.TextSub,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 10)
                });
                nonNvSp.Children.Add(nonNvRow);
                root.Children.Add(Theme.CreateCard("Detected Graphics Controls", "Showing only controls supported by your detected graphics adapter.", nonNvSp));
            }
            return root;
        }

        private UIElement BuildDisplayPage()
        {
            StackPanel root = new StackPanel();
            root.Children.Add(Theme.CreateSectionHeader("Display & Color Calibration",
                "EDID OLED/IPS auto-detection, calibrated hardware RGB LUT color profiles, native refresh rate switching, and WMI brightness."));

            // Card 1: Active Panel & Refresh Rate (exact Snapshot 1 style)
            StackPanel activePanelSp = new StackPanel();
            DisplayModeInfo curDisp = _display.GetCurrentDisplayMode();
            _dispCurrentBig = new TextBlock
            {
                Text = string.Format("{0} x {1} @ {2} Hz", curDisp.Width, curDisp.Height, curDisp.RefreshRateHz),
                Foreground = Theme.Accent,
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 4)
            };
            _dispCurrentDetails = new TextBlock
            {
                Text = string.Format("{0}-bit Color · Active Brightness: {1} · Windows Plan: {2}",
                    curDisp.BitsPerPixel,
                    _display.SupportsInternalBrightness ? (_display.GetScreenBrightness() + "%") : "External OSD",
                    _power.GetActivePowerPlanName()),
                Foreground = Theme.TextSub,
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 0, 12)
            };
            activePanelSp.Children.Add(_dispCurrentBig);
            activePanelSp.Children.Add(_dispCurrentDetails);

            _dispHzPanel = new WrapPanel();
            _dispHzBtns.Clear();
            foreach (int hz in _display.GetSupportedRefreshRatesForCurrentResolution())
            {
                int cap = hz;
                Button hzBtn = Theme.CreateActionButton(cap + " Hz", false, delegate { ApplyQuickRefreshRate(cap); });
                Theme.StylePillButton(hzBtn, cap == curDisp.RefreshRateHz);
                _dispHzBtns[cap] = hzBtn;
                _dispHzPanel.Children.Add(hzBtn);
            }
            activePanelSp.Children.Add(_dispHzPanel);

            if (_display.SupportsDualModePanel)
            {
                WrapPanel dmWrap = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                dmWrap.Children.Add(new TextBlock { Text = "Dual-Mode Panel: ", Foreground = Theme.TextSub, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 4) });
                foreach (DisplayModeInfo dmPreset in _display.DualModePresets)
                {
                    DisplayModeInfo capM = dmPreset;
                    bool isCur = curDisp.Width == capM.Width && curDisp.Height == capM.Height;
                    Button dmBtn = Theme.CreateActionButton(string.Format("{0}x{1} @ {2} Hz", capM.Width, capM.Height, capM.RefreshRateHz), false, delegate
                    {
                        if (_display.SetDisplayMode(capM.Width, capM.Height, capM.RefreshRateHz))
                        {
                            List<int> updatedHz = _display.GetSupportedRefreshRatesForCurrentResolution();
                            if (updatedHz.Count > 0) { _detectedMinHz = updatedHz[0]; _detectedMaxHz = updatedHz[updatedHz.Count - 1]; }
                            ClearCachedPagesAndReferences();
                            BuildShellLayout();
                            SelectPage("Display");
                            ShowToast(string.Format("Dual-Mode -> {0}x{1} @ {2} Hz", capM.Width, capM.Height, capM.RefreshRateHz));
                        }
                        else ShowToast("Display driver rejected mode switch");
                    });
                    Theme.StylePillButton(dmBtn, isCur);
                    dmWrap.Children.Add(dmBtn);
                }
                activePanelSp.Children.Add(dmWrap);
            }
            root.Children.Add(Theme.CreateCard("Active Panel & Refresh Rate", "Auto-detected panel: " + _display.PanelInfo.DetectionReason, activePanelSp));

            // Card 2: Panel-Matched Color Accuracy Profiles (Hardware RGB LUT)
            StackPanel lutPanel = new StackPanel();
            DisplayColorProfile recommended = _display.PanelInfo.IsOled ? DisplayColorProfile.OledTrueBlackReference : DisplayColorProfile.IpsSrgbAccurate;
            Border edidBanner = new Border
            {
                Background = Theme.AccentSoft,
                BorderBrush = Theme.Accent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 7, 12, 7),
                Margin = new Thickness(0, 0, 0, 10),
                Child = new TextBlock
                {
                    Text = string.Format("Auto-Detected Panel Type: {0}  |  Recommended: {1}",
                        _display.PanelInfo.SummaryLine, DisplayController.FormatColorProfileLabel(recommended)),
                    Foreground = Theme.Accent,
                    FontFamily = Theme.MonoFont,
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap
                }
            };
            lutPanel.Children.Add(edidBanner);
            lutPanel.Children.Add(new TextBlock
            {
                Text = (_display.PanelInfo.IsOled ? "OLED" : "IPS LCD") + " Calibrated Color Profiles (Auto-Matched to Detected Panel):",
                Foreground = Theme.TextMain,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 6)
            });

            _colorProfBtns.Clear();
            WrapPanel lutWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            foreach (DisplayColorProfile p in DisplayController.GetProfilesForPanel(_display.PanelInfo.IsOled))
            {
                DisplayColorProfile cap = p;
                Button b = Theme.CreateActionButton(DisplayController.FormatColorProfileLabel(cap), false, delegate
                {
                    ApplyDisplayColorProfileFromUi(cap);
                });
                Theme.StylePillButton(b, _display.ActiveColorProfile == cap);
                _colorProfBtns[cap] = b;
                lutWrap.Children.Add(b);
            }
            lutPanel.Children.Add(lutWrap);

            _dispColorDescLbl = new TextBlock
            {
                Text = DisplayController.GetColorProfileDescription(_display.ActiveColorProfile),
                Foreground = Theme.InfoBrush,
                FontFamily = Theme.MonoFont,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            lutPanel.Children.Add(_dispColorDescLbl);

            WrapPanel lutActions = new WrapPanel();
            lutActions.Children.Add(Theme.CreateActionButton("Apply Recommended for Detected Panel", true, delegate { ApplyDisplayColorProfileFromUi(recommended); }));
            lutActions.Children.Add(Theme.CreateActionButton("Reset Hardware Gamma (Unity 1.00)", false, delegate
            {
                DisplayColorProfile unity = _display.PanelInfo.IsOled ? DisplayColorProfile.OledTrueBlackReference : DisplayColorProfile.IpsNativeReference;
                ApplyDisplayColorProfileFromUi(unity);
            }));
            lutPanel.Children.Add(lutActions);

            string panelKind = _display.PanelInfo.IsOled ? "OLED" : "IPS";
            root.Children.Add(Theme.CreateCard(panelKind + " Color Accuracy Profiles (Hardware RGB LUT)",
                "Showing only calibrated 16-bit hardware gamma & white-point curves matched to your detected " + panelKind + " display via Win32 SetDeviceGammaRamp.",
                lutPanel));

            // Card 3: Backlight Brightness (WMI) — ONLY shown when internal laptop backlight hardware is detected!
            _dispBrightLabel = null;
            _dispBrightDial = null;
            if (_display.SupportsInternalBrightness)
            {
                StackPanel brSp = new StackPanel();
                int curBr = _display.GetScreenBrightness();
                _pendingBrightPct = curBr;
                _dispBrightLabel = new TextBlock { Text = "Internal Panel Brightness: " + curBr + "%", Foreground = Theme.TextMain, FontSize = 12, Margin = new Thickness(0, 0, 0, 6) };
                _dispBrightDial = new RotaryDialControl("Backlight", "Internal Panel", 5, 100, curBr, 80, 5, false, "5%", "100%",
                    delegate(double v) { return string.Format("{0:F0}%", v); });
                _dispBrightDial.HorizontalAlignment = HorizontalAlignment.Left;
                _dispBrightDial.ValueChanged += delegate(double v)
                {
                    if (_suppressDispBrightSync) return;
                    int iv = (int)Math.Round(v);
                    _pendingBrightPct = iv;
                    _dispBrightLabel.Text = "Internal Panel Brightness: " + iv + "%";
                    if (_brightDebounce == null)
                    {
                        _brightDebounce = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
                        _brightDebounce.Tick += delegate
                        {
                            _brightDebounce.Stop();
                            _lastBrightWriteUtc = DateTime.UtcNow;
                            _display.SetScreenBrightness(_pendingBrightPct);
                        };
                    }
                    ThrottleLiveWrite(ref _brightDebounce, ref _lastBrightWriteUtc, 35, delegate
                    {
                        _display.SetScreenBrightness(_pendingBrightPct);
                    });
                };
                _dispBrightDial.ValueCommitted += delegate(double v) { if (_suppressDispBrightSync) return; if (_brightDebounce != null) _brightDebounce.Stop(); _lastBrightWriteUtc = DateTime.UtcNow; _display.SetScreenBrightness((int)Math.Round(v)); };
                brSp.Children.Add(_dispBrightLabel);
                brSp.Children.Add(_dispBrightDial);
                root.Children.Add(Theme.CreateCard("Backlight Brightness (WMI)", "Directly adjusts your laptop's internal display backlight.", brSp));
            }

            // Card 4: Smart AC / Battery Refresh Automation — ONLY shown when a battery / Razer laptop is detected!
            _autoRefreshToggle = null;
            _acRefreshCombo = null;
            _dcRefreshCombo = null;
            if (_sysMon.ReadBatteryTelemetry().Present || _razer.IsConnected || _razer.Capabilities.IsRazerLaptop)
            {
                StackPanel autoSp = new StackPanel();
                _autoRefreshToggle = new ToggleSwitchControl("Auto-Switch Hz", "AC / Battery Trigger", _profiles.Settings.AutoRefreshRateSwitch, "ON", "OFF", false);
                _autoRefreshToggle.Width = 220;
                _autoRefreshToggle.HorizontalAlignment = HorizontalAlignment.Left;
                _autoRefreshToggle.Toggled += delegate(bool on)
                {
                    _profiles.Settings.AutoRefreshRateSwitch = on;
                    _profiles.Save();
                    if (on)
                    {
                        bool onAc = _sysMon.ReadBatteryTelemetry().IsPluggedIn;
                        int targetHz = onAc ? _profiles.Settings.AcRefreshRateHz : _profiles.Settings.BatteryRefreshRateHz;
                        if (targetHz > 0) ApplyQuickRefreshRate(targetHz);
                    }
                    ShowToast("Auto Refresh Switching -> " + (on ? "ON" : "OFF"));
                };
                autoSp.Children.Add(_autoRefreshToggle);

                WrapPanel comboRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                comboRow.Children.Add(new TextBlock { Text = "On AC Power:", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) });
                _acRefreshCombo = Theme.CreateDarkComboBox();
                _acRefreshCombo.MinWidth = 110;
                _dcRefreshCombo = Theme.CreateDarkComboBox();
                _dcRefreshCombo.MinWidth = 110;
                foreach (int hz in _display.GetSupportedRefreshRatesForCurrentResolution())
                {
                    _acRefreshCombo.Items.Add(hz + " Hz");
                    _dcRefreshCombo.Items.Add(hz + " Hz");
                }
                _acRefreshCombo.SelectedItem = _profiles.Settings.AcRefreshRateHz + " Hz";
                _dcRefreshCombo.SelectedItem = _profiles.Settings.BatteryRefreshRateHz + " Hz";
                _acRefreshCombo.SelectionChanged += delegate
                {
                    if (_acRefreshCombo.SelectedItem != null)
                    {
                        int v;
                        if (int.TryParse(_acRefreshCombo.SelectedItem.ToString().Replace(" Hz", ""), out v))
                        {
                            _profiles.Settings.AcRefreshRateHz = v;
                            _profiles.Save();
                            if (_profiles.Settings.AutoRefreshRateSwitch && _sysMon.ReadBatteryTelemetry().IsPluggedIn)
                                ApplyQuickRefreshRate(v);
                        }
                    }
                };
                _dcRefreshCombo.SelectionChanged += delegate
                {
                    if (_dcRefreshCombo.SelectedItem != null)
                    {
                        int v;
                        if (int.TryParse(_dcRefreshCombo.SelectedItem.ToString().Replace(" Hz", ""), out v))
                        {
                            _profiles.Settings.BatteryRefreshRateHz = v;
                            _profiles.Save();
                            if (_profiles.Settings.AutoRefreshRateSwitch && !_sysMon.ReadBatteryTelemetry().IsPluggedIn)
                                ApplyQuickRefreshRate(v);
                        }
                    }
                };
                comboRow.Children.Add(_acRefreshCombo);
                comboRow.Children.Add(new TextBlock { Text = "On Battery:", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 6) });
                comboRow.Children.Add(_dcRefreshCombo);
                autoSp.Children.Add(comboRow);

                root.Children.Add(Theme.CreateCard("Smart AC / Battery Refresh Automation",
                    "Enjoy maximum refresh rate smoothness at your desk and automatic battery savings on the road.", autoSp));
            }
            return root;
        }

        private void ApplyDisplayColorProfileFromUi(DisplayColorProfile cap)
        {
            _display.ApplyColorProfile(cap);
            _profiles.Settings.DisplayColorProfile = cap;
            _profiles.Save();
            foreach (KeyValuePair<DisplayColorProfile, Button> kv in _colorProfBtns)
                Theme.StylePillButton(kv.Value, kv.Key == cap);
            if (_dispColorDescLbl != null) _dispColorDescLbl.Text = DisplayController.GetColorProfileDescription(cap);
            ShowToast("Color LUT -> " + DisplayController.FormatColorProfileLabel(cap));
        }

        private UIElement BuildBatteryPage()
        {
            StackPanel root = new StackPanel();
            bool hasBattery = _sysMon.ReadBatteryTelemetry().Present || _razer.IsConnected || _razer.Capabilities.IsRazerLaptop;
            root.Children.Add(Theme.CreateSectionHeader("Battery Health Optimizer & Power Plans",
                hasBattery
                    ? "Hardware charge threshold limiter (prevents Razer Blade Li-Po swelling), wear monitoring, and Windows power automation."
                    : "Detected AC Direct desktop power (no internal battery installed) — Windows power scheme controls active."));

            // 4 KPI Tiles + Full-Width Charge & Health Bars (exact Snapshot 1 layout)
            Grid battTiles = new Grid();
            for (int i = 0; i < 4; i++) battTiles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Border bt1 = Theme.CreateMetricTile("Charge Level", out _battChargeTileVal, out _battChargeTileSub, Theme.Accent);
            Border bt2 = Theme.CreateMetricTile("Est. Battery Life", out _battEtaTileVal, out _battEtaTileSub, Theme.PurpleBrush);
            Border bt3 = Theme.CreateMetricTile("Battery Health / Wear", out _battHealthTileVal, out _battHealthTileSub, Theme.InfoBrush);
            Border bt4 = Theme.CreateMetricTile("Power Flow & Voltage", out _battFlowTileVal, out _battFlowTileSub, Theme.WarnBrush);
            Grid.SetColumn(bt1, 0); Grid.SetColumn(bt2, 1); Grid.SetColumn(bt3, 2); Grid.SetColumn(bt4, 3);
            battTiles.Children.Add(bt1); battTiles.Children.Add(bt2); battTiles.Children.Add(bt3); battTiles.Children.Add(bt4);
            root.Children.Add(battTiles);

            root.Children.Add(new TextBlock { Text = "Current Charge", Foreground = Theme.TextSub, FontSize = 11, Margin = new Thickness(0, 2, 0, 4) });
            _battChargeBar = Theme.CreateBar(Theme.Accent, 100);
            _battChargeBar.Height = 7;
            _battChargeBar.Margin = new Thickness(0, 0, 10, 10);
            root.Children.Add(_battChargeBar);

            root.Children.Add(new TextBlock { Text = "Battery Pack Health (Full Charged vs Design Capacity)", Foreground = Theme.TextSub, FontSize = 11, Margin = new Thickness(0, 0, 0, 4) });
            _battHealthBar = Theme.CreateBar(Theme.InfoBrush, 100);
            _battHealthBar.Height = 7;
            _battHealthBar.Margin = new Thickness(0, 0, 10, 14);
            root.Children.Add(_battHealthBar);

            // Razer BHO Card — ONLY rendered when battery + BHO EC capability is detected!
            _bhoBtns.Clear();
            _bhoStatusText = null;
            _bhoThresholdLabel = null;
            _bhoThresholdDial = null;
            _bhoEnableToggle = null;
            _bhoFullChargeBtn = null;
            if (hasBattery && _razer.Capabilities.SupportsBho)
            {
                StackPanel bhoPanel = new StackPanel();
                WrapPanel bhoTop = new WrapPanel { Margin = new Thickness(0, 0, 0, 6), VerticalAlignment = VerticalAlignment.Center };
                _bhoEnableToggle = new ToggleSwitchControl("BHO Charge Cap", "Li-Po Swell Guard", _razer.IsBhoEnabled, "ON", "OFF", false);
                _bhoEnableToggle.Width = 200;
                _bhoEnableToggle.Toggled += delegate(bool on)
                {
                    int pct = on ? (_bhoThresholdDial != null ? Math.Min(80, Math.Max(50, (int)Math.Round(_bhoThresholdDial.Value))) : 80) : 100;
                    ApplyBhoFromUi(on, pct);
                };
                _bhoFullChargeBtn = Theme.CreateActionButton(!_razer.IsBhoEnabled ? "Allow 100% Full Charge: ON" : "Allow 100% Full Charge: OFF", false, delegate
                {
                    bool unlock = _razer.IsBhoEnabled;
                    ApplyBhoFromUi(!unlock, unlock ? 100 : Math.Min(80, _razer.BhoThresholdPct));
                });
                Theme.StylePillButton(_bhoFullChargeBtn, !_razer.IsBhoEnabled);
                Button syncEcBtn = Theme.CreateActionButton("Sync EC Battery State", false, delegate
                {
                    _razer.SetBatteryHealthOptimizer(_razer.IsBhoEnabled, _razer.BhoThresholdPct);
                    if (_bhoStatusText != null) _bhoStatusText.Text = _razer.LastBhoStatus;
                    ShowToast("Synced EC Battery Health Optimizer state.");
                });
                bhoTop.Children.Add(_bhoEnableToggle);
                bhoTop.Children.Add(_bhoFullChargeBtn);
                bhoTop.Children.Add(syncEcBtn);
                bhoPanel.Children.Add(bhoTop);

                _bhoStatusText = new TextBlock { Text = _razer.LastBhoStatus, Foreground = Theme.Accent, FontFamily = Theme.MonoFont, FontSize = 11, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
                bhoPanel.Children.Add(_bhoStatusText);

                int initSliderVal = _razer.IsBhoEnabled ? _razer.BhoThresholdPct : 100;
                _bhoThresholdLabel = new TextBlock { Text = FormatBhoThresholdText(_razer.IsBhoEnabled, initSliderVal), Foreground = Theme.TextMain, FontSize = 12, Margin = new Thickness(0, 4, 0, 6) };
                _bhoThresholdDial = new RotaryDialControl("Charge Limit", "BHO Threshold", 50, 100, initSliderVal, 80, 5, false, "50%", "100%",
                    delegate(double v) { return string.Format("{0:F0}%", v); });
                _bhoThresholdDial.HorizontalAlignment = HorizontalAlignment.Left;
                _bhoThresholdDial.ValueChanged += delegate(double v)
                {
                    if (_suppressBhoSlider) return;
                    int iv = (int)Math.Round(v);
                    _bhoThresholdLabel.Text = FormatBhoThresholdText(iv <= 80, iv);
                    if (_bhoSliderDebounce == null)
                    {
                        _bhoSliderDebounce = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(55) };
                        _bhoSliderDebounce.Tick += delegate
                        {
                            _bhoSliderDebounce.Stop();
                            _lastBhoWriteUtc = DateTime.UtcNow;
                            if (_bhoThresholdDial != null)
                            {
                                int bv = (int)Math.Round(_bhoThresholdDial.Value);
                                ApplyBhoFromUi(bv <= 80, bv > 80 ? 100 : bv);
                            }
                        };
                    }
                    ThrottleLiveWrite(ref _bhoSliderDebounce, ref _lastBhoWriteUtc, 55, delegate
                    {
                        ApplyBhoFromUi(iv <= 80, iv > 80 ? 100 : iv);
                    });
                };
                _bhoThresholdDial.ValueCommitted += delegate(double v)
                {
                    if (_suppressBhoSlider) return;
                    if (_bhoSliderDebounce != null) _bhoSliderDebounce.Stop();
                    _lastBhoWriteUtc = DateTime.UtcNow;
                    int iv = (int)Math.Round(v);
                    ApplyBhoFromUi(iv <= 80, iv > 80 ? 100 : iv);
                };
                bhoPanel.Children.Add(_bhoThresholdLabel);
                bhoPanel.Children.Add(_bhoThresholdDial);

                WrapPanel bhoBtns = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                bhoBtns.Children.Add(Theme.CreateActionButton("Apply Charge Limit to EC", true, delegate
                {
                    int v = (int)Math.Round(_bhoThresholdDial.Value);
                    ApplyBhoFromUi(v <= 80, v > 80 ? 100 : v);
                }));
                Button b60 = Theme.CreateActionButton("Desk Protection (60%)", false, delegate { ApplyBhoFromUi(true, 60); });
                Button b80 = Theme.CreateActionButton("Balanced Health (80%)", false, delegate { ApplyBhoFromUi(true, 80); });
                Button b100 = Theme.CreateActionButton("Full Charge (100% / BHO Off)", false, delegate { ApplyBhoFromUi(false, 100); });
                Theme.StylePillButton(b60, _razer.IsBhoEnabled && _razer.BhoThresholdPct == 60);
                Theme.StylePillButton(b80, _razer.IsBhoEnabled && _razer.BhoThresholdPct == 80);
                Theme.StylePillButton(b100, !_razer.IsBhoEnabled);
                _bhoBtns[60] = b60; _bhoBtns[80] = b80; _bhoBtns[100] = b100;
                bhoBtns.Children.Add(b60); bhoBtns.Children.Add(b80); bhoBtns.Children.Add(b100);
                bhoPanel.Children.Add(bhoBtns);

                root.Children.Add(Theme.CreateCard("Razer Battery Health Optimizer & 100% Charge Control (USB HID Class 0x07)",
                    "Writes directly to the Razer Embedded Controller to either unlock full 100% charging or cap charging at 50%-80% to prevent Li-Po swelling.",
                    bhoPanel));
            }

            // Calibration Card — ONLY rendered when an internal battery is detected!
            _calGuidanceText = null;
            _calProgressBar = null;
            _calToggleBtn = null;
            _calAdvanceBtn = null;
            _calTimerText = null;
            _calStageBadgeText = null;
            _calStepPills = null;
            _battCalAssistToggle = null;
            if (hasBattery)
            {
                StackPanel calPanel = new StackPanel();
                DockPanel calHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                _calTimerText = new TextBlock { Text = "Elapsed: 00:00:00", Foreground = Theme.TextSub, FontFamily = Theme.MonoFont, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                DockPanel.SetDock(_calTimerText, Dock.Left);
                calHdr.Children.Add(_calTimerText);
                _calStageBadgeText = new TextBlock { Text = "STATUS: READY", Foreground = Theme.TextMain, FontFamily = Theme.MonoFont, FontSize = 10.5 };
                calHdr.Children.Add(new Border
                {
                    Background = Theme.BgInput,
                    BorderBrush = Theme.BorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(8, 3, 8, 3),
                    Child = _calStageBadgeText
                });
                calPanel.Children.Add(calHdr);

                Grid stepGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                string[] stepTitles = new string[] { "1. Charge 100%", "2. Discharge 6%", "3. Recharge 100%", "4. Restore & Done" };
                _calStepPills = new Border[4];
                for (int i = 0; i < 4; i++)
                {
                    stepGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    Border pill = new Border
                    {
                        Background = Theme.BgInput,
                        BorderBrush = Theme.BorderBrush,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(5),
                        Padding = new Thickness(6, 5, 6, 5),
                        Margin = new Thickness(0, 0, i < 3 ? 6 : 0, 0),
                        Child = new TextBlock { Text = stepTitles[i], Foreground = Theme.TextSub, FontFamily = Theme.MonoFont, FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center }
                    };
                    _calStepPills[i] = pill;
                    Grid.SetColumn(pill, i);
                    stepGrid.Children.Add(pill);
                }
                calPanel.Children.Add(stepGrid);

                _calGuidanceText = new TextBlock { Text = _battCal.GetGuidanceText(_lastSnap != null ? _lastSnap.Battery : null), Foreground = Theme.TextMain, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
                _calProgressBar = Theme.CreateBar(Theme.Accent, 100);
                _calProgressBar.Height = 6;
                _battCalAssistToggle = new ToggleSwitchControl("Auto-Discharge Assist", "Steady ~15W Stage 2 Load", _battCal.SteadyDischargeAssist, "ON", "OFF", false);
                _battCalAssistToggle.Width = 230;
                _battCalAssistToggle.HorizontalAlignment = HorizontalAlignment.Left;
                _battCalAssistToggle.Margin = new Thickness(0, 10, 0, 10);
                _battCalAssistToggle.Toggled += delegate(bool on)
                {
                    _battCal.SteadyDischargeAssist = on;
                    ShowToast("Calibration Discharge Assist -> " + (on ? "ON (~15W Stage 2 Load)" : "OFF (Passive)"));
                };

                WrapPanel calBtns = new WrapPanel();
                _calToggleBtn = Theme.CreateActionButton(_battCal.IsRunning ? "Stop Battery Calibration" : "Auto-Calibrate Battery: OFF (Click to Start)", false, delegate
                {
                    _battCal.ToggleAutomatedCalibration(_lastSnap != null ? _lastSnap.Battery : null, _razer, _display);
                    _calToggleBtn.Content = _battCal.IsRunning ? "Stop Battery Calibration" : "Auto-Calibrate Battery: OFF (Click to Start)";
                    Theme.StyleAlertPillButton(_calToggleBtn, _battCal.IsRunning);
                });
                _calAdvanceBtn = Theme.CreateActionButton("Skip / Next Stage", false, delegate
                {
                    _battCal.AdvanceStageManually(_lastSnap != null ? _lastSnap.Battery : null, _razer, _display);
                });
                calBtns.Children.Add(_calToggleBtn);
                calBtns.Children.Add(_calAdvanceBtn);
                calBtns.Children.Add(Theme.CreateActionButton("Generate Windows Battery Report", false, delegate
                {
                    string f = _battCal.GenerateWindowsBatteryReport();
                    ShowToast(f != null ? "Battery report saved to Desktop" : "Unable to generate battery report");
                }));
                calPanel.Children.Add(_calGuidanceText);
                calPanel.Children.Add(_calProgressBar);
                calPanel.Children.Add(_battCalAssistToggle);
                calPanel.Children.Add(calBtns);

                root.Children.Add(Theme.CreateCard("Automated Smart Battery Gauge Calibration",
                    "One-click toggle runs a hands-free 100% -> 6% -> 100% calibration: automatically pauses BHO, switches display/power per stage, alerts on AC plug/unplug, and restores everything when finished.",
                    calPanel));
            }

            // Windows Power Schemes & AC/Battery Automation
            StackPanel pwrPanel = new StackPanel();
            WrapPanel planRow = new WrapPanel { Margin = new Thickness(0, 0, 0, hasBattery ? 8 : 0), VerticalAlignment = VerticalAlignment.Center };
            planRow.Children.Add(new TextBlock { Text = "Windows Power Plan:", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) });
            _winPowerPlanCombo = Theme.CreateDarkComboBox();
            _winPowerPlanCombo.MinWidth = 220;
            List<PowerPlanInfo> plans = _power.GetPowerPlans();
            _suppressPowerPlanEvents = true;
            foreach (PowerPlanInfo pl in plans)
            {
                _winPowerPlanCombo.Items.Add(pl.Name);
                if (pl.IsActive) _winPowerPlanCombo.SelectedItem = pl.Name;
            }
            if (_winPowerPlanCombo.SelectedIndex < 0 && _winPowerPlanCombo.Items.Count > 0) _winPowerPlanCombo.SelectedIndex = 0;
            _suppressPowerPlanEvents = false;
            _winPowerPlanCombo.SelectionChanged += delegate
            {
                if (_suppressPowerPlanEvents) return;
                ActivateSelectedWindowsPowerPlanLive();
            };
            planRow.Children.Add(_winPowerPlanCombo);
            planRow.Children.Add(Theme.CreateActionButton("Activate Plan", true, delegate
            {
                ActivateSelectedWindowsPowerPlanLive();
            }));
            planRow.Children.Add(Theme.CreateActionButton("Unlock Ultimate Performance", false, delegate
            {
                _power.UnlockUltimatePerformancePlan();
                _suppressPowerPlanEvents = true;
                try
                {
                    _winPowerPlanCombo.Items.Clear();
                    foreach (PowerPlanInfo pl in _power.GetPowerPlans())
                    {
                        _winPowerPlanCombo.Items.Add(pl.Name);
                        if (pl.IsActive) _winPowerPlanCombo.SelectedItem = pl.Name;
                    }
                }
                finally { _suppressPowerPlanEvents = false; }
                ShowToast("Ultimate Performance power scheme unlocked.");
            }));
            pwrPanel.Children.Add(planRow);

            _autoPowerSwitchToggle = null;
            _acAutoProfileCombo = null;
            _batAutoProfileCombo = null;
            if (hasBattery)
            {
                _autoPowerSwitchToggle = new ToggleSwitchControl("Auto-Switch Profile", "AC / Battery Power", _profiles.Settings.AutoSwitchOnPowerChange, "ON", "OFF", false);
                _autoPowerSwitchToggle.Width = 220;
                _autoPowerSwitchToggle.HorizontalAlignment = HorizontalAlignment.Left;
                _autoPowerSwitchToggle.Toggled += delegate(bool on)
                {
                    _profiles.Settings.AutoSwitchOnPowerChange = on;
                    _profiles.Save();
                    ShowToast("Auto Profile Switching -> " + (on ? "ON" : "OFF"));
                };
                pwrPanel.Children.Add(_autoPowerSwitchToggle);

                WrapPanel autoProfRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                autoProfRow.Children.Add(new TextBlock { Text = "AC Profile:", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) });
                _acAutoProfileCombo = Theme.CreateDarkComboBox();
                _batAutoProfileCombo = Theme.CreateDarkComboBox();
                foreach (BladeProfile pr in _profiles.Settings.Profiles)
                {
                    _acAutoProfileCombo.Items.Add(pr.Name);
                    _batAutoProfileCombo.Items.Add(pr.Name);
                }
                _acAutoProfileCombo.SelectedItem = _profiles.Settings.AcAutoProfileName;
                _batAutoProfileCombo.SelectedItem = _profiles.Settings.BatteryAutoProfileName;
                _acAutoProfileCombo.SelectionChanged += delegate { if (_acAutoProfileCombo.SelectedItem != null) { _profiles.Settings.AcAutoProfileName = _acAutoProfileCombo.SelectedItem.ToString(); _profiles.Save(); } };
                _batAutoProfileCombo.SelectionChanged += delegate { if (_batAutoProfileCombo.SelectedItem != null) { _profiles.Settings.BatteryAutoProfileName = _batAutoProfileCombo.SelectedItem.ToString(); _profiles.Save(); } };
                autoProfRow.Children.Add(_acAutoProfileCombo);
                autoProfRow.Children.Add(new TextBlock { Text = "Battery Profile:", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 6) });
                autoProfRow.Children.Add(_batAutoProfileCombo);
                pwrPanel.Children.Add(autoProfRow);
            }

            root.Children.Add(Theme.CreateCard("Windows Power Schemes & AC/Battery Automation",
                "Coordinate Windows power plans with Razer EC profiles automatically.", pwrPanel));
            return root;
        }

        private bool _pendingGpuTdpApply;

        private void ScheduleGpuTuningLiveApply(bool isTdp)
        {
            _pendingGpuTdpApply = isTdp;
            if (_gpuSliderDebounce == null)
            {
                _gpuSliderDebounce = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
                _gpuSliderDebounce.Tick += delegate
                {
                    _gpuSliderDebounce.Stop();
                    _lastGpuWriteUtc = DateTime.UtcNow;
                    ApplyPendingGpuTuningNow();
                };
            }
            ThrottleLiveWrite(ref _gpuSliderDebounce, ref _lastGpuWriteUtc, 50, ApplyPendingGpuTuningNow);
        }

        private void ApplyPendingGpuTuningNow()
        {
            if (_pendingGpuTdpApply && _gpuTdpDial != null)
            {
                int w = (int)Math.Round(_gpuTdpDial.Value);
                _gpu.SetPowerLimitWatts(w);
                ShowToast("GPU Power Limit -> " + w + " W");
            }
            else
            {
                ApplyGpuClockCapFromSliderLive();
            }
        }

        private void ApplyGpuClockCapFromSliderLive()
        {
            if (_gpuClockCapDial == null) return;
            int mhz = (int)Math.Round(_gpuClockCapDial.Value);
            if (mhz <= 900)
            {
                _gpu.ResetAllGpuClocks();
                foreach (KeyValuePair<int, Button> kv in _gpuClockBtns) Theme.StylePillButton(kv.Value, kv.Key == 0);
                ShowToast("GPU Clocks unlocked to stock");
            }
            else
            {
                _gpu.SetCoreClockCap(mhz);
                foreach (KeyValuePair<int, Button> kv in _gpuClockBtns) Theme.StylePillButton(kv.Value, kv.Key == mhz);
                ShowToast("GPU Clock Cap -> " + mhz + " MHz");
            }
        }

        private void ActivateSelectedWindowsPowerPlanLive()
        {
            if (_winPowerPlanCombo == null || _winPowerPlanCombo.SelectedItem == null) return;
            string chosen = _winPowerPlanCombo.SelectedItem.ToString();
            if (string.IsNullOrEmpty(chosen)) return;
            foreach (PowerPlanInfo pl in _power.GetPowerPlans())
            {
                if (string.Equals(pl.Name, chosen, StringComparison.OrdinalIgnoreCase))
                {
                    _power.ActivatePowerPlan(pl.Guid);
                    ShowToast("Power Plan -> " + pl.Name);
                    break;
                }
            }
        }

        private static string FormatBhoThresholdText(bool enabled, int pct)
        {
            return enabled
                ? string.Format("Target Charge Limit: {0}% (Battery Health Optimizer ON)", pct)
                : "Target Charge Limit: 100% (Full Charge Unlocked — Battery Health Optimizer OFF)";
        }

        private void ApplyBhoFromUi(bool enabled, int pct)
        {
            if (_bhoSliderDebounce != null) _bhoSliderDebounce.Stop();
            _razer.SetBatteryHealthOptimizer(enabled, pct);
            if (_bhoEnableToggle != null) _bhoEnableToggle.SetCheckedSilent(enabled);
            _suppressBhoSlider = true;
            try
            {
                if (_bhoThresholdDial != null && !_bhoThresholdDial.IsDragging) _bhoThresholdDial.SetValueSilent(enabled ? pct : 100);
            }
            finally { _suppressBhoSlider = false; }
            if (_bhoThresholdLabel != null) _bhoThresholdLabel.Text = FormatBhoThresholdText(enabled, enabled ? pct : 100);
            if (_bhoFullChargeBtn != null)
            {
                _bhoFullChargeBtn.Content = !enabled ? "Allow 100% Full Charge: ON" : "Allow 100% Full Charge: OFF";
                Theme.StylePillButton(_bhoFullChargeBtn, !enabled);
            }
            int activeKey = enabled ? pct : 100;
            foreach (KeyValuePair<int, Button> kv in _bhoBtns) Theme.StylePillButton(kv.Value, kv.Key == activeKey);
            if (_bhoStatusText != null) _bhoStatusText.Text = _razer.LastBhoStatus;
            ShowToast(enabled ? ("BHO Charge Cap -> " + pct + "%") : "BHO OFF — 100% Full Charge Unlocked");
        }
    }
}
