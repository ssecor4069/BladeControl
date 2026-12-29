using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using BladeControl.UI;

namespace BladeControl
{
    public static class Program
    {
        private static Mutex _singleInstanceMutex;
        private static int _uiErrorPromptActive;

        public static string CrashLogPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "BladeControl",
                    "crash.log");
            }
        }

        [STAThread]
        public static void Main(string[] args)
        {
            bool createdNew;
            _singleInstanceMutex = new Mutex(true, @"Local\BladeControl_RazerBlade15_SingleInstance", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show("BladeControl is already running in the background or system tray.",
                    "BladeControl", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            bool startMinimized = false;
            if (args != null)
            {
                foreach (string a in args)
                {
                    if (string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "/minimized", StringComparison.OrdinalIgnoreCase))
                    {
                        startMinimized = true;
                    }
                }
            }

            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                LogCrash("AppDomain.UnhandledException", e.ExceptionObject as Exception);
            };
            TaskScheduler.UnobservedTaskException += delegate(object sender, UnobservedTaskExceptionEventArgs e)
            {
                LogCrash("TaskScheduler.UnobservedTaskException", e.Exception);
                e.SetObserved();
            };

            try
            {
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.DispatcherUnhandledException += OnDispatcherUnhandledException;

                MainWindow win = new MainWindow();
                app.MainWindow = win;
                if (startMinimized)
                {
                    win.ShowInTaskbar = false;
                    win.WindowState = WindowState.Minimized;
                    win.Show();
                    win.Hide();
                    win.EnterBackgroundTrayMode();
                }
                else
                {
                    win.Show();
                }
                app.Run();
            }
            catch (Exception ex)
            {
                LogCrash("StartupException", ex);
                MessageBox.Show("BladeControl encountered an unexpected startup error:\n\n" + ex.Message +
                    "\n\nDetails were logged to:\n" + CrashLogPath,
                    "BladeControl Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                if (_singleInstanceMutex != null)
                {
                    try { _singleInstanceMutex.ReleaseMutex(); } catch { }
                    _singleInstanceMutex.Dispose();
                }
            }
        }

        private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            LogCrash("DispatcherUnhandledException", e.Exception);
            e.Handled = true;

            if (Interlocked.CompareExchange(ref _uiErrorPromptActive, 1, 0) != 0) return;
            try
            {
                MessageBoxResult res = MessageBox.Show(
                    "BladeControl encountered an unexpected UI error:\n\n" + e.Exception.Message +
                    "\n\nFull details were written to:\n" + CrashLogPath +
                    "\n\nClick OK to keep running, or Cancel to exit BladeControl.",
                    "BladeControl — Unexpected Error",
                    MessageBoxButton.OKCancel,
                    MessageBoxImage.Warning);
                if (res == MessageBoxResult.Cancel)
                {
                    Application.Current.Shutdown(1);
                }
            }
            finally
            {
                Interlocked.Exchange(ref _uiErrorPromptActive, 0);
            }
        }

        public static void LogCrash(string source, Exception ex)
        {
            try
            {
                string dir = Path.GetDirectoryName(CrashLogPath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string entry = string.Format(
                    "=== [{0:yyyy-MM-dd HH:mm:ss} UTC] {1} ==={2}{3}{2}{2}",
                    DateTime.UtcNow,
                    source,
                    Environment.NewLine,
                    ex != null ? ex.ToString() : "(null exception)");
                File.AppendAllText(CrashLogPath, entry);
            }
            catch { }
        }
    }
}
