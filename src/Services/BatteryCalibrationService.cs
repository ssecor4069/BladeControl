using System;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;
using BladeControl.Hardware;
using BladeControl.Models;

namespace BladeControl.Services
{
    public class BatteryCalibrationService : IDisposable
    {
        private const uint ES_CONTINUOUS = 0x80000000;
        private const uint ES_SYSTEM_REQUIRED = 0x00000001;
        private const uint ES_DISPLAY_REQUIRED = 0x00000002;

        private readonly Action<string, string, bool> _logger;
        private readonly Action<string, string> _notifier;
        private BatteryCalibrationStage _stage = BatteryCalibrationStage.Idle;
        private bool _savedBhoEnabled;
        private int _savedBhoThreshold = 80;
        private BladePerformanceMode _savedPerfMode;
        private int _savedRefreshHz = 240;
        private int _savedBrightnessPct = 75;
        private double _startFullCapacityWh;
        private double _endFullCapacityWh;
        private double _startHealthPct;
        private double _endHealthPct;
        private DateTime _startedUtc;
        private DateTime _stageEnteredUtc;
        private bool _dischargeStageConfigured;
        private bool _rechargeStageConfigured;
        private bool _steadyDischargeAssist = true;
        private volatile bool _dischargeWorkerRunning;
        private bool _awakeLockActive;

        public BatteryCalibrationStage Stage { get { return _stage; } }
        public bool IsRunning { get { return _stage != BatteryCalibrationStage.Idle && _stage != BatteryCalibrationStage.Completed; } }
        public bool SteadyDischargeAssist
        {
            get { return _steadyDischargeAssist; }
            set
            {
                _steadyDischargeAssist = value;
                if (!value) StopDischargeWorker();
            }
        }
        public double StartFullCapacityWh { get { return _startFullCapacityWh; } }
        public double EndFullCapacityWh { get { return _endFullCapacityWh; } }
        public double StartHealthPct { get { return _startHealthPct; } }
        public double EndHealthPct { get { return _endHealthPct; } }
        public TimeSpan Elapsed { get { return _stage == BatteryCalibrationStage.Idle ? TimeSpan.Zero : (DateTime.UtcNow - _startedUtc); } }

        public BatteryCalibrationService(Action<string, string, bool> logger, Action<string, string> notifier)
        {
            _logger = logger;
            _notifier = notifier;
        }

        private void Log(string msg, bool warn)
        {
            if (_logger != null) _logger("BATT-CAL", msg, warn);
        }

        private void Notify(string title, string body)
        {
            try { SystemSounds.Asterisk.Play(); } catch { }
            if (_notifier != null) _notifier(title, body);
        }

        public bool ToggleAutomatedCalibration(BatteryTelemetry currentBattery, RazerHidController razer, DisplayController display)
        {
            if (IsRunning) CancelCalibration(razer, display);
            else StartCalibration(currentBattery, razer, display);
            return IsRunning;
        }

        public void StartCalibration(BatteryTelemetry currentBattery, RazerHidController razer, DisplayController display)
        {
            if (currentBattery == null || !currentBattery.Present)
            {
                Log("No physical battery detected for calibration.", true);
                return;
            }
            _savedBhoEnabled = razer.IsBhoEnabled;
            _savedBhoThreshold = razer.BhoThresholdPct;
            _savedPerfMode = razer.CurrentPerformanceMode;
            _savedRefreshHz = display.GetCurrentDisplayMode().RefreshRateHz;
            _savedBrightnessPct = display.GetScreenBrightness();

            _startFullCapacityWh = currentBattery.FullChargedCapacityWh;
            _startHealthPct = currentBattery.HealthPct;
            _endFullCapacityWh = _startFullCapacityWh;
            _endHealthPct = _startHealthPct;
            _startedUtc = DateTime.UtcNow;
            _stageEnteredUtc = DateTime.UtcNow;
            _dischargeStageConfigured = false;
            _rechargeStageConfigured = false;

            if (razer.Capabilities.SupportsBho)
                razer.SetBatteryHealthOptimizer(false, 100);
            razer.SetPerformanceMode(BladePerformanceMode.Silent);
            if (display.SupportsInternalBrightness)
                display.SetScreenBrightness(Math.Min(50, _savedBrightnessPct));
            AcquireAwakeLock();
            _stage = BatteryCalibrationStage.ChargingTo100;

            Log(string.Format("Automated Battery Calibration STARTED (Baseline: {0:F2} Wh / {1:F1}% health). BHO paused, sleep lock ON.",
                _startFullCapacityWh, _startHealthPct), false);
            Notify("Battery Calibration Active", "Stage 1/3: Charging to 100% (BHO automatically paused).");
        }

