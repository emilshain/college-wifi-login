using System;
using System.Threading;
using System.Threading.Tasks;
using CollegeWifiLogin.Models;

namespace CollegeWifiLogin.Services
{
    public static class LoginRunner
    {
        // Only one check or login runs at a time. Other requests are skipped, never
        // queued and never run in a second process.
        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
        private static readonly TimeSpan LoginRetryDelay = TimeSpan.FromSeconds(60);
        private static readonly int MonitorIntervalMs = 5000;
        private static DateTime _nextLoginAllowed = DateTime.MinValue;
        private static CancellationTokenSource _monitorCts;

        // Starts the live state monitor in the app process. It checks the network
        // every few seconds, so the tray state changes without waiting for the
        // scheduled task.
        public static void StartMonitor()
        {
            if (_monitorCts != null) return;
            _monitorCts = new CancellationTokenSource();
            var ct = _monitorCts.Token;
            _ = Task.Run(async () =>
            {
                while (!ct.IsCancellationRequested)
                {
                    try { await CheckAsync(allowBackoff: true); } catch { }
                    try { await Task.Delay(MonitorIntervalMs, ct); } catch { break; }
                }
            });
        }

        // Manual login (tray menu, window button, network change, scheduled task).
        // It always tries the accounts, even during the failure backoff.
        public static void RunInBackground()
        {
            _ = Task.Run(async () =>
            {
                try { await CheckAsync(allowBackoff: false, waitForGate: true); } catch { }
            });
        }

        public static async Task RunAsync(bool quiet = false)
        {
            await CheckAsync(allowBackoff: false, waitForGate: true);
        }

        private static async Task CheckAsync(bool allowBackoff, bool waitForGate = false)
        {
            // Manual requests wait so a click during a monitor check still runs.
            // Monitor checks skip when a login is already in progress.
            if (waitForGate) await Gate.WaitAsync();
            else if (!Gate.Wait(0)) return;
            try
            {
                if (await LoginService.HasInternetAsync())
                {
                    _nextLoginAllowed = DateTime.MinValue;
                    if (await LoginService.PortalReachableAsync())
                        StateService.Write("connected", "Online on college Wi-Fi");
                    else
                        StateService.Write("online", "Online on another network");
                    return;
                }

                if (!await LoginService.PortalReachableAsync())
                {
                    _nextLoginAllowed = DateTime.MinValue;
                    StateService.Write("inactive", "Not on a college network");
                    return;
                }

                // Portal is reachable but there is no internet. Try the accounts.
                if (allowBackoff && DateTime.UtcNow < _nextLoginAllowed)
                    return; // keep the "failed" state until the retry delay ends

                StateService.Write("trying", "Waiting for the college portal");
                var accounts = AccountService.Load();
                if (accounts.Count == 0)
                {
                    StateService.Write("failed", "No accounts saved");
                    _nextLoginAllowed = DateTime.UtcNow + LoginRetryDelay;
                    return;
                }
                bool success = false;
                for (int i = 0; i < accounts.Count; i++)
                {
                    var a = accounts[i];
                    StateService.Write("trying", $"Trying {a.Username} ({i + 1} of {accounts.Count})");
                    if (await LoginService.TryLoginAsync(a.Username, a.Password))
                    {
                        success = true;
                        break;
                    }
                }
                if (success)
                {
                    _nextLoginAllowed = DateTime.MinValue;
                    StateService.Write("connected", "Connected to college Wi-Fi");
                }
                else
                {
                    _nextLoginAllowed = DateTime.UtcNow + LoginRetryDelay;
                    StateService.Write("failed", "All accounts failed");
                }
            }
            finally
            {
                Gate.Release();
            }
        }
    }
}
