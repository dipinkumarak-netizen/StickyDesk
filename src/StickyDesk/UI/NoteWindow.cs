using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using StickyDesk.Interop;
using StickyDesk.Models;

namespace StickyDesk.UI
{
    public sealed class NoteWindow : Window
    {
        private readonly NoteItem _note;
        private readonly AppController _controller;
        private readonly DispatcherTimer _saveTimer;
        private readonly DispatcherTimer _progmanRetryTimer;

        private Border _cardBorder;
        private Border _headerBorder;
        private Grid _unlockedButtonsGrid;
        private Button _lockButton;
        private Button _paletteButton;
        private Button _deleteButton;
        private TextBox _editor;
        private Border _confirmDeleteBar;
        private Popup _optionsPopup;
        private Slider _opacitySlider;
        private TextBlock _opacityValueText;
        private CheckBox _alwaysOnTopCheck;
        private Grid _resizeThumbsGrid;

        private HwndSource _hwndSource;
        private uint _taskbarCreatedMsg;
        private bool _isInitializing = true;
        private bool _isClosingCleanly = false;

        public string NoteId { get { return _note.Id; } }
        public NoteItem Model { get { return _note; } }

        public NoteWindow(NoteItem note, AppController controller)
        {
            _note = note;
            _controller = controller;

            _saveTimer = new DispatcherTimer();
            _saveTimer.Interval = TimeSpan.FromMilliseconds(350);
            _saveTimer.Tick += OnSaveTimerTick;

            _progmanRetryTimer = new DispatcherTimer();
            _progmanRetryTimer.Interval = TimeSpan.FromMilliseconds(600);
            _progmanRetryTimer.Tick += OnProgmanRetryTick;

            ConfigureWindowProperties();
            BuildVisualTree();
            ApplyModelToUI();

            _isInitializing = false;
        }

        private void ConfigureWindowProperties()
        {
            Title = "StickyDesk Note";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            MinWidth = 190;
            MinHeight = 150;

            Left = _note.Left;
            Top = _note.Top;
            Width = _note.Width;
            Height = _note.Height;

            SourceInitialized += OnSourceInitialized;
            Loaded += OnWindowLoaded;
            LocationChanged += OnBoundsChanged;
            SizeChanged += OnBoundsChanged;
            Closing += OnWindowClosing;
        }

        private void BuildVisualTree()
        {
            Grid rootGrid = new Grid();
            rootGrid.Margin = new Thickness(10);

            _cardBorder = new Border();
            _cardBorder.CornerRadius = new CornerRadius(10);
            _cardBorder.BorderThickness = new Thickness(1);
            _cardBorder.SnapsToDevicePixels = true;
            _cardBorder.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 14,
                ShadowDepth = 3,
                Opacity = 0.22,
                Direction = 270
            };

            Grid cardLayout = new Grid();
            cardLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            cardLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Header
            _headerBorder = new Border();
            _headerBorder.CornerRadius = new CornerRadius(9, 9, 0, 0);
            _headerBorder.Padding = new Thickness(6, 0, 6, 0);
            _headerBorder.MouseLeftButtonDown += OnHeaderMouseLeftButtonDown;
            Grid.SetRow(_headerBorder, 0);

            Grid headerGrid = new Grid();

            // Unlocked toolbar controls
            _unlockedButtonsGrid = new Grid();
            _unlockedButtonsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _unlockedButtonsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _unlockedButtonsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel leftToolbar = new StackPanel();
            leftToolbar.Orientation = Orientation.Horizontal;
            leftToolbar.VerticalAlignment = VerticalAlignment.Center;

            Button newBtn = CreateIconButton("+", "New Note (Ctrl+Alt+N)", 16);
            newBtn.FontWeight = FontWeights.Bold;
            newBtn.Click += delegate { _controller.CreateNewNoteNear(this); };

