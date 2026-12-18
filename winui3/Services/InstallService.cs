using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace CollegeWifiLogin.Services
{
    public static class InstallService
    {
        private const string TaskName = "CollegeWifiLogin";
        private const string TrayAutostartName = "CollegeWifiLoginTray";

        public static string ExePath => Path.Combine(AppContext.BaseDirectory, "CollegeWifiLogin.exe");

        public static bool TaskExists()
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe", "/Query /TN " + TaskName)
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                using var p = Process.Start(psi);
                p?.WaitForExit();
                return p?.ExitCode == 0;
            }
            catch { return false; }
        }

        public static bool RegisterScheduledTask()
        {
            var exe = ExePath;
            var workdir = AppContext.BaseDirectory;
            var user = Environment.UserDomainName + "\\" + Environment.UserName;
            var ps = $@"
$ErrorActionPreference='Stop'
$action = New-ScheduledTaskAction -Execute '{exe}' -Argument '--run-login' -WorkingDirectory '{workdir}'
$subNet = '<QueryList><Query Id=""0"" Path=""Microsoft-Windows-NetworkProfile/Operational""><Select Path=""Microsoft-Windows-NetworkProfile/Operational"">*[System[EventID=10000]]</Select></Query></QueryList>'
$cls = Get-CimClass -ClassName MSFT_TaskEventTrigger -Namespace Root/Microsoft/Windows/TaskScheduler
$tNet = New-CimInstance -CimClass $cls -ClientOnly -Property @{{Subscription=$subNet; Enabled=$true}}
$tTime = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(1) -RepetitionInterval (New-TimeSpan -Minutes 5) -RepetitionDuration (New-TimeSpan -Days 3650)
$principal = New-ScheduledTaskPrincipal -UserId '{user}' -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Minutes 5) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable
Register-ScheduledTask -TaskName '{TaskName}' -Action $action -Trigger $tNet,$tTime -Principal $principal -Settings $settings -Force | Out-Null
";
            return RunPowerShell(ps);
        }

        public static void RegisterTrayAutostart()
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            key?.SetValue(TrayAutostartName, $"\"{ExePath}\" --tray");
        }

        public static bool RunPowerShell(string script)
        {
            try
            {
                var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -EncodedCommand " + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script)))
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                };
                using var p = Process.Start(psi);
                p?.WaitForExit();
                return p?.ExitCode == 0;
            }
            catch { return false; }
        }

        public static void Uninstall()
        {
            try { Process.Start("schtasks.exe", $"/Delete /TN {TaskName} /F"); } catch { }
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
                key?.DeleteValue(TrayAutostartName, false);
            }
            catch { }
        }
    }
}