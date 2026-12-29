using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using BladeControl.Models;

namespace BladeControl.UI
{
    public static class Theme
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MARGINS
        {
            public int cxLeftWidth;
            public int cxRightWidth;
            public int cyTopHeight;
            public int cyBottomHeight;
        }

        public static readonly FontFamily MainFont = new FontFamily("Segoe UI");
        public static readonly FontFamily MonoFont = new FontFamily("Consolas");

        public static bool IsLightMode { get; private set; }
        public static bool IsGlassEnabled { get; private set; }
        public static AppColorTheme ActiveColorTheme { get; private set; }

        public static Brush BgWindow { get; private set; }
        public static Brush BgSidebar { get; private set; }
        public static Brush BgCard { get; private set; }
        public static Brush BgSubCard { get; private set; }
        public static Brush BgInput { get; private set; }
        public static Brush BorderBrush { get; private set; }
        public static Brush BorderSubtle { get; private set; }
        public static Brush Accent { get; private set; }
        public static Brush AccentSoft { get; private set; }
        public static Brush AccentText { get; private set; }
        public static Brush TextMain { get; private set; }
        public static Brush TextSub { get; private set; }
        public static Brush WarnBrush { get; private set; }
        public static Brush DangerBrush { get; private set; }
        public static Brush InfoBrush { get; private set; }
        public static Brush PurpleBrush { get; private set; }
        public static Brush TextMuted { get; private set; }
        public static ControlTemplate SharedButtonTemplate { get; private set; }
        public static ControlTemplate SharedRoundSwatchTemplate { get; private set; }
        public static ControlTemplate SharedSliderTemplate { get; private set; }
        public static ControlTemplate SharedVerticalSliderTemplate { get; private set; }
        public static ControlTemplate SharedProgressBarTemplate { get; private set; }
        public static ControlTemplate SharedComboBoxTemplate { get; private set; }

