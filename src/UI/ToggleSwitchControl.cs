using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace BladeControl.UI
{
    /// <summary>
    /// Tactile hardware-style sliding toggle switch card with glowing ON/OFF pill track,
    /// live state badge, click + Space/Enter keyboard support, and silent programmatic sync.
    /// </summary>
    public class ToggleSwitchControl : Border
    {
        private readonly string _title;
        private readonly string _subtitle;
        private readonly string _onLabel;
        private readonly string _offLabel;
        private readonly bool _isAlertStyle;

        private readonly TextBlock _titleText;
        private readonly TextBlock _subText;
        private readonly TextBlock _stateText;
        private readonly Border _track;
        private readonly Border _thumb;

        private bool _isChecked;
        private bool _suppressEvent;
        private static readonly Brush AlertSoftBrush = CreateAlertSoftBrush();
        private static readonly DropShadowEffect ThumbShadow = CreateThumbShadow();

        private static DropShadowEffect CreateThumbShadow()
        {
            DropShadowEffect e = new DropShadowEffect { Color = Colors.Black, BlurRadius = 4, ShadowDepth = 1, Direction = 270, Opacity = 0.35 };
            e.Freeze();
            return e;
        }

        private static Brush CreateAlertSoftBrush()
        {
            SolidColorBrush b = new SolidColorBrush(Color.FromArgb(40, 255, 82, 82));
            b.Freeze();
            return b;
        }

        public event Action<bool> Toggled;

        public string Title { get { return _title; } }
        public string Subtitle { get { return _subtitle; } }
        public string OnLabel { get { return _onLabel; } }
        public string OffLabel { get { return _offLabel; } }

        public bool IsChecked
        {
            get { return _isChecked; }
            set
            {
                if (_isChecked == value) return;
                _isChecked = value;
                UpdateVisualState();
                if (!_suppressEvent && Toggled != null)
                    Toggled(_isChecked);
            }
        }

        public ToggleSwitchControl(string title, string subtitle, bool initialChecked,
            string onLabel, string offLabel, bool isAlertStyle)
        {
            _title = title ?? "";
            _subtitle = subtitle ?? "";
            _onLabel = string.IsNullOrEmpty(onLabel) ? "ON" : onLabel;
            _offLabel = string.IsNullOrEmpty(offLabel) ? "OFF" : offLabel;
            _isAlertStyle = isAlertStyle;
            _isChecked = initialChecked;

            Width = 176;
            MinHeight = 58;
            Margin = new Thickness(0, 0, 8, 8);
            Padding = new Thickness(11, 8, 11, 8);
            CornerRadius = new CornerRadius(8);
            BorderThickness = new Thickness(1);
            Cursor = Cursors.Hand;
            Focusable = true;

            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            DockPanel topRow = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            _stateText = new TextBlock
            {
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(_stateText, Dock.Right);
            topRow.Children.Add(_stateText);

            _titleText = new TextBlock
            {
                Text = _title,
                Foreground = Theme.TextMain,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            topRow.Children.Add(_titleText);

            DockPanel botRow = new DockPanel();
            _thumb = new Border
            {
                Width = 14,
                Height = 14,
                CornerRadius = new CornerRadius(7),
                Background = Brushes.White,
                Effect = ThumbShadow,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(2, 0, 2, 0)
            };
            _track = new Border
            {
                Width = 38,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = _thumb
            };
            DockPanel.SetDock(_track, Dock.Right);
            botRow.Children.Add(_track);

            _subText = new TextBlock
            {
                Text = _subtitle,
                Foreground = Theme.TextSub,
                FontSize = 9.8,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            botRow.Children.Add(_subText);

            Grid.SetRow(topRow, 0);
            Grid.SetRow(botRow, 1);
            root.Children.Add(topRow);
            root.Children.Add(botRow);
            Child = root;

            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                IsChecked = !_isChecked;
                e.Handled = true;
            };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Space || e.Key == Key.Enter)
                {
                    IsChecked = !_isChecked;
                    e.Handled = true;
                }
            };
            MouseEnter += delegate { BorderBrush = ActiveAccentBrush(); };
            MouseLeave += delegate { UpdateVisualState(); };

            UpdateVisualState();
        }

        public void SetCheckedSilent(bool value)
        {
            if (_isChecked == value) return;
            _suppressEvent = true;
            try
            {
                _isChecked = value;
                UpdateVisualState();
            }
            finally { _suppressEvent = false; }
        }

        public void SetSubtitle(string subtitle)
        {
            _subText.Text = subtitle ?? "";
        }

        private Brush ActiveAccentBrush()
        {
            return _isAlertStyle ? Theme.DangerBrush : Theme.Accent;
        }

        private void UpdateVisualState()
        {
            Brush accent = ActiveAccentBrush();
            if (_isChecked)
            {
                Background = _isAlertStyle ? AlertSoftBrush : Theme.AccentSoft;
                BorderBrush = accent;
                _stateText.Text = _onLabel;
                _stateText.Foreground = accent;
                _track.Background = accent;
                _track.BorderBrush = accent;
                _thumb.HorizontalAlignment = HorizontalAlignment.Right;
                _thumb.Background = _isAlertStyle ? Brushes.White : Theme.AccentText;
            }
            else
            {
                Background = Theme.BgSubCard;
                BorderBrush = Theme.BorderBrush;
                _stateText.Text = _offLabel;
                _stateText.Foreground = Theme.TextSub;
                _track.Background = Theme.BgInput;
                _track.BorderBrush = Theme.BorderBrush;
                _thumb.HorizontalAlignment = HorizontalAlignment.Left;
                _thumb.Background = Theme.TextSub;
            }
        }
    }
}
