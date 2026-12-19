using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;
using Microsoft.UI.Windowing;
using CollegeWifiLogin.Models;
using CollegeWifiLogin.Services;

namespace CollegeWifiLogin
{
    public sealed partial class MainWindow : Window
    {
        public ObservableCollection<Account> Accounts { get; } = new();

        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        private const int SW_HIDE = 0;

        public MainWindow()
        {
            InitializeComponent();
            try { this.AppWindow.Closing += OnWindowClosing; } catch { }
            StatusText.Visibility = Visibility.Collapsed;
            try { this.AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico")); } catch { }
            ApplyTitleBarColors();
            SetupMinWidth();
            AccountsList.ItemsSource = Accounts;
            foreach (var a in AccountService.Load())
                Accounts.Add(a);
            // Auto-login is the purpose of the app: register the scheduled task and tray
            // icon once (on first run) so the user does not have to click an install button.
            // Do not overwrite saved accounts here.
            try
            {
                if (!InstallService.TaskExists())
                {
                    InstallService.RegisterScheduledTask();
                    InstallService.RegisterTrayAutostart();
                }
            }
            catch { }
        }

        // Closing the window hides it to the tray. The process stays alive so the
        // tray icon and login keep working. Use Exit in the tray menu to quit.
        private void OnWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
        {
            args.Cancel = true;
            try
            {
                var hwnd = WindowNative.GetWindowHandle(this);
                ShowWindow(hwnd, SW_HIDE);
            }
            catch { }
        }

        // Size the window to fit the content. The account list stretches to fill the
        // window when the user resizes it, so cap the list height used for the first
        // fit (beyond that the list scrolls inside the stretched area).
        private const double ListFitCap = 260;

        public void FitToContent()
        {
            try
            {
                var fe = this.Content as Microsoft.UI.Xaml.FrameworkElement;
                if (fe == null) return;
                fe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                double listH = Math.Min(AccountsList.DesiredSize.Height, ListFitCap);
                double leftH = listH + SelectAllCheckBox.DesiredSize.Height + SelectAllCheckBox.Margin.Bottom;
                double rowH = Math.Max(leftH, RightPanel.DesiredSize.Height);
                double h = RootGrid.Padding.Top + RootGrid.Padding.Bottom
                    + TitleText.DesiredSize.Height + TitleText.Margin.Bottom + rowH;
                if (StatusText.Visibility == Visibility.Visible)
                    h += StatusText.DesiredSize.Height + StatusText.Margin.Top;
                int w = (int)Math.Ceiling(fe.DesiredSize.Width);
                int hi = (int)Math.Ceiling(h);
                UpdateMinHeight();
                if (w > 0 && hi > 0)
                {
                    try { this.AppWindow.ResizeClient(new Windows.Graphics.SizeInt32(w, hi)); }
                    catch { this.AppWindow.Resize(new Windows.Graphics.SizeInt32(w, hi + 40)); }
                }
            }
            catch { }
        }

        // Minimum window height: the right panel with the buttons that are shown
        // now, plus the title, padding and status text. This keeps every button
        // visible when the user shrinks the window.
        private void UpdateMinHeight()
        {
            try
            {
                RightPanel.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                double titleH = TitleText.DesiredSize.Height;
                if (titleH <= 0) titleH = 40;
                double h = RootGrid.Padding.Top + RootGrid.Padding.Bottom
                    + titleH + TitleText.Margin.Bottom
                    + RightPanel.DesiredSize.Height;
                if (StatusText.Visibility == Visibility.Visible)
                    h += StatusText.DesiredSize.Height + StatusText.Margin.Top;
                if (h > 0) _minHeightDip = Math.Ceiling(h);
            }
            catch { }
        }

        // Keep the window wide enough that the account names stay visible, and tall
        // enough that every button in the right panel stays visible.
        private const int MinWindowWidth = 456;
        private double _minHeightDip = 420;
        private const uint WM_GETMINMAXINFO = 0x0024;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MINMAXINFO
        {
            public POINT ptReserved, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize;
        }

        private delegate IntPtr SubclassProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr uIdSubclass, IntPtr dwRefData);
        [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, UIntPtr uIdSubclass, IntPtr dwRefData);
        [DllImport("comctl32.dll")] private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hWnd);

        private SubclassProc _minWidthProc;

