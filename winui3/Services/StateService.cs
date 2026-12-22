using System;
using System.IO;
using System.Text.Json;

namespace CollegeWifiLogin.Services
{
    public static class StateService
    {
        private static readonly object _lock = new object();
        private static string _lastState;
        private static string _lastMessage;

        private static string FilePath => System.IO.Path.Combine(AppContext.BaseDirectory, "state.json");

        public static void Write(string state, string message = "")
        {
            lock (_lock)
            {
                // Skip identical writes so the monitor does not rewrite the file
                // every few seconds when nothing changed.
                if (state == _lastState && message == _lastMessage && File.Exists(FilePath))
                    return;
                var data = new
                {
                    state,
                    message,
                    time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                };
                var tmp = FilePath + ".tmp";
                try
                {
                    File.WriteAllText(tmp, JsonSerializer.Serialize(data));
                    File.Move(tmp, FilePath, overwrite: true);
                    _lastState = state;
                    _lastMessage = message;
                }
                catch { }
            }
        }

        public static (string State, string Message) Read()
        {
            try
            {
                var json = File.ReadAllText(FilePath);
                using var doc = JsonDocument.Parse(json);
                var state = doc.RootElement.TryGetProperty("state", out var s) ? s.GetString() ?? "inactive" : "inactive";
                var msg = doc.RootElement.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "";
                return (state, msg);
            }
            catch { return ("inactive", ""); }
        }
    }
}