            _paletteButton = CreateIconButton("\u25CF", "Color, Opacity & Options", 14);
            _paletteButton.Click += delegate { _optionsPopup.IsOpen = !_optionsPopup.IsOpen; };

            Button checkBtn = CreateIconButton("\u2610", "Insert Checklist Item", 13);
            checkBtn.Click += delegate { InsertChecklistItem(); };

            Button priorityBtn = CreateIconButton("\u2605", "Insert High Priority Marker", 13);
            priorityBtn.Click += delegate { InsertHighPriorityMarker(); };

            leftToolbar.Children.Add(newBtn);
            leftToolbar.Children.Add(_paletteButton);
            leftToolbar.Children.Add(checkBtn);
            leftToolbar.Children.Add(priorityBtn);
            Grid.SetColumn(leftToolbar, 0);

            StackPanel rightToolbar = new StackPanel();
            rightToolbar.Orientation = Orientation.Horizontal;
            rightToolbar.VerticalAlignment = VerticalAlignment.Center;

            _lockButton = CreateIconButton("\uD83D\uDD12", "Lock to Desktop (Non-intrusive, behind all apps)", 13);
            _lockButton.Click += delegate { SetLocked(true); };

            _deleteButton = CreateIconButton("\u2715", "Delete Note", 12);
            _deleteButton.Click += delegate { RequestDelete(); };

            rightToolbar.Children.Add(_lockButton);
            rightToolbar.Children.Add(_deleteButton);
            Grid.SetColumn(rightToolbar, 2);

            _unlockedButtonsGrid.Children.Add(leftToolbar);
            _unlockedButtonsGrid.Children.Add(rightToolbar);

            headerGrid.Children.Add(_unlockedButtonsGrid);
            _headerBorder.Child = headerGrid;

            // Body area
            Grid bodyGrid = new Grid();
            Grid.SetRow(bodyGrid, 1);

            _editor = new TextBox();
            _editor.AcceptsReturn = true;
            _editor.AcceptsTab = true;
            _editor.TextWrapping = TextWrapping.Wrap;
            _editor.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _editor.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _editor.BorderThickness = new Thickness(0);
            _editor.Background = Brushes.Transparent;
            _editor.Padding = new Thickness(12, 8, 12, 12);
            _editor.FontFamily = new FontFamily("Segoe UI");
            _editor.TextChanged += OnEditorTextChanged;
            _editor.PreviewMouseLeftButtonDown += OnEditorPreviewMouseDown;

            // Inline Delete Confirmation bar
            _confirmDeleteBar = new Border();
            _confirmDeleteBar.VerticalAlignment = VerticalAlignment.Top;
            _confirmDeleteBar.Background = new SolidColorBrush(Color.FromArgb(235, 30, 41, 59));
            _confirmDeleteBar.Padding = new Thickness(10, 6, 10, 6);
            _confirmDeleteBar.Visibility = Visibility.Collapsed;

            DockPanel confirmDock = new DockPanel();
            TextBlock confirmText = new TextBlock();
            confirmText.Text = "Delete this note?";
            confirmText.Foreground = Brushes.White;
            confirmText.FontSize = 12;
            confirmText.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(confirmText, Dock.Left);

            StackPanel confirmBtns = new StackPanel();
            confirmBtns.Orientation = Orientation.Horizontal;
            confirmBtns.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel.SetDock(confirmBtns, Dock.Right);

            Button yesDeleteBtn = new Button();
            yesDeleteBtn.Content = "Delete";
            yesDeleteBtn.Padding = new Thickness(8, 2, 8, 2);
            yesDeleteBtn.Margin = new Thickness(0, 0, 6, 0);
            yesDeleteBtn.Background = new SolidColorBrush(Color.FromRgb(220, 38, 38));
            yesDeleteBtn.Foreground = Brushes.White;
            yesDeleteBtn.BorderThickness = new Thickness(0);
            yesDeleteBtn.Cursor = Cursors.Hand;
            yesDeleteBtn.Click += delegate { ConfirmDelete(); };