        public void Tick(BatteryTelemetry b, RazerHidController razer, DisplayController display, SystemMonitorService sysMon)
        {
            if (!IsRunning || b == null || !b.Present) return;

            if (_stage == BatteryCalibrationStage.ChargingTo100)
            {
                if (b.IsPluggedIn && b.ChargePct >= 99 && (DateTime.UtcNow - _stageEnteredUtc).TotalSeconds >= 15.0)
                {
                    _stage = BatteryCalibrationStage.DischargingToLow;
                    _stageEnteredUtc = DateTime.UtcNow;
                    _dischargeStageConfigured = false;
                    Log("Stage 1 complete (100% charged). Unplug AC adapter to begin automated controlled discharge to 6%.", false);
                    Notify("Unplug AC Adapter", "Battery is at 100%. Unplug your charger to begin automated discharge to 6%.");
                }
            }
            else if (_stage == BatteryCalibrationStage.DischargingToLow)
            {
                if (!b.IsPluggedIn && !_dischargeStageConfigured)
                {
                    _dischargeStageConfigured = true;
                    razer.SetPerformanceMode(BladePerformanceMode.Balanced);
                    display.SetScreenBrightness(85);
                    if (_steadyDischargeAssist) StartDischargeWorker();
                    Log("AC unplugged -> Automated controlled discharge running (sleep locked, targeting 6%).", false);
                }
                else if (b.IsPluggedIn && _dischargeStageConfigured)
                {
                    StopDischargeWorker();
                }

                if (!b.IsPluggedIn && b.ChargePct <= 6)
                {
                    StopDischargeWorker();
                    _stage = BatteryCalibrationStage.RechargingTo100;
                    _stageEnteredUtc = DateTime.UtcNow;
                    _rechargeStageConfigured = false;
                    Log("Stage 2 complete (discharged to <=6%). Plug AC adapter back in for uninterrupted cool recharge to 100%.", false);
                    Notify("Plug In AC Adapter Now", "Battery reached 6%. Plug in your charger for uninterrupted recharge to 100%.");
                }
            }
            else if (_stage == BatteryCalibrationStage.RechargingTo100)
            {
                if (b.IsPluggedIn && !_rechargeStageConfigured)
                {
                    _rechargeStageConfigured = true;
                    StopDischargeWorker();
                    razer.SetPerformanceMode(BladePerformanceMode.Silent);
                    display.SetScreenBrightness(35);
                    Log("AC reconnected -> Automated cool recharge to 100% underway.", false);
                }
                if (b.IsPluggedIn && b.ChargePct >= 99 && (DateTime.UtcNow - _stageEnteredUtc).TotalSeconds >= 15.0)
                {
                    if (sysMon != null) sysMon.RefreshBatteryCapacities();
                    CompleteCalibration(b, razer, display);
                }
            }
        }

        public void AdvanceStageManually(BatteryTelemetry b, RazerHidController razer, DisplayController display)
        {
            if (_stage == BatteryCalibrationStage.ChargingTo100)
            {
                _stage = BatteryCalibrationStage.DischargingToLow;
                _stageEnteredUtc = DateTime.UtcNow;
                _dischargeStageConfigured = false;
                Log("Advanced to Stage 2: Automated Controlled Discharge (unplug AC adapter).", false);
            }
            else if (_stage == BatteryCalibrationStage.DischargingToLow)
            {
                StopDischargeWorker();
                _stage = BatteryCalibrationStage.RechargingTo100;
                _stageEnteredUtc = DateTime.UtcNow;
                _rechargeStageConfigured = false;
                Log("Advanced to Stage 3: Uninterrupted Recharge to 100% (plug AC in).", false);
            }
            else if (_stage == BatteryCalibrationStage.RechargingTo100)
            {
                CompleteCalibration(b, razer, display);
            }
        }

        private void CompleteCalibration(BatteryTelemetry b, RazerHidController razer, DisplayController display)
        {
            StopDischargeWorker();
            _endFullCapacityWh = b != null ? b.FullChargedCapacityWh : _startFullCapacityWh;
            _endHealthPct = b != null ? b.HealthPct : _startHealthPct;
            _stage = BatteryCalibrationStage.Completed;
            RestoreSystemState(razer, display);
            Log(string.Format("Automated Battery Calibration COMPLETE! Capacity: {0:F2} Wh -> {1:F2} Wh ({2:F1}% Health). Restored BHO & display settings.",
                _startFullCapacityWh, _endFullCapacityWh, _endHealthPct), false);
            Notify("Battery Calibration Complete!",
                string.Format("Full Charge Capacity: {0:F1} Wh ({1:F1}% Health). Previous BHO protection restored.", _endFullCapacityWh, _endHealthPct));
        }

        public void CancelCalibration(RazerHidController razer, DisplayController display)
        {
            StopDischargeWorker();
            if (_stage != BatteryCalibrationStage.Idle)
            {
                _stage = BatteryCalibrationStage.Idle;
                RestoreSystemState(razer, display);
                Log("Automated Battery Calibration stopped. All original BHO, display & sleep settings restored.", false);
            }
        }

