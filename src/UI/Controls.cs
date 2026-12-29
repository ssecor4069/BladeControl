using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using BladeControl.Models;

namespace BladeControl.UI
{
    public enum ChromaStudioTool { Brush = 0, Eraser = 1, Eyedropper = 2 }

    public class ChartSeries
    {
        public string Name { get; set; }
        public string Unit { get; set; }
        public Color StrokeColor { get; set; }
        public Pen FrozenPen { get; private set; }
        public SolidColorBrush FrozenBrush { get; private set; }
        public Queue<double> Samples { get; set; }
        public double LatestValue { get; set; }

        public ChartSeries(string name, string unit, Color color)
        {
            Name = name;
            Unit = unit;
            StrokeColor = color;
            FrozenBrush = new SolidColorBrush(color);
            FrozenBrush.Freeze();
            FrozenPen = new Pen(FrozenBrush, 2.0);
            FrozenPen.Freeze();
            Samples = new Queue<double>(64);
        }
    }

    public class LiveChartControl : Border
    {
        private class ChartPlotCanvas : FrameworkElement
        {
            private readonly List<ChartSeries> _series;
            private readonly double _minY;
            private readonly double _maxY;
            private readonly string _yUnit;
            private readonly int _maxSamples;
            private static readonly Pen GridPen = CreateGridPen();
            private static readonly Typeface AxisTypeface = new Typeface(Theme.MonoFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            private FormattedText[] _cachedAxisLabels;
            private Brush _cachedAxisBrush;
            private double _cachedDpi;

            public ChartPlotCanvas(List<ChartSeries> series, double minY, double maxY, string yUnit, int maxSamples)
            {
                _series = series;
                _minY = minY;
                _maxY = maxY;
                _yUnit = yUnit;
                _maxSamples = maxSamples;
                Height = 120;
            }

            private static Pen CreateGridPen()
            {
                SolidColorBrush b = new SolidColorBrush(Color.FromArgb(40, 140, 170, 155));
                b.Freeze();
                Pen p = new Pen(b, 1);
                p.Freeze();
                return p;
            }

            protected override void OnRender(DrawingContext dc)
            {
                base.OnRender(dc);
                double w = ActualWidth;
                double h = ActualHeight;
                if (w < 20 || h < 20) return;

                double padL = 38, padR = 8, padT = 8, padB = 12;
                double plotW = Math.Max(10, w - padL - padR);
                double plotH = Math.Max(10, h - padT - padB);
                double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

                if (_cachedAxisLabels == null || _cachedAxisBrush != Theme.TextSub || Math.Abs(_cachedDpi - dpi) > 0.01)
                {
                    _cachedAxisBrush = Theme.TextSub;
                    _cachedDpi = dpi;
                    _cachedAxisLabels = new FormattedText[5];
                    for (int i = 0; i <= 4; i++)
                    {
                        double val = _maxY - (_maxY - _minY) * i / 4.0;
                        _cachedAxisLabels[i] = new FormattedText(string.Format("{0:F0}{1}", val, _yUnit),
                            CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                            AxisTypeface, 9.5, Theme.TextSub, dpi);
                    }
                }

                for (int i = 0; i <= 4; i++)
                {
                    double y = padT + (plotH * i / 4.0);
                    dc.DrawLine(GridPen, new Point(padL, y), new Point(w - padR, y));
                    dc.DrawText(_cachedAxisLabels[i], new Point(2, y - 6));
                }

                double denom = Math.Max(1, _maxSamples - 1);
                double ySpan = Math.Max(1.0, _maxY - _minY);
                foreach (ChartSeries s in _series)
                {
                    if (s.Samples.Count < 2) continue;
                    StreamGeometry geo = new StreamGeometry();
                    using (StreamGeometryContext ctx = geo.Open())
                    {
                        int i = 0;
                        foreach (double sample in s.Samples)
                        {
                            double x = padL + (plotW * i / denom);
                            double norm = (sample - _minY) / ySpan;
                            if (norm < 0) norm = 0;
                            else if (norm > 1) norm = 1;
                            double y = padT + plotH * (1.0 - norm);
                            Point pt = new Point(x, y);
                            if (i == 0) ctx.BeginFigure(pt, false, false);
                            else ctx.LineTo(pt, true, false);
                            i++;
                        }
                    }
                    geo.Freeze();
                    dc.DrawGeometry(null, s.FrozenPen, geo);
                }
            }
        }

        private readonly List<ChartSeries> _series = new List<ChartSeries>();
        private readonly List<TextBlock> _legendLabels = new List<TextBlock>();
        private readonly WrapPanel _legendPanel;
        private readonly ChartPlotCanvas _plot;
        private readonly int _maxSamples;

        public LiveChartControl(string title, double minY, double maxY, string yUnit, int maxSamples)
        {
            _maxSamples = maxSamples;
            Background = Theme.BgCard;
            BorderBrush = Theme.BorderBrush;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(8);
            Padding = new Thickness(12);
            Margin = new Thickness(0, 0, 10, 10);

            StackPanel root = new StackPanel();
            DockPanel header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            header.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = Theme.TextMain,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold
            });
            _legendPanel = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            DockPanel.SetDock(_legendPanel, Dock.Right);
            header.Children.Add(_legendPanel);
            root.Children.Add(header);

            _plot = new ChartPlotCanvas(_series, minY, maxY, yUnit, maxSamples);
            root.Children.Add(_plot);
            Child = root;
        }

        public int AddSeries(string name, string unit, Color color)
        {
            ChartSeries s = new ChartSeries(name, unit, color);
            _series.Add(s);
            TextBlock tb = new TextBlock
            {
                Text = string.Format("{0}: 0{1}", name, unit),
                Foreground = s.FrozenBrush,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(10, 0, 0, 0)
            };
            _legendLabels.Add(tb);
            _legendPanel.Children.Add(tb);
            return _series.Count - 1;
        }

