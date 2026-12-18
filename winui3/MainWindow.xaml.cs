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
            AccountsList.ItemsSource = Accounts;
            foreach (var a in AccountService.Load())
                Accounts.Add(a);
            // Size the window to its content (WinUI 3 does not auto-size to content).
            // Measure with infinite space so the desired size reflects the content, not
            // the (large) default window size.
            try
            {
                var fe = this.Content as Microsoft.UI.Xaml.FrameworkElement;
                if (fe != null)
                {
                    fe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                    int w = (int)Math.Ceiling(fe.DesiredSize.Width);
                    int h = (int)Math.Ceiling(fe.DesiredSize.Height);
                    if (w > 0 && h > 0)
                    {
                        try { this.AppWindow.ResizeClient(new Windows.Graphics.SizeInt32(w, h)); }
                        catch { this.AppWindow.Resize(new Windows.Graphics.SizeInt32(w, h + 40)); }
                    }
                }
            }
            catch { }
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

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(UsernameBox.Text)) return;
            Accounts.Add(new Account { Username = UsernameBox.Text, Password = PasswordBox.Password });
            UsernameBox.Text = "";
            PasswordBox.Password = "";
            SetStatus("Added. Click Save to store.");
        }

        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            if (AccountsList.SelectedItem is Account a)
                Accounts.Remove(a);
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