        private void SetupMinWidth()
        {
            try
            {
                var hwnd = WindowNative.GetWindowHandle(this);
                _minWidthProc = MinWidthProc;
                SetWindowSubclass(hwnd, _minWidthProc, (UIntPtr)1, IntPtr.Zero);
            }
            catch { }
        }

        private IntPtr MinWidthProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr uIdSubclass, IntPtr dwRefData)
        {
            var result = DefSubclassProc(hWnd, msg, wParam, lParam);
            if (msg == WM_GETMINMAXINFO && lParam != IntPtr.Zero)
            {
                try
                {
                    var info = Marshal.PtrToStructure<MINMAXINFO>(lParam);
                    uint dpi = GetDpiForWindow(hWnd);
                    if (dpi == 0) dpi = 96;
                    int minW = (int)Math.Ceiling(MinWindowWidth * dpi / 96.0);
                    // _minHeightDip is the client height; add the title bar and border.
                    int minH = (int)Math.Ceiling((_minHeightDip + 40) * dpi / 96.0);
                    if (info.ptMinTrackSize.X < minW) info.ptMinTrackSize.X = minW;
                    if (info.ptMinTrackSize.Y < minH) info.ptMinTrackSize.Y = minH;
                    Marshal.StructureToPtr(info, lParam, false);
                }
                catch { }
            }
            return result;
        }

        // Match the title bar to the page background so it does not stand out.
        private void ApplyTitleBarColors()
        {
            try
            {
                var tb = this.AppWindow.TitleBar;
                var bg = ((Microsoft.UI.Xaml.Media.SolidColorBrush)RootGrid.Background).Color;
                bool dark = (bg.R + bg.G + bg.B) < 384;
                var fg = dark ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black;
                var hover = dark ? Windows.UI.Color.FromArgb(255, 40, 40, 40) : Windows.UI.Color.FromArgb(255, 230, 230, 230);
                var pressed = dark ? Windows.UI.Color.FromArgb(255, 50, 50, 50) : Windows.UI.Color.FromArgb(255, 220, 220, 220);
                tb.BackgroundColor = bg;
                tb.InactiveBackgroundColor = bg;
                tb.ForegroundColor = fg;
                tb.InactiveForegroundColor = Windows.UI.Color.FromArgb(255, 120, 120, 120);
                tb.ButtonBackgroundColor = bg;
                tb.ButtonInactiveBackgroundColor = bg;
                tb.ButtonForegroundColor = fg;
                tb.ButtonInactiveForegroundColor = Windows.UI.Color.FromArgb(255, 120, 120, 120);
                tb.ButtonHoverBackgroundColor = hover;
                tb.ButtonHoverForegroundColor = fg;
                tb.ButtonPressedBackgroundColor = pressed;
                tb.ButtonPressedForegroundColor = fg;
            }
            catch { }
        }

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(UsernameBox.Text)) return;
            Accounts.Add(new Account { Username = UsernameBox.Text, Password = PasswordBox.Password });
            UsernameBox.Text = "";
            PasswordBox.Password = "";
            SetStatus("Added. Click Save to store.");
            FitToContent();
        }

        private void ClearInputsIfFromSelection()
        {
            if (_inputsFromSelection && UsernameBox.Text == _filledUsername && PasswordBox.Password == _filledPassword)
            {
                UsernameBox.Text = "";
                PasswordBox.Password = "";
            }
            _inputsFromSelection = false;
        }

        private void Reveal_Click(object sender, RoutedEventArgs e)
        {
            bool show = PasswordBox.PasswordRevealMode != PasswordRevealMode.Visible;
            PasswordBox.PasswordRevealMode = show ? PasswordRevealMode.Visible : PasswordRevealMode.Hidden;
            RevealButton.Content = show ? "Hide" : "Show";
        }

        private void Update_Click(object sender, RoutedEventArgs e)
        {
            if (AccountsList.SelectedItems.Count != 1) return;
            var selected = (Account)AccountsList.SelectedItems[0];
            if (string.IsNullOrWhiteSpace(UsernameBox.Text))
            {
                SetStatus("Username cannot be empty.");
                return;
            }
            int idx = Accounts.IndexOf(selected);
            if (idx < 0) return;
            Accounts[idx] = new Account { Username = UsernameBox.Text, Password = PasswordBox.Password };
            _inputsFromSelection = false;
            AccountsList.SelectedItems.Clear();
            UsernameBox.Text = "";
            PasswordBox.Password = "";
            SetStatus("Updated. Click Save to store.");
            UpdateSelectionUi();
        }

        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            foreach (var a in AccountsList.SelectedItems.Cast<Account>().ToList())
                Accounts.Remove(a);
            UpdateSelectionUi();
            FitToContent();
        }

        private bool _inputsFromSelection;
        private bool _syncingSelectAll;
        private string _filledUsername = "";
        private string _filledPassword = "";

        private void SelectAll_Click(object sender, RoutedEventArgs e)
        {
            if (_syncingSelectAll) return;
            if (SelectAllCheckBox.IsChecked == true)
                AccountsList.SelectAll();
            else
                AccountsList.SelectedItems.Clear();
        }

        private void AccountsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (AccountsList.SelectedItems.Count == 1 && AccountsList.SelectedItems[0] is Account a)
            {
                UsernameBox.Text = a.Username;
                PasswordBox.Password = a.Password;
                _filledUsername = a.Username;
                _filledPassword = a.Password;
                _inputsFromSelection = true;
            }
            else
            {
                ClearInputsIfFromSelection();
            }
            UpdateSelectionUi();
        }

        private void UpdateSelectionUi()
        {
            int n = AccountsList.SelectedItems.Count;
            _syncingSelectAll = true;
            SelectAllCheckBox.IsChecked = n > 0 && n == Accounts.Count;
            _syncingSelectAll = false;
            var removeWanted = n > 0 ? Visibility.Visible : Visibility.Collapsed;
            var updateWanted = n == 1 ? Visibility.Visible : Visibility.Collapsed;
            var addWanted = n == 1 ? Visibility.Collapsed : Visibility.Visible;
            bool changed = RemoveButton.Visibility != removeWanted || UpdateButton.Visibility != updateWanted || AddButton.Visibility != addWanted;
            RemoveButton.Visibility = removeWanted;
            UpdateButton.Visibility = updateWanted;
            AddButton.Visibility = addWanted;
            if (changed) FitToContent();
        }

        private async void Import_Click(object sender, RoutedEventArgs e)
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".csv");
            var hwnd = WindowNative.GetWindowHandle(this);
            InitializeWithWindow.Initialize(picker, hwnd);
            var file = await picker.PickSingleFileAsync();
            if (file == null) return;
            try
            {
                var imported = ParseCsv(await FileIO.ReadTextAsync(file));
                foreach (var a in imported) Accounts.Add(a);
                SetStatus($"Imported {imported.Count} account(s). Click Save to store.");
            }
            catch (Exception ex) { SetStatus("Import failed: " + ex.Message); }
        }

        private async void Export_Click(object sender, RoutedEventArgs e)
        {
            var picker = new FileSavePicker();
            picker.SuggestedFileName = "accounts.csv";
            picker.FileTypeChoices.Add("CSV", new[] { ".csv" });
            var hwnd = WindowNative.GetWindowHandle(this);
            InitializeWithWindow.Initialize(picker, hwnd);
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;
            var lines = new[] { "username,password" }.Concat(Accounts.Select(a => $"{a.Username},{a.Password}"));
            await FileIO.WriteTextAsync(file, string.Join("\n", lines));
            SetStatus($"Exported {Accounts.Count} account(s).");
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            AccountService.Save(Accounts.ToList());
            // Accounts changed: re-register so the task uses the updated list (account
            // data is read from accounts.csv at run time, so registration is idempotent).
            InstallService.RegisterScheduledTask();
            InstallService.RegisterTrayAutostart();
            SetStatus("Saved.");
        }

        private async void TryLogin_Click(object sender, RoutedEventArgs e)
        {
            SetStatus("Running login...");
            await LoginRunner.RunAsync();
            var s = StateService.Read();
            SetStatus(s.Message);
        }


        private void SetStatus(string text)
        {
            StatusText.Text = text ?? "";
            StatusText.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
            UpdateMinHeight();
        }

        private static System.Collections.Generic.List<Account> ParseCsv(string text)
        {
            var result = new System.Collections.Generic.List<Account>();
            foreach (var raw in text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("username", StringComparison.OrdinalIgnoreCase)) continue;
                var parts = line.Split(',', 2);
                if (parts.Length < 2) continue;
                result.Add(new Account { Username = parts[0].Trim(), Password = parts[1] });
            }
            return result;
        }
    }
}