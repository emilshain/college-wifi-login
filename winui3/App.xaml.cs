using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using CollegeWifiLogin.Services;
using Microsoft.UI.Xaml;

namespace CollegeWifiLogin
{
    public partial class App : Microsoft.UI.Xaml.Application
    {
        // One tray process per user session. The main window starts a tray process
        // when it is not running (for example after the installer restart or after
        // the user clicked Exit in the tray menu).
        private const string TrayMutexName = "CollegeWifiLoginTray";
        // One main window per user session. A second launch focuses the open window.
        private const string WindowMutexName = "CollegeWifiLoginMainWindow";
        private Mutex _trayMutex;
        private Mutex _windowMutex;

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
            _windowMutex = new Mutex(true, WindowMutexName, out bool firstWindow);
            if (!firstWindow)
            {
                FocusExistingWindow();
                try { Microsoft.UI.Xaml.Application.Current.Exit(); } catch { }
                Environment.Exit(0);
            }
            var window = new MainWindow();
            window.Activate();
            EnsureTray();
            window.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => window.FitToContent());
        }

        private static void FocusExistingWindow()
        {
            try
            {
                foreach (var p in Process.GetProcessesByName("CollegeWifiLogin"))
                {
                    if (p.Id == Environment.ProcessId) continue;
                    var h = p.MainWindowHandle;
                    if (h == IntPtr.Zero) continue;
                    ShowWindow(h, 9); // SW_RESTORE
                    SetForegroundWindow(h);
                    break;
                }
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
