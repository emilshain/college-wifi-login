using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Windows.Forms;

namespace CollegeWifiLogin.Services
{
    public static class TrayService
    {
        private static NotifyIcon _icon;
        private static System.Windows.Forms.Timer _timer;
        private static string _stateFile;

        // Runs a Windows Forms message loop on its own thread so the tray icon
        // works inside the WinUI app process. Start is called once per process.
        public static void Start(string stateFile, Action onShow, Action onLogin)
        {
            _stateFile = stateFile;
            var thread = new Thread(() =>
            {
                if (_icon != null) return;
                _icon = new NotifyIcon
                {
                    Visible = true,
                    Text = "College Wi-Fi: inactive",
                    Icon = MakeIcon(Color.Gray, "inactive"),
                };
                var menu = new ContextMenuStrip();
                menu.Items.Add("Try login now", null, (s, e) => onLogin?.Invoke());
                menu.Items.Add("Setup...", null, (s, e) => onShow?.Invoke());
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("Exit", null, (s, e) =>
                {
                    // Exit ends this process and any other app process that may exist.
                    try
                    {
                        foreach (var p in Process.GetProcessesByName("CollegeWifiLogin"))
                        {
                            if (p.Id == Environment.ProcessId) continue;
                            try { p.Kill(); } catch { }
                        }
                    }
                    catch { }
                    try { _timer?.Stop(); } catch { }
                    try { _icon.Visible = false; _icon.Dispose(); } catch { }
                    Environment.Exit(0);
                });
                _icon.ContextMenuStrip = menu;

                _timer = new System.Windows.Forms.Timer { Interval = 1000 };
                _timer.Tick += (s, e) => Refresh();
                _timer.Start();
                Refresh();
                Application.Run();
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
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
                    _icon.Icon = MakeIcon(color, state ?? "inactive");
                    _icon.Text = ("College Wi-Fi: " + (state ?? "inactive")).Substring(0, Math.Min(63, ("College Wi-Fi: " + (state ?? "inactive")).Length));
                }
            }
            catch { }
        }

        private static Icon MakeIcon(Color color, string state)
        {
            var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using var b = new SolidBrush(color);
                g.FillEllipse(b, 2, 2, 28, 28);
                using var w = new SolidBrush(Color.White);
                using var pen = new Pen(Color.White, 3);
                if (state == "connected")
                {
                    g.DrawLines(pen, new[] { new Point(8, 17), new Point(13, 22), new Point(24, 10) });
                }
                else if (state == "online")
                {
                    g.FillEllipse(w, 12, 12, 8, 8);
                }
                else if (state == "failed")
                {
                    g.DrawLine(pen, 10, 10, 22, 22);
                    g.DrawLine(pen, 22, 10, 10, 22);
                }
                else if (state == "trying")
                {
                    for (int x = 9; x <= 23; x += 7)
                        g.FillEllipse(w, x - 2, 14, 4, 4);
                }
                else // inactive: pause bars
                {
                    g.FillRectangle(w, 11, 9, 4, 14);
                    g.FillRectangle(w, 17, 9, 4, 14);
                }
            }
            return Icon.FromHandle(bmp.GetHicon());
        }
    }
}