        public void PushSample(int seriesIndex, double value)
        {
            if (seriesIndex < 0 || seriesIndex >= _series.Count) return;
            ChartSeries s = _series[seriesIndex];
            s.LatestValue = value;
            s.Samples.Enqueue(value);
            while (s.Samples.Count > _maxSamples) s.Samples.Dequeue();
            _legendLabels[seriesIndex].Text = string.Format("{0}: {1:F0}{2}", s.Name, value, s.Unit);
        }

        public void RefreshChart()
        {
            if (IsVisible) _plot.InvalidateVisual();
        }
    }

    public class FanCurveEditorControl : Border
    {
        private const double MinTemp = 35;
        private const double MaxTemp = 95;
        private const double PadLeft = 48;
        private const double PadRight = 18;
        private const double PadTop = 16;
        private const double PadBottom = 28;

        private readonly Canvas _canvas;
        private readonly TextBlock _hintText;
        private readonly int _minRpm;
        private readonly int _maxRpm;
        private List<FanCurvePoint> _points;
        private int _dragIndex = -1;
        private double _liveTemp = -1;

        public event Action<List<FanCurvePoint>> CurveChanged;

        public FanCurveEditorControl(List<FanCurvePoint> initialPoints, int minRpm, int maxRpm)
        {
            _minRpm = minRpm;
            _maxRpm = maxRpm;
            _points = ClonePoints(initialPoints);

            Background = Theme.BgSubCard;
            BorderBrush = Theme.BorderBrush;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(8);
            Padding = new Thickness(10);

            StackPanel sp = new StackPanel();
            _hintText = new TextBlock
            {
                Text = string.Format("Drag any green node to tune thermal fan response ({0} - {1} RPM).", _minRpm, _maxRpm),
                Foreground = Theme.TextSub,
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 0, 6)
            };
            sp.Children.Add(_hintText);

            _canvas = new Canvas { Height = 190, Background = Brushes.Transparent, ClipToBounds = true };
            _canvas.SizeChanged += delegate { Redraw(); };
            _canvas.MouseLeftButtonDown += OnMouseDown;
            _canvas.MouseMove += OnMouseMove;
            _canvas.MouseLeftButtonUp += OnMouseUp;
            sp.Children.Add(_canvas);
            Child = sp;
        }

        public List<FanCurvePoint> GetPoints() { return ClonePoints(_points); }

        public void SetPoints(List<FanCurvePoint> points)
        {
            _points = ClonePoints(points);
            Redraw();
        }

        public void SetLiveTemperature(double tempC)
        {
            if (Math.Abs(tempC - _liveTemp) < 0.5) return;
            _liveTemp = tempC;
            if (IsVisible) Redraw();
        }

        private static List<FanCurvePoint> ClonePoints(List<FanCurvePoint> src)
        {
            List<FanCurvePoint> list = new List<FanCurvePoint>();
            if (src != null)
            {
                foreach (FanCurvePoint p in src) list.Add(new FanCurvePoint(p.TemperatureC, p.TargetRpm));
            }
            list.Sort(delegate(FanCurvePoint a, FanCurvePoint b) { return a.TemperatureC.CompareTo(b.TemperatureC); });
            return list;
        }

        private Point ToCanvas(double tempC, double rpm)
        {
            double w = Math.Max(100, _canvas.ActualWidth);
            double h = Math.Max(80, _canvas.ActualHeight);
            double x = PadLeft + ((tempC - MinTemp) / (MaxTemp - MinTemp)) * (w - PadLeft - PadRight);
            double y = PadTop + (1.0 - (rpm - _minRpm) / Math.Max(1.0, _maxRpm - _minRpm)) * (h - PadTop - PadBottom);
            return new Point(x, y);
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            Point pos = e.GetPosition(_canvas);
            _dragIndex = -1;
            for (int i = 0; i < _points.Count; i++)
            {
                Point c = ToCanvas(_points[i].TemperatureC, _points[i].TargetRpm);
                if (Math.Sqrt((pos.X - c.X) * (pos.X - c.X) + (pos.Y - c.Y) * (pos.Y - c.Y)) <= 12)
                {
                    _dragIndex = i;
                    _canvas.CaptureMouse();
                    break;
                }
            }
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (_dragIndex < 0 || e.LeftButton != MouseButtonState.Pressed) return;
            Point pos = e.GetPosition(_canvas);
            double w = Math.Max(100, _canvas.ActualWidth);
            double h = Math.Max(80, _canvas.ActualHeight);

            double temp = MinTemp + ((pos.X - PadLeft) / (w - PadLeft - PadRight)) * (MaxTemp - MinTemp);
            double rpm = _minRpm + (1.0 - (pos.Y - PadTop) / (h - PadTop - PadBottom)) * (_maxRpm - _minRpm);

            int minT = _dragIndex > 0 ? (_points[_dragIndex - 1].TemperatureC + 3) : (int)MinTemp;
            int maxT = _dragIndex < _points.Count - 1 ? (_points[_dragIndex + 1].TemperatureC - 3) : (int)MaxTemp;
            int tInt = Math.Max(minT, Math.Min(maxT, (int)Math.Round(temp)));
            int rInt = Math.Max(_minRpm, Math.Min(_maxRpm, ((int)Math.Round(rpm / 100.0)) * 100));

            _points[_dragIndex].TemperatureC = tInt;
            _points[_dragIndex].TargetRpm = rInt;
            _hintText.Text = string.Format("Node #{0}: {1} C -> {2} RPM", _dragIndex + 1, tInt, rInt);
            Redraw();
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_dragIndex >= 0)
            {
                _dragIndex = -1;
                _canvas.ReleaseMouseCapture();
                if (CurveChanged != null) CurveChanged(GetPoints());
            }
        }

        private void Redraw()
        {
            _canvas.Children.Clear();
            double w = _canvas.ActualWidth;
            double h = _canvas.ActualHeight;
            if (w < 80 || h < 60) return;

            for (int r = _minRpm; r <= _maxRpm; r += 1000)
            {
                Point p1 = ToCanvas(MinTemp, r);
                Point p2 = ToCanvas(MaxTemp, r);
                _canvas.Children.Add(new Line { X1 = p1.X, Y1 = p1.Y, X2 = p2.X, Y2 = p2.Y, Stroke = Theme.BorderBrush, StrokeThickness = 1 });
                TextBlock lbl = new TextBlock { Text = r.ToString(), Foreground = Theme.TextSub, FontSize = 9.5 };
                Canvas.SetLeft(lbl, 4);
                Canvas.SetTop(lbl, p1.Y - 7);
                _canvas.Children.Add(lbl);
            }

            for (int t = 40; t <= 90; t += 10)
            {
                Point p1 = ToCanvas(t, _minRpm);
                Point p2 = ToCanvas(t, _maxRpm);
                _canvas.Children.Add(new Line { X1 = p1.X, Y1 = p1.Y, X2 = p2.X, Y2 = p2.Y, Stroke = Theme.BorderBrush, StrokeThickness = 0.6 });
                TextBlock lbl = new TextBlock { Text = t + "C", Foreground = Theme.TextSub, FontSize = 9.5 };
                Canvas.SetLeft(lbl, p1.X - 10);
                Canvas.SetTop(lbl, h - 18);
                _canvas.Children.Add(lbl);
            }

            if (_liveTemp >= MinTemp && _liveTemp <= MaxTemp)
            {
                Point lt1 = ToCanvas(_liveTemp, _minRpm);
                Point lt2 = ToCanvas(_liveTemp, _maxRpm);
                _canvas.Children.Add(new Line { X1 = lt1.X, Y1 = lt1.Y, X2 = lt2.X, Y2 = lt2.Y, Stroke = Theme.WarnBrush, StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection(new double[] { 3, 3 }) });
            }

            Polyline poly = new Polyline { Stroke = Theme.Accent, StrokeThickness = 2.5 };
            foreach (FanCurvePoint pt in _points) poly.Points.Add(ToCanvas(pt.TemperatureC, pt.TargetRpm));
            _canvas.Children.Add(poly);

            foreach (FanCurvePoint pt in _points)
            {
                Point c = ToCanvas(pt.TemperatureC, pt.TargetRpm);
                Ellipse el = new Ellipse
                {
                    Width = 12,
                    Height = 12,
                    Fill = Theme.Accent,
                    Stroke = Theme.BgWindow,
                    StrokeThickness = 2,
                    Cursor = Cursors.Hand
                };
                Canvas.SetLeft(el, c.X - 6);
                Canvas.SetTop(el, c.Y - 6);
                _canvas.Children.Add(el);

                TextBlock tag = new TextBlock
                {
                    Text = string.Format("{0}C/{1}", pt.TemperatureC, pt.TargetRpm),
                    Foreground = Theme.TextMain,
                    FontSize = 9
                };
                Canvas.SetLeft(tag, c.X - 16);
                Canvas.SetTop(tag, c.Y - 20);
                _canvas.Children.Add(tag);
            }
        }
    }

    public class ColorPickerCanvas : Border
    {
        private readonly Grid _svGrid;
        private readonly Rectangle _hueTintRect;
        private readonly Ellipse _svCursor;
        private readonly Grid _hueGrid;
        private readonly Border _hueCursor;
        private double _h = 112;
        private double _s = 0.79;
        private double _v = 0.84;
        private bool _draggingSv;
        private bool _draggingHue;

        public event Action<byte, byte, byte> ColorChanged;

        public ColorPickerCanvas(byte initR, byte initG, byte initB)
        {
            RgbToHsv(initR, initG, initB, out _h, out _s, out _v);

            Background = Theme.BgSubCard;
            BorderBrush = Theme.BorderBrush;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(8);
            Padding = new Thickness(10);

            StackPanel root = new StackPanel();
            root.Children.Add(new TextBlock
            {
                Text = "Interactive Custom RGB Color Picker (Drag inside spectrum or rainbow hue bar)",
                Foreground = Theme.TextSub,
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 8)
            });

            _svGrid = new Grid { Height = 140, Margin = new Thickness(0, 0, 0, 10), ClipToBounds = true, Cursor = Cursors.Cross };
            _hueTintRect = new Rectangle();
            _svGrid.Children.Add(_hueTintRect);
            _svGrid.Children.Add(new Rectangle
            {
                Fill = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), new Point(0, 0.5), new Point(1, 0.5))
            });
            _svGrid.Children.Add(new Rectangle
            {
                Fill = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, new Point(0.5, 0), new Point(0.5, 1))
            });
            Canvas svOverlay = new Canvas();
            _svCursor = new Ellipse { Width = 12, Height = 12, Stroke = Brushes.White, StrokeThickness = 2, Fill = Brushes.Transparent };
            svOverlay.Children.Add(_svCursor);
            _svGrid.Children.Add(svOverlay);
            _svGrid.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { _draggingSv = true; _svGrid.CaptureMouse(); UpdateSv(e.GetPosition(_svGrid)); };
            _svGrid.MouseMove += delegate(object s, MouseEventArgs e) { if (_draggingSv) UpdateSv(e.GetPosition(_svGrid)); };
            _svGrid.MouseLeftButtonUp += delegate { _draggingSv = false; _svGrid.ReleaseMouseCapture(); };
            _svGrid.SizeChanged += delegate { RepositionCursors(); };
            root.Children.Add(_svGrid);

            _hueGrid = new Grid { Height = 20, ClipToBounds = true, Cursor = Cursors.Hand };
            LinearGradientBrush rainbow = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            rainbow.GradientStops.Add(new GradientStop(Color.FromRgb(255, 0, 0), 0.00));
            rainbow.GradientStops.Add(new GradientStop(Color.FromRgb(255, 255, 0), 0.17));
            rainbow.GradientStops.Add(new GradientStop(Color.FromRgb(0, 255, 0), 0.33));
            rainbow.GradientStops.Add(new GradientStop(Color.FromRgb(0, 255, 255), 0.50));
            rainbow.GradientStops.Add(new GradientStop(Color.FromRgb(0, 0, 255), 0.67));
            rainbow.GradientStops.Add(new GradientStop(Color.FromRgb(255, 0, 255), 0.83));
            rainbow.GradientStops.Add(new GradientStop(Color.FromRgb(255, 0, 0), 1.00));
            _hueGrid.Children.Add(new Rectangle { Fill = rainbow });
            Canvas hueOverlay = new Canvas();
            _hueCursor = new Border { Width = 6, Height = 20, BorderBrush = Brushes.White, BorderThickness = new Thickness(1.5), Background = Brushes.Transparent };
            hueOverlay.Children.Add(_hueCursor);
            _hueGrid.Children.Add(hueOverlay);
            _hueGrid.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { _draggingHue = true; _hueGrid.CaptureMouse(); UpdateHue(e.GetPosition(_hueGrid)); };
            _hueGrid.MouseMove += delegate(object s, MouseEventArgs e) { if (_draggingHue) UpdateHue(e.GetPosition(_hueGrid)); };
            _hueGrid.MouseLeftButtonUp += delegate { _draggingHue = false; _hueGrid.ReleaseMouseCapture(); };
            _hueGrid.SizeChanged += delegate { RepositionCursors(); };
            root.Children.Add(_hueGrid);

            Child = root;
            UpdateHueLayer();
        }

        public void SetColor(byte r, byte g, byte b)
        {
            RgbToHsv(r, g, b, out _h, out _s, out _v);
            UpdateHueLayer();
            RepositionCursors();
        }

        private void UpdateSv(Point p)
        {
            double w = Math.Max(1, _svGrid.ActualWidth);
            double h = Math.Max(1, _svGrid.ActualHeight);
            _s = Math.Max(0, Math.Min(1, p.X / w));
            _v = Math.Max(0, Math.Min(1, 1.0 - p.Y / h));
            RepositionCursors();
            EmitColor();
        }

        private void UpdateHue(Point p)
        {
            double w = Math.Max(1, _hueGrid.ActualWidth);
            _h = Math.Max(0, Math.Min(359.9, (p.X / w) * 360.0));
            UpdateHueLayer();
            RepositionCursors();
            EmitColor();
        }

        private void UpdateHueLayer()
        {
            byte r, g, b;
            HsvToRgb(_h, 1.0, 1.0, out r, out g, out b);
            SolidColorBrush sb = new SolidColorBrush(Color.FromRgb(r, g, b));
            sb.Freeze();
            _hueTintRect.Fill = sb;
        }

        private void RepositionCursors()
        {
            if (_svGrid.ActualWidth > 0 && _svGrid.ActualHeight > 0)
            {
                Canvas.SetLeft(_svCursor, _s * _svGrid.ActualWidth - 6);
                Canvas.SetTop(_svCursor, (1.0 - _v) * _svGrid.ActualHeight - 6);
            }
            if (_hueGrid.ActualWidth > 0)
            {
                Canvas.SetLeft(_hueCursor, (_h / 360.0) * _hueGrid.ActualWidth - 3);
                Canvas.SetTop(_hueCursor, 0);
            }
        }

        private void EmitColor()
        {
            if (ColorChanged == null) return;
            byte r, g, b;
            HsvToRgb(_h, _s, _v, out r, out g, out b);
            ColorChanged(r, g, b);
        }

        public static void HsvToRgb(double h, double s, double v, out byte r, out byte g, out byte b)
        {
            double c = v * s;
            double x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
            double m = v - c;
            double r1 = 0, g1 = 0, b1 = 0;
            if (h < 60) { r1 = c; g1 = x; }
            else if (h < 120) { r1 = x; g1 = c; }
            else if (h < 180) { g1 = c; b1 = x; }
            else if (h < 240) { g1 = x; b1 = c; }
            else if (h < 300) { r1 = x; b1 = c; }
            else { r1 = c; b1 = x; }
            r = (byte)Math.Max(0, Math.Min(255, (int)Math.Round((r1 + m) * 255.0)));
            g = (byte)Math.Max(0, Math.Min(255, (int)Math.Round((g1 + m) * 255.0)));
            b = (byte)Math.Max(0, Math.Min(255, (int)Math.Round((b1 + m) * 255.0)));
        }

        public static void RgbToHsv(byte r, byte g, byte b, out double h, out double s, out double v)
        {
            double rf = r / 255.0, gf = g / 255.0, bf = b / 255.0;
            double max = Math.Max(rf, Math.Max(gf, bf));
            double min = Math.Min(rf, Math.Min(gf, bf));
            double d = max - min;
            v = max;
            s = max == 0 ? 0 : d / max;
            if (d == 0) h = 0;
            else if (max == rf) h = 60.0 * (((gf - bf) / d) % 6.0);
            else if (max == gf) h = 60.0 * (((bf - rf) / d) + 2.0);
            else h = 60.0 * (((rf - gf) / d) + 4.0);
            if (h < 0) h += 360.0;
        }
    }

    public class PerKeyKeyboardControl : FrameworkElement
    {
        private class KeyCapDef
        {
            public string Label;
            public int Row;
            public int ColStart;
            public int ColEnd;
            public double X;
            public double W;
        }

        private const double TotalUnits = 16.0;
        private const double DeckPad = 10.0;
        private static readonly Typeface KeyTypeface = new Typeface(Theme.MainFont, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private static readonly SolidColorBrush DimTextBrush = CreateFrozenBrush(Color.FromRgb(135, 148, 142));
        private static readonly Pen HoverPen = CreateFrozenPen(Colors.White, 1.8);

        private readonly List<KeyCapDef> _keys = new List<KeyCapDef>();
        private readonly byte[, ,] _matrix = new byte[6, 16, 3];
        private readonly Stack<byte[, ,]> _undo = new Stack<byte[, ,]>();
        private readonly Stack<byte[, ,]> _redo = new Stack<byte[, ,]>();
        private byte _brushR = 68, _brushG = 214, _brushB = 44;
        private ChromaStudioTool _tool = ChromaStudioTool.Brush;
        private bool _painting;
        private bool _erasing;
        private int _hoverIdx = -1;
        private int _selectedIdx = -1;
        private int _lastPaintedIdx = -1;

        public ChromaStudioTool ActiveTool { get { return _tool; } set { _tool = value; } }
        public int KeyCount { get { return _keys.Count; } }
        public int SelectedKeyIndex { get { return _selectedIdx; } }
        public event Action MatrixChanged;
        public event Action<byte, byte, byte> ColorSampled;
        public event Action<string> KeyHovered;

        public PerKeyKeyboardControl()
        {
            Height = 236;
            MinHeight = 200;
            HorizontalAlignment = HorizontalAlignment.Stretch;
            ClipToBounds = true;
            SnapsToDevicePixels = true;
            Cursor = Cursors.Hand;
            BuildBlade15Layout();
            FillAllSilent(68, 214, 44);
        }

        private static SolidColorBrush CreateFrozenBrush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private static Pen CreateFrozenPen(Color c, double thickness)
        {
            Pen p = new Pen(CreateFrozenBrush(c), thickness);
            p.Freeze();
            return p;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            double w = double.IsInfinity(availableSize.Width) || double.IsNaN(availableSize.Width) ? 760.0 : Math.Max(320.0, availableSize.Width);
            double h = double.IsNaN(Height) ? 236.0 : Height;
            if (!double.IsInfinity(availableSize.Height) && !double.IsNaN(availableSize.Height))
                h = Math.Min(h, availableSize.Height);
            return new Size(w, Math.Max(MinHeight, h));
        }

        public void SetBrushColor(byte r, byte g, byte b) { _brushR = r; _brushG = g; _brushB = b; }

        public byte[, ,] GetMatrixCopy() { return (byte[, ,])_matrix.Clone(); }

        public void FillAll(byte r, byte g, byte b)
        {
            PushUndoSnapshot();
            FillAllSilent(r, g, b);
            InvalidateVisual();
            if (MatrixChanged != null) MatrixChanged();
        }

        public void ApplyGradient(byte r1, byte g1, byte b1, byte r2, byte g2, byte b2, bool diagonal)
        {
            PushUndoSnapshot();
            for (int row = 0; row < 6; row++)
            {
                for (int col = 0; col < 16; col++)
                {
                    double t = diagonal ? ((col / 15.0) * 0.65 + (row / 5.0) * 0.35) : (col / 15.0);
                    _matrix[row, col, 0] = (byte)Math.Round(r1 + (r2 - r1) * t);
                    _matrix[row, col, 1] = (byte)Math.Round(g1 + (g2 - g1) * t);
                    _matrix[row, col, 2] = (byte)Math.Round(b1 + (b2 - b1) * t);
                }
            }
            InvalidateVisual();
            if (MatrixChanged != null) MatrixChanged();
        }

        public void PaintZone(string zone, byte r, byte g, byte b)
        {
            PushUndoSnapshot();
            PaintZoneSilent(zone, r, g, b);
            InvalidateVisual();
            if (MatrixChanged != null) MatrixChanged();
        }

        private void PaintZoneSilent(string zone, byte r, byte g, byte b)
        {
            if (zone == "WASD")
            {
                PaintKeyLabelSilent("W", r, g, b);
                PaintKeyLabelSilent("A", r, g, b);
                PaintKeyLabelSilent("S", r, g, b);
                PaintKeyLabelSilent("D", r, g, b);
            }
            else if (zone == "ARROWS")
            {
                PaintKeyLabelSilent("←", r, g, b);
                PaintKeyLabelSilent("↓", r, g, b);
                PaintKeyLabelSilent("↑", r, g, b);
                PaintKeyLabelSilent("→", r, g, b);
            }
            else if (zone == "FROW")
            {
                for (int c = 0; c < 16; c++) SetCell(0, c, r, g, b);
            }
            else if (zone == "NUMROW")
            {
                for (int c = 0; c < 16; c++) SetCell(1, c, r, g, b);
            }
            else if (zone == "ALPHAS")
            {
                for (int row = 2; row <= 4; row++)
                    for (int col = 1; col <= 11; col++)
                        SetCell(row, col, r, g, b);
            }
            else if (zone == "MODIFIERS")
            {
                foreach (string lbl in new string[] { "Tab", "Caps", "Shift", "RShift", "Ctrl", "Fn", "Win", "Alt", "Enter", "Bksp", "Space" })
                    PaintKeyLabelSilent(lbl, r, g, b);
            }
        }

        public void ScaleBrightness(double factor)
        {
            PushUndoSnapshot();
            for (int row = 0; row < 6; row++)
                for (int col = 0; col < 16; col++)
                    for (int ch = 0; ch < 3; ch++)
                        _matrix[row, col, ch] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(_matrix[row, col, ch] * factor)));
            InvalidateVisual();
            if (MatrixChanged != null) MatrixChanged();
        }

        private void PaintKeyLabelSilent(string label, byte r, byte g, byte b)
        {
            for (int i = 0; i < _keys.Count; i++)
            {
                if (string.Equals(_keys[i].Label, label, StringComparison.OrdinalIgnoreCase))
                    SetKeyColor(_keys[i], r, g, b);
            }
        }

        public void ApplyStudioPreset(string presetKey)
        {
            PushUndoSnapshot();
            if (presetKey == "FPS")
            {
                FillAllSilent(18, 28, 36);
                PaintZoneSilent("WASD", 68, 214, 44);
                PaintKeyLabelSilent("Esc", 255, 60, 60);
                PaintKeyLabelSilent("Space", 0, 220, 255);
                PaintKeyLabelSilent("Shift", 255, 186, 52);
                PaintKeyLabelSilent("Ctrl", 255, 186, 52);
            }
            else if (presetKey == "MOBA")
            {
                FillAllSilent(16, 22, 34);
                foreach (string k in new string[] { "Q", "W", "E", "R" }) PaintKeyLabelSilent(k, 0, 229, 255);
                foreach (string k in new string[] { "D", "F" }) PaintKeyLabelSilent(k, 255, 179, 0);
                foreach (string k in new string[] { "1", "2", "3", "4", "5", "6" }) PaintKeyLabelSilent(k, 68, 214, 44);
                PaintKeyLabelSilent("B", 179, 136, 255);
            }
            else if (presetKey == "CYBERPUNK")
            {
                ApplyGradient(0, 235, 255, 255, 20, 147, true);
                return;
            }
            else if (presetKey == "AURORA")
            {
                ApplyGradient(68, 214, 44, 0, 190, 255, true);
                return;
            }
            else if (presetKey == "HEAT")
            {
                ApplyGradient(255, 45, 30, 255, 195, 0, false);
                return;
            }
            else if (presetKey == "VAPORWAVE" || presetKey == "SUNSET")
            {
                ApplyGradient(255, 70, 180, 90, 60, 255, true);
                return;
            }
            else if (presetKey == "ICEWHITE")
            {
                FillAllSilent(225, 240, 255);
            }
            else
            {
                FillAllSilent(68, 214, 44);
            }
            InvalidateVisual();
            if (MatrixChanged != null) MatrixChanged();
        }

        public void Undo()
        {
            if (_undo.Count == 0) return;
            _redo.Push((byte[, ,])_matrix.Clone());
            Array.Copy(_undo.Pop(), _matrix, _matrix.Length);
            InvalidateVisual();
            if (MatrixChanged != null) MatrixChanged();
        }

        public void Redo()
        {
            if (_redo.Count == 0) return;
            _undo.Push((byte[, ,])_matrix.Clone());
            Array.Copy(_redo.Pop(), _matrix, _matrix.Length);
            InvalidateVisual();
            if (MatrixChanged != null) MatrixChanged();
        }

        public string SerializeHexGrid()
        {
            StringBuilder sb = new StringBuilder(6 * 16 * 6);
            for (int r = 0; r < 6; r++)
                for (int c = 0; c < 16; c++)
                    sb.AppendFormat("{0:X2}{1:X2}{2:X2}", _matrix[r, c, 0], _matrix[r, c, 1], _matrix[r, c, 2]);
            return sb.ToString();
        }

        public void LoadHexGrid(string hex)
        {
            if (string.IsNullOrEmpty(hex) || hex.Length < 6 * 16 * 6) return;
            try
            {
                int idx = 0;
                for (int r = 0; r < 6; r++)
                    for (int c = 0; c < 16; c++)
                    {
                        _matrix[r, c, 0] = Convert.ToByte(hex.Substring(idx, 2), 16);
                        _matrix[r, c, 1] = Convert.ToByte(hex.Substring(idx + 2, 2), 16);
                        _matrix[r, c, 2] = Convert.ToByte(hex.Substring(idx + 4, 2), 16);
                        idx += 6;
                    }
                InvalidateVisual();
            }
            catch { }
        }

        private void PushUndoSnapshot()
        {
            _undo.Push((byte[, ,])_matrix.Clone());
            _redo.Clear();
        }

        private void FillAllSilent(byte r, byte g, byte b)
        {
            for (int row = 0; row < 6; row++)
                for (int col = 0; col < 16; col++)
                    SetCell(row, col, r, g, b);
        }

        private void SetCell(int row, int col, byte r, byte g, byte b)
        {
            if (row < 0 || row >= 6 || col < 0 || col >= 16) return;
            _matrix[row, col, 0] = r;
            _matrix[row, col, 1] = g;
            _matrix[row, col, 2] = b;
        }

        private void SetKeyColor(KeyCapDef k, byte r, byte g, byte b)
        {
            for (int col = k.ColStart; col <= k.ColEnd; col++)
                SetCell(k.Row, col, r, g, b);
        }

        private void BuildBlade15Layout()
        {
            // Every row sums to EXACTLY 16.00 visual units AND strictly partitions the 16 hardware
            // matrix columns (0..15) with ZERO overlap so clicking any 1 key affects ONLY that 1 key.
            string[][] rows = new string[][]
            {
                new string[] { "Esc","F1","F2","F3","F4","F5","F6","F7","F8","F9","F10","F11","F12","Ins","Del","Pwr" },
                new string[] { "`","1","2","3","4","5","6","7","8","9","0","-","=","Bksp" },
                new string[] { "Tab","Q","W","E","R","T","Y","U","I","O","P","[","]","\\" },
                new string[] { "Caps","A","S","D","F","G","H","J","K","L",";","'","Enter" },
                new string[] { "Shift","Z","X","C","V","B","N","M",",",".","/","RShift" },
                new string[] { "Ctrl","Fn","Win","Alt","Space","Alt","Fn","Ctrl","←","↓","↑","→" }
            };
            double[][] widths = new double[][]
            {
                new double[] { 1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1 },                         // 16.00
                new double[] { 1,1,1,1,1,1,1,1,1,1,1,1,1,3 },                             // 16.00
                new double[] { 1.5,1,1,1,1,1,1,1,1,1,1,1,1,2.5 },                         // 16.00
                new double[] { 1.8,1,1,1,1,1,1,1,1,1,1,1,3.2 },                           // 16.00
                new double[] { 2.3,1,1,1,1,1,1,1,1,1,1,3.7 },                             // 16.00
                new double[] { 1.25,1.0,1.0,1.1,5.25,1.1,1.0,1.1,0.8,0.8,0.8,0.8 }        // 16.00
            };
            // Exact disjoint hardware LED column spans per key (each cell [r, 0..15] belongs to strictly ONE key)
            int[][] colSpans = new int[][]
            {
                new int[] { 1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1 },                            // 16 cols
                new int[] { 1,1,1,1,1,1,1,1,1,1,1,1,1,3 },                                // 16 cols (Bksp=13..15)
                new int[] { 1,1,1,1,1,1,1,1,1,1,1,1,1,3 },                                // 16 cols (\=13..15)
                new int[] { 1,1,1,1,1,1,1,1,1,1,1,1,4 },                                  // 16 cols (Enter=12..15)
                new int[] { 2,1,1,1,1,1,1,1,1,1,1,4 },                                    // 16 cols (Shift=0..1, RShift=12..15)
                new int[] { 1,1,1,1,5,1,1,1,1,1,1,1 }                                     // 16 cols (Space=4..8, arrows=12..15)
            };

            for (int r = 0; r < rows.Length; r++)
            {
                double x = 0;
                int matCol = 0;
                for (int c = 0; c < rows[r].Length; c++)
                {
                    double w = widths[r][c];
                    int span = colSpans[r][c];
                    int colStart = matCol;
                    int colEnd = Math.Min(15, matCol + span - 1);
                    _keys.Add(new KeyCapDef { Label = rows[r][c], Row = r, ColStart = colStart, ColEnd = colEnd, X = x, W = w });
                    x += w;
                    matCol += span;
                }
            }
        }

        public bool VerifyExclusiveKeyColumns()
        {
            int[,] owner = new int[6, 16];
            for (int r = 0; r < 6; r++)
                for (int c = 0; c < 16; c++)
                    owner[r, c] = -1;

            for (int i = 0; i < _keys.Count; i++)
            {
                KeyCapDef k = _keys[i];
                if (k.ColStart < 0 || k.ColEnd > 15 || k.ColStart > k.ColEnd) return false;
                for (int c = k.ColStart; c <= k.ColEnd; c++)
                {
                    if (owner[k.Row, c] != -1) return false; // Overlap detected!
                    owner[k.Row, c] = i;
                }
            }
            for (int r = 0; r < 6; r++)
                for (int c = 0; c < 16; c++)
                    if (owner[r, c] == -1) return false; // Unassigned cell!
            return true;
        }

        public int ClickKeyByIndexForTest(int idx, byte r, byte g, byte b)
        {
            if (idx < 0 || idx >= _keys.Count) return 0;
            byte[, ,] before = (byte[, ,])_matrix.Clone();
            _brushR = r; _brushG = g; _brushB = b;
            _tool = ChromaStudioTool.Brush;
            _selectedIdx = idx;
            SetKeyColor(_keys[idx], r, g, b);
            InvalidateVisual();
            if (MatrixChanged != null) MatrixChanged();

            int keysAffected = 0;
            for (int i = 0; i < _keys.Count; i++)
            {
                KeyCapDef k = _keys[i];
                if (_matrix[k.Row, k.ColStart, 0] != before[k.Row, k.ColStart, 0] ||
                    _matrix[k.Row, k.ColStart, 1] != before[k.Row, k.ColStart, 1] ||
                    _matrix[k.Row, k.ColStart, 2] != before[k.Row, k.ColStart, 2])
                {
                    keysAffected++;
                }
            }
            return keysAffected;
        }

        public bool VerifyAllKeysWithinBounds(double totalW, double totalH)
        {
            for (int i = 0; i < _keys.Count; i++)
            {
                Rect rect = GetKeyRect(_keys[i], totalW, totalH);
                if (rect.Left < 0 || rect.Top < 0 || rect.Right > totalW + 0.01 || rect.Bottom > totalH + 0.01 || rect.Width <= 1 || rect.Height <= 1)
                    return false;
            }
            return _keys.Count > 0;
        }

        private Rect GetKeyRect(KeyCapDef k, double totalW, double totalH)
        {
            double innerW = Math.Max(32.0, totalW - DeckPad * 2.0);
            double innerH = Math.Max(32.0, totalH - DeckPad * 2.0);
            double unitW = innerW / TotalUnits;
            double rowH = innerH / 6.0;
            double gap = Math.Max(2.0, Math.Min(3.5, unitW * 0.07));
            double rx = DeckPad + k.X * unitW + gap * 0.5;
            double ry = DeckPad + k.Row * rowH + gap * 0.5;
            double rw = Math.Max(4.0, k.W * unitW - gap);
            double rh = Math.Max(4.0, rowH - gap);
            if (rx + rw > totalW - DeckPad) rw = Math.Max(2.0, (totalW - DeckPad) - rx);
            if (ry + rh > totalH - DeckPad) rh = Math.Max(2.0, (totalH - DeckPad) - ry);
            return new Rect(rx, ry, rw, rh);
        }

        private int HitTestKey(Point pt)
        {
            for (int i = 0; i < _keys.Count; i++)
                if (GetKeyRect(_keys[i], ActualWidth, ActualHeight).Contains(pt)) return i;
            return -1;
        }

        private void ApplyToolAt(int idx, bool forceErase)
        {
            if (idx < 0 || idx >= _keys.Count) return;
            KeyCapDef k = _keys[idx];
            _selectedIdx = idx;
            if (!forceErase && _tool == ChromaStudioTool.Eyedropper)
            {
                if (ColorSampled != null) ColorSampled(_matrix[k.Row, k.ColStart, 0], _matrix[k.Row, k.ColStart, 1], _matrix[k.Row, k.ColStart, 2]);
                InvalidateVisual();
                return;
            }
            if (forceErase || _tool == ChromaStudioTool.Eraser)
                SetKeyColor(k, 0, 0, 0);
            else
                SetKeyColor(k, _brushR, _brushG, _brushB);
            _lastPaintedIdx = idx;
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            int idx = HitTestKey(e.GetPosition(this));
            if (idx < 0) return;
            if (_tool == ChromaStudioTool.Eyedropper)
            {
                ApplyToolAt(idx, false);
                e.Handled = true;
                return;
            }
            PushUndoSnapshot();
            _painting = true;
            _erasing = false;
            _lastPaintedIdx = -1;
            CaptureMouse();
            ApplyToolAt(idx, false);
            e.Handled = true;
        }

        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonDown(e);
            int idx = HitTestKey(e.GetPosition(this));
            if (idx < 0) return;
            PushUndoSnapshot();
            _painting = true;
            _erasing = true;
            _lastPaintedIdx = -1;
            CaptureMouse();
            ApplyToolAt(idx, true);
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = HitTestKey(e.GetPosition(this));
            if (idx != _hoverIdx)
            {
                _hoverIdx = idx;
                if (KeyHovered != null)
                {
                    if (idx >= 0)
                    {
                        KeyCapDef hk = _keys[idx];
                        KeyHovered(string.Format("{0} · Row {1}, LED {2}{3}", hk.Label, hk.Row + 1, hk.ColStart + 1,
                            hk.ColEnd > hk.ColStart ? ("–" + (hk.ColEnd + 1)) : ""));
                    }
                    else
                    {
                        KeyHovered("");
                    }
                }
                InvalidateVisual();
            }
            if (_painting && idx >= 0 && idx != _lastPaintedIdx) ApplyToolAt(idx, _erasing);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { base.OnMouseLeftButtonUp(e); EndStroke(); }
        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { base.OnMouseRightButtonUp(e); EndStroke(); }
        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverIdx = -1;
            if (KeyHovered != null) KeyHovered("");
            InvalidateVisual();
        }

        private void EndStroke()
        {
            if (!_painting) return;
            _painting = false;
            _erasing = false;
            _lastPaintedIdx = -1;
            ReleaseMouseCapture();
            if (MatrixChanged != null) MatrixChanged();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (ActualWidth < 40 || ActualHeight < 40) return;

            // Anodized dark aluminum deck bezel
            Pen deckBorder = new Pen(Theme.BorderBrush, 1.0);
            deckBorder.Freeze();
            dc.DrawRoundedRectangle(Theme.BgInput, deckBorder, new Rect(0.5, 0.5, ActualWidth - 1.0, ActualHeight - 1.0), 12, 12);

            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            double unitW = Math.Max(16.0, (ActualWidth - DeckPad * 2.0) / TotalUnits);
            double fontSize = Math.Max(7.5, Math.Min(10.5, unitW * 0.23));

            for (int i = 0; i < _keys.Count; i++)
            {
                KeyCapDef k = _keys[i];
                Rect rect = GetKeyRect(k, ActualWidth, ActualHeight);
                byte r = _matrix[k.Row, k.ColStart, 0];
                byte g = _matrix[k.Row, k.ColStart, 1];
                byte b = _matrix[k.Row, k.ColStart, 2];
                bool isLit = (r + g + b) > 30;
                bool isHovered = (i == _hoverIdx);
                bool isSelected = (i == _selectedIdx);

                Color glow = Color.FromRgb(r, g, b);
                SolidColorBrush fill = CreateFrozenBrush(Theme.IsLightMode
                    ? Color.FromRgb((byte)(228 + (r - 228) / 4), (byte)(234 + (g - 234) / 4), (byte)(231 + (b - 231) / 4))
                    : Color.FromRgb((byte)(16 + r / 7), (byte)(20 + g / 7), (byte)(19 + b / 7)));
                Pen border = isHovered
                    ? HoverPen
                    : (isSelected
                        ? CreateFrozenPen(isLit ? glow : Colors.White, 1.7)
                        : CreateFrozenPen(isLit ? Color.FromArgb(200, r, g, b) : Color.FromRgb(48, 58, 53), isLit ? 1.15 : 0.9));
                dc.DrawRoundedRectangle(fill, border, rect, 5.0, 5.0);

                if (isLit && rect.Height > 14 && rect.Width > 10)
                {
                    SolidColorBrush glowBar = CreateFrozenBrush(Color.FromArgb(215, r, g, b));
                    dc.DrawRoundedRectangle(glowBar, null, new Rect(rect.X + 4.5, rect.Bottom - 3.3, Math.Max(2, rect.Width - 9), 2.1), 1.0, 1.0);
                }

                Brush textBrush = isLit
                    ? (Theme.IsLightMode ? Theme.TextMain : CreateFrozenBrush(glow))
                    : DimTextBrush;
                FormattedText ft = new FormattedText(k.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    KeyTypeface, k.Label.Length >= 5 ? Math.Max(7.0, fontSize - 1.0) : fontSize, textBrush, dpi);
                ft.MaxTextWidth = Math.Max(4.0, rect.Width - 3.0);
                ft.Trimming = TextTrimming.CharacterEllipsis;
                dc.DrawText(ft, new Point(rect.X + (rect.Width - ft.Width) / 2.0, rect.Y + (rect.Height - ft.Height) / 2.0 - 0.8));
            }
        }
    }
}
