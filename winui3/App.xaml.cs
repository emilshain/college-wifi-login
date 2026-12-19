using System;
using System.Diagnostics;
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
        // One tray process per user session. The main window starts a tray process
        // when it is not running (for example after the installer restart or after
        // the user clicked Exit in the tray menu).
        private const string TrayMutexName = "CollegeWifiLoginTray";
        // One main window per user session. A second launch shows the open window.
        private const string WindowMutexName = "CollegeWifiLoginMainWindow";
        public const string ShowEventName = "CollegeWifiLoginShow";
        public const string ExitEventName = "CollegeWifiLoginExit";
        private Mutex _trayMutex;
        private Mutex _windowMutex;
        private EventWaitHandle _showEvent;
        private EventWaitHandle _exitEvent;

        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

        public App()
        {
            InitializeComponent();
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            var cmd = Environment.GetCommandLineArgs();
            if (Array.IndexOf(cmd, "--run-login") >= 0)
            {
                System.Threading.Tasks.Task.Run(() => LoginRunner.RunAsync()).GetAwaiter().GetResult();
                try { Microsoft.UI.Xaml.Application.Current.Exit(); } catch { }
                Environment.Exit(0);
            }
            if (Array.IndexOf(cmd, "--uninstall") >= 0)
            {
                InstallService.Uninstall();
                try { Microsoft.UI.Xaml.Application.Current.Exit(); } catch { }
                Environment.Exit(0);
            }
            if (Array.IndexOf(cmd, "--tray") >= 0)
            {
                _trayMutex = new Mutex(true, TrayMutexName, out bool createdNew);
                if (!createdNew)
                {
                    try { Microsoft.UI.Xaml.Application.Current.Exit(); } catch { }
                    Environment.Exit(0);
                }
                var stateFile = System.IO.Path.Combine(AppContext.BaseDirectory, "state.json");
                TrayService.Start(stateFile);
                System.Windows.Forms.Application.Run();
                return;
            }
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
            _windowMutex = new Mutex(true, WindowMutexName, out bool firstWindow);
            if (!firstWindow)
            {
                // Ask the open window to show itself, then stop this second process.
                try { _showEvent.Set(); } catch { }
                try { Microsoft.UI.Xaml.Application.Current.Exit(); } catch { }
                Environment.Exit(0);
            }
            var window = new MainWindow();
            window.Activate();
            EnsureTray();
            StartWindowListeners(window);
            window.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => window.FitToContent());
        }

        // The window hides to the tray when it is closed. A background thread waits
        // for "show" requests (new launch or tray menu) and for the tray Exit menu.
        private void StartWindowListeners(MainWindow window)
        {
            try
            {
                var hwnd = WindowNative.GetWindowHandle(window);
                var thread = new Thread(() =>
                {
                    var handles = new WaitHandle[] { _showEvent, _exitEvent };
                    while (true)
                    {
                        int i = WaitHandle.WaitAny(handles);
                        if (i == 0)
                        {
                            window.DispatcherQueue.TryEnqueue(() =>
                            {
                                ShowWindow(hwnd, 9); // SW_RESTORE
                                SetForegroundWindow(hwnd);
                            });
                        }
                        else if (i == 1)
                        {
                            window.DispatcherQueue.TryEnqueue(() => Environment.Exit(0));
                        }
                    }
                })
                { IsBackground = true };
                thread.Start();
            }
            catch { }
        }

        private static void EnsureTray()
        {
            try
            {
                if (Mutex.TryOpenExisting(TrayMutexName, out var existing))
                {
                    existing.Dispose();
                    return;
                }
                Process.Start(new ProcessStartInfo(InstallService.ExePath, "--tray")
                {
                    UseShellExecute = false,
                    WorkingDirectory = AppContext.BaseDirectory,
                    CreateNoWindow = true,
                });
            }
            catch { }
        }
    }
}
