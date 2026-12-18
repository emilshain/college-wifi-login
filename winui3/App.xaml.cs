using System;
using System.Diagnostics;
using System.Windows.Forms;
using CollegeWifiLogin.Services;
using Microsoft.UI.Xaml;

namespace CollegeWifiLogin
{
    public partial class App : Microsoft.UI.Xaml.Application
    {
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
                var stateFile = System.IO.Path.Combine(AppContext.BaseDirectory, "state.json");
                TrayService.Start(stateFile);
                System.Windows.Forms.Application.Run();
                return;
            }
            var window = new MainWindow();
            window.Activate();
            window.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                try
                {
                    var fe = window.Content as Microsoft.UI.Xaml.FrameworkElement;
                    if (fe == null) return;
                    fe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                    int w = (int)Math.Ceiling(fe.DesiredSize.Width);
                    int h = (int)Math.Ceiling(fe.DesiredSize.Height);
                    if (w > 0 && h > 0)
                    {
                        try { window.AppWindow.ResizeClient(new Windows.Graphics.SizeInt32(w, h)); }
                        catch { window.AppWindow.Resize(new Windows.Graphics.SizeInt32(w, h + 40)); }
                    }
                }
                catch { }
            });
        }
    }
}