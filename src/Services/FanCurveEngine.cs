using System;
using System.Collections.Generic;
using BladeControl.Hardware;
using BladeControl.Models;

namespace BladeControl.Services
{
    public class FanCurveEngine
    {
        private readonly Action<string, string, bool> _logger;
        private int _lastAppliedRpm = -1;
        private double _lastTrackedTemp;
        private DateTime _lastApplyUtc = DateTime.MinValue;

        public int LastComputedRpm { get { return _lastAppliedRpm; } }

        public FanCurveEngine(Action<string, string, bool> logger)
        {
            _logger = logger;
        }

        public static int EvaluateTargetRpm(double tempC, List<FanCurvePoint> curve)
        {
            return EvaluateTargetRpm(tempC, curve, 2000, 5300);
        }

        public static int EvaluateTargetRpm(double tempC, List<FanCurvePoint> curve, int minRpm, int maxRpm)
        {
            if (curve == null || curve.Count == 0) return RoundRpm(3000, minRpm, maxRpm);
            List<FanCurvePoint> sorted = new List<FanCurvePoint>(curve);
            sorted.Sort(delegate(FanCurvePoint a, FanCurvePoint b) { return a.TemperatureC.CompareTo(b.TemperatureC); });

            if (tempC <= sorted[0].TemperatureC) return RoundRpm(sorted[0].TargetRpm, minRpm, maxRpm);
            if (tempC >= sorted[sorted.Count - 1].TemperatureC) return RoundRpm(sorted[sorted.Count - 1].TargetRpm, minRpm, maxRpm);

            for (int i = 0; i < sorted.Count - 1; i++)
            {
                FanCurvePoint p0 = sorted[i];
                FanCurvePoint p1 = sorted[i + 1];
                if (tempC >= p0.TemperatureC && tempC <= p1.TemperatureC)
                {
                    double span = Math.Max(1.0, p1.TemperatureC - p0.TemperatureC);
                    double ratio = (tempC - p0.TemperatureC) / span;
                    double rpm = p0.TargetRpm + ratio * (p1.TargetRpm - p0.TargetRpm);
                    return RoundRpm((int)Math.Round(rpm), minRpm, maxRpm);
                }
            }
            return RoundRpm(3200, minRpm, maxRpm);
        }

        public void Tick(TelemetrySnapshot snap, AppSettings settings, RazerHidController razer)
        {
            if (snap == null || settings == null || razer == null || !settings.CustomFanCurveEnabled) return;

            double tracked = settings.CurveTracksGpuTemp
                ? Math.Max(snap.Gpu.TemperatureC, snap.Cpu.TemperatureC * 0.92)
                : Math.Max(snap.Cpu.TemperatureC, snap.Gpu.TemperatureC * 0.95);

            int minRpm = razer.Capabilities.MinFanRpm;
            int maxRpm = razer.Capabilities.MaxFanRpm;
            int targetRpm = EvaluateTargetRpm(tracked, settings.CustomFanCurve, minRpm, maxRpm);

            bool tempChanged = Math.Abs(tracked - _lastTrackedTemp) >= 3.0;
            bool rpmChanged = Math.Abs(targetRpm - _lastAppliedRpm) >= 200;
            bool cooldownElapsed = (DateTime.UtcNow - _lastApplyUtc).TotalSeconds >= 3.0;

            if (_lastAppliedRpm < 0 || (cooldownElapsed && (tempChanged || rpmChanged)))
            {
                if (targetRpm != _lastAppliedRpm)
                {
                    razer.SetManualFanRpm(targetRpm);
                    _lastAppliedRpm = targetRpm;
                    _lastTrackedTemp = tracked;
                    _lastApplyUtc = DateTime.UtcNow;
                    if (_logger != null)
                        _logger("FAN-CURVE", string.Format("Thermal {0:F1} C -> Adjusted Blade fans to {1} RPM", tracked, targetRpm), false);
                }
            }
        }

        public void Reset()
        {
            _lastAppliedRpm = -1;
            _lastApplyUtc = DateTime.MinValue;
        }

        private static int RoundRpm(int rpm, int minRpm, int maxRpm)
        {
            if (rpm < minRpm) rpm = minRpm;
            if (rpm > maxRpm) rpm = maxRpm;
            return ((rpm + 50) / 100) * 100;
        }
    }
}
