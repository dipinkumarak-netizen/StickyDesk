using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace StickyDesk.Setup
{
    public sealed class InstallOptions
    {
        public string InstallDir { get; set; }
        public bool AutoStart { get; set; }
        public bool DesktopShortcut { get; set; }
        public bool StartMenuShortcut { get; set; }
        public bool LaunchAfterInstall { get; set; }

        public InstallOptions()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            InstallDir = Path.Combine(localAppData, "Programs", "StickyDesk");
            AutoStart = true;
            DesktopShortcut = true;
            StartMenuShortcut = true;
            LaunchAfterInstall = true;
        }
    }

    internal static class InstallerEngine
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\StickyDesk";

        public static void Install(InstallOptions opts)
        {
            // 1. Close any running instance before upgrading/overwriting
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

            string installDir = opts.InstallDir.Trim();
            Directory.CreateDirectory(installDir);

            string appExePath = Path.Combine(installDir, "StickyDesk.exe");
            string iconPath = Path.Combine(installDir, "StickyDesk.ico");
            string uninstallExePath = Path.Combine(installDir, "Uninstall.exe");

            // 2. Extract embedded payloads
            ExtractResource("StickyDesk.exe", appExePath);
            ExtractResource("StickyDesk.ico", iconPath);
            ExtractResource("Uninstall.exe", uninstallExePath);

            // 3. Configure Windows Startup (HKCU Run)
            using (RegistryKey runKey = Registry.CurrentUser.CreateSubKey(RunKeyPath))
            {
                if (runKey != null)
                {
                    if (opts.AutoStart)
                    {
                        runKey.SetValue("StickyDesk", "\"" + appExePath + "\" --autostart", RegistryValueKind.String);
                    }
                    else if (runKey.GetValue("StickyDesk") != null)
                    {
                        runKey.DeleteValue("StickyDesk", false);
                    }
                }
            }

            // 4. Create Shortcuts
            if (opts.DesktopShortcut)
            {
                string desktopLnk = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "StickyDesk.lnk");
                ShortcutHelper.CreateShortcut(
                    desktopLnk,
                    appExePath,
                    string.Empty,
                    installDir,
                    "StickyDesk — Desktop Sticky Notes",
                    iconPath);
            }

            if (opts.StartMenuShortcut)
            {
                string startMenuDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    "StickyDesk");
                Directory.CreateDirectory(startMenuDir);

                ShortcutHelper.CreateShortcut(
                    Path.Combine(startMenuDir, "StickyDesk.lnk"),
                    appExePath,
                    string.Empty,
                    installDir,
                    "StickyDesk — Desktop Sticky Notes",
                    iconPath);

                ShortcutHelper.CreateShortcut(
                    Path.Combine(startMenuDir, "Uninstall StickyDesk.lnk"),
                    uninstallExePath,
                    string.Empty,
                    installDir,
                    "Uninstall StickyDesk",
                    iconPath);
            }

            // 5. Register in Windows Installed Apps (Add/Remove Programs)
            long totalBytes = 0;
            if (File.Exists(appExePath)) totalBytes += new FileInfo(appExePath).Length;
            if (File.Exists(uninstallExePath)) totalBytes += new FileInfo(uninstallExePath).Length;
            int estimatedKb = (int)Math.Max(100, totalBytes / 1024);

            using (RegistryKey uKey = Registry.CurrentUser.CreateSubKey(UninstallKeyPath))
            {
                if (uKey != null)
                {
                    uKey.SetValue("DisplayName", "StickyDesk", RegistryValueKind.String);
                    uKey.SetValue("DisplayVersion", "1.0.0", RegistryValueKind.String);
                    uKey.SetValue("Publisher", "StickyDesk", RegistryValueKind.String);
                    uKey.SetValue("InstallLocation", installDir, RegistryValueKind.String);
                    uKey.SetValue("DisplayIcon", iconPath, RegistryValueKind.String);
                    uKey.SetValue("UninstallString", "\"" + uninstallExePath + "\"", RegistryValueKind.String);
                    uKey.SetValue("QuietUninstallString", "\"" + uninstallExePath + "\" --silent", RegistryValueKind.String);
                    uKey.SetValue("EstimatedSize", estimatedKb, RegistryValueKind.DWord);
                    uKey.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    uKey.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                }
            }
        }

        private static void ExtractResource(string resourceName, string outputPath)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(resourceName))
            {
                if (s == null)
                {
                    throw new InvalidOperationException("Missing embedded resource: " + resourceName);
                }
                using (FileStream fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    s.CopyTo(fs);
                }
            }
        }
    }

    public sealed class InstallerWindow : Window
    {
        private readonly InstallOptions _options = new InstallOptions();

        private TextBox _pathBox;
        private CheckBox _autoStartCheck;
        private CheckBox _desktopShortcutCheck;
        private CheckBox _startMenuCheck;
        private CheckBox _launchNowCheck;

        private Grid _setupPage;
        private Grid _donePage;
        private Button _primaryBtn;
        private Button _cancelBtn;
        private bool _isCompleted = false;

        public InstallerWindow()
        {
            Title = "StickyDesk Setup";
            Width = 520;
            Height = 420;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Color.FromRgb(248, 250, 252));

            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("StickyDesk.ico"))
                {
                    if (s != null)
                    {
                        using (System.Drawing.Icon ico = new System.Drawing.Icon(s))
                        {
                            Icon = Imaging.CreateBitmapSourceFromHIcon(
                                ico.Handle,
                                Int32Rect.Empty,
                                BitmapSizeOptions.FromEmptyOptions());
                        }
                    }
                }
            }
            catch { }

            BuildUI();
        }

        private void BuildUI()
        {
            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Top Banner
            Border banner = new Border();
            banner.Background = new SolidColorBrush(Color.FromRgb(254, 240, 138));
            banner.BorderBrush = new SolidColorBrush(Color.FromRgb(234, 179, 8));
            banner.BorderThickness = new Thickness(0, 0, 0, 1);
            banner.Padding = new Thickness(22, 16, 22, 16);

            StackPanel bannerStack = new StackPanel();
            TextBlock appTitle = new TextBlock();
            appTitle.Text = "StickyDesk Setup (v1.0.0)";
            appTitle.FontSize = 20;
            appTitle.FontWeight = FontWeights.Bold;
            appTitle.Foreground = new SolidColorBrush(Color.FromRgb(44, 34, 4));

            TextBlock appSub = new TextBlock();
            appSub.Text = "Desktop-pinned sticky notes that stay behind other apps and survive PC reboots.";
            appSub.FontSize = 12.5;
            appSub.Foreground = new SolidColorBrush(Color.FromRgb(113, 63, 18));
            appSub.Margin = new Thickness(0, 3, 0, 0);

            bannerStack.Children.Add(appTitle);
            bannerStack.Children.Add(appSub);
            banner.Child = bannerStack;
            Grid.SetRow(banner, 0);

            // Body Content Area
            Grid contentArea = new Grid();
            contentArea.Margin = new Thickness(22, 18, 22, 14);
            Grid.SetRow(contentArea, 1);

            BuildSetupPage();
            BuildDonePage();
            _donePage.Visibility = Visibility.Collapsed;

            contentArea.Children.Add(_setupPage);
            contentArea.Children.Add(_donePage);

            // Footer Bar
            Border footer = new Border();
            footer.Background = Brushes.White;
            footer.BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240));
            footer.BorderThickness = new Thickness(0, 1, 0, 0);
            footer.Padding = new Thickness(22, 12, 22, 12);

            StackPanel footerBtns = new StackPanel();
            footerBtns.Orientation = Orientation.Horizontal;
            footerBtns.HorizontalAlignment = HorizontalAlignment.Right;

            _cancelBtn = new Button();
            _cancelBtn.Content = "Cancel";
            _cancelBtn.Width = 90;
            _cancelBtn.Height = 32;
            _cancelBtn.Margin = new Thickness(0, 0, 10, 0);
            _cancelBtn.Click += delegate { Close(); };

            _primaryBtn = new Button();
            _primaryBtn.Content = "Install";
            _primaryBtn.Width = 115;
            _primaryBtn.Height = 32;
            _primaryBtn.Background = new SolidColorBrush(Color.FromRgb(37, 99, 235));
            _primaryBtn.Foreground = Brushes.White;
            _primaryBtn.FontWeight = FontWeights.SemiBold;
            _primaryBtn.BorderThickness = new Thickness(0);
            _primaryBtn.Cursor = System.Windows.Input.Cursors.Hand;
            _primaryBtn.Click += OnPrimaryButtonClick;

            footerBtns.Children.Add(_cancelBtn);
            footerBtns.Children.Add(_primaryBtn);
            footer.Child = footerBtns;
            Grid.SetRow(footer, 2);

            root.Children.Add(banner);
            root.Children.Add(contentArea);
            root.Children.Add(footer);
            Content = root;
        }

        private void BuildSetupPage()
        {
            _setupPage = new Grid();
            StackPanel stack = new StackPanel();

            TextBlock locLabel = new TextBlock();
            locLabel.Text = "Install Location";
            locLabel.FontWeight = FontWeights.SemiBold;
            locLabel.FontSize = 13;
            locLabel.Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59));
            locLabel.Margin = new Thickness(0, 0, 0, 6);

            DockPanel locRow = new DockPanel();
            locRow.Margin = new Thickness(0, 0, 0, 16);

            Button browseBtn = new Button();
            browseBtn.Content = "Browse...";
            browseBtn.Width = 85;
            browseBtn.Height = 30;
            browseBtn.Margin = new Thickness(8, 0, 0, 0);
            browseBtn.Click += OnBrowseClick;
            DockPanel.SetDock(browseBtn, Dock.Right);

            _pathBox = new TextBox();
            _pathBox.Text = _options.InstallDir;
            _pathBox.Height = 30;
            _pathBox.Padding = new Thickness(6, 4, 6, 4);
            _pathBox.VerticalContentAlignment = VerticalAlignment.Center;

            locRow.Children.Add(browseBtn);
            locRow.Children.Add(_pathBox);

            TextBlock optLabel = new TextBlock();
            optLabel.Text = "Options";
            optLabel.FontWeight = FontWeights.SemiBold;
            optLabel.FontSize = 13;
            optLabel.Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59));
            optLabel.Margin = new Thickness(0, 0, 0, 8);

            _autoStartCheck = new CheckBox();
            _autoStartCheck.Content = "Start StickyDesk automatically when Windows boots (Recommended)";
            _autoStartCheck.IsChecked = true;
            _autoStartCheck.FontSize = 12.5;
            _autoStartCheck.Margin = new Thickness(0, 0, 0, 8);

            _desktopShortcutCheck = new CheckBox();
            _desktopShortcutCheck.Content = "Create a Desktop shortcut";
            _desktopShortcutCheck.IsChecked = true;
            _desktopShortcutCheck.FontSize = 12.5;
            _desktopShortcutCheck.Margin = new Thickness(0, 0, 0, 8);

            _startMenuCheck = new CheckBox();
            _startMenuCheck.Content = "Create Start Menu shortcuts";
            _startMenuCheck.IsChecked = true;
            _startMenuCheck.FontSize = 12.5;

            stack.Children.Add(locLabel);
            stack.Children.Add(locRow);
            stack.Children.Add(optLabel);
            stack.Children.Add(_autoStartCheck);
            stack.Children.Add(_desktopShortcutCheck);
            stack.Children.Add(_startMenuCheck);

            _setupPage.Children.Add(stack);
        }

        private void BuildDonePage()
        {
            _donePage = new Grid();
            StackPanel stack = new StackPanel();

            TextBlock doneTitle = new TextBlock();
            doneTitle.Text = "Installation Complete!";
            doneTitle.FontSize = 17;
            doneTitle.FontWeight = FontWeights.Bold;
            doneTitle.Foreground = new SolidColorBrush(Color.FromRgb(22, 163, 74));
            doneTitle.Margin = new Thickness(0, 0, 0, 10);

            TextBlock doneDesc = new TextBlock();
            doneDesc.Text =
                "StickyDesk has been installed on your computer.\r\n\r\n" +
                "• Use the Lock icon (🔒) on any note to pin it cleanly onto your desktop behind all other apps.\r\n" +
                "• Your notes, colors, lock state, and positions will automatically restore after PC reboot.\r\n" +
                "• Look for the StickyDesk icon in the System Tray (bottom-right) anytime.";
            doneDesc.TextWrapping = TextWrapping.Wrap;
            doneDesc.FontSize = 12.5;
            doneDesc.Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85));
            doneDesc.Margin = new Thickness(0, 0, 0, 16);

            _launchNowCheck = new CheckBox();
            _launchNowCheck.Content = "Launch StickyDesk now";
            _launchNowCheck.IsChecked = true;
            _launchNowCheck.FontSize = 13;
            _launchNowCheck.FontWeight = FontWeights.SemiBold;

            stack.Children.Add(doneTitle);
            stack.Children.Add(doneDesc);
            stack.Children.Add(_launchNowCheck);
            _donePage.Children.Add(stack);
        }

        private void OnBrowseClick(object sender, RoutedEventArgs e)
        {
            using (Forms.FolderBrowserDialog dlg = new Forms.FolderBrowserDialog())
            {
                dlg.Description = "Select folder to install StickyDesk";
                dlg.SelectedPath = _pathBox.Text;
                if (dlg.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                {
                    string selected = dlg.SelectedPath.TrimEnd('\\');
                    if (!selected.EndsWith("StickyDesk", StringComparison.OrdinalIgnoreCase))
                    {
                        selected = Path.Combine(selected, "StickyDesk");
                    }
                    _pathBox.Text = selected;
                }
            }
        }

        private void OnPrimaryButtonClick(object sender, RoutedEventArgs e)
        {
            if (_isCompleted)
            {
                if (_launchNowCheck.IsChecked == true)
                {
                    try
                    {
                        string exePath = Path.Combine(_options.InstallDir, "StickyDesk.exe");
                        Process.Start(new ProcessStartInfo(exePath) { WorkingDirectory = _options.InstallDir });
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Could not launch StickyDesk: " + ex.Message, "StickyDesk Setup", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
                Close();
                return;
            }

            if (string.IsNullOrWhiteSpace(_pathBox.Text))
            {
                MessageBox.Show("Please select an installation folder.", "StickyDesk Setup", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _options.InstallDir = _pathBox.Text.Trim();
            _options.AutoStart = _autoStartCheck.IsChecked == true;
            _options.DesktopShortcut = _desktopShortcutCheck.IsChecked == true;
            _options.StartMenuShortcut = _startMenuCheck.IsChecked == true;

            _primaryBtn.IsEnabled = false;
            _cancelBtn.IsEnabled = false;

            try
            {
                InstallerEngine.Install(_options);
                _isCompleted = true;
                _setupPage.Visibility = Visibility.Collapsed;
                _donePage.Visibility = Visibility.Visible;
                _cancelBtn.Visibility = Visibility.Collapsed;
                _primaryBtn.Content = "Finish";
                _primaryBtn.IsEnabled = true;
            }
            catch (Exception ex)
            {
                _primaryBtn.IsEnabled = true;
                _cancelBtn.IsEnabled = true;
                MessageBox.Show("Installation failed: " + ex.Message, "StickyDesk Setup", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    internal static class InstallerProgram
    {
        [STAThread]
        public static void Main(string[] args)
        {
            bool silent = false;
            bool launch = false;
            InstallOptions opts = new InstallOptions();

            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--silent", StringComparison.OrdinalIgnoreCase)) silent = true;
                else if (string.Equals(args[i], "--launch", StringComparison.OrdinalIgnoreCase)) launch = true;
                else if (string.Equals(args[i], "--no-autostart", StringComparison.OrdinalIgnoreCase)) opts.AutoStart = false;
            }

            if (silent)
            {
                InstallerEngine.Install(opts);
                if (launch)
                {
                    string exePath = Path.Combine(opts.InstallDir, "StickyDesk.exe");
                    Process.Start(new ProcessStartInfo(exePath) { WorkingDirectory = opts.InstallDir });
                }
                return;
            }

            Application app = new Application();
            InstallerWindow win = new InstallerWindow();
            app.Run(win);
        }
    }
}