        public string GetGuidanceText(BatteryTelemetry b)
        {
            int pct = b != null ? b.ChargePct : 0;
            bool ac = b != null && b.IsPluggedIn;
            string eta = (b != null && !string.IsNullOrEmpty(b.EstimatedLifeDisplay)) ? (" · ETA: " + b.EstimatedLifeDisplay) : "";

            switch (_stage)
            {
                case BatteryCalibrationStage.ChargingTo100:
                    return ac
                        ? string.Format("Stage 1/3 (Auto) — Charging to 100% ({0}% on AC{1}). BHO & sleep are paused; auto-advances when full.", pct, eta)
                        : string.Format("Stage 1/3 (Waiting for AC) — Plug in your AC adapter to charge to 100% (Currently {0}%).", pct);
                case BatteryCalibrationStage.DischargingToLow:
                    return ac
                        ? string.Format("Stage 2/3 (Action Needed) — Battery is full ({0}%). Unplug AC adapter now; BladeControl will automate discharge automatically.", pct)
                        : string.Format("Stage 2/3 (Auto) — Controlled discharge to 6% ({0}%{1}). Sleep locked; you will be alerted at 6%.", pct, eta);
                case BatteryCalibrationStage.RechargingTo100:
                    return ac
                        ? string.Format("Stage 3/3 (Auto) — Cool uninterrupted recharge to 100% ({0}%{1}). Original BHO & settings auto-restore when full.", pct, eta)
                        : string.Format("Stage 3/3 (Action Needed) — Low threshold reached ({0}%). Plug in AC adapter now for automated cool recharge to 100%.", pct);
                case BatteryCalibrationStage.Completed:
                    return string.Format("Calibration Complete! Capacity: {0:F2} Wh -> {1:F2} Wh ({2:F1}% Health). Restored BHO ({3}) and original display/power settings.",
                        _startFullCapacityWh, _endFullCapacityWh, _endHealthPct, _savedBhoEnabled ? (_savedBhoThreshold + "%") : "Off");
                default:
                    return "Click the Auto-Calibrate toggle to run a hands-free 100% -> 6% -> 100% fuel-gauge calibration. Automatically pauses BHO & sleep, adjusts brightness/power per stage, alerts you when to unplug/plug AC, and restores all settings when finished.";
            }
        }

        public int GetOverallProgressPct(BatteryTelemetry b)
        {
            int pct = b != null ? b.ChargePct : 0;
            switch (_stage)
            {
                case BatteryCalibrationStage.ChargingTo100: return Math.Max(5, (int)(pct * 0.30));
                case BatteryCalibrationStage.DischargingToLow: return 30 + (int)(((100 - Math.Max(6, pct)) / 94.0) * 40.0);
                case BatteryCalibrationStage.RechargingTo100: return 70 + (int)((pct / 100.0) * 30.0);
                case BatteryCalibrationStage.Completed: return 100;
                default: return 0;
            }
        }

        public string GenerateWindowsBatteryReport()
        {
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string file = Path.Combine(desktop, string.Format("BladeControl_Battery_Report_{0:yyyyMMdd_HHmmss}.html", DateTime.Now));
                ProcessStartInfo psi = new ProcessStartInfo("powercfg.exe", string.Format("/batteryreport /output \"{0}\"", file));
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                using (Process p = Process.Start(psi))
                {
                    p.WaitForExit(5000);
                }
                if (File.Exists(file))
                {
                    ProcessStartInfo openPsi = new ProcessStartInfo(file);
                    openPsi.UseShellExecute = true;
                    Process.Start(openPsi);
                    Log("Generated official Windows Battery Report: " + file, false);
                    return file;
                }
            }
            catch (Exception ex)
            {
                Log("Battery report generation notice: " + ex.Message, true);
            }
            return null;
        }

        private void StartDischargeWorker()
        {
            if (_dischargeWorkerRunning) return;
            _dischargeWorkerRunning = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                double acc = 1.0;
                while (_dischargeWorkerRunning)
                {
                    for (int i = 0; i < 40000 && _dischargeWorkerRunning; i++)
                        acc = Math.Sqrt(acc + i * 0.001);
                    Thread.Sleep(60);
                }
            });
        }

        private void StopDischargeWorker() { _dischargeWorkerRunning = false; }

        private void RestoreSystemState(RazerHidController razer, DisplayController display)
        {
            StopDischargeWorker();
            ReleaseAwakeLock();
            if (razer != null)
            {
                razer.SetPerformanceMode(_savedPerfMode);
                if (razer.Capabilities.SupportsBho)
                    razer.SetBatteryHealthOptimizer(_savedBhoEnabled, _savedBhoThreshold);
            }
            if (display != null)
            {
                if (display.SupportsInternalBrightness)
                    display.SetScreenBrightness(_savedBrightnessPct);
                display.SetRefreshRate(_savedRefreshHz);
            }
        }

        private void AcquireAwakeLock()
        {
            SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED);
            _awakeLockActive = true;
        }

        private void ReleaseAwakeLock()
        {
            if (_awakeLockActive)
            {
                SetThreadExecutionState(ES_CONTINUOUS);
                _awakeLockActive = false;
            }
        }

        public void Dispose()
        {
            StopDischargeWorker();
            ReleaseAwakeLock();
        }

        [DllImport("kernel32.dll")]
        private static extern uint SetThreadExecutionState(uint esFlags);
    }
}