        static Theme()
        {
            SharedButtonTemplate = BuildSharedButtonTemplate(6);
            SharedRoundSwatchTemplate = BuildSharedButtonTemplate(11);
            WarnBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 179, 0)));
            DangerBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 77, 90)));
            InfoBrush = Freeze(new SolidColorBrush(Color.FromRgb(0, 229, 255)));
            PurpleBrush = Freeze(new SolidColorBrush(Color.FromRgb(179, 136, 255)));
            ApplyTheme(false, true, AppColorTheme.RazerGreen);
        }

        public static void ApplyTheme(bool lightMode, bool glassEnabled)
        {
            ApplyTheme(lightMode, glassEnabled, ActiveColorTheme);
        }

        public static void ApplyTheme(bool lightMode, bool glassEnabled, AppColorTheme colorTheme)
        {
            IsLightMode = lightMode;
            IsGlassEnabled = glassEnabled;
            ActiveColorTheme = colorTheme;

            Color accent = GetColorThemeSwatch(colorTheme, lightMode);
            Accent = Freeze(new SolidColorBrush(accent));
            AccentSoft = Freeze(new SolidColorBrush(Color.FromArgb(42, accent.R, accent.G, accent.B)));
            AccentText = Freeze(new SolidColorBrush(lightMode ? Colors.White : Color.FromRgb(9, 13, 11)));

            if (lightMode)
            {
                BgWindow = Freeze(new SolidColorBrush(glassEnabled ? Color.FromArgb(218, 240, 244, 248) : Color.FromRgb(240, 244, 248)));
                BgSidebar = Freeze(new SolidColorBrush(glassEnabled ? Color.FromArgb(204, 226, 233, 240) : Color.FromRgb(230, 236, 242)));
                BgCard = Freeze(new SolidColorBrush(glassEnabled ? Color.FromArgb(228, 255, 255, 255) : Color.FromRgb(255, 255, 255)));
                BgSubCard = Freeze(new SolidColorBrush(glassEnabled ? Color.FromArgb(214, 242, 246, 250) : Color.FromRgb(244, 247, 250)));
                BgInput = Freeze(new SolidColorBrush(glassEnabled ? Color.FromArgb(224, 246, 249, 252) : Color.FromRgb(248, 250, 252)));
                BorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(190, 186, 200, 212)));
                BorderSubtle = Freeze(new SolidColorBrush(Color.FromArgb(130, 206, 218, 228)));
                TextMain = Freeze(new SolidColorBrush(Color.FromRgb(16, 22, 26)));
                TextSub = Freeze(new SolidColorBrush(Color.FromRgb(78, 94, 106)));
                TextMuted = Freeze(new SolidColorBrush(Color.FromRgb(118, 134, 146)));
            }
            else
            {
                BgWindow = Freeze(new SolidColorBrush(glassEnabled ? Color.FromArgb(222, 9, 12, 15) : Color.FromRgb(10, 12, 15)));
                BgSidebar = Freeze(new SolidColorBrush(glassEnabled ? Color.FromArgb(208, 12, 16, 20) : Color.FromRgb(13, 16, 20)));
                BgCard = Freeze(new SolidColorBrush(glassEnabled ? Color.FromArgb(214, 18, 24, 29) : Color.FromRgb(18, 23, 27)));
                BgSubCard = Freeze(new SolidColorBrush(glassEnabled ? Color.FromArgb(200, 14, 19, 23) : Color.FromRgb(14, 18, 22)));
                BgInput = Freeze(new SolidColorBrush(glassEnabled ? Color.FromArgb(212, 12, 16, 20) : Color.FromRgb(12, 16, 19)));
                BorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(152, 66, 84, 94)));
                BorderSubtle = Freeze(new SolidColorBrush(Color.FromArgb(95, 66, 84, 94)));
                TextMain = Freeze(new SolidColorBrush(Color.FromRgb(238, 244, 247)));
                TextSub = Freeze(new SolidColorBrush(Color.FromRgb(148, 165, 173)));
                TextMuted = Freeze(new SolidColorBrush(Color.FromRgb(94, 110, 118)));
            }

            SharedButtonTemplate = BuildSharedButtonTemplate(6);
            SharedRoundSwatchTemplate = BuildSharedButtonTemplate(11);
            SharedSliderTemplate = BuildHorizontalSliderTemplate();
            SharedVerticalSliderTemplate = BuildVerticalSliderTemplate();
            SharedProgressBarTemplate = BuildRoundedProgressBarTemplate();
            SharedComboBoxTemplate = BuildDarkComboBoxTemplate();
        }

        public static Color GetColorThemeSwatch(AppColorTheme theme, bool lightMode)
        {
            switch (theme)
            {
                case AppColorTheme.CyberCyan: return lightMode ? Color.FromRgb(0, 145, 190) : Color.FromRgb(0, 224, 255);
                case AppColorTheme.Ultraviolet: return lightMode ? Color.FromRgb(126, 70, 225) : Color.FromRgb(176, 114, 255);
                case AppColorTheme.CrimsonRed: return lightMode ? Color.FromRgb(205, 38, 60) : Color.FromRgb(255, 68, 92);
                case AppColorTheme.SunsetGold: return lightMode ? Color.FromRgb(205, 132, 0) : Color.FromRgb(255, 186, 52);
                case AppColorTheme.ArcticBlue: return lightMode ? Color.FromRgb(30, 115, 220) : Color.FromRgb(74, 168, 255);
                case AppColorTheme.NeonMagenta: return lightMode ? Color.FromRgb(200, 24, 120) : Color.FromRgb(255, 64, 174);
                case AppColorTheme.StealthSilver: return lightMode ? Color.FromRgb(70, 86, 100) : Color.FromRgb(210, 222, 232);
                default: return lightMode ? Color.FromRgb(24, 154, 22) : Color.FromRgb(68, 214, 44);
            }
        }

        public static string FormatColorThemeName(AppColorTheme theme)
        {
            switch (theme)
            {
                case AppColorTheme.CyberCyan: return "Cyber Cyan";
                case AppColorTheme.Ultraviolet: return "Ultraviolet";
                case AppColorTheme.CrimsonRed: return "Crimson Red";
                case AppColorTheme.SunsetGold: return "Sunset Gold";
                case AppColorTheme.ArcticBlue: return "Arctic Blue";
                case AppColorTheme.NeonMagenta: return "Neon Magenta";
                case AppColorTheme.StealthSilver: return "Stealth Silver";
                default: return "Razer Green";
            }
        }

        public static void ApplyWindowBackdrop(Window win)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(win).Handle;
                if (hwnd == IntPtr.Zero) return;
                int darkMode = IsLightMode ? 0 : 1;
                DwmSetWindowAttribute(hwnd, 20, ref darkMode, sizeof(int));
                int backdrop = IsGlassEnabled ? 3 : 1; // DWMSBT_TRANSIENTWINDOW (Acrylic Glass) vs None
                DwmSetWindowAttribute(hwnd, 38, ref backdrop, sizeof(int));
                MARGINS m = IsGlassEnabled
                    ? new MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 }
                    : new MARGINS { cxLeftWidth = 0, cxRightWidth = 0, cyTopHeight = 0, cyBottomHeight = 0 };
                DwmExtendFrameIntoClientArea(hwnd, ref m);
            }
            catch { }
        }

        public static Brush GetTempBrush(double tempC)
        {
            if (tempC >= 85.0) return DangerBrush;
            if (tempC >= 72.0) return WarnBrush;
            return Accent;
        }

        public static void StylePillButton(Button btn, bool active)
        {
            if (btn == null) return;
            btn.Background = active ? Accent : BgInput;
            btn.Foreground = active ? AccentText : TextMain;
            btn.BorderBrush = active ? Accent : BorderBrush;
            btn.FontWeight = active ? FontWeights.Bold : FontWeights.SemiBold;
        }

        public static void StyleSolidPillButton(Button btn, bool active)
        {
            StylePillButton(btn, active);
        }

        public static void StyleAlertPillButton(Button btn, bool alertActive)
        {
            if (btn == null) return;
            btn.Background = alertActive ? DangerBrush : BgSubCard;
            btn.Foreground = alertActive ? Brushes.White : TextMain;
            btn.BorderBrush = alertActive ? DangerBrush : BorderBrush;
        }

        public static Button CreateActionButton(string text, bool primary, RoutedEventHandler onClick)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.FontFamily = MainFont;
            btn.FontSize = 12;
            btn.FontWeight = primary ? FontWeights.Bold : FontWeights.SemiBold;
            btn.MinHeight = 31;
            btn.Padding = new Thickness(13, 6, 13, 6);
            btn.Margin = new Thickness(0, 0, 8, 6);
            btn.VerticalAlignment = VerticalAlignment.Center;
            btn.VerticalContentAlignment = VerticalAlignment.Center;
            btn.HorizontalContentAlignment = HorizontalAlignment.Center;
            btn.Cursor = Cursors.Hand;
            btn.Foreground = primary ? AccentText : TextMain;
            btn.Background = primary ? Accent : BgInput;
            btn.BorderBrush = primary ? Accent : BorderBrush;
            btn.BorderThickness = new Thickness(1);
            btn.Template = SharedButtonTemplate;
            if (onClick != null) btn.Click += onClick;
            return btn;
        }

        public static StackPanel CreateSectionHeader(string title, string subtitle)
        {
            StackPanel sp = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
            StackPanel titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(new Border
            {
                Width = 4,
                Height = 22,
                CornerRadius = new CornerRadius(2),
                Background = Accent,
                Margin = new Thickness(0, 1, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            titleRow.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = TextMain,
                FontSize = 21,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            });
            sp.Children.Add(titleRow);
            if (!string.IsNullOrEmpty(subtitle))
            {
                TextBlock sub = CreateSubHeader(subtitle);
                sub.Margin = new Thickness(14, 4, 0, 0);
                sp.Children.Add(sub);
            }
            return sp;
        }

        public static TextBlock CreateSubHeader(string subtitle)
        {
            return new TextBlock
            {
                Text = subtitle,
                Foreground = TextSub,
                FontSize = 12,
                LineHeight = 18,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            };
        }

        public static Border CreateMetricTile(string label, out TextBlock valueText, out TextBlock subText, Brush accentBrush)
        {
            Brush dotBrush = accentBrush ?? Accent;
            StackPanel outer = new StackPanel();
            outer.Children.Add(new Border
            {
                Height = 2,
                CornerRadius = new CornerRadius(1),
                Background = dotBrush,
                Opacity = 0.72,
                Margin = new Thickness(0, 0, 0, 8)
            });
            StackPanel hdr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
            hdr.Children.Add(new Border
            {
                Width = 7,
                Height = 7,
                CornerRadius = new CornerRadius(3.5),
                Background = dotBrush,
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            hdr.Children.Add(new TextBlock
            {
                Text = label.ToUpperInvariant(),
                Foreground = TextSub,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            outer.Children.Add(hdr);

            valueText = new TextBlock
            {
                Text = "--",
                Foreground = TextMain,
                FontSize = 21,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 2, 0, 4)
            };
            subText = new TextBlock
            {
                Text = "",
                Foreground = TextSub,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap
            };
            outer.Children.Add(valueText);
            outer.Children.Add(subText);

            return new Border
            {
                Background = BgCard,
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                MinHeight = 104,
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 0, 10, 10),
                Effect = CreateSoftShadow(),
                Child = outer
            };
        }

        public static Border CreateCard(string title, string subtitle, UIElement content)
        {
            StackPanel sp = new StackPanel();
            if (!string.IsNullOrEmpty(title))
            {
                sp.Children.Add(new TextBlock
                {
                    Text = title,
                    Foreground = TextMain,
                    FontSize = 14.5,
                    FontWeight = FontWeights.SemiBold
                });
            }
            if (!string.IsNullOrEmpty(subtitle))
            {
                sp.Children.Add(new TextBlock
                {
                    Text = subtitle,
                    Foreground = TextSub,
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 0, 12)
                });
            }
            else if (!string.IsNullOrEmpty(title))
            {
                sp.Children.Add(new Border { Height = 8 });
            }
            if (content != null) sp.Children.Add(content);

            return new Border
            {
                Background = BgCard,
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(16, 14, 16, 15),
                Margin = new Thickness(0, 0, 0, 13),
                Effect = CreateSoftShadow(),
                Child = sp
            };
        }

        public static ProgressBar CreateBar(Brush fillBrush, double max)
        {
            return new ProgressBar
            {
                Minimum = 0,
                Maximum = max,
                Value = 0,
                Height = 8,
                Background = BgInput,
                BorderBrush = BorderBrush,
                Foreground = fillBrush ?? Accent,
                Template = SharedProgressBarTemplate
            };
        }

        public static ComboBox CreateDarkComboBox()
        {
            ComboBox cb = new ComboBox
            {
                MinWidth = 180,
                MinHeight = 31,
                Padding = new Thickness(10, 5, 10, 5),
                VerticalAlignment = VerticalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                FontSize = 12,
                FontFamily = MainFont,
                Background = BgInput,
                Foreground = TextMain,
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 8, 6),
                Cursor = Cursors.Hand,
                Template = SharedComboBoxTemplate
            };

            Style itemStyle = new Style(typeof(ComboBoxItem));
            itemStyle.Setters.Add(new Setter(Control.BackgroundProperty, BgCard));
            itemStyle.Setters.Add(new Setter(Control.ForegroundProperty, TextMain));
            itemStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 7, 10, 7)));
            Trigger hi = new Trigger { Property = ComboBoxItem.IsHighlightedProperty, Value = true };
            hi.Setters.Add(new Setter(Control.BackgroundProperty, Accent));
            hi.Setters.Add(new Setter(Control.ForegroundProperty, AccentText));
            itemStyle.Triggers.Add(hi);
            cb.ItemContainerStyle = itemStyle;
            return cb;
        }

        public static Slider CreateVerticalEqSlider(double min, double max, double val)
        {
            return new Slider
            {
                Orientation = Orientation.Vertical,
                Minimum = min,
                Maximum = max,
                Value = Math.Max(min, Math.Min(max, val)),
                Height = 116,
                TickFrequency = 0.5,
                IsSnapToTickEnabled = true,
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Center,
                Template = SharedVerticalSliderTemplate
            };
        }

        public static Slider CreateStyledSlider(double min, double max, double val, double tick)
        {
            return new Slider
            {
                Minimum = min,
                Maximum = max,
                Value = Math.Max(min, Math.Min(max, val)),
                TickFrequency = tick,
                IsSnapToTickEnabled = tick > 0,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Height = 22,
                Template = SharedSliderTemplate
            };
        }

        public static CheckBox CreateDarkCheckBox(string label, bool isChecked)
        {
            return new CheckBox
            {
                Content = label,
                IsChecked = isChecked,
                Foreground = TextMain,
                FontSize = 12.5,
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 5, 0, 5)
            };
        }

        public static Effect CreateSoftShadow()
        {
            DropShadowEffect eff = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 16,
                ShadowDepth = 4,
                Opacity = IsLightMode ? 0.14 : 0.45
            };
            eff.Freeze();
            return eff;
        }

        private static SolidColorBrush Freeze(SolidColorBrush b)
        {
            b.Freeze();
            return b;
        }

        private static ControlTemplate BuildSharedButtonTemplate(double radius)
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "BtnBorder";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            border.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
            border.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = RelativeSource.TemplatedParent });
            border.SetBinding(Border.BorderThicknessProperty, new Binding("BorderThickness") { RelativeSource = RelativeSource.TemplatedParent });
            border.SetBinding(Border.PaddingProperty, new Binding("Padding") { RelativeSource = RelativeSource.TemplatedParent });

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetBinding(FrameworkElement.HorizontalAlignmentProperty, new Binding("HorizontalContentAlignment") { RelativeSource = RelativeSource.TemplatedParent });
            cp.SetBinding(FrameworkElement.VerticalAlignmentProperty, new Binding("VerticalContentAlignment") { RelativeSource = RelativeSource.TemplatedParent });
            border.AppendChild(cp);
            tpl.VisualTree = border;

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.93));
            if (Accent != null)
                hover.Setters.Add(new Setter(Border.BorderBrushProperty, Accent, "BtnBorder"));
            tpl.Triggers.Add(hover);

            Trigger pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.76));
            tpl.Triggers.Add(pressed);

            Trigger dis = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            dis.Setters.Add(new Setter(UIElement.OpacityProperty, 0.42));
            tpl.Triggers.Add(dis);
            return tpl;
        }

        private static ControlTemplate BuildRoundedProgressBarTemplate()
        {
            ControlTemplate tpl = new ControlTemplate(typeof(ProgressBar));
            FrameworkElementFactory track = new FrameworkElementFactory(typeof(Border));
            track.Name = "PART_Track";
            track.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            track.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
            track.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = RelativeSource.TemplatedParent });
            track.SetValue(Border.BorderThicknessProperty, new Thickness(1));

            FrameworkElementFactory ind = new FrameworkElementFactory(typeof(Border));
            ind.Name = "PART_Indicator";
            ind.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            ind.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            ind.SetBinding(Border.BackgroundProperty, new Binding("Foreground") { RelativeSource = RelativeSource.TemplatedParent });

            track.AppendChild(ind);
            tpl.VisualTree = track;
            return tpl;
        }

        private static string ColorToHex(Brush b, string fallback)
        {
            SolidColorBrush sb = b as SolidColorBrush;
            if (sb == null) return fallback;
            Color c = sb.Color;
            return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        private static ControlTemplate BuildHorizontalSliderTemplate()
        {
            string acc = ColorToHex(Accent, "#44D62C");
            string bg = ColorToHex(BgInput, "#090E0C");
            string brd = ColorToHex(BorderBrush, "#24312B");
            string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Slider'>" +
                "<Grid VerticalAlignment='Center'>" +
                "<Border Height='5' CornerRadius='2.5' Background='" + bg + "' BorderBrush='" + brd + "' BorderThickness='1' VerticalAlignment='Center'/>" +
                "<Track Name='PART_Track'>" +
                "<Track.DecreaseRepeatButton>" +
                "<RepeatButton Command='Slider.DecreaseLarge'>" +
                "<RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>" +
                "<Border Height='5' CornerRadius='2.5' Background='" + acc + "' VerticalAlignment='Center'/>" +
                "</ControlTemplate></RepeatButton.Template>" +
                "</RepeatButton>" +
                "</Track.DecreaseRepeatButton>" +
                "<Track.IncreaseRepeatButton>" +
                "<RepeatButton Command='Slider.IncreaseLarge'>" +
                "<RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>" +
                "<Border Height='16' Background='Transparent'/>" +
                "</ControlTemplate></RepeatButton.Template>" +
                "</RepeatButton>" +
                "</Track.IncreaseRepeatButton>" +
                "<Track.Thumb>" +
                "<Thumb Width='16' Height='16'>" +
                "<Thumb.Template><ControlTemplate TargetType='Thumb'>" +
                "<Border Width='16' Height='16' CornerRadius='8' Background='" + acc + "' BorderBrush='#FFFFFF' BorderThickness='2'/>" +
                "</ControlTemplate></Thumb.Template>" +
                "</Thumb>" +
                "</Track.Thumb>" +
                "</Track>" +
                "</Grid>" +
                "</ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        private static ControlTemplate BuildVerticalSliderTemplate()
        {
            string acc = ColorToHex(Accent, "#44D62C");
            string bg = ColorToHex(BgInput, "#0C1012");
            string brd = ColorToHex(BorderBrush, "#3E4E56");
            string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Slider'>" +
                "<Grid HorizontalAlignment='Center' Width='24'>" +
                "<Border Width='5' CornerRadius='2.5' Background='" + bg + "' BorderBrush='" + brd + "' BorderThickness='1' HorizontalAlignment='Center'/>" +
                "<Track Name='PART_Track'>" +
                "<Track.DecreaseRepeatButton>" +
                "<RepeatButton Command='Slider.DecreaseLarge'>" +
                "<RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>" +
                "<Border Width='5' CornerRadius='2.5' Background='" + acc + "' HorizontalAlignment='Center'/>" +
                "</ControlTemplate></RepeatButton.Template>" +
                "</RepeatButton>" +
                "</Track.DecreaseRepeatButton>" +
                "<Track.IncreaseRepeatButton>" +
                "<RepeatButton Command='Slider.IncreaseLarge'>" +
                "<RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>" +
                "<Border Width='16' Background='Transparent'/>" +
                "</ControlTemplate></RepeatButton.Template>" +
                "</RepeatButton>" +
                "</Track.IncreaseRepeatButton>" +
                "<Track.Thumb>" +
                "<Thumb Width='15' Height='15'>" +
                "<Thumb.Template><ControlTemplate TargetType='Thumb'>" +
                "<Border Width='15' Height='15' CornerRadius='7.5' Background='" + acc + "' BorderBrush='#FFFFFF' BorderThickness='2'/>" +
                "</ControlTemplate></Thumb.Template>" +
                "</Thumb>" +
                "</Track.Thumb>" +
                "</Track>" +
                "</Grid>" +
                "</ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        private static ControlTemplate BuildDarkComboBoxTemplate()
        {
            string bg = ColorToHex(BgInput, "#0C1012");
            string card = ColorToHex(BgCard, "#12171A");
            string brd = ColorToHex(BorderBrush, "#3E4E56");
            string acc = ColorToHex(Accent, "#44D62C");
            string fg = ColorToHex(TextMain, "#ECF2F4");
            string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ComboBox'>" +
                "<Grid>" +
                "<ToggleButton Name='ToggleButton' Focusable='False' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}' ClickMode='Press'>" +
                "<ToggleButton.Template>" +
                "<ControlTemplate TargetType='ToggleButton'>" +
                "<Border Name='CbBorder' Background='" + bg + "' BorderBrush='" + brd + "' BorderThickness='1' CornerRadius='6'>" +
                "<Grid>" +
                "<Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='26'/></Grid.ColumnDefinitions>" +
                "<Path Grid.Column='1' HorizontalAlignment='Center' VerticalAlignment='Center' Fill='" + fg + "' Data='M 0 0 L 4.5 5 L 9 0 Z'/>" +
                "</Grid>" +
                "</Border>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='CbBorder' Property='BorderBrush' Value='" + acc + "'/></Trigger>" +
                "<Trigger Property='IsChecked' Value='True'><Setter TargetName='CbBorder' Property='BorderBrush' Value='" + acc + "'/></Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</ToggleButton.Template>" +
                "</ToggleButton>" +
                "<ContentPresenter Name='ContentSite' IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' Margin='10,4,28,4' VerticalAlignment='Center' HorizontalAlignment='Left'/>" +
                "<Popup Name='Popup' Placement='Bottom' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='True' Focusable='False' PopupAnimation='Fade'>" +
                "<Border Name='DropDownBorder' MinWidth='{TemplateBinding ActualWidth}' MaxHeight='{TemplateBinding MaxDropDownHeight}' Margin='0,3,0,0' Background='" + card + "' BorderBrush='" + acc + "' BorderThickness='1' CornerRadius='6'>" +
                "<ScrollViewer VerticalScrollBarVisibility='Auto' SnapsToDevicePixels='True'>" +
                "<StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Contained'/>" +
                "</ScrollViewer>" +
                "</Border>" +
                "</Popup>" +
                "</Grid>" +
                "</ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
        [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);
    }
}
