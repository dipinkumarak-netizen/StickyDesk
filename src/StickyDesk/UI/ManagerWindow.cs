using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using StickyDesk.Interop;
using StickyDesk.Models;

namespace StickyDesk.UI
{
    public sealed class ManagerWindow : Window
    {
        private readonly AppController _controller;
        private StackPanel _notesListPanel;
        private CheckBox _startupCheck;
        private CheckBox _clickThroughCheck;
        private CheckBox _hotkeysCheck;
        private TextBlock _pinStatusText;
        private Button _setPinBtn;
        private Button _removePinBtn;
        private TextBox _searchBox;
        private TextBlock _countLabel;
        private bool _updatingChecks = false;

        public ManagerWindow(AppController controller)
        {
            _controller = controller;

            Title = "StickyDesk — Notes Manager & Settings";
            Width = 560;
            Height = 580;
            MinWidth = 460;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Color.FromRgb(248, 250, 252));

            try
            {
                System.Drawing.Icon appIcon = _controller.GetAppIcon();
                if (appIcon != null)
                {
                    Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                        appIcon.Handle,
                        Int32Rect.Empty,
                        System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                }
            }
            catch { }

            BuildUI();
            RefreshView();
        }

        private void BuildUI()
        {
            Grid root = new Grid();
            root.Margin = new Thickness(16);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Top Header
            DockPanel header = new DockPanel();
            header.Margin = new Thickness(0, 0, 0, 12);

            StackPanel titleStack = new StackPanel();
            TextBlock title = new TextBlock();
            title.Text = "StickyDesk";
            title.FontSize = 20;
            title.FontWeight = FontWeights.Bold;
            title.Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42));

            _countLabel = new TextBlock();
            _countLabel.FontSize = 12;
            _countLabel.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
            titleStack.Children.Add(title);
            titleStack.Children.Add(_countLabel);
            DockPanel.SetDock(titleStack, Dock.Left);

            StackPanel actionBtns = new StackPanel();
            actionBtns.Orientation = Orientation.Horizontal;
            actionBtns.HorizontalAlignment = HorizontalAlignment.Right;
            actionBtns.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(actionBtns, Dock.Right);

            Button newBtn = CreatePrimaryButton("+ New Note", Color.FromRgb(37, 99, 235), Brushes.White);
            newBtn.Click += delegate { _controller.CreateNewNote(); };

            Button lockAllBtn = CreateSecondaryButton("Lock All");
            lockAllBtn.Margin = new Thickness(8, 0, 0, 0);
            lockAllBtn.Click += delegate { _controller.SetAllLocked(true); };

            Button unlockAllBtn = CreateSecondaryButton("Unlock All");
            unlockAllBtn.Margin = new Thickness(6, 0, 0, 0);
            unlockAllBtn.Click += delegate { _controller.SetAllLocked(false); };

            actionBtns.Children.Add(newBtn);
            actionBtns.Children.Add(lockAllBtn);
            actionBtns.Children.Add(unlockAllBtn);

            header.Children.Add(titleStack);
            header.Children.Add(actionBtns);
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // Settings Card
            Border settingsCard = new Border();
            settingsCard.Background = Brushes.White;
            settingsCard.BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240));
            settingsCard.BorderThickness = new Thickness(1);
            settingsCard.CornerRadius = new CornerRadius(8);
            settingsCard.Padding = new Thickness(12);
            settingsCard.Margin = new Thickness(0, 0, 0, 12);

            StackPanel settingsStack = new StackPanel();

            _startupCheck = new CheckBox();
            _startupCheck.Content = "Start StickyDesk automatically when Windows boots (keeps notes after reboot)";
            _startupCheck.FontSize = 12.5;
            _startupCheck.Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59));
            _startupCheck.Margin = new Thickness(0, 0, 0, 6);
            _startupCheck.Checked += OnStartupCheckChanged;
            _startupCheck.Unchecked += OnStartupCheckChanged;

            _clickThroughCheck = new CheckBox();
            _clickThroughCheck.Content = "Click-Through when locked (mouse clicks pass right through to desktop icons)";
            _clickThroughCheck.FontSize = 12.5;
            _clickThroughCheck.Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59));
            _clickThroughCheck.Margin = new Thickness(0, 0, 0, 6);
            _clickThroughCheck.Checked += OnClickThroughChanged;
            _clickThroughCheck.Unchecked += OnClickThroughChanged;

            _hotkeysCheck = new CheckBox();
            _hotkeysCheck.Content = "Enable global shortcuts (Ctrl+Alt+N: New Note, Ctrl+Alt+L: Lock/Unlock All)";
            _hotkeysCheck.FontSize = 12.5;
            _hotkeysCheck.Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59));
            _hotkeysCheck.Checked += OnHotkeysChanged;
            _hotkeysCheck.Unchecked += OnHotkeysChanged;

            DockPanel pinRow = new DockPanel();
            pinRow.Margin = new Thickness(0, 8, 0, 0);

            _pinStatusText = new TextBlock();
            _pinStatusText.FontSize = 12;
            _pinStatusText.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(_pinStatusText, Dock.Left);

            StackPanel pinBtns = new StackPanel();
            pinBtns.Orientation = Orientation.Horizontal;
            pinBtns.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel.SetDock(pinBtns, Dock.Right);

            _setPinBtn = CreateSecondaryButton("Set 4-Digit PIN");
            _setPinBtn.Padding = new Thickness(10, 4, 10, 4);
            _setPinBtn.Click += OnSetPinClicked;

            _removePinBtn = CreateSecondaryButton("Remove PIN");
            _removePinBtn.Padding = new Thickness(10, 4, 10, 4);
            _removePinBtn.Margin = new Thickness(6, 0, 0, 0);
            _removePinBtn.Click += OnRemovePinClicked;

            pinBtns.Children.Add(_setPinBtn);
            pinBtns.Children.Add(_removePinBtn);

            pinRow.Children.Add(_pinStatusText);
            pinRow.Children.Add(pinBtns);

            settingsStack.Children.Add(_startupCheck);
            settingsStack.Children.Add(_clickThroughCheck);
            settingsStack.Children.Add(_hotkeysCheck);
            settingsStack.Children.Add(pinRow);
            settingsCard.Child = settingsStack;
            Grid.SetRow(settingsCard, 1);
            root.Children.Add(settingsCard);

            // Search box
            Border searchBorder = new Border();
            searchBorder.Background = Brushes.White;
            searchBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225));
            searchBorder.BorderThickness = new Thickness(1);
            searchBorder.CornerRadius = new CornerRadius(6);
            searchBorder.Padding = new Thickness(8, 5, 8, 5);
            searchBorder.Margin = new Thickness(0, 0, 0, 10);

            DockPanel searchDock = new DockPanel();
            TextBlock searchHint = new TextBlock();
            searchHint.Text = "Search:";
            searchHint.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
            searchHint.VerticalAlignment = VerticalAlignment.Center;
            searchHint.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(searchHint, Dock.Left);

            _searchBox = new TextBox();
            _searchBox.BorderThickness = new Thickness(0);
            _searchBox.FontSize = 13;
            _searchBox.VerticalAlignment = VerticalAlignment.Center;
            _searchBox.TextChanged += delegate { RefreshNotesList(); };

            searchDock.Children.Add(searchHint);
            searchDock.Children.Add(_searchBox);
            searchBorder.Child = searchDock;
            Grid.SetRow(searchBorder, 2);
            root.Children.Add(searchBorder);

            // Notes Scroll List
            ScrollViewer scroll = new ScrollViewer();
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _notesListPanel = new StackPanel();
            scroll.Content = _notesListPanel;
            Grid.SetRow(scroll, 3);
            root.Children.Add(scroll);

            // Footer tip
            TextBlock footer = new TextBlock();
            footer.Text = "Tip: Closing this window keeps StickyDesk running in the System Tray (bottom-right).";
            footer.FontSize = 11.5;
            footer.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
            footer.Margin = new Thickness(0, 10, 0, 0);
            Grid.SetRow(footer, 4);
            root.Children.Add(footer);

            Content = root;
        }

        private Button CreatePrimaryButton(string text, Color bg, Brush fg)
        {
            Button b = new Button();
            b.Content = text;
            b.Background = new SolidColorBrush(bg);
            b.Foreground = fg;
            b.FontWeight = FontWeights.SemiBold;
            b.FontSize = 12.5;
            b.Padding = new Thickness(12, 6, 12, 6);
            b.BorderThickness = new Thickness(0);
            b.Cursor = Cursors.Hand;
            return b;
        }

        private Button CreateSecondaryButton(string text)
        {
            Button b = new Button();
            b.Content = text;
            b.Background = new SolidColorBrush(Color.FromRgb(226, 232, 240));
            b.Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59));
            b.FontWeight = FontWeights.SemiBold;
            b.FontSize = 12.5;
            b.Padding = new Thickness(10, 6, 10, 6);
            b.BorderThickness = new Thickness(0);
            b.Cursor = Cursors.Hand;
            return b;
        }

        private void OnStartupCheckChanged(object sender, RoutedEventArgs e)
        {
            if (_updatingChecks) return;
            bool enabled = _startupCheck.IsChecked == true;
            StartupManager.SetStartupEnabled(enabled);
            _controller.NotifyStateChanged();
        }

        private void OnClickThroughChanged(object sender, RoutedEventArgs e)
        {
            if (_updatingChecks) return;
            _controller.SetClickThroughWhenLocked(_clickThroughCheck.IsChecked == true);
        }

        private void OnHotkeysChanged(object sender, RoutedEventArgs e)
        {
            if (_updatingChecks) return;
            _controller.SetHotkeysEnabled(_hotkeysCheck.IsChecked == true);
        }

        private void OnSetPinClicked(object sender, RoutedEventArgs e)
        {
            if (_controller.HasUnlockPin())
            {
                if (!_controller.VerifyUnlockPin(this)) return;
            }

            string newPin = PinDialog.Prompt(this, "Set 4-Digit PIN", "Enter a new 4-digit PIN (numbers only):");
            if (newPin == null) return;

            if (!IsFourDigits(newPin))
            {
                MessageBox.Show(this, "PIN must be exactly 4 digits (0-9).", "StickyDesk", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string confirmPin = PinDialog.Prompt(this, "Confirm PIN", "Re-enter the 4-digit PIN to confirm:");
            if (confirmPin == null) return;

            if (newPin != confirmPin)
            {
                MessageBox.Show(this, "PINs do not match. Please try again.", "StickyDesk", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _controller.SetUnlockPin(newPin);
            MessageBox.Show(this, "4-digit Unlock PIN saved.", "StickyDesk", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void OnRemovePinClicked(object sender, RoutedEventArgs e)
        {
            if (!_controller.HasUnlockPin()) return;
            if (!_controller.VerifyUnlockPin(this)) return;

            _controller.SetUnlockPin(string.Empty);
            MessageBox.Show(this, "Unlock PIN removed.", "StickyDesk", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private static bool IsFourDigits(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 4) return false;
            for (int i = 0; i < 4; i++)
            {
                if (value[i] < '0' || value[i] > '9') return false;
            }
            return true;
        }

        public void RefreshView()
        {
            _updatingChecks = true;
            _startupCheck.IsChecked = StartupManager.IsStartupEnabled();
            _clickThroughCheck.IsChecked = _controller.State.ClickThroughWhenLocked;
            _hotkeysCheck.IsChecked = _controller.State.HotkeysEnabled;
            _updatingChecks = false;

            bool hasPin = _controller.HasUnlockPin();
            _pinStatusText.Text = hasPin
                ? "Unlock PIN: Enabled (4-digit PIN required to unlock/edit)"
                : "Unlock PIN: Not set (optional)";
            _pinStatusText.Foreground = hasPin
                ? new SolidColorBrush(Color.FromRgb(22, 163, 74))
                : new SolidColorBrush(Color.FromRgb(100, 116, 139));
            _setPinBtn.Content = hasPin ? "Change PIN" : "Set 4-Digit PIN";
            _removePinBtn.Visibility = hasPin ? Visibility.Visible : Visibility.Collapsed;

            RefreshNotesList();
        }

        private void RefreshNotesList()
        {
            _notesListPanel.Children.Clear();
            IReadOnlyList<NoteWindow> windows = _controller.GetNoteWindows();
            string query = (_searchBox.Text ?? string.Empty).Trim();

            int lockedCount = 0;
            for (int i = 0; i < windows.Count; i++)
            {
                if (windows[i].Model.IsLocked) lockedCount++;
            }
            _countLabel.Text = string.Format("{0} note(s) • {1} locked on desktop", windows.Count, lockedCount);

            int shown = 0;
            for (int i = 0; i < windows.Count; i++)
            {
                NoteWindow nw = windows[i];
                NoteItem item = nw.Model;
                if (!string.IsNullOrEmpty(query))
                {
                    if ((item.Content ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }
                }
                shown++;
                _notesListPanel.Children.Add(BuildNoteRowCard(nw));
            }

            if (shown == 0)
            {
                TextBlock empty = new TextBlock();
                empty.Text = windows.Count == 0 ? "No notes yet. Click '+ New Note' to create one." : "No matching notes.";
                empty.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
                empty.Margin = new Thickness(4, 18, 4, 4);
                empty.HorizontalAlignment = HorizontalAlignment.Center;
                _notesListPanel.Children.Add(empty);
            }
        }

        private Border BuildNoteRowCard(NoteWindow nw)
        {
            NoteItem item = nw.Model;
            ThemePalette pal = ThemePalette.Get(item.Theme);

            Border card = new Border();
            card.Background = Brushes.White;
            card.BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240));
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(8);
            card.Padding = new Thickness(10);
            card.Margin = new Thickness(0, 0, 0, 8);

            DockPanel dock = new DockPanel();

            Border colorDot = new Border();
            colorDot.Width = 14;
            colorDot.Height = 36;
            colorDot.CornerRadius = new CornerRadius(4);
            colorDot.Background = pal.SwatchBrush;
            colorDot.Margin = new Thickness(0, 0, 10, 0);
            colorDot.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(colorDot, Dock.Left);

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(buttons, Dock.Right);

            Button lockBtn = CreateSecondaryButton(item.IsLocked ? "Unlock" : "Lock");
            lockBtn.Padding = new Thickness(8, 4, 8, 4);
            lockBtn.Margin = new Thickness(4, 0, 0, 0);
            lockBtn.Click += delegate
            {
                if (item.IsLocked && !_controller.VerifyUnlockPin(this)) return;
                nw.ToggleLock();
            };

            Button editBtn = CreateSecondaryButton("Edit");
            editBtn.Padding = new Thickness(8, 4, 8, 4);
            editBtn.Margin = new Thickness(4, 0, 0, 0);
            editBtn.Click += delegate
            {
                if (item.IsLocked && !_controller.VerifyUnlockPin(this)) return;
                nw.BringToFrontForEdit();
            };

            Button centerBtn = CreateSecondaryButton("Center");
            centerBtn.Padding = new Thickness(8, 4, 8, 4);
            centerBtn.Margin = new Thickness(4, 0, 0, 0);
            centerBtn.Click += delegate { _controller.CenterNote(nw); };

            Button delBtn = new Button();
            delBtn.Content = "Delete";
            delBtn.Padding = new Thickness(8, 4, 8, 4);
            delBtn.Margin = new Thickness(4, 0, 0, 0);
            delBtn.Background = new SolidColorBrush(Color.FromRgb(254, 226, 226));
            delBtn.Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28));
            delBtn.BorderThickness = new Thickness(0);
            delBtn.Cursor = Cursors.Hand;
            delBtn.Click += delegate
            {
                _controller.DeleteNoteAndCloseWindow(nw);
            };

            buttons.Children.Add(lockBtn);
            buttons.Children.Add(editBtn);
            buttons.Children.Add(centerBtn);
            buttons.Children.Add(delBtn);

            StackPanel info = new StackPanel();
            info.VerticalAlignment = VerticalAlignment.Center;

            string preview = (item.Content ?? string.Empty).Replace("\r\n", " ").Replace("\n", " ").Trim();
            if (string.IsNullOrEmpty(preview)) preview = "(Empty note)";
            if (preview.Length > 68) preview = preview.Substring(0, 68) + "...";

            TextBlock previewText = new TextBlock();
            previewText.Text = preview;
            previewText.FontSize = 13;
            previewText.FontWeight = FontWeights.Medium;
            previewText.Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42));
            previewText.TextTrimming = TextTrimming.CharacterEllipsis;

            TextBlock metaText = new TextBlock();
            string status = item.IsLocked ? "Locked on Desktop" : "Unlocked";
            metaText.Text = string.Format("{0}  •  Pos ({1:0}, {2:0})", status, item.Left, item.Top);
            metaText.FontSize = 11.5;
            metaText.Foreground = item.IsLocked
                ? new SolidColorBrush(Color.FromRgb(22, 163, 74))
                : new SolidColorBrush(Color.FromRgb(100, 116, 139));
            metaText.Margin = new Thickness(0, 2, 0, 0);

            info.Children.Add(previewText);
            info.Children.Add(metaText);

            dock.Children.Add(colorDot);
            dock.Children.Add(buttons);
            dock.Children.Add(info);
            card.Child = dock;
            return card;
        }
    }

    internal static class PinDialog
    {
        public static string Prompt(Window owner, string title, string message)
        {
            Window dlg = new Window();
            dlg.Title = title;
            dlg.Width = 310;
            dlg.Height = 165;
            dlg.ResizeMode = ResizeMode.NoResize;
            dlg.WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null) dlg.Owner = owner;
            dlg.Background = new SolidColorBrush(Color.FromRgb(248, 250, 252));

            StackPanel stack = new StackPanel();
            stack.Margin = new Thickness(16);

            TextBlock msg = new TextBlock();
            msg.Text = message;
            msg.FontSize = 12.5;
            msg.Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59));
            msg.Margin = new Thickness(0, 0, 0, 8);
            stack.Children.Add(msg);

            PasswordBox pinBox = new PasswordBox();
            pinBox.MaxLength = 4;
            pinBox.FontSize = 16;
            pinBox.Padding = new Thickness(8, 4, 8, 4);
            pinBox.Margin = new Thickness(0, 0, 0, 12);
            pinBox.PreviewTextInput += delegate(object s, TextCompositionEventArgs e)
            {
                for (int i = 0; i < e.Text.Length; i++)
                {
                    if (e.Text[i] < '0' || e.Text[i] > '9')
                    {
                        e.Handled = true;
                        return;
                    }
                }
            };
            stack.Children.Add(pinBox);

            StackPanel btnPanel = new StackPanel();
            btnPanel.Orientation = Orientation.Horizontal;
            btnPanel.HorizontalAlignment = HorizontalAlignment.Right;

            Button okBtn = new Button();
            okBtn.Content = "OK";
            okBtn.Width = 72;
            okBtn.Height = 28;
            okBtn.IsDefault = true;
            okBtn.Margin = new Thickness(0, 0, 8, 0);
            okBtn.Background = new SolidColorBrush(Color.FromRgb(37, 99, 235));
            okBtn.Foreground = Brushes.White;
            okBtn.BorderThickness = new Thickness(0);
            okBtn.Cursor = Cursors.Hand;
            okBtn.Click += delegate { dlg.DialogResult = true; };

            Button cancelBtn = new Button();
            cancelBtn.Content = "Cancel";
            cancelBtn.Width = 72;
            cancelBtn.Height = 28;
            cancelBtn.IsCancel = true;
            cancelBtn.Background = new SolidColorBrush(Color.FromRgb(226, 232, 240));
            cancelBtn.Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59));
            cancelBtn.BorderThickness = new Thickness(0);
            cancelBtn.Cursor = Cursors.Hand;

            btnPanel.Children.Add(okBtn);
            btnPanel.Children.Add(cancelBtn);
            stack.Children.Add(btnPanel);

            dlg.Content = stack;
            dlg.Loaded += delegate { pinBox.Focus(); };

            bool? result = dlg.ShowDialog();
            return result == true ? pinBox.Password : null;
        }
    }
}