            Button cancelDeleteBtn = new Button();
            cancelDeleteBtn.Content = "Cancel";
            cancelDeleteBtn.Padding = new Thickness(8, 2, 8, 2);
            cancelDeleteBtn.Background = new SolidColorBrush(Color.FromRgb(71, 85, 105));
            cancelDeleteBtn.Foreground = Brushes.White;
            cancelDeleteBtn.BorderThickness = new Thickness(0);
            cancelDeleteBtn.Cursor = Cursors.Hand;
            cancelDeleteBtn.Click += delegate { _confirmDeleteBar.Visibility = Visibility.Collapsed; };

            confirmBtns.Children.Add(yesDeleteBtn);
            confirmBtns.Children.Add(cancelDeleteBtn);
            confirmDock.Children.Add(confirmText);
            confirmDock.Children.Add(confirmBtns);
            _confirmDeleteBar.Child = confirmDock;

            bodyGrid.Children.Add(_editor);
            bodyGrid.Children.Add(_confirmDeleteBar);

            cardLayout.Children.Add(_headerBorder);
            cardLayout.Children.Add(bodyGrid);
            _cardBorder.Child = cardLayout;

            // Resize grips overlay
            _resizeThumbsGrid = BuildResizeThumbs();

            rootGrid.Children.Add(_cardBorder);
            rootGrid.Children.Add(_resizeThumbsGrid);

            BuildOptionsPopup();
            rootGrid.Children.Add(_optionsPopup);

            Content = rootGrid;
        }

