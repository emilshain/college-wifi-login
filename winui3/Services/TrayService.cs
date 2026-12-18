using System;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Timers;
using System.Windows.Forms;

namespace CollegeWifiLogin.Services
{
    public static class TrayService
    {
        private static NotifyIcon _icon;
        private static System.Timers.Timer _timer;
        private static string _stateFile;

        public static void Start(string stateFile)
        {
            _stateFile = stateFile;
            if (_icon != null) return;
            _icon = new NotifyIcon
            {
                Visible = true,
                Text = "College Wi-Fi: inactive",
                Icon = MakeIcon(Color.Gray),
            };
            var menu = new ContextMenuStrip();
            menu.Items.Add("Try login now", null, (s, e) => { });
            menu.Items.Add("Setup...", null, (s, e) => { });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, (s, e) => { _icon.Visible = false; Application.Exit(); });
            _icon.ContextMenuStrip = menu;

            _timer = new System.Timers.Timer(1000);
            _timer.Elapsed += (s, e) => Refresh();
            _timer.Start();
            Refresh();
        }

        private static void Refresh()
        {
            try
            {
                if (!File.Exists(_stateFile)) return;
                var json = File.ReadAllText(_stateFile);
                using var doc = JsonDocument.Parse(json);
                var state = doc.RootElement.TryGetProperty("state", out var s) ? s.GetString() : "inactive";
                var msg = doc.RootElement.TryGetProperty("message", out var m) ? m.GetString() : "";
                Color color = state switch
                {
                    "connected" => Color.Green,
                    "online" => Color.DodgerBlue,
                    "trying" => Color.Orange,
                    "failed" => Color.Red,
                    _ => Color.Gray,
                };
                if (_icon != null)
                {
                    _icon.Icon = MakeIcon(color);
                    _icon.Text = ("College Wi-Fi: " + (state ?? "inactive")).Substring(0, Math.Min(63, ("College Wi-Fi: " + (state ?? "inactive")).Length));
                }
            }
            catch { }
        }

        private static Icon MakeIcon(Color color)
        {
            var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                using var b = new SolidBrush(color);
                g.FillEllipse(b, 1, 1, 14, 14);
            }
            return Icon.FromHandle(bmp.GetHicon());
        }
    }
}