using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace CollegeWifiLogin.Services
{
    public static class LoginService
    {
        private const string Portal = "http://172.16.16.16:8090";
        private const string LoginUrl = Portal + "/login.xml";
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

        private static async Task<HttpResponseMessage> GetQuickAsync(string url, int seconds)
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
            return await Http.GetAsync(url, cts.Token);
        }

        public static async Task<bool> HasInternetAsync()
        {
            try
            {
                var r = await GetQuickAsync("http://connectivitycheck.gstatic.com/generate_204", 4);
                return r.StatusCode == System.Net.HttpStatusCode.NoContent;
            }
            catch { return false; }
        }

        public static async Task<bool> PortalReachableAsync()
        {
            try { await GetQuickAsync(Portal, 3); return true; }
            catch { return false; }
        }

        public static async Task<bool> TryLoginAsync(string user, string password)
        {
            var content = new FormUrlEncodedContent(new[]
            {
                new KeyValuePair<string,string>("mode", "191"),
                new KeyValuePair<string,string>("username", user),
                new KeyValuePair<string,string>("password", password),
                new KeyValuePair<string,string>("a", DateTimeOffset.Now.ToUnixTimeMilliseconds().ToString()),
                new KeyValuePair<string,string>("producttype", "0"),
            });
            try
            {
                var r = await Http.PostAsync(LoginUrl, content);
                var text = await r.Content.ReadAsStringAsync();
                if (text.Contains("LIVE")) return true;
                // The internet connection can take a moment to come up after login.
                for (int i = 0; i < 3; i++)
                {
                    if (await HasInternetAsync()) return true;
                    await Task.Delay(1000);
                }
                return false;
            }
            catch { return false; }
        }
    }
}
