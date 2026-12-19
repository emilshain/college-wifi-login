using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;
using CollegeWifiLogin.Models;
using CollegeWifiLogin.Services;

namespace CollegeWifiLogin
{
    public sealed partial class MainWindow : Window
    {
        public ObservableCollection<Account> Accounts { get; } = new();

        public MainWindow()
        {
            InitializeComponent();
            StatusText.Visibility = Visibility.Collapsed;
            try { this.AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico")); } catch { }
            ApplyTitleBarColors();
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
                double rowH = Math.Max(listH, RightPanel.DesiredSize.Height);
                double h = RootGrid.Padding.Top + RootGrid.Padding.Bottom
                    + TitleText.DesiredSize.Height + TitleText.Margin.Bottom + rowH;
                if (StatusText.Visibility == Visibility.Visible)
                    h += StatusText.DesiredSize.Height + StatusText.Margin.Top;
                int w = (int)Math.Ceiling(fe.DesiredSize.Width);
                int hi = (int)Math.Ceiling(h);
                if (w > 0 && hi > 0)
                {
                    try { this.AppWindow.ResizeClient(new Windows.Graphics.SizeInt32(w, hi)); }
                    catch { this.AppWindow.Resize(new Windows.Graphics.SizeInt32(w, hi + 40)); }
                }
            }
            catch { }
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

        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            foreach (var a in AccountsList.SelectedItems.Cast<Account>().ToList())
                Accounts.Remove(a);
            UpdateRemoveButton();
            FitToContent();
        }

        private void AccountsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateRemoveButton();
        }

        private void UpdateRemoveButton()
        {
            var wanted = AccountsList.SelectedItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (RemoveButton.Visibility != wanted)
            {
                RemoveButton.Visibility = wanted;
                FitToContent();
            }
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