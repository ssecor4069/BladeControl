using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using BladeControl.Hardware;
using BladeControl.Models;
using BladeControl.Services;

namespace BladeControl.UI
{
    public partial class MainWindow
    {
        // Chroma elements (exact Snapshot 1 single-page layout + 1:1 Per-Key)
        private ChromaEffectMode _selChromaMode = ChromaEffectMode.Static;
        private LogoLedMode _selLogoMode = LogoLedMode.Static;
        private byte _selR = 68, _selG = 214, _selB = 44;
        private Border _chromaPreviewBar;
        private TextBlock _chromaStatusText, _chromaHexLabel, _kbdBrightLabel, _studioHoverLabel, _perKeyStatusLabel;
        private TextBox _chromaHexBox, _customSwatchNameBox;
        private ComboBox _chromaTransportCombo;
        private RotaryDialControl _kbdBrightDial;
        private Slider _chromaRSlider, _chromaGSlider, _chromaBSlider;
        private bool _suppressChromaSliders;
        private WrapPanel _swatchPanel;
        private ColorPickerCanvas _colorPicker;
        private PerKeyKeyboardControl _perKeyBoard;
        private Button _perKeyLiveSyncBtn;
        private bool _perKeyLiveSync = true;
        private ToggleSwitchControl _kbdGamingModeToggle, _kbdFnRowToggle;
        private System.Windows.Threading.DispatcherTimer _chromaColorDebounce;
        private System.Windows.Threading.DispatcherTimer _kbdBrightDebounce;
        private System.Windows.Threading.DispatcherTimer _perKeyPushDebounce;
        private System.Windows.Threading.DispatcherTimer _perKeySaveDebounce;
        private DateTime _lastChromaWriteUtc = DateTime.MinValue;
        private DateTime _lastKbdBrightWriteUtc = DateTime.MinValue;
        private DateTime _lastPerKeyWriteUtc = DateTime.MinValue;
        private int _pendingKbdBrightPct = 75;
        private readonly Dictionary<ChromaEffectMode, Button> _chromaEffectBtns = new Dictionary<ChromaEffectMode, Button>();
        private readonly Dictionary<LogoLedMode, Button> _logoModeBtns = new Dictionary<LogoLedMode, Button>();
        private readonly Dictionary<ChromaStudioTool, Button> _studioToolBtns = new Dictionary<ChromaStudioTool, Button>();
        private readonly Dictionary<string, Button> _studioZoneBtns = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> _studioLayoutBtns = new Dictionary<string, Button>();
        private readonly List<KeyValuePair<CustomColorSwatch, Button>> _swatchBtnEntries = new List<KeyValuePair<CustomColorSwatch, Button>>();

        // Audio elements (Snapshot 1 Audio Console + instant live HW + Rotary Dials + Toggle Switches)
        private ComboBox _audioDevCombo;
        private TextBlock _audioSysFxStatusLabel, _audioApoText, _audioDeviceLabel, _audioCapsSummaryLabel;
        private TextBlock _audioVolLabel, _audioBalanceLabel, _volBoostStatusLabel, _audioCurveReadoutLabel;
        private Button _audioSysFxToggleBtn, _audioMuteBtn;
        private RotaryDialControl _audioVolDial, _audioBalanceDial;
        private ProgressBar _audioVuBar;
        private ToggleSwitchControl _audioVolBoostToggle, _audioAntiClipToggle, _audioHeadphoneToggle, _audioNormToggle, _audioEqToggle;
        private StackPanel _audioEqControlsWrap, _audioSessionsPanel;
        private RotaryDialControl _odGainDial, _bassBoostDial, _voiceClarityDial, _spatialWidthDial;
        private RotaryDialControl _hiResBassDial, _hiResMidDial, _hiResTrebleDial, _spectralTiltDial;
        private readonly Dictionary<SurroundEngineMode, Button> _surroundBtns = new Dictionary<SurroundEngineMode, Button>();
        private readonly Dictionary<ThxSpatialMode, Button> _thxModeBtns = new Dictionary<ThxSpatialMode, Button>();
        private readonly Dictionary<SpatialRoomSize, Button> _roomSizeBtns = new Dictionary<SpatialRoomSize, Button>();
        private readonly Dictionary<ThxStageWidth, Button> _thxStageBtns = new Dictionary<ThxStageWidth, Button>();
        private readonly Dictionary<ThxEqPreset, Button> _eqPresetBtns = new Dictionary<ThxEqPreset, Button>();
        private readonly Slider[] _eqSliders = new Slider[10];
        private readonly TextBlock[] _eqValLabels = new TextBlock[10];
        private bool _suppressAudioUiEvents;
        private System.Windows.Threading.DispatcherTimer _audioSaveDebounce;

        // Profiles elements (exact Snapshot 1 layout + commercial toggle switches)
        private StackPanel _profilesListPanel;
        private TextBox _newProfileNameBox;
        private ComboBox _pollIntervalCombo;

        // Tools elements (exact Snapshot 1 layout + highlighted toggle pills)
        private TextBlock _toolRamHeroVal, _toolRamHeroSub, _toolRamAvailVal, _toolRamAvailSub, _toolRamStatusLbl;
        private ProgressBar _toolRamUsageBar, _toolDiskProgressBar;
        private ToggleSwitchControl _toolRamStandbyToggle;
        private bool _cleanUserTemp = true, _cleanWinTemp = true, _cleanShader = true, _cleanWinUpd, _cleanRecycle;
        private StackPanel _toolDrivesPanel;
        private TextBlock _toolTrimStatusLbl, _toolDiskScanSummaryLbl, _toolDiskStatusLbl;

        // =========================================================================
        // CHROMA PAGE — Exact Snapshot 1 Single-Page Layout + 1:1 Disjoint Per-Key
        // =========================================================================
        private UIElement BuildChromaPage()
        {
            _chromaEffectBtns.Clear();
            _logoModeBtns.Clear();
            _studioToolBtns.Clear();
            _studioZoneBtns.Clear();
            _studioLayoutBtns.Clear();
            _swatchBtnEntries.Clear();

            BladeLaptopCapabilities caps = _razer.Capabilities;
            StackPanel root = new StackPanel();
            root.Children.Add(Theme.CreateSectionHeader(
                caps.SupportsPerKeyRgb ? "Chroma Per-Key RGB & Lid Logo" : "Chroma RGB Keyboard Lighting",
                "Lightweight direct USB HID keyboard lighting" + (caps.SupportsLidLogo ? " & Razer lid logo control" : "") + " — zero Razer Synapse overhead."));

            // Card 1: Keyboard Matrix, Custom RGB Picker & Lid Logo
            StackPanel kbCard = new StackPanel();
            _chromaPreviewBar = new Border
            {
                Height = 36,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromRgb(_selR, _selG, _selB)),
                Margin = new Thickness(0, 0, 0, 10),
                Child = new TextBlock
                {
                    Text = (caps.ShortBadgeName + (caps.SupportsPerKeyRgb ? " PER-KEY CHROMA PREVIEW" : " CHROMA PREVIEW")).ToUpperInvariant(),
                    Foreground = Colors.White.A > 0 ? Brushes.White : Theme.TextMain,
                    FontSize = 11.5,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            kbCard.Children.Add(_chromaPreviewBar);

            _chromaStatusText = new TextBlock
            {
                Text = "RGB Transport: " + _razer.LastRgbStatus,
                Foreground = Theme.InfoBrush,
                FontFamily = Theme.MonoFont,
                FontSize = 11,
                Margin = new Thickness(0, 0, 0, 8),
                TextWrapping = TextWrapping.Wrap
            };
            kbCard.Children.Add(_chromaStatusText);

            WrapPanel transportRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center };
            transportRow.Children.Add(new TextBlock { Text = "RGB Transport:", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) });
            _chromaTransportCombo = Theme.CreateDarkComboBox();
            _chromaTransportCombo.MinWidth = 260;
            _chromaTransportCombo.Items.Add("Auto (Chroma SDK if Synapse running, else USB HID)");
            _chromaTransportCombo.Items.Add("Direct USB HID (Zero Synapse)");
            _chromaTransportCombo.Items.Add("Razer Chroma SDK (REST localhost:54235)");
            _chromaTransportCombo.SelectedIndex = _razer.RgbTransport == RgbTransportPreference.DirectUsbHid ? 1 : (_razer.RgbTransport == RgbTransportPreference.RazerChromaSdk ? 2 : 0);
            _chromaTransportCombo.SelectionChanged += delegate
            {
                int idx = _chromaTransportCombo.SelectedIndex;
                _razer.RgbTransport = idx == 1 ? RgbTransportPreference.DirectUsbHid : (idx == 2 ? RgbTransportPreference.RazerChromaSdk : RgbTransportPreference.Auto);
                _razer.SetChromaEffect(_selChromaMode, _selR, _selG, _selB);
                if (_chromaStatusText != null) _chromaStatusText.Text = "RGB Transport: " + _razer.LastRgbStatus;
            };
            transportRow.Children.Add(_chromaTransportCombo);
            transportRow.Children.Add(Theme.CreateActionButton("Test RGB Flash", false, delegate
            {
                _razer.RunRgbFlashTest(delegate(string st)
                {
                    Dispatcher.BeginInvoke(new Action(delegate { if (_chromaStatusText != null) _chromaStatusText.Text = "RGB Transport: " + st; }));
                });
            }));
            transportRow.Children.Add(Theme.CreateActionButton("Reconnect HID", false, delegate
            {
                bool ok = _razer.TryConnect();
                if (_chromaStatusText != null) _chromaStatusText.Text = "RGB Transport: " + _razer.LastRgbStatus;
                ShowToast(ok ? ("Connected: " + _razer.ConnectedDeviceName) : "No Razer USB HID detected (Preview mode)");
            }));
            kbCard.Children.Add(transportRow);

            _pendingKbdBrightPct = _razer.KeyboardBrightnessPct;
            _kbdBrightLabel = new TextBlock { Text = "Keyboard Backlight Brightness: " + _pendingKbdBrightPct + "%", Foreground = Theme.TextMain, FontSize = 12, Margin = new Thickness(0, 0, 0, 6) };
            _kbdBrightDial = new RotaryDialControl("KBD Brightness", "Backlight Level", 0, 100, _pendingKbdBrightPct, 100, 5, false, "0%", "100%",
                delegate(double v) { return string.Format("{0:F0}%", v); });
            _kbdBrightDial.HorizontalAlignment = HorizontalAlignment.Left;
            _kbdBrightDial.ValueChanged += delegate(double v)
            {
                int iv = (int)Math.Round(v);
                _pendingKbdBrightPct = iv;
                _kbdBrightLabel.Text = "Keyboard Backlight Brightness: " + iv + "%";
                if (_kbdBrightDebounce == null)
                {
                    _kbdBrightDebounce = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
                    _kbdBrightDebounce.Tick += delegate
                    {
                        _kbdBrightDebounce.Stop();
                        _lastKbdBrightWriteUtc = DateTime.UtcNow;
                        _razer.SetKeyboardBrightness(_pendingKbdBrightPct);
                    };
                }
                ThrottleLiveWrite(ref _kbdBrightDebounce, ref _lastKbdBrightWriteUtc, 35, delegate
                {
                    _razer.SetKeyboardBrightness(_pendingKbdBrightPct);
                });
            };
            _kbdBrightDial.ValueCommitted += delegate(double v) { if (_kbdBrightDebounce != null) _kbdBrightDebounce.Stop(); _lastKbdBrightWriteUtc = DateTime.UtcNow; _razer.SetKeyboardBrightness((int)Math.Round(v)); };
            kbCard.Children.Add(_kbdBrightLabel);
            kbCard.Children.Add(_kbdBrightDial);

            kbCard.Children.Add(new TextBlock { Text = "Lighting Effect Mode:", Foreground = Theme.TextSub, FontSize = 12, Margin = new Thickness(0, 10, 0, 6) });
            WrapPanel effRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            foreach (ChromaEffectMode em in Enum.GetValues(typeof(ChromaEffectMode)))
            {
                ChromaEffectMode cap = em;
                Button b = Theme.CreateActionButton(cap.ToString(), false, delegate
                {
                    _selChromaMode = cap;
                    _razer.SetChromaEffect(cap, _selR, _selG, _selB);
                    foreach (KeyValuePair<ChromaEffectMode, Button> kv in _chromaEffectBtns) Theme.StylePillButton(kv.Value, kv.Key == cap);
                    if (_chromaStatusText != null) _chromaStatusText.Text = "RGB Transport: " + _razer.LastRgbStatus;
                    ShowToast("Chroma Effect -> " + cap);
                });
                Theme.StylePillButton(b, _selChromaMode == cap);
                _chromaEffectBtns[cap] = b;
                effRow.Children.Add(b);
            }
            kbCard.Children.Add(effRow);

