using System;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using CollegeWifiLogin.Services;
using Microsoft.UI.Xaml;
using WinRT.Interop;

namespace CollegeWifiLogin
{
    public partial class App : Microsoft.UI.Xaml.Application
    {
        // One app process per user session. It owns both the tray icon and the
        // setup window, so no duplicate processes can run.
        private const string InstanceMutexName = "CollegeWifiLoginInstance";
        public const string ShowEventName = "CollegeWifiLoginShow";
        public const string RunLoginEventName = "CollegeWifiLoginRunLogin";
        private Mutex _instanceMutex;
        private EventWaitHandle _showEvent;
        private EventWaitHandle _runLoginEvent;
        private MainWindow _window;

        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

        public App()
        {
            InitializeComponent();
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            var cmd = Environment.GetCommandLineArgs();
            bool runLogin = Array.IndexOf(cmd, "--run-login") >= 0;
            bool trayOnly = Array.IndexOf(cmd, "--tray") >= 0;
            if (Array.IndexOf(cmd, "--uninstall") >= 0)
            {
                InstallService.Uninstall();
                try { Microsoft.UI.Xaml.Application.Current.Exit(); } catch { }
                Environment.Exit(0);
            }

            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            _runLoginEvent = new EventWaitHandle(false, EventResetMode.AutoReset, RunLoginEventName);
            _instanceMutex = new Mutex(true, InstanceMutexName, out bool isFirst);
            if (!isFirst)
            {
                // Another process is the app host. Ask it to act, then stop.
                try
                {
                    if (runLogin) _runLoginEvent.Set();
                    else if (!trayOnly) _showEvent.Set();
                }
                catch { }
                try { Microsoft.UI.Xaml.Application.Current.Exit(); } catch { }
                Environment.Exit(0);
            }

            _window = new MainWindow();
            _window.Activate();
            bool headless = runLogin || trayOnly;
            if (headless)
            {
                // Scheduled login and tray autostart start with the tray icon only.
                try
                {
                    var hwnd = WindowNative.GetWindowHandle(_window);
                    ShowWindow(hwnd, 0); // SW_HIDE
                }
                catch { }
            }

            // The tray icon is always shown while this process runs.
            var stateFile = System.IO.Path.Combine(AppContext.BaseDirectory, "state.json");
            TrayService.Start(
                stateFile,
                onShow: () => _window?.DispatcherQueue.TryEnqueue(() =>
                {
                    try
                    {
                        var hwnd = WindowNative.GetWindowHandle(_window);
                        ShowWindow(hwnd, 9); // SW_RESTORE
                        SetForegroundWindow(hwnd);
                    }
                    catch { }
                }),
                onLogin: () => LoginRunner.RunInBackground());

            StartWindowListeners(_window);

            // Live detection: the tray state follows the network without waiting
            // for the scheduled task. Network changes also trigger an immediate check.
            LoginRunner.StartMonitor();
            try
            {
                NetworkChange.NetworkAvailabilityChanged += (s, e) => LoginRunner.RunInBackground();
                NetworkChange.NetworkAddressChanged += (s, e) => LoginRunner.RunInBackground();
            }
            catch { }

            if (runLogin)
                LoginRunner.RunInBackground();

            if (!headless)
                _window.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _window.FitToContent());
        }

        // A new launch asks the host to show the window. A scheduled login asks
        // the host to run a login. Either way, no second app process stays alive.
        private void StartWindowListeners(MainWindow window)
        {
            try
            {
                var hwnd = WindowNative.GetWindowHandle(window);
                var thread = new Thread(() =>
                {
                    var handles = new WaitHandle[] { _showEvent, _runLoginEvent };
                    while (true)
                    {
                        int i = WaitHandle.WaitAny(handles);
                        if (i == 0)
                        {
                            window.DispatcherQueue.TryEnqueue(() =>
                            {
                                try
                                {
                                    ShowWindow(hwnd, 9); // SW_RESTORE
                                    SetForegroundWindow(hwnd);
                                }
                                catch { }
                            });
                        }
                        else if (i == 1)
                        {
                            LoginRunner.RunInBackground();
                        }
                    }
                })
                { IsBackground = true };
                thread.Start();
            }
            catch { }
        }
    }
}
