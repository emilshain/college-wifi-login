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
            try { this.AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico")); } catch { }
            AccountsList.ItemsSource = Accounts;
            foreach (var a in AccountService.Load())
                Accounts.Add(a);
        }

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(UsernameBox.Text)) return;
            Accounts.Add(new Account { Username = UsernameBox.Text, Password = PasswordBox.Password });
            UsernameBox.Text = "";
            PasswordBox.Password = "";
            StatusText.Text = "Added. Click Save to store.";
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
                StatusText.Text = $"Imported {imported.Count} account(s). Click Save to store.";
            }
            catch (Exception ex) { StatusText.Text = "Import failed: " + ex.Message; }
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
            StatusText.Text = $"Exported {Accounts.Count} account(s).";
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            AccountService.Save(Accounts.ToList());
            StatusText.Text = "Saved.";
        }

        private async void TryLogin_Click(object sender, RoutedEventArgs e)
        {
            StatusText.Text = "Trying...";
            foreach (var a in Accounts)
            {
                if (await LoginService.TryLoginAsync(a.Username, a.Password))
                {
                    StatusText.Text = "Online now.";
                    return;
                }
            }
            StatusText.Text = "Login failed for all accounts.";
        }

        private void Install_Click(object sender, RoutedEventArgs e)
        {
            AccountService.Save(Accounts.ToList());
            var ok = InstallService.RegisterScheduledTask();
            InstallService.RegisterTrayAutostart();
            StatusText.Text = ok ? "Installed. Task registered." : "Task registration failed.";
        }

        private void Uninstall_Click(object sender, RoutedEventArgs e)
        {
            InstallService.Uninstall();
            StatusText.Text = "Uninstalled.";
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