            // Lid Snake Logo — ONLY shown if detected hardware supports Lid Logo!
            if (caps.SupportsLidLogo)
            {
                WrapPanel logoRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center };
                logoRow.Children.Add(new TextBlock { Text = "Lid Snake Logo: ", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) });
                foreach (LogoLedMode lm in Enum.GetValues(typeof(LogoLedMode)))
                {
                    LogoLedMode cap = lm;
                    Button lb = Theme.CreateActionButton(cap.ToString(), false, delegate
                    {
                        _selLogoMode = cap;
                        _razer.SetLogoLedMode(cap);
                        foreach (KeyValuePair<LogoLedMode, Button> kv in _logoModeBtns) Theme.StylePillButton(kv.Value, kv.Key == cap);
                        ShowToast("Lid Snake Logo -> " + cap);
                    });
                    Theme.StylePillButton(lb, _selLogoMode == cap);
                    _logoModeBtns[cap] = lb;
                    logoRow.Children.Add(lb);
                }
                kbCard.Children.Add(logoRow);
            }

            // Razer EC Keyboard Hardware Switches (Gaming Mode + Fn-Row Default)
            WrapPanel ecKbdRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            _kbdGamingModeToggle = new ToggleSwitchControl("Gaming Mode", "Locks Windows Key", _razer.IsGamingModeEnabled, "ON", "OFF", false);
            _kbdGamingModeToggle.Toggled += delegate(bool on) { _razer.SetGamingMode(on); ShowToast("Gaming Mode -> " + (on ? "ON" : "OFF")); };
            _kbdFnRowToggle = new ToggleSwitchControl("Fn-Row Default", "Top Row Keys", _razer.IsFnMediaPrimary, "Media", "F1-F12", false);
            _kbdFnRowToggle.Toggled += delegate(bool mediaPrimary) { _razer.SetFnRowMode(mediaPrimary); ShowToast("Fn-Row -> " + (mediaPrimary ? "Media Keys" : "F1-F12")); };
            ecKbdRow.Children.Add(_kbdGamingModeToggle);
            ecKbdRow.Children.Add(_kbdFnRowToggle);
            kbCard.Children.Add(ecKbdRow);

            // Full-width Snapshot 1 ColorPickerCanvas (SV square + horizontal rainbow hue bar)
            _colorPicker = new ColorPickerCanvas(_selR, _selG, _selB);
            _colorPicker.Margin = new Thickness(0, 0, 0, 10);
            _colorPicker.ColorChanged += delegate(byte r, byte g, byte b) { OnChromaColorSelected(r, g, b, false, true); };
            kbCard.Children.Add(_colorPicker);

            // Hex + Windows Color Dialog + Save Swatch row (exact Snapshot 1!)
            WrapPanel hexRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
            _chromaHexLabel = new TextBlock
            {
                Text = FormatChromaColorReadout(_selR, _selG, _selB),
                Foreground = Theme.Accent,
                FontFamily = Theme.MonoFont,
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 6)
            };
            _chromaHexBox = new TextBox
            {
                Text = string.Format("#{0:X2}{1:X2}{2:X2}", _selR, _selG, _selB),
                Width = 96,
                Padding = new Thickness(8, 5, 8, 5),
                Background = Theme.BgInput,
                Foreground = Theme.TextMain,
                BorderBrush = Theme.BorderBrush,
                FontFamily = Theme.MonoFont,
                Margin = new Thickness(0, 0, 6, 6)
            };
            _chromaHexBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { ApplyHexColorFromBox(); e.Handled = true; }
            };
            Button applyHexBtn = Theme.CreateActionButton("Apply Hex", false, delegate { ApplyHexColorFromBox(); });
            Button winDlgBtn = Theme.CreateActionButton("Pick Custom Color...", false, delegate
            {
                using (System.Windows.Forms.ColorDialog dlg = new System.Windows.Forms.ColorDialog())
                {
                    dlg.FullOpen = true;
                    dlg.Color = System.Drawing.Color.FromArgb(_selR, _selG, _selB);
                    if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    {
                        OnChromaColorSelected(dlg.Color.R, dlg.Color.G, dlg.Color.B, true, true);
                        PushChromaEffectImmediate();
                    }
                }
            });
            _customSwatchNameBox = new TextBox
            {
                Text = "My Color",
                Width = 110,
                Padding = new Thickness(8, 5, 8, 5),
                Background = Theme.BgInput,
                Foreground = Theme.TextMain,
                BorderBrush = Theme.BorderBrush,
                Margin = new Thickness(0, 0, 6, 6)
            };
            Button saveSwBtn = Theme.CreateActionButton("+ Save Swatch", false, delegate
            {
                string nm = (_customSwatchNameBox.Text ?? "").Trim();
                if (string.IsNullOrEmpty(nm)) nm = string.Format("#{0:X2}{1:X2}{2:X2}", _selR, _selG, _selB);
                if (_profiles.Settings.CustomRgbSwatches == null) _profiles.Settings.CustomRgbSwatches = new List<CustomColorSwatch>();
                _profiles.Settings.CustomRgbSwatches.Add(new CustomColorSwatch { Name = nm, R = _selR, G = _selG, B = _selB });
                _profiles.Save();
                RebuildChromaSwatches();
                ShowToast("Saved custom swatch: " + nm);
            });
            hexRow.Children.Add(_chromaHexLabel);
            hexRow.Children.Add(_chromaHexBox);
            hexRow.Children.Add(applyHexBtn);
            hexRow.Children.Add(winDlgBtn);
            hexRow.Children.Add(_customSwatchNameBox);
            hexRow.Children.Add(saveSwBtn);
            kbCard.Children.Add(hexRow);

            // R / G / B sliders (exact Snapshot 1!)
            kbCard.Children.Add(BuildRgbSliderRow("R", Theme.DangerBrush, _selR, out _chromaRSlider));
            kbCard.Children.Add(BuildRgbSliderRow("G", Theme.Accent, _selG, out _chromaGSlider));
            kbCard.Children.Add(BuildRgbSliderRow("B", Theme.InfoBrush, _selB, out _chromaBSlider));

            // Named color swatches (exact Snapshot 1!)
            _swatchPanel = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
            RebuildChromaSwatches();
            kbCard.Children.Add(_swatchPanel);

            Button applyChromaBtn = Theme.CreateActionButton("Apply Chroma Lighting", true, delegate
            {
                _razer.SetChromaEffect(_selChromaMode, _selR, _selG, _selB);
                if (_chromaStatusText != null) _chromaStatusText.Text = "RGB Transport: " + _razer.LastRgbStatus;
                ShowToast("Applied Chroma Lighting -> " + _selChromaMode);
            });
            applyChromaBtn.HorizontalAlignment = HorizontalAlignment.Left;
            kbCard.Children.Add(applyChromaBtn);

            root.Children.Add(Theme.CreateCard("Keyboard Matrix, Custom RGB Picker & Lid Logo",
                "Pick any custom color via the 2D HSV spectrum, Hex code, or Windows Color Dialog. Auto-switches between Direct USB HID and Razer Chroma SDK.",
                kbCard));

            // Card 2: Per-Key RGB Studio — ONLY rendered when Per-Key RGB hardware is detected!
            _perKeyBoard = null;
            _perKeyLiveSyncBtn = null;
            if (caps.SupportsPerKeyRgb)
            {
                StackPanel studioPanel = new StackPanel();
                WrapPanel pkHdrRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
                _perKeyLiveSyncBtn = Theme.CreateActionButton(_perKeyLiveSync ? "Per-Key Studio Mode: ON" : "Per-Key Studio Mode: OFF", false, delegate
                {
                    _perKeyLiveSync = !_perKeyLiveSync;
                    _perKeyLiveSyncBtn.Content = _perKeyLiveSync ? "Per-Key Studio Mode: ON" : "Per-Key Studio Mode: OFF";
                    Theme.StylePillButton(_perKeyLiveSyncBtn, _perKeyLiveSync);
                    if (_perKeyStatusLabel != null)
                        _perKeyStatusLabel.Text = _perKeyLiveSync ? "ACTIVE — Click or drag keys below to paint live Per-Key RGB with your selected brush color" : "PAUSED — Click Apply Per-Key RGB to Keyboard when finished";
                    if (_perKeyLiveSync) PushPerKeyMatrixLive("Per-Key Studio Mode active");
                });
                Theme.StylePillButton(_perKeyLiveSyncBtn, _perKeyLiveSync);
                _perKeyStatusLabel = new TextBlock
                {
                    Text = "ACTIVE — Click or drag keys below to paint live Per-Key RGB with your selected brush color",
                    Foreground = Theme.Accent,
                    FontFamily = Theme.MonoFont,
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 6)
                };
                pkHdrRow.Children.Add(_perKeyLiveSyncBtn);
                pkHdrRow.Children.Add(_perKeyStatusLabel);
                studioPanel.Children.Add(pkHdrRow);

                WrapPanel toolsRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
                toolsRow.Children.Add(new TextBlock { Text = "Studio Tools: ", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 6) });
                Button brushBtn = Theme.CreateActionButton("Brush", false, delegate { SelectStudioTool(ChromaStudioTool.Brush); });
                Button eraserBtn = Theme.CreateActionButton("Eraser", false, delegate { SelectStudioTool(ChromaStudioTool.Eraser); });
                Button pickBtn = Theme.CreateActionButton("Eyedropper", false, delegate { SelectStudioTool(ChromaStudioTool.Eyedropper); });
                Theme.StylePillButton(brushBtn, true);
                _studioToolBtns[ChromaStudioTool.Brush] = brushBtn;
                _studioToolBtns[ChromaStudioTool.Eraser] = eraserBtn;
                _studioToolBtns[ChromaStudioTool.Eyedropper] = pickBtn;
                toolsRow.Children.Add(brushBtn);
                toolsRow.Children.Add(eraserBtn);
                toolsRow.Children.Add(pickBtn);
                toolsRow.Children.Add(Theme.CreateActionButton("Undo", false, delegate { if (_perKeyBoard != null) _perKeyBoard.Undo(); }));
                toolsRow.Children.Add(Theme.CreateActionButton("Redo", false, delegate { if (_perKeyBoard != null) _perKeyBoard.Redo(); }));
                toolsRow.Children.Add(Theme.CreateActionButton("Dim -15%", false, delegate { if (_perKeyBoard != null) _perKeyBoard.ScaleBrightness(0.85); }));
                toolsRow.Children.Add(Theme.CreateActionButton("Boost +15%", false, delegate { if (_perKeyBoard != null) _perKeyBoard.ScaleBrightness(1.18); }));
                toolsRow.Children.Add(Theme.CreateActionButton("Gradient Fill", false, delegate { if (_perKeyBoard != null) _perKeyBoard.ApplyGradient(_selR, _selG, _selB, (byte)(255 - _selR / 2), (byte)Math.Min(255, _selG / 2 + 80), 255, true); }));
                studioPanel.Children.Add(toolsRow);

                // Exact 1:1 Disjoint 81-Key PerKeyKeyboardControl (0 double-key selections, 0 off-screen keys)
                _perKeyBoard = new PerKeyKeyboardControl();
                _perKeyBoard.SetBrushColor(_selR, _selG, _selB);
                if (!string.IsNullOrEmpty(_profiles.Settings.PerKeyRgbHexGrid))
                    _perKeyBoard.LoadHexGrid(_profiles.Settings.PerKeyRgbHexGrid);
                _perKeyBoard.MatrixChanged += delegate
                {
                    if (_perKeyLiveSync) PushPerKeyMatrixLive(null);
                };
                _perKeyBoard.ColorSampled += delegate(byte r, byte g, byte b)
                {
                    OnChromaColorSelected(r, g, b, true, false);
                    SelectStudioTool(ChromaStudioTool.Brush);
                };
                _perKeyBoard.KeyHovered += delegate(string infoText)
                {
                    if (_studioHoverLabel != null)
                        _studioHoverLabel.Text = string.IsNullOrEmpty(infoText)
                            ? "Hover any key to inspect · Left-click/drag to paint · Right-click to erase · Ctrl+click to pick color"
                            : infoText;
                };
                studioPanel.Children.Add(_perKeyBoard);

                _studioHoverLabel = new TextBlock
                {
                    Text = "Hover any key to inspect · Left-click/drag to paint · Right-click to erase · Ctrl+click to pick color",
                    Foreground = Theme.TextSub,
                    FontFamily = Theme.MonoFont,
                    FontSize = 11,
                    Margin = new Thickness(0, 6, 0, 8)
                };
                studioPanel.Children.Add(_studioHoverLabel);

                WrapPanel zoneRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 4), VerticalAlignment = VerticalAlignment.Center };
                zoneRow.Children.Add(new TextBlock { Text = "Paint Zone: ", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 6) });
                Action<string, string, Action> addZoneBtn = delegate(string key, string label, Action act)
                {
                    Button zb = Theme.CreateActionButton(label, false, delegate
                    {
                        act();
                        HighlightStudioZoneButton(key);
                        HighlightStudioLayoutButton(null);
                    });
                    _studioZoneBtns[key] = zb;
                    zoneRow.Children.Add(zb);
                };
                addZoneBtn("WASD", "WASD", delegate { if (_perKeyBoard != null) _perKeyBoard.PaintZone("WASD", _selR, _selG, _selB); });
                addZoneBtn("ARROWS", "Arrow Keys", delegate { if (_perKeyBoard != null) _perKeyBoard.PaintZone("ARROWS", _selR, _selG, _selB); });
                addZoneBtn("FROW", "Function Row", delegate { if (_perKeyBoard != null) _perKeyBoard.PaintZone("FROW", _selR, _selG, _selB); });
                addZoneBtn("NUMROW", "Number Row", delegate { if (_perKeyBoard != null) _perKeyBoard.PaintZone("NUMROW", _selR, _selG, _selB); });
                addZoneBtn("ALPHAS", "Alphas", delegate { if (_perKeyBoard != null) _perKeyBoard.PaintZone("ALPHAS", _selR, _selG, _selB); });
                addZoneBtn("MODIFIERS", "Modifiers", delegate { if (_perKeyBoard != null) _perKeyBoard.PaintZone("MODIFIERS", _selR, _selG, _selB); });
                addZoneBtn("FILL", "Fill All", delegate { if (_perKeyBoard != null) _perKeyBoard.FillAll(_selR, _selG, _selB); });
                addZoneBtn("CLEAR", "Clear Black", delegate { if (_perKeyBoard != null) _perKeyBoard.FillAll(0, 0, 0); });
                studioPanel.Children.Add(zoneRow);

                WrapPanel layoutRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
                layoutRow.Children.Add(new TextBlock { Text = "Studio Layouts: ", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 6) });
                Action<string, string> addLayoutBtn = delegate(string key, string label)
                {
                    Button lb = Theme.CreateActionButton(label, false, delegate
                    {
                        if (_perKeyBoard != null) _perKeyBoard.ApplyStudioPreset(key);
                        HighlightStudioLayoutButton(key);
                        HighlightStudioZoneButton(null);
                    });
                    _studioLayoutBtns[key] = lb;
                    layoutRow.Children.Add(lb);
                };
                addLayoutBtn("FPS", "FPS Pro");
                addLayoutBtn("MOBA", "MOBA / MMO");
                addLayoutBtn("CYBERPUNK", "Cyberpunk");
                addLayoutBtn("RAZER", "Razer Emerald");
                addLayoutBtn("AURORA", "Aurora");
                addLayoutBtn("HEAT", "Heat");
                addLayoutBtn("VAPORWAVE", "Vaporwave");
                addLayoutBtn("ICEWHITE", "Ice White");
                studioPanel.Children.Add(layoutRow);

                Button applyPkBtn = Theme.CreateActionButton("Apply Per-Key RGB to Keyboard", true, delegate
                {
                    PushPerKeyMatrixLive("Applied Per-Key 6x16 RGB Matrix to keyboard");
                });
                applyPkBtn.HorizontalAlignment = HorizontalAlignment.Left;
                studioPanel.Children.Add(applyPkBtn);

                root.Children.Add(Theme.CreateCard("Per-Key RGB Studio (Chroma Studio Mode)",
                    "Precision 1:1 per-keycap RGB editor with glowing key preview, Brush/Eraser/Eyedropper, Undo/Redo, and live Razer HID 0x0F/0x03 or Chroma SDK output.",
                    studioPanel));
            }
            return root;
        }

        private Grid BuildRgbSliderRow(string chLabel, Brush chBrush, byte initVal, out Slider sliderOut)
        {
            Grid g = new Grid { Margin = new Thickness(0, 2, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock lbl = new TextBlock { Text = chLabel, Foreground = chBrush, FontWeight = FontWeights.Bold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            Slider sl = Theme.CreateStyledSlider(0, 255, initVal, 1);
            sl.ValueChanged += delegate
            {
                if (_suppressChromaSliders) return;
                byte r = _chromaRSlider != null ? (byte)_chromaRSlider.Value : _selR;
                byte gr = _chromaGSlider != null ? (byte)_chromaGSlider.Value : _selG;
                byte b = _chromaBSlider != null ? (byte)_chromaBSlider.Value : _selB;
                OnChromaColorSelected(r, gr, b, true, true);
            };
            Grid.SetColumn(lbl, 0); Grid.SetColumn(sl, 1);
            g.Children.Add(lbl); g.Children.Add(sl);
            sliderOut = sl;
            return g;
        }

        private void RebuildChromaSwatches()
        {
            if (_swatchPanel == null) return;
            _swatchPanel.Children.Clear();
            _swatchBtnEntries.Clear();
            List<CustomColorSwatch> all = new List<CustomColorSwatch>
            {
                new CustomColorSwatch { Name = "Razer Green", R = 68, G = 214, B = 44 },
                new CustomColorSwatch { Name = "Cyber Cyan", R = 0, G = 229, B = 255 },
                new CustomColorSwatch { Name = "Ice White", R = 232, G = 244, B = 255 },
                new CustomColorSwatch { Name = "Ember Red", R = 255, G = 64, B = 74 },
                new CustomColorSwatch { Name = "Ultraviolet", R = 179, G = 136, B = 255 },
                new CustomColorSwatch { Name = "Neon Lime", R = 160, G = 255, B = 40 },
                new CustomColorSwatch { Name = "Sunset Gold", R = 255, G = 179, B = 0 },
                new CustomColorSwatch { Name = "Magenta", R = 255, G = 42, B = 158 }
            };
            if (_profiles.Settings.CustomRgbSwatches != null)
            {
                foreach (CustomColorSwatch cw in _profiles.Settings.CustomRgbSwatches)
                {
                    bool dup = false;
                    foreach (CustomColorSwatch ex in all)
                        if (string.Equals(ex.Name, cw.Name, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                    if (!dup) all.Add(cw);
                }
            }

            foreach (CustomColorSwatch sw in all)
            {
                CustomColorSwatch cap = sw;
                StackPanel content = new StackPanel { Orientation = Orientation.Horizontal };
                SolidColorBrush dotBr = new SolidColorBrush(Color.FromRgb(cap.R, cap.G, cap.B));
                dotBr.Freeze();
                content.Children.Add(new Border
                {
                    Width = 10,
                    Height = 10,
                    CornerRadius = new CornerRadius(5),
                    Background = dotBr,
                    BorderBrush = Theme.BgWindow,
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 7, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                content.Children.Add(new TextBlock { Text = cap.Name, VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5 });
                bool selected = cap.R == _selR && cap.G == _selG && cap.B == _selB;
                Button b = Theme.CreateActionButton("", false, delegate
                {
                    OnChromaColorSelected(cap.R, cap.G, cap.B, true, true);
                    PushChromaEffectImmediate();
                });
                b.Content = content;
                b.Padding = new Thickness(10, 5, 11, 5);
                Theme.StylePillButton(b, selected);
                _swatchBtnEntries.Add(new KeyValuePair<CustomColorSwatch, Button>(cap, b));
                _swatchPanel.Children.Add(b);
            }
        }

        private void HighlightMatchingChromaSwatch()
        {
            foreach (KeyValuePair<CustomColorSwatch, Button> kv in _swatchBtnEntries)
            {
                bool matched = kv.Key.R == _selR && kv.Key.G == _selG && kv.Key.B == _selB;
                Theme.StylePillButton(kv.Value, matched);
            }
        }

        private void HighlightStudioZoneButton(string activeKey)
        {
            foreach (KeyValuePair<string, Button> kv in _studioZoneBtns)
                Theme.StylePillButton(kv.Value, activeKey != null && kv.Key == activeKey);
        }

        private void HighlightStudioLayoutButton(string activeKey)
        {
            foreach (KeyValuePair<string, Button> kv in _studioLayoutBtns)
                Theme.StylePillButton(kv.Value, activeKey != null && kv.Key == activeKey);
        }

        private void ApplyHexColorFromBox()
        {
            if (_chromaHexBox == null) return;
            string hex = (_chromaHexBox.Text ?? "").Trim().TrimStart('#');
            if (hex.Length == 6)
            {
                byte r, g, b;
                if (byte.TryParse(hex.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r) &&
                    byte.TryParse(hex.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g) &&
                    byte.TryParse(hex.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b))
                {
                    OnChromaColorSelected(r, g, b, true, true);
                    PushChromaEffectImmediate();
                    ShowToast(string.Format("Chroma Color -> #{0:X2}{1:X2}{2:X2}", r, g, b));
                }
            }
        }

        private static string FormatChromaColorReadout(byte r, byte g, byte b)
        {
            return string.Format("Color: #{0:X2}{1:X2}{2:X2} (R:{0} G:{1} B:{2})", r, g, b);
        }

        private void OnChromaColorSelected(byte r, byte g, byte b, bool updatePicker, bool pushGlobalEffect)
        {
            _selR = r; _selG = g; _selB = b;
            if (updatePicker && _colorPicker != null) _colorPicker.SetColor(r, g, b);
            if (_perKeyBoard != null) _perKeyBoard.SetBrushColor(r, g, b);
            _suppressChromaSliders = true;
            try
            {
                if (_chromaRSlider != null) _chromaRSlider.Value = r;
                if (_chromaGSlider != null) _chromaGSlider.Value = g;
                if (_chromaBSlider != null) _chromaBSlider.Value = b;
            }
            finally { _suppressChromaSliders = false; }

            SolidColorBrush br = new SolidColorBrush(Color.FromRgb(r, g, b));
            br.Freeze();
            if (_chromaPreviewBar != null) _chromaPreviewBar.Background = br;
            if (_chromaHexLabel != null) _chromaHexLabel.Text = FormatChromaColorReadout(r, g, b);
            if (_chromaHexBox != null) _chromaHexBox.Text = string.Format("#{0:X2}{1:X2}{2:X2}", r, g, b);
            HighlightMatchingChromaSwatch();

            if (!pushGlobalEffect) return;
            if (_selChromaMode == ChromaEffectMode.Off || _selChromaMode == ChromaEffectMode.Spectrum ||
                _selChromaMode == ChromaEffectMode.WaveLeft || _selChromaMode == ChromaEffectMode.WaveRight)
            {
                _selChromaMode = ChromaEffectMode.Static;
                foreach (KeyValuePair<ChromaEffectMode, Button> kv in _chromaEffectBtns)
                    Theme.StylePillButton(kv.Value, kv.Key == ChromaEffectMode.Static);
            }
            if (_chromaColorDebounce == null)
            {
                _chromaColorDebounce = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
                _chromaColorDebounce.Tick += delegate
                {
                    _chromaColorDebounce.Stop();
                    _lastChromaWriteUtc = DateTime.UtcNow;
                    _razer.SetChromaEffect(_selChromaMode, _selR, _selG, _selB);
                    if (_chromaStatusText != null) _chromaStatusText.Text = "RGB Transport: " + _razer.LastRgbStatus;
                };
            }
            ThrottleLiveWrite(ref _chromaColorDebounce, ref _lastChromaWriteUtc, 35, delegate
            {
                _razer.SetChromaEffect(_selChromaMode, _selR, _selG, _selB);
                if (_chromaStatusText != null) _chromaStatusText.Text = "RGB Transport: " + _razer.LastRgbStatus;
            });
        }

        private void PushChromaEffectImmediate()
        {
            if (_chromaColorDebounce != null) _chromaColorDebounce.Stop();
            _lastChromaWriteUtc = DateTime.UtcNow;
            _razer.SetChromaEffect(_selChromaMode, _selR, _selG, _selB);
            if (_chromaStatusText != null) _chromaStatusText.Text = "RGB Transport: " + _razer.LastRgbStatus;
        }

        private void SelectStudioTool(ChromaStudioTool tool)
        {
            if (_perKeyBoard != null) _perKeyBoard.ActiveTool = tool;
            foreach (KeyValuePair<ChromaStudioTool, Button> kv in _studioToolBtns)
                Theme.StylePillButton(kv.Value, kv.Key == tool);
        }

        private void PushPerKeyMatrixLive(string toastMessage)
        {
            if (_perKeyBoard == null) return;
            if (!string.IsNullOrEmpty(toastMessage))
            {
                if (_perKeyPushDebounce != null) _perKeyPushDebounce.Stop();
                _lastPerKeyWriteUtc = DateTime.UtcNow;
                _razer.SetPerKeyMatrix(_perKeyBoard.GetMatrixCopy());
                if (_chromaStatusText != null) _chromaStatusText.Text = "RGB Transport: " + _razer.LastRgbStatus;
                SchedulePerKeySettingsSave();
                ShowToast(toastMessage);
                return;
            }
            if (_perKeyPushDebounce == null)
            {
                _perKeyPushDebounce = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
                _perKeyPushDebounce.Tick += delegate
                {
                    _perKeyPushDebounce.Stop();
                    _lastPerKeyWriteUtc = DateTime.UtcNow;
                    if (_perKeyBoard == null) return;
                    _razer.SetPerKeyMatrix(_perKeyBoard.GetMatrixCopy());
                    if (_chromaStatusText != null) _chromaStatusText.Text = "RGB Transport: " + _razer.LastRgbStatus;
                };
            }
            ThrottleLiveWrite(ref _perKeyPushDebounce, ref _lastPerKeyWriteUtc, 35, delegate
            {
                if (_perKeyBoard == null) return;
                _razer.SetPerKeyMatrix(_perKeyBoard.GetMatrixCopy());
                if (_chromaStatusText != null) _chromaStatusText.Text = "RGB Transport: " + _razer.LastRgbStatus;
            });
            SchedulePerKeySettingsSave();
        }

        private void SchedulePerKeySettingsSave()
        {
            if (_perKeySaveDebounce == null)
            {
                _perKeySaveDebounce = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                _perKeySaveDebounce.Tick += delegate
                {
                    _perKeySaveDebounce.Stop();
                    if (_perKeyBoard == null) return;
                    _profiles.Settings.PerKeyRgbEnabled = true;
                    _profiles.Settings.PerKeyRgbHexGrid = _perKeyBoard.SerializeHexGrid();
                    _profiles.Save();
                };
            }
            _perKeySaveDebounce.Stop();
            _perKeySaveDebounce.Start();
        }

        // =========================================================================
        // AUDIO PAGE — Snapshot 1 Console + Instant Live HW + Studio DSP + Rotary Dials
        // =========================================================================
        private void ScheduleAudioSettingsSave()
        {
            if (_audioSaveDebounce == null)
            {
                _audioSaveDebounce = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                _audioSaveDebounce.Tick += delegate { _audioSaveDebounce.Stop(); PersistAudioSettingsToProfile(); };
            }
            _audioSaveDebounce.Stop();
            _audioSaveDebounce.Start();
        }

        private void PersistAudioSettingsToProfile()
        {
            AppSettings s = _profiles.Settings;
            s.AudioSurroundMode = _audio.CurrentSurroundMode;
            s.AudioDolbyPreset = _audio.CurrentDolbyPreset;
            s.AudioSurroundVirtualizer = _audio.SurroundVirtualizer;
            s.AudioDialogueEnhancer = _audio.DialogueEnhancer;
            s.AudioVolumeLeveler = _audio.VolumeLeveler;
            s.AudioRoomSize = _audio.CurrentRoomSize;
            s.AudioDynamicRange = _audio.CurrentDynamicRange;
            s.AudioSpatialWidthPct = _audio.SpatialWidthPct;
            s.AudioHeadphoneOpt = _audio.HeadphoneOptimization;
            s.AudioThxMode = _audio.CurrentThxMode;
            s.AudioThxBassBoostPct = _audio.ThxBassBoostPct;
            s.AudioThxVoiceClarityPct = _audio.ThxVoiceClarityPct;
            s.AudioThxSoundNormalization = _audio.ThxSoundNormalization;
            s.AudioThxStageWidth = _audio.ThxStageWidth;
            s.AudioOverdriveEnabled = _audio.OverdriveEnabled;
            s.AudioOverdriveMode = _audio.CurrentOverdriveMode;
            s.AudioOverdriveGainPct = _audio.OverdriveGainPct;
            s.AudioOverdriveBassPunchPct = _audio.OverdriveBassPunchPct;
            s.AudioOverdriveSubwooferPct = _audio.OverdriveSubwooferPct;
            s.AudioOverdriveAntiDistort = _audio.OverdriveAntiDistort;
            s.AudioHiResBassDb = _audio.HiResBassDb;
            s.AudioHiResMidDb = _audio.HiResMidDb;
            s.AudioHiResTrebleDb = _audio.HiResTrebleDb;
            s.AudioEqEnabled = _audio.EqEnabled;
            s.AudioEqPreset = _audio.CurrentEqPreset;
            s.AudioEqBands10 = _audio.GetEqBands10Copy();
            _profiles.Save();
        }

        private static string FormatThxModeSnapshot1(ThxSpatialMode mode)
        {
            switch (mode)
            {
                case ThxSpatialMode.Off: return "Stereo (Off)";
                case ThxSpatialMode.Environmental: return "Auto / Surround";
                case ThxSpatialMode.Competitive: return "Game (Competitive)";
                case ThxSpatialMode.Movie: return "Movie";
                case ThxSpatialMode.Music: return "Music";
                case ThxSpatialMode.Voice: return "Voice";
                default: return mode.ToString();
            }
        }

        private static string FormatRoomLabel(SpatialRoomSize rs)
        {
            switch (rs)
            {
                case SpatialRoomSize.SmallBooth: return "Small Booth";
                case SpatialRoomSize.Studio: return "Studio";
                case SpatialRoomSize.Theater: return "Theater";
                case SpatialRoomSize.Arena: return "Arena";
                default: return rs.ToString();
            }
        }

        private UIElement BuildAudioPage()
        {
            _surroundBtns.Clear();
            _thxModeBtns.Clear();
            _roomSizeBtns.Clear();
            _thxStageBtns.Clear();
            _eqPresetBtns.Clear();

            AudioCapabilitiesInfo caps = _audio.Capabilities;
            AudioTelemetry initAud = _audio.ReadTelemetry();
            StackPanel root = new StackPanel();
            string pageTitle = caps.SupportsThxSpatial ? "THX Spatial Audio & Native Sound"
                : (_audio.HasRealtekApo ? "Realtek Audio APO & 10-Band Equalizer"
                : (_audio.HasMicrosoftHomeTheaterApo ? "Windows Home Theater Effects & Spatial"
                : (caps.SupportsDolbyAtmos ? "Dolby Atmos & Native Sound" : "Native Windows Audio & Equalizer")));
            root.Children.Add(Theme.CreateSectionHeader(pageTitle,
                "Consolidated to strictly auto-detected hardware capabilities — every control writes live to Windows Core Audio & your detected APO instantaneously."));

            // Top Live Hardware APO Status Banner (exact Snapshot 1 layout!)
            DockPanel sysFxDock = new DockPanel();
            StackPanel sysFxBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _audioSysFxToggleBtn = Theme.CreateActionButton(
                _audio.SysFxEnhancementsEnabled ? "Hardware Effects (SysFx): ON" : "Hardware Effects (SysFx): OFF",
                false, delegate
                {
                    bool next = !_audio.SysFxEnhancementsEnabled;
                    _audio.SetNativeAudioEnhancements(next);
                    RefreshAudioUiState();
                    ScheduleAudioSettingsSave();
                    ShowToast("Hardware Audio Effects (SysFx) -> " + (next ? "ON" : "OFF"));
                });
            Theme.StylePillButton(_audioSysFxToggleBtn, _audio.SysFxEnhancementsEnabled);
            Button resyncBtn = Theme.CreateActionButton("Re-Sync APO", false, delegate
            {
                _audio.ApplyHardwareApoProfile();
                RefreshAudioUiState();
                ShowToast("Hardware APO synchronized live.");
            });
            resyncBtn.Margin = new Thickness(0, 0, 0, 6);
            sysFxBtns.Children.Add(_audioSysFxToggleBtn);
            sysFxBtns.Children.Add(resyncBtn);
            DockPanel.SetDock(sysFxBtns, Dock.Right);
            sysFxDock.Children.Add(sysFxBtns);

            StackPanel sysFxText = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            _audioSysFxStatusLabel = new TextBlock
            {
                Text = string.Format("NATIVE HARDWARE AUDIO EFFECTS {0} ({1}): Windows Audio Enhancements (SysFx) are {2}.",
                    _audio.SysFxEnhancementsEnabled ? "ACTIVE" : "PAUSED", caps.ActiveApoName, _audio.SysFxEnhancementsEnabled ? "ON" : "OFF"),
                Foreground = Theme.TextMain,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            };
            _audioApoText = new TextBlock
            {
                Text = "APO Status: " + _audio.LastHardwareApoSyncStatus,
                Foreground = Theme.InfoBrush,
                FontFamily = Theme.MonoFont,
                FontSize = 11,
                Margin = new Thickness(0, 3, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            sysFxText.Children.Add(_audioSysFxStatusLabel);
            sysFxText.Children.Add(_audioApoText);
            sysFxDock.Children.Add(sysFxText);

            root.Children.Add(new Border
            {
                Background = Theme.AccentSoft,
                BorderBrush = Theme.Accent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 13),
                Child = sysFxDock
            });

            // Card 1: Detected Audio Hardware & Master Controls (exact Snapshot 1 layout!)
            StackPanel masterSp = new StackPanel();
            _audioDeviceLabel = new TextBlock
            {
                Text = "Active Output: " + _audio.ActiveDeviceName,
                Foreground = Theme.Accent,
                FontSize = 12.5,
                FontWeight = FontWeights.Bold
            };
            _audioCapsSummaryLabel = new TextBlock
            {
                Text = "Detected Hardware: " + caps.SummaryLine,
                Foreground = Theme.InfoBrush,
                FontFamily = Theme.MonoFont,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 10)
            };
            masterSp.Children.Add(_audioDeviceLabel);
            masterSp.Children.Add(_audioCapsSummaryLabel);

            WrapPanel devRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 12), VerticalAlignment = VerticalAlignment.Center };
            devRow.Children.Add(new TextBlock { Text = "Playback Device:", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) });
            _audioDevCombo = Theme.CreateDarkComboBox();
            _audioDevCombo.MinWidth = 280;
            foreach (AudioOutputDeviceInfo d in _audio.GetActiveOutputDevices())
            {
                _audioDevCombo.Items.Add(d);
                if (d.IsDefault) _audioDevCombo.SelectedItem = d;
            }
            _audioDevCombo.SelectionChanged += delegate
            {
                if (_suppressAudioUiEvents) return;
                AudioOutputDeviceInfo sel = _audioDevCombo.SelectedItem as AudioOutputDeviceInfo;
                if (sel != null)
                {
                    _audio.SetDefaultOutputDevice(sel.Id);
                    ClearCachedPagesAndReferences();
                    SelectPage("Audio");
                    ShowToast("Playback Device -> " + sel.Name);
                }
            };
            devRow.Children.Add(_audioDevCombo);
            devRow.Children.Add(Theme.CreateActionButton("Re-Detect Hardware", false, delegate
            {
                _audio.ReadTelemetry();
                _audio.ApplyHardwareApoProfile();
                ClearCachedPagesAndReferences();
                SelectPage("Audio");
                ShowToast("Audio hardware re-detected: " + _audio.ActiveDeviceName);
            }));
            masterSp.Children.Add(devRow);

            // Master Volume & L/R Stereo Balance Rotary Dials + Quick Mute / Center
            WrapPanel masterDialRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
            _audioVolDial = new RotaryDialControl("Master Volume", "WASAPI Output", 0, 100, initAud.MasterVolumePct, 60, 1, false, "0%", "100%",
                delegate(double v) { return string.Format("{0:F0}%", v); });
            _audioVolDial.ValueChanged += delegate(double v)
            {
                if (_suppressAudioUiEvents) return;
                int iv = (int)Math.Round(v);
                if (_audioVolLabel != null) _audioVolLabel.Text = "Master: " + iv + "%";
                _audio.SetMasterVolume(iv);
                UpdateAudioCurveReadout();
            };

            _audioBalanceDial = new RotaryDialControl("L / R Balance", "Stereo Pan", -100, 100, _audio.Balance * 100.0, 0, 2, true, "L", "R",
                delegate(double v)
                {
                    int iv = (int)Math.Round(v);
                    if (Math.Abs(iv) < 2) return "Center";
                    return iv < 0 ? ("L" + Math.Abs(iv) + "%") : ("R" + iv + "%");
                });
            _audioBalanceDial.ValueChanged += delegate(double v)
            {
                if (_suppressAudioUiEvents) return;
                double bal = v / 100.0;
                if (_audioBalanceLabel != null) _audioBalanceLabel.Text = FormatBalanceLabel(bal);
                _audio.SetBalance(bal);
            };

            StackPanel masterQuickCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            _audioVolLabel = new TextBlock { Text = "Master: " + initAud.MasterVolumePct + "%" + (initAud.IsMuted ? " (MUTED)" : ""), Foreground = Theme.TextMain, FontFamily = Theme.MonoFont, FontSize = 12, Margin = new Thickness(0, 0, 0, 4) };
            _audioBalanceLabel = new TextBlock { Text = FormatBalanceLabel(_audio.Balance), Foreground = Theme.TextSub, FontFamily = Theme.MonoFont, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 8) };
            WrapPanel masterQuickBtns = new WrapPanel();
            _audioMuteBtn = Theme.CreateActionButton(initAud.IsMuted ? "Muted" : "Mute", false, delegate
            {
                bool next = !_audio.ReadTelemetry().IsMuted;
                _audio.SetMute(next);
                RefreshAudioUiState();
            });
            Theme.StyleAlertPillButton(_audioMuteBtn, initAud.IsMuted);
            Button centerBtn = Theme.CreateActionButton("Center L/R", false, delegate
            {
                _audio.SetBalance(0);
                RefreshAudioUiState();
            });
            masterQuickBtns.Children.Add(_audioMuteBtn);
            masterQuickBtns.Children.Add(_audioBalanceBtnOr(centerBtn));
            masterQuickCol.Children.Add(_audioVolLabel);
            masterQuickCol.Children.Add(_audioBalanceLabel);
            masterQuickCol.Children.Add(masterQuickBtns);

            masterDialRow.Children.Add(_audioVolDial);
            masterDialRow.Children.Add(_audioBalanceDial);
            masterDialRow.Children.Add(masterQuickCol);
            masterSp.Children.Add(masterDialRow);

            _audioVuBar = Theme.CreateBar(Theme.Accent, 100);
            _audioVuBar.Height = 6;
            masterSp.Children.Add(_audioVuBar);

            root.Children.Add(Theme.CreateCard("Detected Audio Hardware & Master Controls",
                "Direct native Windows WASAPI output switching, volume, balance, and live peak metering.", masterSp));

            // Card 2: Detected Spatial Audio & Hardware Enhancements (STRICTLY detected engines + Rotary Dials!)
            StackPanel enhSp = new StackPanel();
            List<SurroundEngineMode> detectedEngines = _audio.GetDetectedSurroundEngines();
            if (detectedEngines.Count > 1)
            {
                enhSp.Children.Add(new TextBlock { Text = "Detected Spatial Audio Engines (Live Switch):", Foreground = Theme.TextSub, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 6) });
                WrapPanel engRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
                foreach (SurroundEngineMode em in detectedEngines)
                {
                    SurroundEngineMode cap = em;
                    Button b = Theme.CreateActionButton(AudioController.FormatSurroundLabel(cap), false, delegate
                    {
                        _audio.SetSurroundMode(cap);
                        RefreshAudioUiState();
                        ScheduleAudioSettingsSave();
                        ShowToast("Spatial Engine -> " + AudioController.FormatSurroundLabel(cap));
                    });
                    Theme.StylePillButton(b, _audio.CurrentSurroundMode == cap);
                    _surroundBtns[cap] = b;
                    engRow.Children.Add(b);
                }
                enhSp.Children.Add(engRow);
            }

            if (caps.SupportsThxSpatial)
            {
                enhSp.Children.Add(new TextBlock
                {
                    Text = "THX Spatial Mode (Deep Bass · Full Mids · Crisp Highs):",
                    Foreground = Theme.Accent,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 0, 0, 6)
                });
                WrapPanel thxRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
                ThxSpatialMode[] thxOrder = new ThxSpatialMode[]
                {
                    ThxSpatialMode.Off, ThxSpatialMode.Environmental, ThxSpatialMode.Competitive,
                    ThxSpatialMode.Movie, ThxSpatialMode.Music, ThxSpatialMode.Voice
                };
                foreach (ThxSpatialMode tm in thxOrder)
                {
                    ThxSpatialMode cap = tm;
                    Button b = Theme.CreateActionButton(FormatThxModeSnapshot1(cap), false, delegate
                    {
                        if (cap != ThxSpatialMode.Off && _audio.CurrentSurroundMode != SurroundEngineMode.ThxSpatial)
                            _audio.SetSurroundMode(SurroundEngineMode.ThxSpatial);
                        _audio.ApplyThxMode(cap);
                        RefreshAudioUiState();
                        ScheduleAudioSettingsSave();
                        ShowToast("THX Mode -> " + FormatThxModeSnapshot1(cap));
                    });
                    Theme.StylePillButton(b, _audio.CurrentThxMode == cap);
                    _thxModeBtns[cap] = b;
                    thxRow.Children.Add(b);
                }
                enhSp.Children.Add(thxRow);

                WrapPanel roomDistRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center };
                roomDistRow.Children.Add(new TextBlock { Text = "Room: ", Foreground = Theme.TextSub, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 6) });
                foreach (SpatialRoomSize rs in Enum.GetValues(typeof(SpatialRoomSize)))
                {
                    SpatialRoomSize cap = rs;
                    Button rb = Theme.CreateActionButton(FormatRoomLabel(cap), false, delegate
                    {
                        _audio.SetSpatialEffects(cap, _audio.CurrentDynamicRange, _audio.SpatialWidthPct, _audio.HeadphoneOptimization, _audio.EffectsBypass);
                        RefreshAudioUiState();
                        ScheduleAudioSettingsSave();
                        ShowToast("Room Acoustics -> " + FormatRoomLabel(cap));
                    });
                    Theme.StylePillButton(rb, _audio.CurrentRoomSize == cap);
                    _roomSizeBtns[cap] = rb;
                    roomDistRow.Children.Add(rb);
                }
                roomDistRow.Children.Add(new TextBlock { Text = "  Distance: ", Foreground = Theme.TextSub, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 6, 6) });
                foreach (ThxStageWidth sw in Enum.GetValues(typeof(ThxStageWidth)))
                {
                    ThxStageWidth cap = sw;
                    Button sb = Theme.CreateActionButton(cap.ToString(), false, delegate
                    {
                        _audio.SetThxEnhancements(_audio.ThxBassBoostPct, _audio.ThxVoiceClarityPct, _audio.ThxSoundNormalization, cap);
                        RefreshAudioUiState();
                        ScheduleAudioSettingsSave();
                        ShowToast("Spatial Stage Distance -> " + cap);
                    });
                    Theme.StylePillButton(sb, _audio.ThxStageWidth == cap);
                    _thxStageBtns[cap] = sb;
                    roomDistRow.Children.Add(sb);
                }
                enhSp.Children.Add(roomDistRow);
            }
            else if (_audio.HasRealtekApo)
            {
                WrapPanel rtkRoomRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center };
                rtkRoomRow.Children.Add(new TextBlock { Text = "Room Acoustics (Realtek EAX): ", Foreground = Theme.TextSub, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 6) });
                foreach (SpatialRoomSize rs in Enum.GetValues(typeof(SpatialRoomSize)))
                {
                    SpatialRoomSize cap = rs;
                    Button rb = Theme.CreateActionButton(FormatRoomLabel(cap), false, delegate
                    {
                        _audio.SetSpatialEffects(cap, _audio.CurrentDynamicRange, _audio.SpatialWidthPct, _audio.HeadphoneOptimization, _audio.EffectsBypass);
                        RefreshAudioUiState();
                        ScheduleAudioSettingsSave();
                        ShowToast("Realtek Room Acoustics -> " + FormatRoomLabel(cap));
                    });
                    Theme.StylePillButton(rb, _audio.CurrentRoomSize == cap);
                    _roomSizeBtns[cap] = rb;
                    rtkRoomRow.Children.Add(rb);
                }
                enhSp.Children.Add(rtkRoomRow);
            }

            // Tactile Audio Hardware Toggle Switches (all highlight bright green when ON & write LIVE!)
            WrapPanel audioSwitches = new WrapPanel { Margin = new Thickness(0, 2, 0, 6) };
            _audioVolBoostToggle = new ToggleSwitchControl("Volume Boost", "MaxAudio +8dB", _audio.OverdriveEnabled, "ON", "OFF", false);
            _audioVolBoostToggle.Toggled += delegate(bool on)
            {
                if (_suppressAudioUiEvents) return;
                int gain = on ? Math.Max(75, _audio.OverdriveGainPct) : 0;
                _audio.SetOverdriveDetails(on, gain, _audio.OverdriveBassPunchPct, _audio.OverdriveSubwooferPct, _audio.OverdriveAntiDistort);
                RefreshAudioUiState();
                ScheduleAudioSettingsSave();
                ShowToast("Volume Boost (MaxAudio +8dB) -> " + (on ? "ON (Zero-Clip Protected)" : "OFF"));
            };
            _audioAntiClipToggle = new ToggleSwitchControl("Anti-Clip Limiter", "Zero Distortion", _audio.OverdriveAntiDistort, "ON", "OFF", false);
            _audioAntiClipToggle.Toggled += delegate(bool on)
            {
                if (_suppressAudioUiEvents) return;
                _audio.SetOverdriveDetails(_audio.OverdriveEnabled, _audio.OverdriveGainPct, _audio.OverdriveBassPunchPct, _audio.OverdriveSubwooferPct, on);
                RefreshAudioUiState();
                ScheduleAudioSettingsSave();
                ShowToast("Anti-Clip Headroom Limiter -> " + (on ? "ON (Clean)" : "OFF"));
            };
            _audioHeadphoneToggle = new ToggleSwitchControl("Output Stage", "Acoustic Target", _audio.HeadphoneOptimization, "Headphones", "Speakers", false);
            _audioHeadphoneToggle.Toggled += delegate(bool hp)
            {
                if (_suppressAudioUiEvents) return;
                _audio.SetSpatialEffects(_audio.CurrentRoomSize, _audio.CurrentDynamicRange, _audio.SpatialWidthPct, hp, _audio.EffectsBypass);
                RefreshAudioUiState();
                ScheduleAudioSettingsSave();
                ShowToast("Acoustic Target -> " + (hp ? "Headphones" : "Speakers"));
            };
            _audioNormToggle = new ToggleSwitchControl("Sound Leveler", "Dynamic Balance", _audio.ThxSoundNormalization, "ON", "OFF", false);
            _audioNormToggle.Toggled += delegate(bool on)
            {
                if (_suppressAudioUiEvents) return;
                _audio.SetThxEnhancements(_audio.ThxBassBoostPct, _audio.ThxVoiceClarityPct, on, _audio.ThxStageWidth);
                RefreshAudioUiState();
                ScheduleAudioSettingsSave();
                ShowToast("Sound Normalization -> " + (on ? "ON" : "OFF"));
            };
            audioSwitches.Children.Add(_audioVolBoostToggle);
            audioSwitches.Children.Add(_audioAntiClipToggle);
            audioSwitches.Children.Add(_audioHeadphoneToggle);
            audioSwitches.Children.Add(_audioNormToggle);
            enhSp.Children.Add(audioSwitches);

            _volBoostStatusLabel = new TextBlock
            {
                Text = FormatOverdriveStatusLine(),
                Foreground = Theme.TextSub,
                FontFamily = Theme.MonoFont,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            };
            enhSp.Children.Add(_volBoostStatusLabel);

            // Studio Rotary Dials Deck (only applicable dials for detected hardware!)
            enhSp.Children.Add(new TextBlock
            {
                Text = "PRECISION ACOUSTIC DIALS (DRAG OR SCROLL — LIVE INSTANT HARDWARE WRITE)",
                Foreground = Theme.TextSub,
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 6)
            });
            WrapPanel dialDeck = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };

            _odGainDial = new RotaryDialControl("Volume Boost", "MaxAudio +8dB", 0, 100, _audio.OverdriveEnabled ? _audio.OverdriveGainPct : 0, 0, 2, false, "0%", "100%",
                delegate(double v) { return string.Format("{0:F0}%", v); });
            _odGainDial.ValueChanged += delegate(double v)
            {
                if (_suppressAudioUiEvents) return;
                int iv = (int)Math.Round(v);
                _audio.SetOverdriveDetails(iv > 0, iv, _audio.OverdriveBassPunchPct, _audio.OverdriveSubwooferPct, _audio.OverdriveAntiDistort);
                RefreshAudioUiState();
                ScheduleAudioSettingsSave();
            };
            dialDeck.Children.Add(_odGainDial);

            _bassBoostDial = new RotaryDialControl("Deep Bass", "Tight 64 Hz Punch", 0, 100, _audio.ThxBassBoostPct, 20, 2, false, "0%", "100%",
                delegate(double v) { return string.Format("{0:F0}%", v); });
            _bassBoostDial.ValueChanged += delegate(double v)
            {
                if (_suppressAudioUiEvents) return;
                int iv = (int)Math.Round(v);
                _audio.SetThxEnhancements(iv, _audio.ThxVoiceClarityPct, _audio.ThxSoundNormalization, _audio.ThxStageWidth);
                UpdateAudioCurveReadout();
                ScheduleAudioSettingsSave();
            };
            dialDeck.Children.Add(_bassBoostDial);

            _voiceClarityDial = new RotaryDialControl("Mid & Treble", "Vocal & Air", 0, 100, _audio.ThxVoiceClarityPct, 30, 2, false, "0%", "100%",
                delegate(double v) { return string.Format("{0:F0}%", v); });
            _voiceClarityDial.ValueChanged += delegate(double v)
            {
                if (_suppressAudioUiEvents) return;
                int iv = (int)Math.Round(v);
                _audio.SetThxEnhancements(_audio.ThxBassBoostPct, iv, _audio.ThxSoundNormalization, _audio.ThxStageWidth);
                UpdateAudioCurveReadout();
                ScheduleAudioSettingsSave();
            };
            dialDeck.Children.Add(_voiceClarityDial);

            _spatialWidthDial = null;
            if (caps.SupportsThxSpatial || caps.SupportsDolbyAtmos || caps.SupportsDtsSpatial || _audio.HasRealtekApo || _audio.HasMicrosoftHomeTheaterApo)
            {
                _spatialWidthDial = new RotaryDialControl("Spatial Width", "Stage & Spread", 0, 100, _audio.SpatialWidthPct, 65, 2, false, "Narrow", "Wide",
                    delegate(double v) { return string.Format("{0:F0}%", v); });
                _spatialWidthDial.ValueChanged += delegate(double v)
                {
                    if (_suppressAudioUiEvents) return;
                    int iv = (int)Math.Round(v);
                    _audio.SetSpatialEffects(_audio.CurrentRoomSize, _audio.CurrentDynamicRange, iv, _audio.HeadphoneOptimization, _audio.EffectsBypass);
                    UpdateAudioCurveReadout();
                    ScheduleAudioSettingsSave();
                };
                dialDeck.Children.Add(_spatialWidthDial);
            }
            enhSp.Children.Add(dialDeck);

            string enhTitle = caps.SupportsThxSpatial ? "THX Spatial Audio & Hardware Enhancements"
                : (_audio.HasRealtekApo ? "Realtek APO & Spatial Enhancements"
                : (_audio.HasMicrosoftHomeTheaterApo ? "Microsoft Home Theater Effects & Spatial"
                : (caps.SupportsDolbyAtmos ? "Dolby Atmos & Hardware Enhancements" : "Hardware Audio Enhancements")));
            root.Children.Add(Theme.CreateCard(enhTitle,
                "Detected " + caps.ActiveApoName + " — live multi-endpoint sync across Speakers & Headphones with zero-clipping headroom protection.",
                enhSp));

            // Card 3: 10-Band OEM Graphic Equalizer (-12 to +12 dB) + Tone Shaping Dials (ONLY if Hardware EQ APO is detected)
            _audioEqToggle = null;
            _audioEqControlsWrap = null;
            _audioCurveReadoutLabel = null;
            _hiResBassDial = _hiResMidDial = _hiResTrebleDial = _spectralTiltDial = null;
            if (_audio.HasHardwareEqApo)
            {
                StackPanel eqSp = new StackPanel();
                DockPanel eqTopBar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                WrapPanel eqRightBtns = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                Button pureClarityBtn = Theme.CreateActionButton("Pure Clarity", true, delegate
                {
                    _audio.ApplyPureClarityReference();
                    RefreshAudioUiState();
                    ScheduleAudioSettingsSave();
                    ShowToast("Pure Clarity Studio Reference applied live (zero mud, dry Studio stage)");
                });
                pureClarityBtn.Margin = new Thickness(0, 0, 6, 0);
                Button resetFlatBtn = Theme.CreateActionButton("Reset Flat Reference", false, delegate
                {
                    _audio.ResetAllAudioFlat();
                    RefreshAudioUiState();
                    ScheduleAudioSettingsSave();
                    ShowToast("Audio Equalizer & Tone reset to Flat reference");
                });
                resetFlatBtn.Margin = new Thickness(0);
                eqRightBtns.Children.Add(pureClarityBtn);
                eqRightBtns.Children.Add(resetFlatBtn);
                DockPanel.SetDock(eqRightBtns, Dock.Right);
                eqTopBar.Children.Add(eqRightBtns);

                string eqSubLabel = _audio.IsActiveEndpointThx ? "31-Band THX APO"
                    : (_audio.HasRealtekApo ? "Realtek 10-Band APO" : "Hardware APO");
                _audioEqToggle = new ToggleSwitchControl("10-Band Equalizer", eqSubLabel, _audio.EqEnabled, "ON", "OFF", false);
                _audioEqToggle.Width = 220;
                _audioEqToggle.HorizontalAlignment = HorizontalAlignment.Left;
                _audioEqToggle.Margin = new Thickness(0);
                _audioEqToggle.Toggled += delegate(bool on)
                {
                    if (_suppressAudioUiEvents) return;
                    _audio.SetEqEnabled(on);
                    RefreshAudioUiState();
                    ScheduleAudioSettingsSave();
                    ShowToast("10-Band Graphic Equalizer -> " + (on ? "ON" : "OFF"));
                };
                eqTopBar.Children.Add(_audioEqToggle);
                eqSp.Children.Add(eqTopBar);

                _audioEqControlsWrap = new StackPanel();
                WrapPanel presetRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 10) };
                ThxEqPreset[] presetOrder = new ThxEqPreset[]
                {
                    ThxEqPreset.Default, ThxEqPreset.Flat, ThxEqPreset.Game,
                    ThxEqPreset.Movie, ThxEqPreset.Music, ThxEqPreset.Voice, ThxEqPreset.BassBoost
                };
                foreach (ThxEqPreset ep in presetOrder)
                {
                    ThxEqPreset cap = ep;
                    string lbl = cap == ThxEqPreset.BassBoost ? "Bass Boost" : cap.ToString();
                    Button pb = Theme.CreateActionButton(lbl, false, delegate
                    {
                        _audio.ApplyEqPreset(cap);
                        RefreshAudioUiState();
                        ScheduleAudioSettingsSave();
                        ShowToast("EQ Preset -> " + lbl);
                    });
                    Theme.StylePillButton(pb, _audio.CurrentEqPreset == cap);
                    _eqPresetBtns[cap] = pb;
                    presetRow.Children.Add(pb);
                }
                _audioEqControlsWrap.Children.Add(presetRow);

                // Hi-Res Tone Shaping Rotary Dials (Bass / Mids / Treble / Spectral Tilt)
                WrapPanel toneDials = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
                _hiResBassDial = new RotaryDialControl("Bass Gain", "Deep Sub/Bass", -12, 12, _audio.HiResBassDb, 0, 0.5, true, "-12", "+12",
                    delegate(double v) { return string.Format("{0:+0.0;-0.0;0.0}dB", v); });
                _hiResBassDial.ValueChanged += delegate(double v)
                {
                    if (_suppressAudioUiEvents) return;
                    _audio.SetHiResTone(v, _audio.HiResMidDb, _audio.HiResTrebleDb);
                    UpdateAudioCurveReadout();
                    ScheduleAudioSettingsSave();
                };
                _hiResMidDial = new RotaryDialControl("Mids Gain", "Full Body/Vocal", -12, 12, _audio.HiResMidDb, 0, 0.5, true, "-12", "+12",
                    delegate(double v) { return string.Format("{0:+0.0;-0.0;0.0}dB", v); });
                _hiResMidDial.ValueChanged += delegate(double v)
                {
                    if (_suppressAudioUiEvents) return;
                    _audio.SetHiResTone(_audio.HiResBassDb, v, _audio.HiResTrebleDb);
                    UpdateAudioCurveReadout();
                    ScheduleAudioSettingsSave();
                };
                _hiResTrebleDial = new RotaryDialControl("Treble Gain", "Crisp Highs", -12, 12, _audio.HiResTrebleDb, 0, 0.5, true, "-12", "+12",
                    delegate(double v) { return string.Format("{0:+0.0;-0.0;0.0}dB", v); });
                _hiResTrebleDial.ValueChanged += delegate(double v)
                {
                    if (_suppressAudioUiEvents) return;
                    _audio.SetHiResTone(_audio.HiResBassDb, _audio.HiResMidDb, v);
                    UpdateAudioCurveReadout();
                    ScheduleAudioSettingsSave();
                };
                _spectralTiltDial = new RotaryDialControl("Warm / Bright", "Spectral Tilt", -6, 6, _audio.SpectralTiltDb, 0, 0.5, true, "Warm", "Bright",
                    delegate(double v) { return string.Format("{0:+0.0;-0.0;0.0}dB", v); });
                _spectralTiltDial.ValueChanged += delegate(double v)
                {
                    if (_suppressAudioUiEvents) return;
                    _audio.SetSpectralTilt(v);
                    UpdateAudioCurveReadout();
                    ScheduleAudioSettingsSave();
                };
                toneDials.Children.Add(_hiResBassDial);
                toneDials.Children.Add(_hiResMidDial);
                toneDials.Children.Add(_hiResTrebleDial);
                toneDials.Children.Add(_spectralTiltDial);
                _audioEqControlsWrap.Children.Add(toneDials);

                // 10-Band Vertical Graphic Equalizer (exact Snapshot 1 layout!)
                Grid eqGrid = new Grid { Height = 164, Margin = new Thickness(0, 4, 0, 10) };
                double[] bands = _audio.GetEqBands10Copy();
                for (int i = 0; i < 10; i++)
                {
                    eqGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    int bandIdx = i;
                    Brush bandColor = i < 3 ? Theme.Accent : (i < 7 ? Theme.InfoBrush : Theme.PurpleBrush);
                    StackPanel col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                    TextBlock dbLbl = new TextBlock
                    {
                        Text = string.Format("{0:+0.#;-0.#;0}", bands[i]),
                        Foreground = bandColor,
                        FontFamily = Theme.MonoFont,
                        FontSize = 10.5,
                        FontWeight = FontWeights.SemiBold,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 0, 0, 4)
                    };
                    Slider sl = Theme.CreateVerticalEqSlider(-12, 12, bands[i]);
                    sl.ValueChanged += delegate
                    {
                        if (_suppressAudioUiEvents) return;
                        double v = Math.Round(sl.Value, 1);
                        dbLbl.Text = string.Format("{0:+0.#;-0.#;0}", v);
                        _audio.SetEqBand(bandIdx, v);
                        foreach (KeyValuePair<ThxEqPreset, Button> kv in _eqPresetBtns) Theme.StylePillButton(kv.Value, false);
                        UpdateAudioCurveReadout();
                        ScheduleAudioSettingsSave();
                    };
                    _eqValLabels[i] = dbLbl;
                    _eqSliders[i] = sl;
                    col.Children.Add(dbLbl);
                    col.Children.Add(sl);
                    col.Children.Add(new TextBlock { Text = AudioController.Eq10BandLabels[i], Foreground = Theme.TextSub, FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) });
                    Grid.SetColumn(col, i);
                    eqGrid.Children.Add(col);
                }
                _audioEqControlsWrap.Children.Add(eqGrid);

                _audioCurveReadoutLabel = new TextBlock
                {
                    Text = _audio.GetLiveAcousticTelemetryLine(),
                    Foreground = Theme.Accent,
                    FontFamily = Theme.MonoFont,
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap
                };
                _audioEqControlsWrap.Children.Add(new Border
                {
                    Background = Theme.BgInput,
                    BorderBrush = Theme.BorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 7, 10, 7),
                    Child = _audioCurveReadoutLabel
                });
                eqSp.Children.Add(_audioEqControlsWrap);

                root.Children.Add(Theme.CreateCard("10-Band OEM Graphic Equalizer (-12 to +12 dB)",
                    "Toggle ON/OFF live. Interpolated smoothly across all 31 bands of your Windows hardware Audio APO with zero-clipping headroom protection.",
                    eqSp));
            }

            // Card 4: Per-App Native Volume Mixer (WASAPI)
            StackPanel mixerSp = new StackPanel();
            WrapPanel mixHdr = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            mixHdr.Children.Add(Theme.CreateActionButton("Refresh Active Apps", false, delegate { RebuildAudioSessionsList(); }));
            mixerSp.Children.Add(mixHdr);
            _audioSessionsPanel = new StackPanel();
            RebuildAudioSessionsList();
            mixerSp.Children.Add(_audioSessionsPanel);
            root.Children.Add(Theme.CreateCard("Per-App Native Volume Mixer (WASAPI)",
                "Control individual Windows application volumes and mute states directly.", mixerSp));

            RefreshAudioUiState();
            return root;
        }

        private static UIElement _audioBalanceBtnOr(Button b) { return b; }

        private static string FormatBalanceLabel(double bal)
        {
            int pct = (int)Math.Round(bal * 100.0);
            if (Math.Abs(pct) <= 1) return "Balance: Center";
            return pct < 0 ? ("Balance: L " + Math.Abs(pct) + "%") : ("Balance: R " + pct + "%");
        }

        private string FormatOverdriveStatusLine()
        {
            if (!_audio.OverdriveEnabled)
                return "OFF · Natural Dynamic Range (0 dB DRC) — Toggle ON or turn Volume Boost dial for distortion-free loudness boost";
            return string.Format("ON · Smart Amp {0}% ({1}) — Loudness-adaptive anti-clipping active",
                _audio.OverdriveGainPct, _audio.ReadTelemetry().SmartAmpDrcFeature);
        }

        private void UpdateAudioCurveReadout()
        {
            if (_audioApoText != null) _audioApoText.Text = "APO Status: " + _audio.LastHardwareApoSyncStatus;
            if (_audioCurveReadoutLabel != null) _audioCurveReadoutLabel.Text = _audio.GetLiveAcousticTelemetryLine();
            if (_volBoostStatusLabel != null) _volBoostStatusLabel.Text = FormatOverdriveStatusLine();
        }

        private void RefreshAudioUiState()
        {
            _suppressAudioUiEvents = true;
            try
            {
                if (_audioSysFxToggleBtn != null)
                {
                    _audioSysFxToggleBtn.Content = _audio.SysFxEnhancementsEnabled ? "Hardware Effects (SysFx): ON" : "Hardware Effects (SysFx): OFF";
                    Theme.StylePillButton(_audioSysFxToggleBtn, _audio.SysFxEnhancementsEnabled);
                }
                if (_audioSysFxStatusLabel != null)
                {
                    _audioSysFxStatusLabel.Text = string.Format("NATIVE HARDWARE AUDIO EFFECTS {0} ({1}): Windows Audio Enhancements (SysFx) are {2}.",
                        _audio.SysFxEnhancementsEnabled ? "ACTIVE" : "PAUSED", _audio.Capabilities.ActiveApoName, _audio.SysFxEnhancementsEnabled ? "ON" : "OFF");
                }
                if (_audioDeviceLabel != null) _audioDeviceLabel.Text = "Active Output: " + _audio.ActiveDeviceName;
                if (_audioCapsSummaryLabel != null) _audioCapsSummaryLabel.Text = "Detected Hardware: " + _audio.Capabilities.SummaryLine;

                foreach (KeyValuePair<SurroundEngineMode, Button> kv in _surroundBtns)
                    Theme.StylePillButton(kv.Value, _audio.CurrentSurroundMode == kv.Key);
                foreach (KeyValuePair<ThxSpatialMode, Button> kv in _thxModeBtns)
                    Theme.StylePillButton(kv.Value, _audio.CurrentThxMode == kv.Key);
                foreach (KeyValuePair<SpatialRoomSize, Button> kv in _roomSizeBtns)
                    Theme.StylePillButton(kv.Value, _audio.CurrentRoomSize == kv.Key);
                foreach (KeyValuePair<ThxStageWidth, Button> kv in _thxStageBtns)
                    Theme.StylePillButton(kv.Value, _audio.ThxStageWidth == kv.Key);
                foreach (KeyValuePair<ThxEqPreset, Button> kv in _eqPresetBtns)
                    Theme.StylePillButton(kv.Value, _audio.CurrentEqPreset == kv.Key);

                if (_audioVolBoostToggle != null) _audioVolBoostToggle.SetCheckedSilent(_audio.OverdriveEnabled);
                if (_audioAntiClipToggle != null) _audioAntiClipToggle.SetCheckedSilent(_audio.OverdriveAntiDistort);
                if (_audioHeadphoneToggle != null) _audioHeadphoneToggle.SetCheckedSilent(_audio.HeadphoneOptimization);
                if (_audioNormToggle != null) _audioNormToggle.SetCheckedSilent(_audio.ThxSoundNormalization);
                if (_odGainDial != null) _odGainDial.SetValueSilent(_audio.OverdriveEnabled ? _audio.OverdriveGainPct : 0);
                if (_bassBoostDial != null) _bassBoostDial.SetValueSilent(_audio.ThxBassBoostPct);
                if (_voiceClarityDial != null) _voiceClarityDial.SetValueSilent(_audio.ThxVoiceClarityPct);
                if (_spatialWidthDial != null) _spatialWidthDial.SetValueSilent(_audio.SpatialWidthPct);
                if (_hiResBassDial != null) _hiResBassDial.SetValueSilent(_audio.HiResBassDb);
                if (_hiResMidDial != null) _hiResMidDial.SetValueSilent(_audio.HiResMidDb);
                if (_hiResTrebleDial != null) _hiResTrebleDial.SetValueSilent(_audio.HiResTrebleDb);
                if (_spectralTiltDial != null) _spectralTiltDial.SetValueSilent(_audio.SpectralTiltDb);

                if (_audioEqToggle != null) _audioEqToggle.SetCheckedSilent(_audio.EqEnabled);
                if (_audioEqControlsWrap != null) _audioEqControlsWrap.Opacity = _audio.EqEnabled ? 1.0 : 0.45;

                double[] bands = _audio.GetEqBands10Copy();
                for (int i = 0; i < 10; i++)
                {
                    if (_eqSliders[i] != null) _eqSliders[i].Value = bands[i];
                    if (_eqValLabels[i] != null) _eqValLabels[i].Text = string.Format("{0:+0.#;-0.#;0}", bands[i]);
                }

                AudioTelemetry live = _audio.ReadTelemetry();
                if (_audioVolDial != null && !_audioVolDial.IsDragging) _audioVolDial.SetValueSilent(live.MasterVolumePct);
                if (_audioVolLabel != null) _audioVolLabel.Text = "Master: " + live.MasterVolumePct + "%" + (live.IsMuted ? " (MUTED)" : "");
                if (_audioMuteBtn != null)
                {
                    _audioMuteBtn.Content = live.IsMuted ? "Muted" : "Mute";
                    Theme.StyleAlertPillButton(_audioMuteBtn, live.IsMuted);
                }
                if (_audioBalanceDial != null && !_audioBalanceDial.IsDragging) _audioBalanceDial.SetValueSilent(_audio.Balance * 100.0);
                if (_audioBalanceLabel != null) _audioBalanceLabel.Text = FormatBalanceLabel(_audio.Balance);
                UpdateAudioCurveReadout();
            }
            finally { _suppressAudioUiEvents = false; }
        }

        private void RebuildAudioSessionsList()
        {
            if (_audioSessionsPanel == null) return;
            _audioSessionsPanel.Children.Clear();
            List<AudioSessionItem> sessions = _audio.GetActiveAudioSessions();
            if (sessions.Count == 0)
            {
                _audioSessionsPanel.Children.Add(new TextBlock
                {
                    Text = "No active audio apps playing right now. Start music, a browser video, or a game and click 'Refresh Active Apps'.",
                    Foreground = Theme.TextSub,
                    FontSize = 11.5
                });
                return;
            }
            foreach (AudioSessionItem s in sessions)
            {
                AudioSessionItem cap = s;
                Grid row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
                TextBlock nameLbl = new TextBlock { Text = cap.AppName, Foreground = Theme.TextMain, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                TextBlock pctLbl = new TextBlock { Text = cap.VolumePct + "%", Foreground = Theme.Accent, FontFamily = Theme.MonoFont, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(6, 0, 8, 0) };
                Slider sl = Theme.CreateStyledSlider(0, 100, cap.VolumePct, 1);
                sl.ValueChanged += delegate { int v = (int)sl.Value; pctLbl.Text = v + "%"; _audio.SetAppSessionVolume(cap.ProcessId, v, null); };
                bool isMuted = cap.IsMuted;
                Button mBtn = Theme.CreateActionButton(isMuted ? "Muted" : "Mute", false, null);
                mBtn.Margin = new Thickness(0); mBtn.Padding = new Thickness(8, 3, 8, 3);
                Theme.StyleAlertPillButton(mBtn, isMuted);
                mBtn.Click += delegate { isMuted = !isMuted; _audio.SetAppSessionVolume(cap.ProcessId, (int)sl.Value, isMuted); mBtn.Content = isMuted ? "Muted" : "Mute"; Theme.StyleAlertPillButton(mBtn, isMuted); };
                Grid.SetColumn(nameLbl, 0); Grid.SetColumn(sl, 1); Grid.SetColumn(pctLbl, 2); Grid.SetColumn(mBtn, 3);
                row.Children.Add(nameLbl); row.Children.Add(sl); row.Children.Add(pctLbl); row.Children.Add(mBtn);
                _audioSessionsPanel.Children.Add(row);
            }
        }

        // =========================================================================
        // TOOLS PAGE — Exact Snapshot 1 Layout (RAM Cleaner, SSD TRIM, Disk Cleaner)
        // =========================================================================
        private UIElement BuildToolsPage()
        {
            StackPanel root = new StackPanel();
            root.Children.Add(Theme.CreateSectionHeader("System Optimization Tools",
                "Native Windows Disk Cleaner, NVMe/SSD TRIM Optimizer, and Win32 RAM Cleaner synchronized to your system's detected drives and memory."));

            // Card 1: RAM Cleaner
            StackPanel ramSp = new StackPanel();
            Grid ramTiles = new Grid();
            ramTiles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ramTiles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Border rt1 = Theme.CreateMetricTile("Active Memory In Use", out _toolRamHeroVal, out _toolRamHeroSub, Theme.InfoBrush);
            Border rt2 = Theme.CreateMetricTile("Available Physical RAM", out _toolRamAvailVal, out _toolRamAvailSub, Theme.Accent);
            rt2.Margin = new Thickness(0, 0, 0, 10);
            Grid.SetColumn(rt1, 0); Grid.SetColumn(rt2, 1);
            ramTiles.Children.Add(rt1); ramTiles.Children.Add(rt2);
            ramSp.Children.Add(ramTiles);

            _toolRamUsageBar = Theme.CreateBar(Theme.InfoBrush, 100);
            _toolRamUsageBar.Height = 7;
            _toolRamUsageBar.Margin = new Thickness(0, 0, 0, 10);
            ramSp.Children.Add(_toolRamUsageBar);

            WrapPanel ramActionRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
            _toolRamStandbyToggle = new ToggleSwitchControl("Standby List Purge", "Flush Cached Standby", true, "ON", "OFF", false);
            _toolRamStandbyToggle.Width = 220;
            _toolRamStandbyToggle.Toggled += delegate(bool on)
            {
                if (_toolRamStatusLbl != null)
                    _toolRamStatusLbl.Text = on ? "Mode: Trim Working Sets + Purge Standby List." : "Mode: Trim Idle Working Sets Only.";
                ShowToast("Standby List Purge -> " + (on ? "ON" : "OFF"));
            };
            Button cleanRamBtn = Theme.CreateActionButton("Clean RAM Now", true, delegate
            {
                bool standby = _toolRamStandbyToggle != null && _toolRamStandbyToggle.IsChecked;
                if (_toolRamStatusLbl != null) _toolRamStatusLbl.Text = "Trimming idle process working sets...";
                ThreadPool.QueueUserWorkItem(delegate
                {
                    RamCleanResult r = _sysTools.CleanRam(standby);
                    Dispatcher.BeginInvoke(new Action(delegate { if (_toolRamStatusLbl != null) _toolRamStatusLbl.Text = r.SummaryText; ShowToast("RAM Cleaned: " + r.FreedMB + " MB"); }));
                });
            });
            cleanRamBtn.VerticalAlignment = VerticalAlignment.Center;
            ramActionRow.Children.Add(_toolRamStandbyToggle);
            ramActionRow.Children.Add(cleanRamBtn);
            ramSp.Children.Add(ramActionRow);

            _toolRamStatusLbl = new TextBlock
            {
                Text = "Ready — Trims idle process working sets safely via Win32 EmptyWorkingSet without closing apps.",
                Foreground = Theme.TextSub,
                FontFamily = Theme.MonoFont,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap
            };
            ramSp.Children.Add(_toolRamStatusLbl);
            root.Children.Add(Theme.CreateCard("RAM Cleaner (Win32 Memory Trimmer)",
                "Safely flushes unused process working sets and optional Windows standby cache to reclaim free memory instantly.", ramSp));

            // Card 2: SSD TRIM Optimizer (Detected Storage Volumes)
            StackPanel trimSp = new StackPanel();
            _toolDrivesPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            RebuildDetectedDrivesList();
            trimSp.Children.Add(_toolDrivesPanel);

            WrapPanel trimBtns = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            trimBtns.Children.Add(Theme.CreateActionButton("Run SSD TRIM on All Fixed Drives", true, delegate
            {
                if (_toolTrimStatusLbl != null) _toolTrimStatusLbl.Text = "Running SSD TRIM across all fixed drives...";
                ThreadPool.QueueUserWorkItem(delegate
                {
                    foreach (StorageDriveStatus d in _sysTools.GetFixedDrives())
                        _sysTools.RunSsdTrim(d.DriveLetter, delegate(string st)
                        {
                            Dispatcher.BeginInvoke(new Action(delegate { if (_toolTrimStatusLbl != null) _toolTrimStatusLbl.Text = st; }));
                        });
                });
            }));
            trimBtns.Children.Add(Theme.CreateActionButton("Rescan Drives", false, delegate { RebuildDetectedDrivesList(); ShowToast("Storage volumes rescanned."); }));
            trimSp.Children.Add(trimBtns);

            _toolTrimStatusLbl = new TextBlock
            {
                Text = "Ready — Executes native Windows SSD TRIM (defrag /L) to maintain peak NVMe write speeds and longevity.",
                Foreground = Theme.InfoBrush,
                FontFamily = Theme.MonoFont,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap
            };
            trimSp.Children.Add(_toolTrimStatusLbl);
            root.Children.Add(Theme.CreateCard("SSD TRIM Optimizer (Detected Storage Volumes)",
                "Automatically detects installed NVMe/SSD drives and triggers native Windows TRIM block reclamation.", trimSp));

            // Card 3: Disk Cleaner (Safe Native Cleanup — Highlighted Toggle Pills)
            StackPanel diskSp = new StackPanel();
            diskSp.Children.Add(new TextBlock { Text = "Cleanup Targets (Toggle ON/OFF):", Foreground = Theme.TextSub, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 6) });
            WrapPanel diskToggleRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            Action<string, Func<bool>, Action<bool>> addDiskToggle = delegate(string label, Func<bool> getVal, Action<bool> setVal)
            {
                Button b = null;
                b = Theme.CreateActionButton(label, false, delegate
                {
                    bool next = !getVal();
                    setVal(next);
                    Theme.StylePillButton(b, next);
                });
                Theme.StylePillButton(b, getVal());
                diskToggleRow.Children.Add(b);
            };
            addDiskToggle("User Temp (%TEMP%)", delegate { return _cleanUserTemp; }, delegate(bool v) { _cleanUserTemp = v; });
            addDiskToggle("Windows System Temp", delegate { return _cleanWinTemp; }, delegate(bool v) { _cleanWinTemp = v; });
            addDiskToggle("GPU Shader Caches", delegate { return _cleanShader; }, delegate(bool v) { _cleanShader = v; });
            addDiskToggle("Windows Update Cache", delegate { return _cleanWinUpd; }, delegate(bool v) { _cleanWinUpd = v; });
            addDiskToggle("Empty Recycle Bin", delegate { return _cleanRecycle; }, delegate(bool v) { _cleanRecycle = v; });
            diskSp.Children.Add(diskToggleRow);

            _toolDiskScanSummaryLbl = new TextBlock
            {
                Text = "Click 'Scan Cleanable Space' to analyze temp folders, GPU caches, and Recycle Bin before cleaning.",
                Foreground = Theme.TextSub,
                FontFamily = Theme.MonoFont,
                FontSize = 11,
                Margin = new Thickness(0, 2, 0, 6),
                TextWrapping = TextWrapping.Wrap
            };
            _toolDiskProgressBar = Theme.CreateBar(Theme.Accent, 100);
            _toolDiskProgressBar.Height = 6;
            _toolDiskProgressBar.Margin = new Thickness(0, 0, 0, 10);
            diskSp.Children.Add(_toolDiskScanSummaryLbl);
            diskSp.Children.Add(_toolDiskProgressBar);

            WrapPanel diskBtns = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            diskBtns.Children.Add(Theme.CreateActionButton("Scan Cleanable Space", false, delegate
            {
                _toolDiskScanSummaryLbl.Text = "Scanning cleanable directories...";
                ThreadPool.QueueUserWorkItem(delegate
                {
                    DiskCleanScanResult r = _sysTools.ScanCleanableDiskSpace();
                    string txt = string.Format("Reclaimable: {0} (User Temp: {1} · Win Temp: {2} · Shader Cache: {3} · Win Update: {4} · Recycle Bin: {5})",
                        SystemToolsService.FormatBytes(r.TotalBytes), SystemToolsService.FormatBytes(r.UserTempBytes),
                        SystemToolsService.FormatBytes(r.WinTempBytes), SystemToolsService.FormatBytes(r.ShaderCacheBytes),
                        SystemToolsService.FormatBytes(r.WinUpdateBytes), SystemToolsService.FormatBytes(r.RecycleBinBytes));
                    Dispatcher.BeginInvoke(new Action(delegate { if (_toolDiskScanSummaryLbl != null) _toolDiskScanSummaryLbl.Text = txt; }));
                });
            }));
            diskBtns.Children.Add(Theme.CreateActionButton("Clean Selected Files", true, delegate
            {
                bool u = _cleanUserTemp, w = _cleanWinTemp, sh = _cleanShader, wu = _cleanWinUpd, rb = _cleanRecycle;
                _toolDiskStatusLbl.Text = "Cleaning selected caches...";
                ThreadPool.QueueUserWorkItem(delegate
                {
                    DiskCleanReport r = _sysTools.CleanDisk(u, w, sh, wu, rb, null);
                    Dispatcher.BeginInvoke(new Action(delegate { if (_toolDiskStatusLbl != null) _toolDiskStatusLbl.Text = r.SummaryText; if (_toolDiskProgressBar != null) _toolDiskProgressBar.Value = 100; ShowToast(r.SummaryText); }));
                });
            }));
            diskBtns.Children.Add(Theme.CreateActionButton("Open Windows Disk Cleanup", false, delegate { _sysTools.OpenWindowsDiskCleanup(); }));
            diskBtns.Children.Add(Theme.CreateActionButton("Export Anonymized Hardware Diagnostics", false, delegate
            {
                string f = ExportAnonymizedDiagnosticsReport();
                ShowToast(f != null ? ("Saved diagnostics to Desktop: " + System.IO.Path.GetFileName(f)) : "Could not export diagnostics");
            }));
            diskSp.Children.Add(diskBtns);

            _toolDiskStatusLbl = new TextBlock
            {
                Text = "Ready — Safely skips files currently locked by running apps.",
                Foreground = Theme.TextSub,
                FontFamily = Theme.MonoFont,
                FontSize = 11
            };
            diskSp.Children.Add(_toolDiskStatusLbl);
            root.Children.Add(Theme.CreateCard("Disk Cleaner (Safe Native Cleanup)",
                "Scans and removes temporary files, stale GPU shader caches, update downloads, and Recycle Bin items.", diskSp));
            return root;
        }

        private void RebuildDetectedDrivesList()
        {
            if (_toolDrivesPanel == null) return;
            _toolDrivesPanel.Children.Clear();
            foreach (StorageDriveStatus drv in _sysTools.GetFixedDrives())
            {
                StorageDriveStatus cap = drv;
                double usedPct = cap.TotalGB > 0 ? Math.Max(0, Math.Min(100, ((cap.TotalGB - cap.FreeGB) / cap.TotalGB) * 100.0)) : 0;
                DockPanel row = new DockPanel();
                Button trimBtn = Theme.CreateActionButton("TRIM " + cap.DriveLetter, false, delegate
                {
                    if (_toolTrimStatusLbl != null) _toolTrimStatusLbl.Text = "Running SSD TRIM on " + cap.DriveLetter + "...";
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        _sysTools.RunSsdTrim(cap.DriveLetter, delegate(string st)
                        {
                            Dispatcher.BeginInvoke(new Action(delegate { if (_toolTrimStatusLbl != null) _toolTrimStatusLbl.Text = st; }));
                        });
                    });
                });
                trimBtn.Margin = new Thickness(12, 0, 0, 0);
                trimBtn.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(trimBtn, Dock.Right);
                row.Children.Add(trimBtn);

                StackPanel info = new StackPanel();
                info.Children.Add(new TextBlock
                {
                    Text = string.Format("{0} ({1}) · {2} · {3}", cap.DriveLetter, string.IsNullOrEmpty(cap.VolumeLabel) ? "Local Disk" : cap.VolumeLabel, cap.FileSystem, cap.MediaType),
                    Foreground = Theme.TextMain,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold
                });
                info.Children.Add(new TextBlock
                {
                    Text = string.Format("{0:F1} GB Free of {1:F1} GB ({2:F0}% Used)", cap.FreeGB, cap.TotalGB, usedPct),
                    Foreground = Theme.TextSub,
                    FontFamily = Theme.MonoFont,
                    FontSize = 11,
                    Margin = new Thickness(0, 2, 0, 6)
                });
                ProgressBar bar = Theme.CreateBar(Theme.Accent, 100);
                bar.Height = 6;
                bar.Value = usedPct;
                info.Children.Add(bar);
                row.Children.Add(info);

                _toolDrivesPanel.Children.Add(new Border
                {
                    Background = Theme.BgSubCard,
                    BorderBrush = Theme.BorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12, 10, 12, 10),
                    Margin = new Thickness(0, 0, 0, 8),
                    Child = row
                });
            }
        }

        // =========================================================================
        // PROFILES PAGE — Exact Snapshot 1 Layout (Profiles + Appearance & Theme + App Prefs)
        // =========================================================================
        private UIElement BuildProfilesPage()
        {
            StackPanel root = new StackPanel();
            root.Children.Add(Theme.CreateSectionHeader("Profiles & Application Settings",
                "Manage custom hardware presets, Windows startup, system tray behavior, and sensor polling."));

            // Card 1: Hardware Profiles
            StackPanel profSp = new StackPanel();
            _profilesListPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            RebuildProfilesManagerList();
            profSp.Children.Add(_profilesListPanel);

            WrapPanel saveRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            _newProfileNameBox = new TextBox
            {
                Width = 220,
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 8, 6),
                Background = Theme.BgInput,
                Foreground = Theme.TextMain,
                BorderBrush = Theme.BorderBrush,
                Text = "My Custom Profile"
            };
            saveRow.Children.Add(_newProfileNameBox);
            saveRow.Children.Add(Theme.CreateActionButton("Save Current State as Profile", true, delegate
            {
                string name = (_newProfileNameBox.Text ?? "").Trim();
                if (string.IsNullOrEmpty(name)) return;
                BladeProfile np = new BladeProfile
                {
                    Name = name,
                    Description = string.Format("{0} · {1}Hz · GPU {2}W · BHO {3}",
                        _razer.CurrentPerformanceMode, _display.GetCurrentDisplayMode().RefreshRateHz,
                        _gpu.ConfiguredPowerLimitW, _razer.IsBhoEnabled ? (_razer.BhoThresholdPct + "%") : "Off"),
                    IsBuiltIn = false,
                    PerformanceMode = _razer.CurrentPerformanceMode,
                    CpuBoost = _razer.CurrentCpuBoost,
                    GpuBoost = _razer.CurrentGpuBoost,
                    FanMode = _profiles.Settings.CustomFanCurveEnabled ? FanControlMode.CustomCurve : (_razer.IsManualFanActive ? FanControlMode.Manual : FanControlMode.Auto),
                    ManualFanRpm = _razer.TargetManualRpm,
                    TargetRefreshRateHz = _display.GetCurrentDisplayMode().RefreshRateHz,
                    ScreenBrightnessPct = _display.GetScreenBrightness(),
                    KeyboardBrightnessPct = _razer.KeyboardBrightnessPct,
                    ChromaMode = _selChromaMode, ChromaR = _selR, ChromaG = _selG, ChromaB = _selB,
                    LogoMode = _selLogoMode,
                    GamingModeEnabled = _razer.IsGamingModeEnabled,
                    FnMediaKeysPrimary = _razer.IsFnMediaPrimary,
                    TurboMode = _selTurboMode,
                    MaxCpuStatePct = _cpuMaxAcDial != null ? (int)Math.Round(_cpuMaxAcDial.Value) : 100,
                    GpuPowerLimitWatts = _gpu.ConfiguredPowerLimitW,
                    GpuMaxCoreClockMHz = _gpu.ConfiguredMaxCoreClockMHz,
                    BhoEnabled = _razer.IsBhoEnabled,
                    BhoThresholdPct = _razer.BhoThresholdPct,
                    WindowsPowerPlanHint = _power.GetActivePowerPlanName(),
                    SurroundMode = _audio.CurrentSurroundMode,
                    DolbyPreset = _audio.CurrentDolbyPreset,
                    ThxMode = _audio.CurrentThxMode,
                    OverdriveEnabled = _audio.OverdriveEnabled,
                    OverdriveMode = _audio.CurrentOverdriveMode
                };
                _profiles.SaveOrUpdateProfile(np);
                RebuildProfilesManagerList();
                RebuildDashboardProfileButtons();
                ShowToast("Saved profile: " + name);
            }));
            profSp.Children.Add(saveRow);
            root.Children.Add(Theme.CreateCard("Hardware Profiles", "Saved to BladeControl\\settings.json", profSp));

            // Card 2: Appearance & Color Theme (exact Snapshot 1 layout!)
            StackPanel appSp = new StackPanel();
            appSp.Children.Add(new TextBlock { Text = "App Accent Color Theme:", Foreground = Theme.TextSub, FontSize = 12, Margin = new Thickness(0, 0, 0, 8) });
            WrapPanel themeRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            foreach (AppColorTheme th in Enum.GetValues(typeof(AppColorTheme)))
            {
                AppColorTheme cap = th;
                Color c = Theme.GetColorThemeSwatch(cap, Theme.IsLightMode);
                SolidColorBrush dotBr = new SolidColorBrush(c);
                dotBr.Freeze();
                StackPanel content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = dotBr, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
                content.Children.Add(new TextBlock { Text = Theme.FormatColorThemeName(cap), VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5 });
                Button tb = Theme.CreateActionButton("", false, delegate { ToggleAppearance(Theme.IsLightMode, Theme.IsGlassEnabled, cap); });
                tb.Content = content;
                Theme.StylePillButton(tb, Theme.ActiveColorTheme == cap);
                themeRow.Children.Add(tb);
            }
            appSp.Children.Add(themeRow);

            WrapPanel surfRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            surfRow.Children.Add(new TextBlock { Text = "Surface Style: ", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) });
            Button darkBtn = Theme.CreateActionButton("Dark Mode", false, delegate { ToggleAppearance(false, Theme.IsGlassEnabled, Theme.ActiveColorTheme); });
            Button lightBtn = Theme.CreateActionButton("Light Mode", false, delegate { ToggleAppearance(true, Theme.IsGlassEnabled, Theme.ActiveColorTheme); });
            Button glassBtn = Theme.CreateActionButton(Theme.IsGlassEnabled ? "Glass Transparency: ON" : "Glass Transparency: OFF", false, delegate { ToggleAppearance(Theme.IsLightMode, !Theme.IsGlassEnabled, Theme.ActiveColorTheme); });
            Theme.StylePillButton(darkBtn, !Theme.IsLightMode);
            Theme.StylePillButton(lightBtn, Theme.IsLightMode);
            Theme.StylePillButton(glassBtn, Theme.IsGlassEnabled);
            surfRow.Children.Add(darkBtn);
            surfRow.Children.Add(lightBtn);
            surfRow.Children.Add(glassBtn);
            appSp.Children.Add(surfRow);
            root.Children.Add(Theme.CreateCard("Appearance & Color Theme",
                "Personalize BladeControl's accent color, Light/Dark mode, and Windows 11 Acrylic Glass backdrop live.", appSp));

            // Card 3: Application Preferences (Commercial Toggle Switches)
            StackPanel prefSp = new StackPanel();
            WrapPanel prefSwitchRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            bool actualStartup = ProfileManager.IsStartupEnabledInRegistry();
            _profiles.Settings.StartWithWindows = actualStartup;
            ToggleSwitchControl startToggle = new ToggleSwitchControl("Start with Windows", "Minimized to Tray", actualStartup, "ON", "OFF", false);
            startToggle.Width = 220;
            startToggle.Toggled += delegate(bool on)
            {
                _profiles.SetStartWithWindows(on, Process.GetCurrentProcess().MainModule.FileName);
                ShowToast("Start with Windows -> " + (on ? "ON" : "OFF"));
            };
            ToggleSwitchControl trayToggle = new ToggleSwitchControl("Minimize to Tray", "Keep Curves Active", _profiles.Settings.MinimizeToTray, "ON", "OFF", false);
            trayToggle.Width = 220;
            trayToggle.Toggled += delegate(bool on)
            {
                _profiles.Settings.MinimizeToTray = on;
                _profiles.Save();
                ShowToast("Minimize to System Tray -> " + (on ? "ON" : "OFF"));
            };
            prefSwitchRow.Children.Add(startToggle);
            prefSwitchRow.Children.Add(trayToggle);
            prefSp.Children.Add(prefSwitchRow);

            WrapPanel pollRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            pollRow.Children.Add(new TextBlock { Text = "Sensor Polling Interval:", Foreground = Theme.TextSub, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) });
            _pollIntervalCombo = Theme.CreateDarkComboBox();
            _pollIntervalCombo.MinWidth = 200;
            _pollIntervalCombo.Items.Add("500 ms (Fast)");
            _pollIntervalCombo.Items.Add("1000 ms (Recommended)");
            _pollIntervalCombo.Items.Add("2000 ms (Battery Saver)");
            _pollIntervalCombo.SelectedIndex = _profiles.Settings.PollingIntervalMs <= 600 ? 0 : (_profiles.Settings.PollingIntervalMs >= 1800 ? 2 : 1);
            _pollIntervalCombo.SelectionChanged += delegate
            {
                int ms = _pollIntervalCombo.SelectedIndex == 0 ? 500 : (_pollIntervalCombo.SelectedIndex == 2 ? 2000 : 1000);
                _profiles.Settings.PollingIntervalMs = ms;
                _profiles.Save();
                if (_pollTimer != null && !_inTrayMode) _pollTimer.Interval = TimeSpan.FromMilliseconds(ms);
            };
            pollRow.Children.Add(_pollIntervalCombo);
            prefSp.Children.Add(pollRow);
            root.Children.Add(Theme.CreateCard("Application Preferences", "Native lightweight footprint (<1% CPU in background).", prefSp));
            return root;
        }

        private void RebuildProfilesManagerList()
        {
            if (_profilesListPanel == null) return;
            _profilesListPanel.Children.Clear();
            foreach (BladeProfile p in _profiles.Settings.Profiles)
            {
                BladeProfile cap = p;
                bool active = string.Equals(_profiles.Settings.ActiveProfileName, cap.Name, StringComparison.OrdinalIgnoreCase);
                DockPanel row = new DockPanel();
                StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                Button applyBtn = Theme.CreateActionButton("Apply", true, delegate
                {
                    ApplyProfile(cap);
                    RebuildProfilesManagerList();
                    RebuildDashboardProfileButtons();
                });
                applyBtn.Margin = new Thickness(0, 0, cap.IsBuiltIn ? 0 : 6, 0);
                btns.Children.Add(applyBtn);
                if (!cap.IsBuiltIn)
                {
                    Button delBtn = Theme.CreateActionButton("Delete", false, delegate
                    {
                        _profiles.DeleteProfile(cap.Name);
                        RebuildProfilesManagerList();
                        RebuildDashboardProfileButtons();
                    });
                    delBtn.Margin = new Thickness(0);
                    btns.Children.Add(delBtn);
                }
                DockPanel.SetDock(btns, Dock.Right);
                row.Children.Add(btns);

                StackPanel info = new StackPanel();
                info.Children.Add(new TextBlock { Text = cap.Name + (cap.IsBuiltIn ? "  [Built-In]" : ""), Foreground = Theme.TextMain, FontWeight = FontWeights.SemiBold, FontSize = 12.5 });
                string subDesc = string.Format("{0} · {1}Hz · GPU {2}W · BHO {3}",
                    cap.PerformanceMode, cap.TargetRefreshRateHz, cap.GpuPowerLimitWatts, cap.BhoEnabled ? (cap.BhoThresholdPct + "%") : "Off");
                info.Children.Add(new TextBlock { Text = subDesc, Foreground = Theme.TextSub, FontSize = 11, Margin = new Thickness(0, 2, 0, 0) });
                row.Children.Add(info);

                _profilesListPanel.Children.Add(new Border
                {
                    Background = Theme.BgSubCard,
                    BorderBrush = active ? Theme.Accent : Theme.BorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12, 9, 12, 9),
                    Margin = new Thickness(0, 0, 0, 7),
                    Child = row
                });
            }
        }

        private string ExportAnonymizedDiagnosticsReport()
        {
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string filePath = System.IO.Path.Combine(desktop, "BladeControl_Diagnostics_v" + UpdateService.CurrentVersion + ".txt");
                BladeLaptopCapabilities c = _razer.Capabilities;
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                sb.AppendLine("BladeControl Anonymized Hardware Diagnostic Report");
                sb.AppendLine("==================================================");
                sb.AppendLine("App Version           : " + UpdateService.CurrentVersion);
                sb.AppendLine("OS Version            : " + Environment.OSVersion);
                sb.AppendLine("64-Bit Process        : " + Environment.Is64BitProcess);
                sb.AppendLine("Detected Model        : " + c.ModelDisplayName + " (" + c.ModelSku + ")");
                sb.AppendLine("Detection Source      : " + c.DetectionSource);
                sb.AppendLine("Razer HID Connected   : " + _razer.IsConnected + string.Format(" (PID 0x{0:X4}, Interfaces={1})", c.UsbPid, _razer.OpenInterfaceCount));
                sb.AppendLine("Cooling / Fans        : " + c.CoolingType + " (" + c.FanCount + " fans, " + c.MinFanRpm + "-" + c.MaxFanRpm + " RPM)");
                sb.AppendLine("Capabilities          : BHO=" + c.SupportsBho + ", PerKeyRGB=" + c.SupportsPerKeyRgb + ", LidLogo=" + c.SupportsLidLogo + ", dGPU=" + c.SupportsDiscreteGpu);
                sb.AppendLine("GPU Topology          : dGPU=" + (_gpu.HasDiscreteGpu ? _gpu.DiscreteGpuName : "None") + " | iGPU=" + (_gpu.HasIntegratedGpu ? _gpu.IntegratedGpuName : "None"));
                sb.AppendLine("NVML Ready / TDP      : " + _gpu.IsNvmlReady + " (" + _gpu.MinPowerLimitW + "-" + _gpu.MaxPowerLimitW + " W)");
                sb.AppendLine("Display Panel         : " + _display.PanelInfo.SummaryLine + " | DualMode=" + _display.SupportsDualModePanel + " | Backlight=" + _display.SupportsInternalBrightness);
                sb.AppendLine("Audio Pipeline        : " + _audio.Capabilities.SummaryLine);
                sb.AppendLine("Audio Active Engine   : " + _audio.CurrentSurroundMode + " | VSSrv COM=" + _audio.IsVsSrvComConnected + " | SysFx=" + _audio.SysFxEnhancementsEnabled);
                System.IO.File.WriteAllText(filePath, sb.ToString(), System.Text.Encoding.UTF8);
                return filePath;
            }
            catch { return null; }
        }

        private void ClearPageFieldReferences()
        {
            _dashGpuVal = _dashGpuSub = _dashCpuVal = _dashCpuSub = _dashFanVal = _dashFanSub = null;
            _dashBattVal = _dashBattSub = _dashDispVal = _dashDispSub = _dashRamVal = _dashRamSub = null;
            _dashCpuSpecName = _dashCpuSpecDetails = _dashCpuSpecTemp = null;
            _dashRamSpecSummary = _dashRamSpecUsage = _dashRamSpecSource = _dashRamDimmDetails = null;
            _dashHwCpuVal = _dashHwGpuVal = _dashHwDispVal = _dashHwAudioVal = null;
            _dashCpuTempBar = _dashRamUsageBar = null;
            _tempChart = _loadChart = null;
            _dashProfilePanel = null;

            _perfModeBtns.Clear(); _cpuBoostBtns.Clear(); _gpuBoostBtns.Clear(); _fanPresetBtns.Clear();
            _perfCoolBtns.Clear(); _perfAspmBtns.Clear();
            _cpuBoostCombo = _gpuBoostCombo = _turboBoostCombo = null;
            _perfLiveFanText = _perfFanModeBadgeText = _manualFanLabel = _cpuMaxAcLabel = _cpuMaxDcLabel = null;
            _curveToggle = _curveGpuToggle = null; _fanEditor = null;
            _manualFanDial = _cpuMaxAcDial = _cpuMaxDcDial = null;

            _gpuHeroTitle = _gpuHeroSub = _gpuHeroState = null;
            _gpuTempTileVal = _gpuTempTileSub = _gpuClockTileVal = _gpuClockTileSub = null;
            _gpuPowerTileVal = _gpuPowerTileSub = _gpuVramTileVal = _gpuVramTileSub = null;
            _gpuVramBar = null; _gpuPowerChart = null;
            _gpuRoutingText = _gpuTdpLabel = _gpuClockCapLabel = null;
            _gpuRoutingBtns.Clear(); _gpuClockBtns.Clear();
            _gpuTdpDial = _gpuClockCapDial = null;

            _dispCurrentBig = _dispCurrentDetails = _dispColorDescLbl = _dispBrightLabel = null;
            _dispBrightDial = null; _dispHzPanel = null; _autoRefreshToggle = null; _acRefreshCombo = _dcRefreshCombo = null;
            _dispHzBtns.Clear(); _colorProfBtns.Clear();

            _battChargeTileVal = _battChargeTileSub = _battEtaTileVal = _battEtaTileSub = null;
            _battHealthTileVal = _battHealthTileSub = _battFlowTileVal = _battFlowTileSub = null;
            _battChargeBar = _battHealthBar = _calProgressBar = null;
            _bhoStatusText = _bhoThresholdLabel = _calGuidanceText = _calTimerText = _calStageBadgeText = null;
            _calStepPills = null; _bhoEnableToggle = _battCalAssistToggle = _autoPowerSwitchToggle = null;
            _bhoThresholdDial = null; _bhoFullChargeBtn = _calToggleBtn = _calAdvanceBtn = null;
            _winPowerPlanCombo = _acAutoProfileCombo = _batAutoProfileCombo = null;
            _bhoBtns.Clear(); _turboBtns.Clear();

            _chromaPreviewBar = null; _chromaStatusText = _chromaHexLabel = _kbdBrightLabel = _studioHoverLabel = _perKeyStatusLabel = null;
            _chromaHexBox = _customSwatchNameBox = null; _chromaTransportCombo = null;
            _kbdBrightDial = null; _chromaRSlider = _chromaGSlider = _chromaBSlider = null;
            _swatchPanel = null; _colorPicker = null; _perKeyBoard = null; _perKeyLiveSyncBtn = null;
            _kbdGamingModeToggle = _kbdFnRowToggle = null;
            _chromaEffectBtns.Clear(); _logoModeBtns.Clear(); _studioToolBtns.Clear();
            _studioZoneBtns.Clear(); _studioLayoutBtns.Clear(); _swatchBtnEntries.Clear();

            _audioDevCombo = null;
            _audioSysFxStatusLabel = _audioApoText = _audioDeviceLabel = _audioCapsSummaryLabel = null;
            _audioVolLabel = _audioBalanceLabel = _volBoostStatusLabel = _audioCurveReadoutLabel = null;
            _audioSysFxToggleBtn = _audioMuteBtn = null;
            _audioVolDial = _audioBalanceDial = null; _audioVuBar = null;
            _audioVolBoostToggle = _audioAntiClipToggle = _audioHeadphoneToggle = _audioNormToggle = _audioEqToggle = null;
            _audioEqControlsWrap = _audioSessionsPanel = null;
            _odGainDial = _bassBoostDial = _voiceClarityDial = _spatialWidthDial = null;
            _hiResBassDial = _hiResMidDial = _hiResTrebleDial = _spectralTiltDial = null;
            _surroundBtns.Clear(); _thxModeBtns.Clear(); _roomSizeBtns.Clear(); _thxStageBtns.Clear(); _eqPresetBtns.Clear();
            Array.Clear(_eqSliders, 0, _eqSliders.Length);
            Array.Clear(_eqValLabels, 0, _eqValLabels.Length);

            _profilesListPanel = null; _newProfileNameBox = null; _pollIntervalCombo = null;
            _toolRamHeroVal = _toolRamHeroSub = _toolRamAvailVal = _toolRamAvailSub = _toolRamStatusLbl = null;
            _toolRamUsageBar = _toolDiskProgressBar = null;
            _toolRamStandbyToggle = null;
            _toolDrivesPanel = null; _toolTrimStatusLbl = _toolDiskScanSummaryLbl = _toolDiskStatusLbl = null;
        }

        private void UpdatePageMetrics(TelemetrySnapshot snap)
        {
            if (snap == null) return;

            // Dashboard live charts
            if (_tempChart != null)
            {
                _tempChart.PushSample(_tempGpuIdx, snap.Gpu.TemperatureC);
                _tempChart.PushSample(_tempCpuIdx, snap.Cpu.TemperatureC);
                if (_activePageKey == "Dashboard") _tempChart.RefreshChart();
            }
            if (_loadChart != null)
            {
                _loadChart.PushSample(_loadGpuIdx, snap.Gpu.UtilizationGpuPct);
                _loadChart.PushSample(_loadCpuIdx, snap.Cpu.UsagePct);
                if (_activePageKey == "Dashboard") _loadChart.RefreshChart();
            }

            // Dashboard 6 KPI tiles + 2-column CPU & RAM Specs card
            if (_dashGpuVal != null)
            {
                _dashGpuVal.Text = snap.Gpu.TemperatureC + " °C";
                _dashGpuVal.Foreground = Theme.GetTempBrush(snap.Gpu.TemperatureC);
                _dashGpuSub.Text = string.Format("Active: {0} · {1}% Load · {2:F1}W · {3} MHz",
                    snap.Gpu.IsUsingIntegratedGpu ? "iGPU" : "dGPU", snap.Gpu.UtilizationGpuPct,
                    snap.Gpu.PowerWatts, snap.Gpu.CoreClockMHz);
            }
            if (_dashCpuVal != null)
            {
                _dashCpuVal.Text = string.Format("{0:F0} °C", snap.Cpu.TemperatureC);
                _dashCpuVal.Foreground = Theme.GetTempBrush(snap.Cpu.TemperatureC);
                _dashCpuSub.Text = string.Format("{0:F0}% Load · {1:F2} GHz · {2}C/{3}T",
                    snap.Cpu.UsagePct, snap.Cpu.CurrentClockGHz, snap.Cpu.CoreCount, snap.Cpu.ThreadCount);
            }
            if (_dashFanVal != null)
            {
                if (!snap.Razer.Connected && snap.Gpu.Source == "AMD ADL2 OD8")
                {
                    _dashFanVal.Text = snap.Gpu.FanRpm > 0 ? (snap.Gpu.FanRpm + " RPM") : "0 RPM";
                    _dashFanSub.Text = snap.Gpu.FanRpm > 0
                        ? "GPU Fan (AMD ADL2 Live) · Active Cooling"
                        : "GPU Fan (Zero-RPM Silent Idle · AMD ADL2)";
                }
                else
                {
                    _dashFanVal.Text = snap.Razer.Fan1Rpm + " RPM";
                    _dashFanSub.Text = snap.Razer.FanCount >= 3
                        ? string.Format("Fan 2: {0} · Fan 3: {1} RPM · Mode: {2}", snap.Razer.Fan2Rpm, snap.Razer.Fan3Rpm, snap.Razer.PerformanceMode)
                        : string.Format("Fan 2: {0} RPM · Mode: {1}", snap.Razer.Fan2Rpm, snap.Razer.PerformanceMode);
                }
            }
            if (_dashBattVal != null)
            {
                _dashBattVal.Text = snap.Battery.Present ? (snap.Battery.ChargePct + "%") : "AC Direct";
                _dashBattSub.Text = snap.Battery.Present
                    ? string.Format("{0} · Health {1:F0}%", snap.Battery.EstimatedLifeDisplay, snap.Battery.HealthPct)
                    : "Desktop AC Power · No Battery Installed";
            }
            if (_dashDispVal != null && snap.CurrentDisplay != null)
            {
                _dashDispVal.Text = snap.CurrentDisplay.RefreshRateHz + " Hz";
                _dashDispSub.Text = string.Format("{0}x{1} · {2} · {3}",
                    snap.CurrentDisplay.Width, snap.CurrentDisplay.Height,
                    _display.PanelInfo.IsOled ? "OLED" : "IPS",
                    _display.SupportsInternalBrightness ? (snap.ScreenBrightnessPct + "%") : "OSD");
            }
            if (_dashRamVal != null)
            {
                _dashRamVal.Text = string.Format("{0:F1} / {1:F0} GB", snap.Cpu.RamUsedGB, snap.Cpu.RamTotalGB);
                string memTag = snap.Cpu.MemorySpecs != null ? string.Format("{0}-{1}", snap.Cpu.MemorySpecs.MemoryType, snap.Cpu.MemorySpecs.SpeedMTs) : "RAM";
                _dashRamSub.Text = string.Format("{0} · {1:F0}% Used · {2:F1} GB Free", memTag, snap.Cpu.RamUsagePct, snap.Cpu.RamAvailableGB);
            }
            if (_dashCpuSpecName != null)
            {
                _dashCpuSpecName.Text = snap.Cpu.Name;
                _dashCpuSpecDetails.Text = string.Format("Cores/Threads: {0}C / {1}T  |  Base: {2:F2} GHz  |  Live: {3:F2} GHz  |  Load: {4:F0}%",
                    snap.Cpu.CoreCount, snap.Cpu.ThreadCount, snap.Cpu.MaxClockGHz, snap.Cpu.CurrentClockGHz, snap.Cpu.UsagePct);
                _dashCpuSpecTemp.Text = string.Format("CPU Temp: {0:F1} °C  ({1})", snap.Cpu.TemperatureC, snap.Cpu.TempSource);
                _dashCpuSpecTemp.Foreground = Theme.GetTempBrush(snap.Cpu.TemperatureC);
                if (_dashCpuTempBar != null) _dashCpuTempBar.Value = Math.Max(0, Math.Min(100, snap.Cpu.TemperatureC));
            }
            if (_dashRamSpecSummary != null)
            {
                if (snap.Cpu.MemorySpecs != null)
                {
                    _dashRamSpecSummary.Text = string.Format("{0} GB {1} @ {2} MT/s ({3} · {4}/{5} Slots · {6})",
                        snap.Cpu.MemorySpecs.TotalInstalledGB, snap.Cpu.MemorySpecs.MemoryType, snap.Cpu.MemorySpecs.SpeedMTs,
                        snap.Cpu.MemorySpecs.ChannelMode, snap.Cpu.MemorySpecs.UsedSlots, snap.Cpu.MemorySpecs.TotalSlots, snap.Cpu.MemorySpecs.FormFactor);
                    if (_dashRamDimmDetails != null)
                    {
                        if (snap.Cpu.MemorySpecs.Slots != null && snap.Cpu.MemorySpecs.Slots.Count > 0)
                        {
                            MemorySlotSpec first = snap.Cpu.MemorySpecs.Slots[0];
                            string mfr = !string.IsNullOrWhiteSpace(first.Manufacturer) ? first.Manufacturer : "DIMM";
                            string part = !string.IsNullOrWhiteSpace(first.PartNumber) ? (" (" + first.PartNumber + ")") : "";
                            _dashRamDimmDetails.Text = string.Format("DIMMs: {0}x {1} GB {2}-{3} · {4}{5}",
                                snap.Cpu.MemorySpecs.Slots.Count, first.CapacityGB, snap.Cpu.MemorySpecs.MemoryType, first.SpeedMTs, mfr, part);
                        }
                        else
                        {
                            _dashRamDimmDetails.Text = "";
                        }
                    }
                    _dashRamSpecSource.Text = "Source: " + snap.Cpu.MemorySpecs.DetectionSource;
                }
                else
                {
                    _dashRamSpecSummary.Text = string.Format("{0:F0} GB System Memory", snap.Cpu.RamTotalGB);
                    if (_dashRamDimmDetails != null) _dashRamDimmDetails.Text = "";
                    _dashRamSpecSource.Text = "";
                }
                _dashRamSpecUsage.Text = string.Format("In Use: {0:F1} GB  |  Available: {1:F1} GB  |  Committed: {2:F1} / {3:F1} GB",
                    snap.Cpu.RamUsedGB, snap.Cpu.RamAvailableGB, snap.Cpu.RamCommittedGB, snap.Cpu.RamCommitLimitGB);
                if (_dashRamUsageBar != null) _dashRamUsageBar.Value = Math.Max(0, Math.Min(100, snap.Cpu.RamUsagePct));
            }
            if (_dashHwCpuVal != null)
            {
                _dashHwCpuVal.Text = string.Format("{0} ({1}C/{2}T · {3:F2} GHz · {4:F0}°C)",
                    snap.Cpu.Name, snap.Cpu.CoreCount, snap.Cpu.ThreadCount, snap.Cpu.CurrentClockGHz, snap.Cpu.TemperatureC);
            }
            if (_dashHwGpuVal != null)
            {
                double totVramGb = snap.Gpu.VramTotalMB / 1024.0;
                double usedVramGb = snap.Gpu.VramUsedMB / 1024.0;
                _dashHwGpuVal.Text = string.Format("{0} ({1:F1}/{2:F0} GB VRAM · {3}°C · {4:F0}W · Drv {5} · {6})",
                    snap.Gpu.Name, usedVramGb, totVramGb, snap.Gpu.TemperatureC, snap.Gpu.PowerWatts, snap.Gpu.DriverVersion, snap.Gpu.Source);
            }
            if (_dashHwDispVal != null && snap.CurrentDisplay != null)
            {
                _dashHwDispVal.Text = string.Format("{0} · {1}x{2} @ {3} Hz ({4}-bit)",
                    _display.PanelInfo != null ? _display.PanelInfo.SummaryLine : "Display",
                    snap.CurrentDisplay.Width, snap.CurrentDisplay.Height, snap.CurrentDisplay.RefreshRateHz, snap.CurrentDisplay.BitsPerPixel);
            }
            if (_dashHwAudioVal != null && snap.Audio != null)
            {
                _dashHwAudioVal.Text = string.Format("{0} · {1} (Vol {2}%)",
                    snap.Audio.ActiveDeviceName, _audio.Capabilities.ActiveApoName, snap.Audio.MasterVolumePct);
            }

            // Performance live fans & curve cursor
            if (_perfLiveFanText != null)
            {
                _perfLiveFanText.Text = snap.Razer.FanCount >= 3
                    ? string.Format("Live {0} Fans: Fan 1 = {1} RPM  |  Fan 2 = {2} RPM  |  Fan 3 = {3} RPM  |  EC Mode = {4}", _razer.Capabilities.CoolingType, snap.Razer.Fan1Rpm, snap.Razer.Fan2Rpm, snap.Razer.Fan3Rpm, snap.Razer.PerformanceMode)
                    : string.Format("Live {0} Fans: Fan 1 = {1} RPM  |  Fan 2 = {2} RPM  |  EC Mode = {3}", _razer.Capabilities.CoolingType, snap.Razer.Fan1Rpm, snap.Razer.Fan2Rpm, snap.Razer.PerformanceMode);
            }
            if (_fanEditor != null) _fanEditor.SetLiveTemperature(Math.Max(snap.Gpu.TemperatureC, snap.Cpu.TemperatureC));

            // GPU page live metrics & chart
            if (_gpuPowerChart != null)
            {
                _gpuPowerChart.PushSample(_gpuChartPowerIdx, snap.Gpu.PowerWatts);
                _gpuPowerChart.PushSample(_gpuChartTempIdx, snap.Gpu.TemperatureC);
                if (_activePageKey == "GPU") _gpuPowerChart.RefreshChart();
            }
            if (_gpuHeroSub != null)
            {
                _gpuHeroSub.Text = string.Format("Driver: {0}  |  Mode: {1}  |  PCIe Gen {2} x{3}  |  P-State: {4}  |  Sensor: {5}",
                    snap.Gpu.DriverVersion, snap.Gpu.ActiveGpuMode, snap.Gpu.PcieGen, snap.Gpu.PcieWidth, snap.Gpu.PState, snap.Gpu.ActiveTempSource);
                if (_gpuHeroState != null) _gpuHeroState.Text = "Graphics State: " + snap.Gpu.ThrottleReason;
            }
            if (_gpuTempTileVal != null)
            {
                _gpuTempTileVal.Text = snap.Gpu.TemperatureC + " °C";
                _gpuTempTileVal.Foreground = Theme.GetTempBrush(snap.Gpu.TemperatureC);
                _gpuTempTileSub.Text = snap.Gpu.MemTemperatureC > 0
                    ? string.Format("Load: {0}% · Mem: {1}°C ({2})", snap.Gpu.UtilizationGpuPct, snap.Gpu.MemTemperatureC, snap.Gpu.ActiveTempSource)
                    : string.Format("dGPU Load: {0}% | Mem: {1}% ({2})", snap.Gpu.UtilizationGpuPct, snap.Gpu.UtilizationMemPct, snap.Gpu.ActiveTempSource);
            }
            if (_gpuClockTileVal != null)
            {
                _gpuClockTileVal.Text = snap.Gpu.CoreClockMHz + " MHz";
                _gpuClockTileSub.Text = "GDDR Mem: " + snap.Gpu.MemClockMHz + " MHz";
            }
            if (_gpuPowerTileVal != null)
            {
                _gpuPowerTileVal.Text = string.Format("{0:F1} W", snap.Gpu.PowerWatts);
                _gpuPowerTileSub.Text = snap.Gpu.Source == "AMD ADL2 OD8"
                    ? string.Format("ASIC Power · {0} mV · Fan {1} RPM", snap.Gpu.VoltageMv, snap.Gpu.FanRpm)
                    : string.Format("Cap: {0:F0}W (Max {1:F0}W)", snap.Gpu.PowerLimitWatts, snap.Gpu.MaxPowerLimitWatts);
            }
            if (_gpuVramTileVal != null)
            {
                double usedGb = snap.Gpu.VramUsedMB / 1024.0;
                double totGb = snap.Gpu.VramTotalMB / 1024.0;
                _gpuVramTileVal.Text = string.Format("{0:F1} GB", usedGb);
                _gpuVramTileSub.Text = string.Format("of {0:F0} GB ({1} MB)", totGb, snap.Gpu.VramUsedMB);
                if (_gpuVramBar != null && snap.Gpu.VramTotalMB > 0)
                    _gpuVramBar.Value = Math.Max(0, Math.Min(100, (snap.Gpu.VramUsedMB * 100.0) / snap.Gpu.VramTotalMB));
            }

            // Display page live metrics
            if (_dispCurrentBig != null && snap.CurrentDisplay != null)
            {
                string planName = !string.IsNullOrEmpty(snap.ActivePowerPlanName) ? snap.ActivePowerPlanName : _power.GetActivePowerPlanName();
                _dispCurrentBig.Text = string.Format("{0} x {1} @ {2} Hz", snap.CurrentDisplay.Width, snap.CurrentDisplay.Height, snap.CurrentDisplay.RefreshRateHz);
                _dispCurrentDetails.Text = string.Format("{0}-bit Color · Active Brightness: {1} · Windows Plan: {2}",
                    snap.CurrentDisplay.BitsPerPixel,
                    _display.SupportsInternalBrightness ? (snap.ScreenBrightnessPct + "%") : "External OSD",
                    planName);
                foreach (KeyValuePair<int, Button> kv in _dispHzBtns)
                    Theme.StylePillButton(kv.Value, kv.Key == snap.CurrentDisplay.RefreshRateHz);
                if (_display.SupportsInternalBrightness && _dispBrightDial != null && !_dispBrightDial.IsDragging)
                {
                    _suppressDispBrightSync = true;
                    try
                    {
                        if (Math.Abs(_dispBrightDial.Value - snap.ScreenBrightnessPct) >= 1.0)
                            _dispBrightDial.SetValueSilent(Math.Max(_dispBrightDial.Minimum, Math.Min(_dispBrightDial.Maximum, snap.ScreenBrightnessPct)));
                        if (_dispBrightLabel != null) _dispBrightLabel.Text = "Internal Panel Brightness: " + snap.ScreenBrightnessPct + "%";
                    }
                    finally { _suppressDispBrightSync = false; }
                }
            }

            // Battery page live tiles & bars
            if (_battChargeTileVal != null)
            {
                _battChargeTileVal.Text = snap.Battery.Present ? (snap.Battery.ChargePct + "%") : "AC Direct";
                _battChargeTileSub.Text = string.Format("{0} · {1:F1} Wh left", snap.Battery.ChargeStatusText, snap.Battery.RemainingCapacityWh);
                _battEtaTileVal.Text = snap.Battery.EstimatedLifeDisplay;
                _battEtaTileSub.Text = snap.Battery.Present ? snap.Battery.EstimatedLifeDetail : "No battery installed";
                _battHealthTileVal.Text = string.Format("{0:F1}%", snap.Battery.HealthPct);
                _battHealthTileSub.Text = string.Format("{0:F1} Wh / {1:F1} Wh Design", snap.Battery.FullChargedCapacityWh, snap.Battery.DesignCapacityWh);
                _battFlowTileVal.Text = string.Format("{0:F1} W", Math.Abs(snap.Battery.RateWatts));
                _battFlowTileSub.Text = string.Format("Pack Voltage: {0:F2} V", snap.Battery.VoltageV);
                if (_battChargeBar != null) _battChargeBar.Value = Math.Max(0, Math.Min(100, snap.Battery.ChargePct));
                if (_battHealthBar != null) _battHealthBar.Value = Math.Max(0, Math.Min(100, snap.Battery.HealthPct));
            }
            if (_calGuidanceText != null)
            {
                _calGuidanceText.Text = _battCal.GetGuidanceText(snap.Battery);
                if (_calProgressBar != null) _calProgressBar.Value = _battCal.GetOverallProgressPct(snap.Battery);
                if (_calTimerText != null)
                {
                    TimeSpan el = _battCal.Elapsed;
                    _calTimerText.Text = string.Format("Elapsed: {0:00}:{1:00}:{2:00}", (int)el.TotalHours, el.Minutes, el.Seconds);
                }
                if (_calStageBadgeText != null)
                {
                    _calStageBadgeText.Text = "STATUS: " + _battCal.Stage.ToString().ToUpperInvariant();
                    _calStageBadgeText.Foreground = _battCal.IsRunning ? Theme.Accent : Theme.TextMain;
                }
                if (_calStepPills != null && _calStepPills.Length == 4)
                {
                    int activeIdx = -1;
                    if (_battCal.Stage == BatteryCalibrationStage.ChargingTo100) activeIdx = 0;
                    else if (_battCal.Stage == BatteryCalibrationStage.DischargingToLow) activeIdx = 1;
                    else if (_battCal.Stage == BatteryCalibrationStage.RechargingTo100) activeIdx = 2;
                    else if (_battCal.Stage == BatteryCalibrationStage.Completed) activeIdx = 3;
                    for (int i = 0; i < 4; i++)
                    {
                        bool isCur = i == activeIdx;
                        bool isPast = activeIdx > i;
                        _calStepPills[i].Background = isCur ? Theme.Accent : (isPast ? Theme.AccentSoft : Theme.BgInput);
                        _calStepPills[i].BorderBrush = (isCur || isPast) ? Theme.Accent : Theme.BorderBrush;
                        TextBlock tb = _calStepPills[i].Child as TextBlock;
                        if (tb != null) tb.Foreground = isCur ? Theme.AccentText : (isPast ? Theme.Accent : Theme.TextSub);
                    }
                }
                if (_calToggleBtn != null)
                {
                    _calToggleBtn.Content = _battCal.IsRunning ? "Stop Battery Calibration" : "Auto-Calibrate Battery: OFF (Click to Start)";
                    Theme.StyleAlertPillButton(_calToggleBtn, _battCal.IsRunning);
                }
            }

            // Audio page live telemetry
            if (_audioVolLabel != null && _audioVuBar != null && snap.Audio != null)
            {
                _audioVolLabel.Text = "Master: " + snap.Audio.MasterVolumePct + "%" + (snap.Audio.IsMuted ? " (MUTED)" : "");
                if (_audioVolDial != null && !_audioVolDial.IsDragging)
                {
                    _suppressAudioUiEvents = true;
                    try { _audioVolDial.SetValueSilent(snap.Audio.MasterVolumePct); } finally { _suppressAudioUiEvents = false; }
                }
                if (_audioMuteBtn != null)
                {
                    _audioMuteBtn.Content = snap.Audio.IsMuted ? "Muted" : "Mute";
                    Theme.StyleAlertPillButton(_audioMuteBtn, snap.Audio.IsMuted);
                }
                _audioVuBar.Value = Math.Min(100, snap.Audio.PeakLevel * 100.0);
                if (_audioApoText != null) _audioApoText.Text = "APO Status: " + snap.Audio.HardwareApoSyncStatus;
                if (_audioCurveReadoutLabel != null) _audioCurveReadoutLabel.Text = _audio.GetLiveAcousticTelemetryLine();
            }

            // Tools RAM live tiles & bar
            if (_toolRamHeroVal != null)
            {
                _toolRamHeroVal.Text = string.Format("{0:F1} / {1:F0} GB", snap.Cpu.RamUsedGB, snap.Cpu.RamTotalGB);
                _toolRamHeroSub.Text = string.Format("{0:F0}% Used · Committed {1:F1}/{2:F1} GB", snap.Cpu.RamUsagePct, snap.Cpu.RamCommittedGB, snap.Cpu.RamCommitLimitGB);
                _toolRamAvailVal.Text = string.Format("{0:F1} GB", snap.Cpu.RamAvailableGB);
                _toolRamAvailSub.Text = "Ready for apps & games";
                if (_toolRamUsageBar != null) _toolRamUsageBar.Value = Math.Max(0, Math.Min(100, snap.Cpu.RamUsagePct));
            }
        }
    }
}
