using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CollegeWifiLogin.Services
{
    public static class TrayService
    {
        private static NotifyIcon _icon;
        private static System.Windows.Forms.Timer _timer;
        private static string _stateFile;
        private static string _lastState;
        private static string _lastText;
        private static bool _promoted;
        private static readonly Dictionary<string, Icon> Icons = new Dictionary<string, Icon>();

        // Runs a Windows Forms message loop on its own thread so the tray icon
        // works inside the WinUI app process. Start is called once per process.
        public static void Start(string stateFile, Action onShow, Action onLogin)
        {
            _stateFile = stateFile;
            var thread = new Thread(() =>
            {
                if (_icon != null) return;
                // On Windows 11 new tray icons go to the hidden overflow area.
                // Promote this icon so it is always visible in the tray.
                EnsurePromoted();
                _icon = new NotifyIcon
                {
                    Visible = true,
                    Text = "College Wi-Fi: inactive",
                    Icon = GetIcon("inactive"),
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
                    try { _icon.Visible = false; } catch { }
                    // End at once. Disposing the icon or shutting down WinUI
                    // from this thread makes the exit slow.
                    try { Process.GetCurrentProcess().Kill(); } catch { }
                    Environment.Exit(0);
                });
                _icon.ContextMenuStrip = menu;

                _timer = new System.Windows.Forms.Timer { Interval = 500 };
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
                if (string.IsNullOrWhiteSpace(state)) state = "inactive";
                if (_icon == null) return;
                if (!_promoted) EnsurePromoted();

                // Only update the tray when the state or tooltip text changes.
                if (state != _lastState)
                {
                    _icon.Icon = GetIcon(state);
                    _lastState = state;
                }
                var text = string.IsNullOrWhiteSpace(msg)
                    ? "College Wi-Fi: " + state
                    : "College Wi-Fi: " + state + " - " + msg;
                if (text.Length > 63) text = text.Substring(0, 63);
                if (text != _lastText)
                {
                    _icon.Text = text;
                    _lastText = text;
                }
            }
            catch { }
        }

        private static void EnsurePromoted()
        {
            if (_promoted) return;
            try
            {
                var exe = Environment.ProcessPath;
                if (string.IsNullOrEmpty(exe)) return;
                using var root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings", true);
                if (root == null) return;
                bool found = false;
                foreach (var name in root.GetSubKeyNames())
                {
                    using var k = root.OpenSubKey(name, true);
                    if (k == null) continue;
                    var path = k.GetValue("ExecutablePath") as string;
                    if (string.IsNullOrEmpty(path)) continue;
                    if (!string.Equals(path, exe, StringComparison.OrdinalIgnoreCase)) continue;
                    found = true;
                    if (!(k.GetValue("IsPromoted") is int v && v == 1))
                        k.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                }
                // Explorer creates the key when the icon first appears, so keep
                // trying until the key exists.
                if (found) _promoted = true;
            }
            catch { }
        }

        private static Icon GetIcon(string state)
        {
            if (Icons.TryGetValue(state, out var icon)) return icon;
            Color color = state switch
            {
                "connected" => Color.Green,
                "online" => Color.DodgerBlue,
                "trying" => Color.Orange,
                "failed" => Color.Red,
                _ => Color.Gray,
            };
            icon = MakeIcon(color, state);
            Icons[state] = icon;
            return icon;
        }

        private static Icon MakeIcon(Color color, string state)
        {
            using var bmp = new Bitmap(32, 32);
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
