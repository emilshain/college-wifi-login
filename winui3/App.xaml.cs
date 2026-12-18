using System;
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
            if (Array.IndexOf(cmd, "--tray") >= 0)
            {
                var stateFile = System.IO.Path.Combine(AppContext.BaseDirectory, "state.json");
                TrayService.Start(stateFile);
                System.Windows.Forms.Application.Run(); // message loop for NotifyIcon
                return;
            }
            var window = new MainWindow();
            window.Activate();
        }
    }
}