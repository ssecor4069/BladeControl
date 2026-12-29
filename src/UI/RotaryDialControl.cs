using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace BladeControl.UI
{
    /// <summary>
    /// Precision studio-style rotary audio dial with 270-degree calibrated tick ring,
    /// glowing unipolar or center-detent bipolar arc, pointer indicator, numeric readout,
    /// drag + scroll-wheel tuning, and double-click / right-click reset to default.
    /// </summary>
    public class RotaryDialControl : FrameworkElement
    {
        public event Action<double> ValueChanged;
        public event Action<double> ValueCommitted;

        private double _min;
        private double _max;
        private double _value;
        private double _defaultValue;
        private double _step;
        private bool _isBipolar;
        private string _title;
        private string _subtitle;
        private string _minLabel;
        private string _maxLabel;
        private Func<double, string> _formatter;

        private bool _dragging;
        private Point _dragStartPos;
        private double _dragStartVal;
        private bool _hovered;

        private static readonly Typeface MonoBoldTf = new Typeface(Theme.MonoFont, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        private static readonly Typeface SmallTf = new Typeface(Theme.MainFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private static readonly Typeface TitleTf = new Typeface(Theme.MainFont, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private static readonly RadialGradientBrush KnobFillLight = CreateKnobBrush(Color.FromRgb(252, 254, 253), Color.FromRgb(218, 228, 223));
        private static readonly RadialGradientBrush KnobFillDark = CreateKnobBrush(Color.FromRgb(36, 46, 42), Color.FromRgb(14, 19, 17));

        private static RadialGradientBrush CreateKnobBrush(Color c0, Color c1)
        {
            RadialGradientBrush b = new RadialGradientBrush(c0, c1);
            b.GradientOrigin = new Point(0.35, 0.30);
            b.Freeze();
            return b;
        }

        public double Value
        {
            get { return _value; }
            set { SetValueInternal(value, true); }
        }

        public double Minimum { get { return _min; } }
        public double Maximum { get { return _max; } }
        public double DefaultValue { get { return _defaultValue; } }
        public string Title { get { return _title; } }
        public bool IsDragging { get { return _dragging; } }

        public RotaryDialControl(
            string title,
            string subtitle,
            double min,
            double max,
            double initialValue,
            double defaultValue,
            double step,
            bool isBipolar,
            string minLabel,
            string maxLabel,
            Func<double, string> formatter)
        {
            _title = title ?? "";
            _subtitle = subtitle ?? "";
            _min = min;
            _max = max > min ? max : min + 1;
            _defaultValue = Clamp(defaultValue);
            _step = step > 0 ? step : 1.0;
            _isBipolar = isBipolar;
            _minLabel = minLabel ?? min.ToString("0", CultureInfo.InvariantCulture);
            _maxLabel = maxLabel ?? max.ToString("0", CultureInfo.InvariantCulture);
            _formatter = formatter;
            _value = SnapAndClamp(initialValue);

            Width = 132;
            Height = 138;
            Margin = new Thickness(4, 4, 8, 8);
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            ToolTip = string.Format("{0} ({1} to {2})\nDrag up/down or scroll wheel to adjust · Double-click or right-click to reset.",
                _title, _minLabel, _maxLabel);
        }

        public void SetValueSilent(double val)
        {
            SetValueInternal(val, false);
        }

        private void SetValueInternal(double val, bool fireEvent)
        {
            double next = SnapAndClamp(val);
            if (Math.Abs(next - _value) < 0.0001) return;
            _value = next;
            InvalidateVisual();
            if (fireEvent && ValueChanged != null) ValueChanged(_value);
        }

        private double Clamp(double v)
        {
            if (v < _min) return _min;
            if (v > _max) return _max;
            return v;
        }

        private double SnapAndClamp(double v)
        {
            v = Clamp(v);
            if (_step > 0)
            {
                double steps = Math.Round((v - _min) / _step);
                v = _min + steps * _step;
                v = Math.Round(v, 3);
            }
            return Clamp(v);
        }

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            _hovered = true;
            InvalidateVisual();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            _hovered = false;
            InvalidateVisual();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (e.ClickCount >= 2)
            {
                SetValueInternal(_defaultValue, true);
                if (ValueCommitted != null) ValueCommitted(_value);
                e.Handled = true;
                return;
            }
            _dragging = true;
            _dragStartPos = e.GetPosition(this);
            _dragStartVal = _value;
            CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!_dragging) return;
            Point cur = e.GetPosition(this);
            // Drag up or right increases; drag down or left decreases (135px full sweep)
            double deltaPx = (_dragStartPos.Y - cur.Y) + (cur.X - _dragStartPos.X) * 0.45;
            double frac = deltaPx / 135.0;
            double next = _dragStartVal + frac * (_max - _min);
            SetValueInternal(next, true);
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (_dragging)
            {
                _dragging = false;
                ReleaseMouseCapture();
                if (ValueCommitted != null) ValueCommitted(_value);
                e.Handled = true;
            }
        }

        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            SetValueInternal(_defaultValue, true);
            if (ValueCommitted != null) ValueCommitted(_value);
            e.Handled = true;
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            double dir = e.Delta > 0 ? 1.0 : -1.0;
            SetValueInternal(_value + dir * _step, true);
            if (ValueCommitted != null) ValueCommitted(_value);
            e.Handled = true;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth > 0 ? ActualWidth : Width;
            double h = ActualHeight > 0 ? ActualHeight : Height;
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            // Subtle console bay card background
            Pen cardBorder = new Pen(_hovered || _dragging ? Theme.Accent : Theme.BorderBrush, _hovered || _dragging ? 1.2 : 1.0);
            cardBorder.Freeze();
            dc.DrawRoundedRectangle(Theme.BgSubCard, cardBorder, new Rect(0.5, 0.5, w - 1, h - 1), 10, 10);

            double cx = w * 0.5;
            double cy = 51.0;
            double outerTickR = 39.0;
            double arcR = 33.0;
            double knobR = 25.0;

            double startDeg = 135.0; // 7:30 o'clock (Min)
            double sweepDeg = 270.0; // 4:30 o'clock (Max)
            double norm = (_value - _min) / Math.Max(0.0001, _max - _min);
            double valDeg = startDeg + norm * sweepDeg;

            // 1. Calibrated 11-tick outer ring (2 reused frozen pens instead of 11 per frame)
            Pen majorTickPen = new Pen(Theme.TextSub, 1.5); majorTickPen.Freeze();
            Pen minorTickPen = new Pen(Theme.BorderBrush, 1.0); minorTickPen.Freeze();
            for (int i = 0; i <= 10; i++)
            {
                double deg = startDeg + (i / 10.0) * sweepDeg;
                bool major = (i == 0 || i == 5 || i == 10);
                double r0 = major ? outerTickR - 4.5 : outerTickR - 2.8;
                double r1 = outerTickR + (major ? 1.2 : 0.0);
                dc.DrawLine(major ? majorTickPen : minorTickPen, Polar(cx, cy, r0, deg), Polar(cx, cy, r1, deg));
            }

            // 2. Background track arc (270 deg)
            DrawArc(dc, cx, cy, arcR, startDeg, startDeg + sweepDeg, Theme.BorderBrush, 4.0);

            // 3. Active glowing value arc with soft console halo (Unipolar from Min, or Bipolar from Center 270 deg)
            if (_isBipolar)
            {
                double defNorm = (_defaultValue - _min) / Math.Max(0.0001, _max - _min);
                double defDeg = startDeg + defNorm * sweepDeg;
                if (Math.Abs(valDeg - defDeg) > 1.0)
                {
                    Brush arcBrush = _value >= _defaultValue ? Theme.Accent : Theme.InfoBrush;
                    double a0 = Math.Min(defDeg, valDeg);
                    double a1 = Math.Max(defDeg, valDeg);
                    if (_value >= _defaultValue) DrawArc(dc, cx, cy, arcR, a0, a1, Theme.AccentSoft, 8.2);
                    DrawArc(dc, cx, cy, arcR, a0, a1, arcBrush, 4.4);
                }
            }
            else
            {
                if (valDeg - startDeg > 1.0)
                {
                    DrawArc(dc, cx, cy, arcR, startDeg, valDeg, Theme.AccentSoft, 8.2);
                    DrawArc(dc, cx, cy, arcR, startDeg, valDeg, Theme.Accent, 4.4);
                }
            }

            // 4. Machined metallic knob cap with subtle inner bevel ring
            RadialGradientBrush knobFill = Theme.IsLightMode ? KnobFillLight : KnobFillDark;
            Pen knobRim = new Pen(_dragging ? Theme.Accent : Theme.BorderBrush, _dragging ? 1.6 : 1.3);
            knobRim.Freeze();
            dc.DrawEllipse(knobFill, knobRim, new Point(cx, cy), knobR, knobR);
            Pen innerBevel = new Pen(Theme.BorderSubtle, 0.8);
            innerBevel.Freeze();
            dc.DrawEllipse(null, innerBevel, new Point(cx, cy), knobR - 2.6, knobR - 2.6);

            // 5. Pointer indicator needle + glowing dot on knob perimeter
            Brush needleBrush = (_isBipolar && _value < _defaultValue) ? Theme.InfoBrush : Theme.Accent;
            Point pIn = Polar(cx, cy, knobR - 9.0, valDeg);
            Point pOut = Polar(cx, cy, knobR - 2.0, valDeg);
            Pen needlePen = new Pen(needleBrush, 2.4);
            needlePen.StartLineCap = PenLineCap.Round;
            needlePen.EndLineCap = PenLineCap.Round;
            needlePen.Freeze();
            dc.DrawLine(needlePen, pIn, pOut);
            dc.DrawEllipse(needleBrush, null, Polar(cx, cy, knobR - 3.0, valDeg), 2.3, 2.3);

            // 6. Crisp center numeric readout inside the dial
            string valText = _formatter != null ? _formatter(_value) : string.Format(CultureInfo.InvariantCulture, "{0:0.#}", _value);
            FormattedText ftVal = new FormattedText(valText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                MonoBoldTf, valText.Length > 6 ? 9.5 : 11.0, Theme.TextMain, dpi);
            dc.DrawText(ftVal, new Point(cx - ftVal.Width * 0.5, cy - ftVal.Height * 0.5));

            // 7. Min / Max corner scale labels
            FormattedText ftMin = new FormattedText(_minLabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, SmallTf, 8.5, Theme.TextSub, dpi);
            FormattedText ftMax = new FormattedText(_maxLabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, SmallTf, 8.5, Theme.TextSub, dpi);
            dc.DrawText(ftMin, new Point(10, 82));
            dc.DrawText(ftMax, new Point(w - ftMax.Width - 10, 82));

            // 8. Title & Subtitle below dial
            FormattedText ftTitle = new FormattedText(_title, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, TitleTf, 11.0, Theme.TextMain, dpi);
            ftTitle.MaxTextWidth = w - 10;
            ftTitle.Trimming = TextTrimming.CharacterEllipsis;
            dc.DrawText(ftTitle, new Point(cx - ftTitle.Width * 0.5, 97));

            if (!string.IsNullOrEmpty(_subtitle))
            {
                FormattedText ftSub = new FormattedText(_subtitle, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, SmallTf, 9.5, Theme.TextSub, dpi);
                ftSub.MaxTextWidth = w - 10;
                ftSub.Trimming = TextTrimming.CharacterEllipsis;
                dc.DrawText(ftSub, new Point(cx - ftSub.Width * 0.5, 113));
            }
        }

        private static Point Polar(double cx, double cy, double r, double deg)
        {
            double rad = deg * Math.PI / 180.0;
            return new Point(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad));
        }

        private static void DrawArc(DrawingContext dc, double cx, double cy, double r, double startDeg, double endDeg, Brush brush, double thickness)
        {
            double span = endDeg - startDeg;
            if (span <= 0.5) return;
            Point p0 = Polar(cx, cy, r, startDeg);
            Point p1 = Polar(cx, cy, r, endDeg);
            bool largeArc = span > 180.0;

            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                ctx.BeginFigure(p0, false, false);
                ctx.ArcTo(p1, new Size(r, r), 0, largeArc, SweepDirection.Clockwise, true, false);
            }
            geo.Freeze();
            Pen pen = new Pen(brush, thickness);
            pen.StartLineCap = PenLineCap.Round;
            pen.EndLineCap = PenLineCap.Round;
            pen.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }
    }
}