        private Button CreateIconButton(string glyph, string tooltip, double fontSize)
        {
            Button btn = new Button();
            btn.Content = glyph;
            btn.ToolTip = tooltip;
            btn.FontSize = fontSize;
            btn.FontFamily = new FontFamily("Segoe UI Symbol, Segoe UI Emoji, Segoe UI");
            btn.Width = 26;
            btn.Height = 24;
            btn.Margin = new Thickness(1, 0, 1, 0);
            btn.BorderThickness = new Thickness(0);
            btn.Background = Brushes.Transparent;
            btn.Cursor = Cursors.Hand;
            btn.Focusable = false;

            // Clean flat button template
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "bd";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(32, 0, 0, 0)), "bd"));
            tpl.Triggers.Add(hover);

            Trigger pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(55, 0, 0, 0)), "bd"));
            tpl.Triggers.Add(pressed);

            tpl.VisualTree = border;
            btn.Template = tpl;
            return btn;
        }

        private void BuildOptionsPopup()
        {
            _optionsPopup = new Popup();
            _optionsPopup.PlacementTarget = _paletteButton;
            _optionsPopup.Placement = PlacementMode.Bottom;
            _optionsPopup.StaysOpen = false;
            _optionsPopup.AllowsTransparency = true;

            Border popupBorder = new Border();
            popupBorder.Background = new SolidColorBrush(Color.FromRgb(255, 255, 255));
            popupBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225));
            popupBorder.BorderThickness = new Thickness(1);
            popupBorder.CornerRadius = new CornerRadius(8);
            popupBorder.Padding = new Thickness(12);
            popupBorder.Margin = new Thickness(6);
            popupBorder.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 12,
                ShadowDepth = 2,
                Opacity = 0.2
            };

            StackPanel stack = new StackPanel();
            stack.Width = 228;

            TextBlock colorLabel = new TextBlock();
            colorLabel.Text = "Note Color";
            colorLabel.FontSize = 11.5;
            colorLabel.FontWeight = FontWeights.SemiBold;
            colorLabel.Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105));
            colorLabel.Margin = new Thickness(0, 0, 0, 6);
            stack.Children.Add(colorLabel);

            StackPanel swatches = new StackPanel();
            swatches.Orientation = Orientation.Horizontal;
            swatches.Margin = new Thickness(0, 0, 0, 10);
            for (int i = 0; i < ThemePalette.All.Count; i++)
            {
                ThemePalette pal = ThemePalette.All[i];
                Button sw = new Button();
                sw.Width = 26;
                sw.Height = 26;
                sw.Margin = new Thickness(0, 0, 5, 0);
                sw.ToolTip = pal.Name == "Red" ? "Red (High Priority)" : pal.Name;
                sw.Cursor = Cursors.Hand;
                sw.Focusable = false;

                ControlTemplate tpl = new ControlTemplate(typeof(Button));
                FrameworkElementFactory circle = new FrameworkElementFactory(typeof(Border));
                circle.SetValue(Border.CornerRadiusProperty, new CornerRadius(13));
                circle.SetValue(Border.BackgroundProperty, pal.SwatchBrush);
                circle.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)));
                circle.SetValue(Border.BorderThicknessProperty, new Thickness(1));
                tpl.VisualTree = circle;
                sw.Template = tpl;

                string themeName = pal.Name;
                sw.Click += delegate
                {
                    _note.Theme = themeName;
                    ApplyTheme();
                    ScheduleSave();
                };
                swatches.Children.Add(sw);
            }
            stack.Children.Add(swatches);

            // Opacity row
            DockPanel opHeader = new DockPanel();
            TextBlock opLabel = new TextBlock();
            opLabel.Text = "Opacity";
            opLabel.FontSize = 11.5;
            opLabel.FontWeight = FontWeights.SemiBold;
            opLabel.Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105));
            DockPanel.SetDock(opLabel, Dock.Left);

            _opacityValueText = new TextBlock();
            _opacityValueText.FontSize = 11.5;
            _opacityValueText.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
            _opacityValueText.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel.SetDock(_opacityValueText, Dock.Right);

            opHeader.Children.Add(opLabel);
            opHeader.Children.Add(_opacityValueText);
            stack.Children.Add(opHeader);

            _opacitySlider = new Slider();
            _opacitySlider.Minimum = 0.35;
            _opacitySlider.Maximum = 1.0;
            _opacitySlider.TickFrequency = 0.05;
            _opacitySlider.Margin = new Thickness(0, 2, 0, 10);
            _opacitySlider.ValueChanged += delegate
            {
                if (_isInitializing) return;
                _note.Opacity = _opacitySlider.Value;
                _cardBorder.Opacity = _note.Opacity;
                _opacityValueText.Text = string.Format("{0:0}%", _note.Opacity * 100);
                ScheduleSave();
            };
            stack.Children.Add(_opacitySlider);

            // Font size row
            DockPanel fontRow = new DockPanel();
            fontRow.Margin = new Thickness(0, 0, 0, 8);
            TextBlock fontLbl = new TextBlock();
            fontLbl.Text = "Text Size";
            fontLbl.FontSize = 11.5;
            fontLbl.FontWeight = FontWeights.SemiBold;
            fontLbl.Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105));
            fontLbl.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(fontLbl, Dock.Left);

            StackPanel fontBtns = new StackPanel();
            fontBtns.Orientation = Orientation.Horizontal;
            fontBtns.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel.SetDock(fontBtns, Dock.Right);

            Button smallerBtn = new Button { Content = "A-", Width = 30, Height = 22, Margin = new Thickness(0, 0, 4, 0), Cursor = Cursors.Hand };
            smallerBtn.Click += delegate { ChangeFontSize(-1.5); };
            Button largerBtn = new Button { Content = "A+", Width = 30, Height = 22, Cursor = Cursors.Hand };
            largerBtn.Click += delegate { ChangeFontSize(1.5); };

            fontBtns.Children.Add(smallerBtn);
            fontBtns.Children.Add(largerBtn);
            fontRow.Children.Add(fontLbl);
            fontRow.Children.Add(fontBtns);
            stack.Children.Add(fontRow);

            // Always on Top (only when unlocked)
            _alwaysOnTopCheck = new CheckBox();
            _alwaysOnTopCheck.Content = "Float on top (while unlocked)";
            _alwaysOnTopCheck.FontSize = 11.5;
            _alwaysOnTopCheck.Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85));
            _alwaysOnTopCheck.Margin = new Thickness(0, 2, 0, 6);
            _alwaysOnTopCheck.Checked += delegate { SetAlwaysOnTop(true); };
            _alwaysOnTopCheck.Unchecked += delegate { SetAlwaysOnTop(false); };
            stack.Children.Add(_alwaysOnTopCheck);

            // Manage Notes shortcut
            Button mgrBtn = new Button();
            mgrBtn.Content = "Open Notes Manager...";
            mgrBtn.Padding = new Thickness(6, 5, 6, 5);
            mgrBtn.Margin = new Thickness(0, 4, 0, 0);
            mgrBtn.Cursor = Cursors.Hand;
            mgrBtn.Click += delegate
            {
                _optionsPopup.IsOpen = false;
                _controller.ShowManagerWindow();
            };
            stack.Children.Add(mgrBtn);

            popupBorder.Child = stack;
            _optionsPopup.Child = popupBorder;
        }

        private Grid BuildResizeThumbs()
        {
            Grid g = new Grid();
            const double edge = 6;
            const double corner = 12;

            g.Children.Add(CreateThumb(HorizontalAlignment.Left, VerticalAlignment.Stretch, edge, double.NaN, Cursors.SizeWE, -1, 0));
            g.Children.Add(CreateThumb(HorizontalAlignment.Right, VerticalAlignment.Stretch, edge, double.NaN, Cursors.SizeWE, 1, 0));
            g.Children.Add(CreateThumb(HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, edge, Cursors.SizeNS, 0, -1));
            g.Children.Add(CreateThumb(HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, edge, Cursors.SizeNS, 0, 1));

            g.Children.Add(CreateThumb(HorizontalAlignment.Left, VerticalAlignment.Top, corner, corner, Cursors.SizeNWSE, -1, -1));
            g.Children.Add(CreateThumb(HorizontalAlignment.Right, VerticalAlignment.Top, corner, corner, Cursors.SizeNESW, 1, -1));
            g.Children.Add(CreateThumb(HorizontalAlignment.Left, VerticalAlignment.Bottom, corner, corner, Cursors.SizeNESW, -1, 1));
            g.Children.Add(CreateThumb(HorizontalAlignment.Right, VerticalAlignment.Bottom, corner, corner, Cursors.SizeNWSE, 1, 1));

            return g;
        }

        private Thumb CreateThumb(
            HorizontalAlignment hAlign,
            VerticalAlignment vAlign,
            double width,
            double height,
            Cursor cursor,
            int dx,
            int dy)
        {
            Thumb t = new Thumb();
            t.HorizontalAlignment = hAlign;
            t.VerticalAlignment = vAlign;
            if (!double.IsNaN(width)) t.Width = width;
            if (!double.IsNaN(height)) t.Height = height;
            t.Cursor = cursor;
            t.Opacity = 0.0;

            t.DragDelta += delegate(object sender, DragDeltaEventArgs e)
            {
                if (_note.IsLocked) return;

                if (dx < 0)
                {
                    double newWidth = Math.Max(MinWidth, Width - e.HorizontalChange);
                    double delta = Width - newWidth;
                    Left += delta;
                    Width = newWidth;
                }
                else if (dx > 0)
                {
                    Width = Math.Max(MinWidth, Width + e.HorizontalChange);
                }

                if (dy < 0)
                {
                    double newHeight = Math.Max(MinHeight, Height - e.VerticalChange);
                    double delta = Height - newHeight;
                    Top += delta;
                    Height = newHeight;
                }
                else if (dy > 0)
                {
                    Height = Math.Max(MinHeight, Height + e.VerticalChange);
                }
            };

            return t;
        }

        private void ApplyModelToUI()
        {
            _editor.Text = _note.Content ?? string.Empty;
            _editor.FontSize = _note.FontSize;
            _cardBorder.Opacity = _note.Opacity;
            _opacitySlider.Value = _note.Opacity;
            _opacityValueText.Text = string.Format("{0:0}%", _note.Opacity * 100);
            _alwaysOnTopCheck.IsChecked = _note.IsAlwaysOnTop;

            ApplyTheme();
            ApplyLockVisualState();
        }

        private void ApplyTheme()
        {
            ThemePalette pal = ThemePalette.Get(_note.Theme);
            _cardBorder.Background = pal.BodyBrush;
            _cardBorder.BorderBrush = pal.BorderBrush;
            _headerBorder.Background = pal.HeaderBrush;
            _editor.Foreground = pal.TextBrush;
            _editor.CaretBrush = _note.IsLocked ? Brushes.Transparent : pal.TextBrush;

            // Update header icon foregrounds to match theme text
            UpdateChildrenForeground(_unlockedButtonsGrid, pal.TextBrush);
        }

        private static void UpdateChildrenForeground(DependencyObject parent, Brush brush)
        {
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                Button b = child as Button;
                if (b != null)
                {
                    b.Foreground = brush;
                }
                else
                {
                    UpdateChildrenForeground(child, brush);
                }
            }
        }

        private void ApplyLockVisualState()
        {
            if (_note.IsLocked)
            {
                _unlockedButtonsGrid.Visibility = Visibility.Collapsed;
                _resizeThumbsGrid.Visibility = Visibility.Collapsed;
                _confirmDeleteBar.Visibility = Visibility.Collapsed;
                _optionsPopup.IsOpen = false;

                _editor.IsReadOnly = true;
                _editor.IsHitTestVisible = false;
                _editor.Focusable = false;
                _editor.CaretBrush = Brushes.Transparent;
                if (_editor.IsKeyboardFocused)
                {
                    Keyboard.ClearFocus();
                }
                _headerBorder.Cursor = Cursors.Arrow;
            }
            else
            {
                _unlockedButtonsGrid.Visibility = Visibility.Visible;
                _resizeThumbsGrid.Visibility = Visibility.Visible;

                _editor.IsReadOnly = false;
                _editor.IsHitTestVisible = true;
                _editor.Focusable = true;
                _editor.CaretBrush = ThemePalette.Get(_note.Theme).TextBrush;
                _headerBorder.Cursor = Cursors.SizeAll;
            }
        }

        public void SetLocked(bool locked)
        {
            if (_note.IsLocked == locked)
            {
                // Still refresh Win32 flags in case ClickThrough changed
                ApplyWin32DesktopState();
                ApplyLockVisualState();
                return;
            }

            _note.IsLocked = locked;
            _note.UpdatedUtc = DateTime.UtcNow.ToString("o");
            ApplyLockVisualState();
            ApplyWin32DesktopState();
            ScheduleSave();
            _controller.NotifyStateChanged();
        }

        public void RefreshClickThroughAndDesktopLayer()
        {
            ApplyLockVisualState();
            ApplyWin32DesktopState();
        }

        public void ToggleLock()
        {
            SetLocked(!_note.IsLocked);
        }

        private void SetAlwaysOnTop(bool top)
        {
            if (_isInitializing) return;
            _note.IsAlwaysOnTop = top;
            if (!_note.IsLocked)
            {
                Topmost = top;
            }
            ScheduleSave();
        }

        private void ChangeFontSize(double delta)
        {
            double next = Math.Max(10.0, Math.Min(28.0, _note.FontSize + delta));
            _note.FontSize = next;
            _editor.FontSize = next;
            ScheduleSave();
        }

        private void InsertChecklistItem()
        {
            int caret = _editor.CaretIndex;
            string text = _editor.Text ?? string.Empty;
            string prefix = (caret == 0 || text[caret - 1] == '\n') ? "\u2610 " : "\r\n\u2610 ";
            _editor.Text = text.Insert(caret, prefix);
            _editor.CaretIndex = caret + prefix.Length;
            _editor.Focus();
        }

        private void InsertHighPriorityMarker()
        {
            int caret = _editor.CaretIndex;
            string text = _editor.Text ?? string.Empty;
            string prefix = (caret == 0 || text[caret - 1] == '\n') ? "\u2605 " : "\r\n\u2605 ";
            _editor.Text = text.Insert(caret, prefix);
            _editor.CaretIndex = caret + prefix.Length;
            _editor.Focus();
        }

        private void OnEditorPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_note.IsLocked) return;

            // Allow clicking ☐ or ☑ characters in the note to toggle them!
            Point pt = e.GetPosition(_editor);
            int charIdx = _editor.GetCharacterIndexFromPoint(pt, false);
            if (charIdx >= 0 && charIdx < _editor.Text.Length)
            {
                char ch = _editor.Text[charIdx];
                if (ch == '\u2610' || ch == '\u2611')
                {
                    char replacement = (ch == '\u2610') ? '\u2611' : '\u2610';
                    string txt = _editor.Text;
                    _editor.Text = txt.Substring(0, charIdx) + replacement + txt.Substring(charIdx + 1);
                    _editor.CaretIndex = charIdx + 1;
                    e.Handled = true;
                }
            }
        }

        private void RequestDelete()
        {
            if (string.IsNullOrWhiteSpace(_editor.Text))
            {
                ConfirmDelete();
            }
            else
            {
                _confirmDeleteBar.Visibility = Visibility.Visible;
            }
        }

        private void ConfirmDelete()
        {
            _isClosingCleanly = true;
            _saveTimer.Stop();
            _progmanRetryTimer.Stop();
            _controller.DeleteNote(_note.Id);
            Close();
        }

        public void ForceCloseWithoutDeleting()
        {
            _isClosingCleanly = true;
            _saveTimer.Stop();
            _progmanRetryTimer.Stop();
            Close();
        }

        private void OnHeaderMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_note.IsLocked) return;
            if (e.ChangedButton == MouseButton.Left)
            {
                try
                {
                    DragMove();
                }
                catch { }
            }
        }

        private void OnEditorTextChanged(object sender, TextChangedEventArgs e)
        {
            if (_isInitializing) return;
            _note.Content = _editor.Text;
            _note.UpdatedUtc = DateTime.UtcNow.ToString("o");
            ScheduleSave();
        }

        private void OnBoundsChanged(object sender, EventArgs e)
        {
            if (_isInitializing || WindowState == WindowState.Minimized) return;
            _note.Left = Left;
            _note.Top = Top;
            _note.Width = Width;
            _note.Height = Height;
            _note.UpdatedUtc = DateTime.UtcNow.ToString("o");
            ScheduleSave();
        }

        private void ScheduleSave()
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        private void OnSaveTimerTick(object sender, EventArgs e)
        {
            _saveTimer.Stop();
            _controller.SaveNow();
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            _hwndSource = HwndSource.FromHwnd(hwnd);
            if (_hwndSource != null)
            {
                _hwndSource.AddHook(WndProc);
            }
            _taskbarCreatedMsg = Win32.RegisterWindowMessage("TaskbarCreated");
            ApplyWin32DesktopState();
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            ApplyWin32DesktopState();
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_isClosingCleanly)
            {
                // Ignore Alt+F4 accidental close when locked; save otherwise
                if (_note.IsLocked)
                {
                    e.Cancel = true;
                    return;
                }
            }
            _saveTimer.Stop();
            _progmanRetryTimer.Stop();
            if (_hwndSource != null)
            {
                _hwndSource.RemoveHook(WndProc);
            }
        }

        private void OnProgmanRetryTick(object sender, EventArgs e)
        {
            if (!_note.IsLocked)
            {
                _progmanRetryTimer.Stop();
                return;
            }
            IntPtr progman = Win32.GetProgmanHandle();
            if (progman != IntPtr.Zero)
            {
                _progmanRetryTimer.Stop();
                ApplyWin32DesktopState();
            }
        }

        public void ApplyWin32DesktopState()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            int exStyle = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt32();

            // Always hide from Taskbar and Alt+Tab
            exStyle |= Win32.WS_EX_TOOLWINDOW;
            exStyle &= ~Win32.WS_EX_APPWINDOW;

            if (_note.IsLocked)
            {
                exStyle |= Win32.WS_EX_NOACTIVATE;
                if (_controller.State.ClickThroughWhenLocked)
                {
                    exStyle |= Win32.WS_EX_TRANSPARENT;
                }
                else
                {
                    exStyle &= ~Win32.WS_EX_TRANSPARENT;
                }

                Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, new IntPtr(exStyle));

                Topmost = false;

                // Attach owner to Progman so Win+D keeps desktop-locked notes visible above wallpaper & below all apps
                IntPtr progman = Win32.GetProgmanHandle();
                if (progman != IntPtr.Zero)
                {
                    Win32.SetWindowLongPtr(hwnd, Win32.GWLP_HWNDPARENT, progman);
                }
                else
                {
                    _progmanRetryTimer.Start();
                }

                if (Win32.IsIconic(hwnd))
                {
                    Win32.ShowWindow(hwnd, Win32.SW_SHOWNOACTIVATE);
                }

                Win32.SetWindowPos(
                    hwnd,
                    Win32.HWND_BOTTOM,
                    0, 0, 0, 0,
                    Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE | Win32.SWP_FRAMECHANGED);
            }
            else
            {
                exStyle &= ~Win32.WS_EX_NOACTIVATE;
                exStyle &= ~Win32.WS_EX_TRANSPARENT;

                Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, new IntPtr(exStyle));
                Win32.SetWindowLongPtr(hwnd, Win32.GWLP_HWNDPARENT, IntPtr.Zero);

                Topmost = _note.IsAlwaysOnTop;
                Win32.SetWindowPos(
                    hwnd,
                    _note.IsAlwaysOnTop ? Win32.HWND_TOPMOST : Win32.HWND_NOTOPMOST,
                    0, 0, 0, 0,
                    Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE | Win32.SWP_FRAMECHANGED);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (_taskbarCreatedMsg != 0 && (uint)msg == _taskbarCreatedMsg)
            {
                if (_note.IsLocked)
                {
                    ApplyWin32DesktopState();
                }
                return IntPtr.Zero;
            }

            if (_note.IsLocked)
            {
                if (msg == Win32.WM_MOUSEACTIVATE)
                {
                    handled = true;
                    return new IntPtr(Win32.MA_NOACTIVATE);
                }

                if (msg == Win32.WM_SYSCOMMAND)
                {
                    int cmd = wParam.ToInt32() & 0xFFF0;
                    if (cmd == Win32.SC_MINIMIZE)
                    {
                        // Prevent locked desktop notes from minimizing on Show Desktop
                        handled = true;
                        return IntPtr.Zero;
                    }
                }

                if (msg == Win32.WM_WINDOWPOSCHANGING)
                {
                    Win32.WINDOWPOS wp = (Win32.WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(Win32.WINDOWPOS));
                    // Always pin Z-order to bottom (just above Progman desktop) so it never covers other apps
                    wp.hwndInsertAfter = Win32.HWND_BOTTOM;
                    wp.flags &= ~Win32.SWP_NOZORDER;
                    wp.flags |= Win32.SWP_NOACTIVATE;
                    Marshal.StructureToPtr(wp, lParam, true);
                }
            }

            return IntPtr.Zero;
        }

        public void BringToFrontForEdit()
        {
            if (_note.IsLocked)
            {
                SetLocked(false);
            }
            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }
            Show();
            Activate();
            _editor.Focus();
        }
    }
}
