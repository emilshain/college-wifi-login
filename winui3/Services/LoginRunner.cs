using System;
using System.Threading.Tasks;
using CollegeWifiLogin.Models;

namespace CollegeWifiLogin.Services
{
    public static class LoginRunner
    {
        public static async Task RunAsync(bool quiet = false)
        {
            if (await LoginService.HasInternetAsync())
            {
                if (await LoginService.PortalReachableAsync())
                    StateService.Write("connected", "Online on college Wi-Fi");
                else
                    StateService.Write("online", "Online on another network");
                return;
            }
            StateService.Write("trying", "Waiting for the college portal");
            for (int i = 0; i < 20; i++)
            {
                if (await LoginService.PortalReachableAsync()) break;
                await Task.Delay(3000);
            }
            if (!await LoginService.PortalReachableAsync())
            {
                StateService.Write("inactive", "Not on a college network");
                return;
            }
            var accounts = AccountService.Load();
            if (accounts.Count == 0)
            {
                StateService.Write("failed", "No accounts saved");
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
                StateService.Write("connected", "Connected to college Wi-Fi");
            else
                StateService.Write("failed", "All accounts failed");
        }
    }
}