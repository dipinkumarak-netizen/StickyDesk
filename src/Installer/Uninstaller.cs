using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace StickyDesk.Setup
{
    public sealed class UninstallerWindow : Window
    {
        private CheckBox _deleteDataCheck;
        private Button _uninstallBtn;
        private Button _cancelBtn;
        private TextBlock _statusText;

        public UninstallerWindow()
        {
            Title = "Uninstall StickyDesk";
            Width = 440;
            Height = 285;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Color.FromRgb(248, 250, 252));

            BuildUI();
        }

        private void BuildUI()
        {
            Grid root = new Grid();
            root.Margin = new Thickness(20);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock header = new TextBlock();
            header.Text = "Uninstall StickyDesk";
            header.FontSize = 18;
            header.FontWeight = FontWeights.Bold;
            header.Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42));
            header.Margin = new Thickness(0, 0, 0, 10);
            Grid.SetRow(header, 0);

            StackPanel body = new StackPanel();
            TextBlock desc = new TextBlock();
            desc.Text = "This will remove StickyDesk, its shortcuts, and Windows auto-start settings from your computer.";
            desc.TextWrapping = TextWrapping.Wrap;
            desc.FontSize = 13;
            desc.Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85));
            desc.Margin = new Thickness(0, 0, 0, 14);

            _deleteDataCheck = new CheckBox();
            _deleteDataCheck.Content = "Also delete my saved sticky notes (AppData\\StickyDesk)";
            _deleteDataCheck.FontSize = 12.5;
            _deleteDataCheck.Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59));
            _deleteDataCheck.Margin = new Thickness(0, 0, 0, 12);

            _statusText = new TextBlock();
            _statusText.FontSize = 12;
            _statusText.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
            _statusText.TextWrapping = TextWrapping.Wrap;

            body.Children.Add(desc);
            body.Children.Add(_deleteDataCheck);
            body.Children.Add(_statusText);
            Grid.SetRow(body, 1);

            StackPanel footer = new StackPanel();
            footer.Orientation = Orientation.Horizontal;
            footer.HorizontalAlignment = HorizontalAlignment.Right;

            _cancelBtn = new Button();
            _cancelBtn.Content = "Cancel";
            _cancelBtn.Width = 90;
            _cancelBtn.Height = 32;
            _cancelBtn.Margin = new Thickness(0, 0, 10, 0);
            _cancelBtn.Click += delegate { Close(); };

            _uninstallBtn = new Button();
            _uninstallBtn.Content = "Uninstall";
            _uninstallBtn.Width = 105;
            _uninstallBtn.Height = 32;
            _uninstallBtn.Background = new SolidColorBrush(Color.FromRgb(220, 38, 38));
            _uninstallBtn.Foreground = Brushes.White;
            _uninstallBtn.FontWeight = FontWeights.SemiBold;
            _uninstallBtn.BorderThickness = new Thickness(0);
            _uninstallBtn.Click += OnUninstallClick;

            footer.Children.Add(_cancelBtn);
            footer.Children.Add(_uninstallBtn);
            Grid.SetRow(footer, 2);

            root.Children.Add(header);
            root.Children.Add(body);
            root.Children.Add(footer);
            Content = root;
        }

        private void OnUninstallClick(object sender, RoutedEventArgs e)
        {
            _uninstallBtn.IsEnabled = false;
            _cancelBtn.IsEnabled = false;
            _statusText.Text = "Removing StickyDesk...";

            bool deleteData = _deleteDataCheck.IsChecked == true;
            UninstallerCore.PerformUninstall(deleteData);

            MessageBox.Show(
                "StickyDesk has been uninstalled.",
                "Uninstall StickyDesk",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Close();
        }
    }

    internal static class UninstallerCore
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\StickyDesk";

        public static void PerformUninstall(bool deleteUserData)
        {
            // 1. Stop running StickyDesk instances
            try
            {
                Process[] procs = Process.GetProcessesByName("StickyDesk");
                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        procs[i].Kill();
                        procs[i].WaitForExit(3000);
                    }
                    catch { }
                }
                Thread.Sleep(250);
            }
            catch { }

            // 2. Remove Startup registry value
            try
            {
                using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (runKey != null && runKey.GetValue("StickyDesk") != null)
                    {
                        runKey.DeleteValue("StickyDesk", false);
                    }
                }
            }
            catch { }

            // 3. Remove Uninstall registry key
            string installDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            try
            {
                using (RegistryKey uKey = Registry.CurrentUser.OpenSubKey(UninstallKeyPath, false))
                {
                    if (uKey != null)
                    {
                        object loc = uKey.GetValue("InstallLocation");
                        if (loc != null && !string.IsNullOrWhiteSpace(loc.ToString()))
                        {
                            installDir = loc.ToString().TrimEnd('\\');
                        }
                    }
                }
                Registry.CurrentUser.DeleteSubKeyTree(UninstallKeyPath, false);
            }
            catch { }

            // 4. Remove Shortcuts
            try
            {
                string desktopShortcut = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "StickyDesk.lnk");
                if (File.Exists(desktopShortcut)) File.Delete(desktopShortcut);
            }
            catch { }

            try
            {
                string startMenuDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    "StickyDesk");
                if (Directory.Exists(startMenuDir)) Directory.Delete(startMenuDir, true);
            }
            catch { }

            // 5. Optional: remove saved notes data
            if (deleteUserData)
            {
                try
                {
                    string dataDir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                        "StickyDesk");
                    if (Directory.Exists(dataDir)) Directory.Delete(dataDir, true);
                }
                catch { }
            }

            // 6. Remove installed files
            TryDeleteFile(Path.Combine(installDir, "StickyDesk.exe"));
            TryDeleteFile(Path.Combine(installDir, "StickyDesk.ico"));

            // 7. Schedule self-deletion of Uninstall.exe and installDir
            try
            {
                string cmdArgs = "/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"" + installDir + "\"";
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", cmdArgs);
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
            }
            catch { }
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch { }
        }
    }

    internal static class UninstallerProgram
    {
        [STAThread]
        public static void Main(string[] args)
        {
            bool silent = false;
            bool deleteData = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--silent", StringComparison.OrdinalIgnoreCase)) silent = true;
                if (string.Equals(args[i], "--delete-data", StringComparison.OrdinalIgnoreCase)) deleteData = true;
            }

            if (silent)
            {
                UninstallerCore.PerformUninstall(deleteData);
                return;
            }

            Application app = new Application();
            UninstallerWindow win = new UninstallerWindow();
            app.Run(win);
        }
    }
}
