using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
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
        private readonly DispatcherTimer _starBlinkTimer;

        private Border _cardBorder;
        private Border _headerBorder;
        private Border _formatBar;
        private Grid _unlockedButtonsGrid;
        private Button _lockButton;
        private Button _paletteButton;
        private Button _deleteButton;
        private RichTextBox _editor;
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
        private bool _starBlinkOn = true;
        private bool _isBlinkingStars = false;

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

            _starBlinkTimer = new DispatcherTimer();
            _starBlinkTimer.Interval = TimeSpan.FromMilliseconds(550);
            _starBlinkTimer.Tick += OnStarBlinkTick;

            ConfigureWindowProperties();
            BuildVisualTree();
            ApplyModelToUI();

            _isInitializing = false;
            _starBlinkTimer.Start();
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
            cardLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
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

            // Compact selection formatting bar (visible while unlocked)
            _formatBar = BuildFormatBar();
            Grid.SetRow(_formatBar, 1);

            // Body area
            Grid bodyGrid = new Grid();
            Grid.SetRow(bodyGrid, 2);

            _editor = new RichTextBox();
            _editor.AcceptsReturn = true;
            _editor.AcceptsTab = true;
            _editor.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _editor.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _editor.BorderThickness = new Thickness(0);
            _editor.Background = Brushes.Transparent;
            _editor.Padding = new Thickness(12, 8, 12, 12);
            _editor.FontFamily = new FontFamily("Segoe UI");
            _editor.Document.PagePadding = new Thickness(0);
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
            cardLayout.Children.Add(_formatBar);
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

        private Border BuildFormatBar()
        {
            Border bar = new Border();
            bar.Padding = new Thickness(8, 3, 8, 3);
            bar.BorderThickness = new Thickness(0, 0, 0, 1);
            bar.BorderBrush = new SolidColorBrush(Color.FromArgb(24, 0, 0, 0));

            WrapPanel panel = new WrapPanel();
            panel.Orientation = Orientation.Horizontal;
            panel.VerticalAlignment = VerticalAlignment.Center;

            Button boldBtn = CreateFormatButton("B", "Bold (Ctrl+B)");
            boldBtn.FontWeight = FontWeights.Bold;
            boldBtn.Click += delegate { EditingCommands.ToggleBold.Execute(null, _editor); _editor.Focus(); };

            Button italicBtn = CreateFormatButton("I", "Italic (Ctrl+I)");
            italicBtn.FontStyle = FontStyles.Italic;
            italicBtn.Click += delegate { EditingCommands.ToggleItalic.Execute(null, _editor); _editor.Focus(); };

            Button underlineBtn = CreateFormatButton("U", "Underline (Ctrl+U)");
            TextBlock uText = new TextBlock { Text = "U", TextDecorations = TextDecorations.Underline };
            underlineBtn.Content = uText;
            underlineBtn.Click += delegate { EditingCommands.ToggleUnderline.Execute(null, _editor); _editor.Focus(); };

            Button sizeDownBtn = CreateFormatButton("A-", "Decrease Selected Text Size");
            sizeDownBtn.Width = 24;
            sizeDownBtn.FontSize = 10.5;
            sizeDownBtn.Click += delegate { ApplySelectionFontSize(-1.5); };

            Button sizeUpBtn = CreateFormatButton("A+", "Increase Selected Text Size");
            sizeUpBtn.Width = 24;
            sizeUpBtn.FontSize = 10.5;
            sizeUpBtn.Click += delegate { ApplySelectionFontSize(1.5); };

            panel.Children.Add(boldBtn);
            panel.Children.Add(italicBtn);
            panel.Children.Add(underlineBtn);
            panel.Children.Add(sizeDownBtn);
            panel.Children.Add(sizeUpBtn);

            Border sep = new Border();
            sep.Width = 1;
            sep.Height = 14;
            sep.Margin = new Thickness(4, 0, 5, 0);
            sep.Background = new SolidColorBrush(Color.FromArgb(40, 0, 0, 0));
            panel.Children.Add(sep);

            string[] textColors = new string[] { "#111827", "#DC2626", "#2563EB", "#16A34A", "#EA580C", "#FFFFFF" };
            string[] colorNames = new string[] { "Black", "Red", "Blue", "Green", "Orange", "White" };
            for (int i = 0; i < textColors.Length; i++)
            {
                Color c = (Color)ColorConverter.ConvertFromString(textColors[i]);
                SolidColorBrush brush = new SolidColorBrush(c);
                brush.Freeze();

                Button sw = new Button();
                sw.Width = 14;
                sw.Height = 14;
                sw.Margin = new Thickness(0, 0, 4, 0);
                sw.ToolTip = "Text Color: " + colorNames[i];
                sw.Cursor = Cursors.Hand;
                sw.Focusable = false;

                ControlTemplate tpl = new ControlTemplate(typeof(Button));
                FrameworkElementFactory dot = new FrameworkElementFactory(typeof(Border));
                dot.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
                dot.SetValue(Border.BackgroundProperty, brush);
                dot.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)));
                dot.SetValue(Border.BorderThicknessProperty, new Thickness(1));
                tpl.VisualTree = dot;
                sw.Template = tpl;

                Color targetColor = c;
                sw.Click += delegate { ApplySelectionColor(targetColor); };
                panel.Children.Add(sw);
            }

            bar.Child = panel;
            return bar;
        }

        private Button CreateFormatButton(string text, string tooltip)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.ToolTip = tooltip;
            btn.FontSize = 11.5;
            btn.Width = 22;
            btn.Height = 20;
            btn.Margin = new Thickness(0, 0, 2, 0);
            btn.BorderThickness = new Thickness(0);
            btn.Background = Brushes.Transparent;
            btn.Cursor = Cursors.Hand;
            btn.Focusable = false;

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(28, 0, 0, 0)), "bd"));
            tpl.Triggers.Add(hover);

            Trigger pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(50, 0, 0, 0)), "bd"));
            tpl.Triggers.Add(pressed);

            tpl.VisualTree = bd;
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
            _editor.FontSize = _note.FontSize;
            LoadDocumentContent();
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
            _formatBar.Background = pal.BodyBrush;
            _editor.Foreground = pal.TextBrush;
            _editor.CaretBrush = _note.IsLocked ? Brushes.Transparent : pal.TextBrush;

            // Update header and format bar icon foregrounds to match theme text
            UpdateChildrenForeground(_unlockedButtonsGrid, pal.TextBrush);
            UpdateChildrenForeground(_formatBar, pal.TextBrush);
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
                _formatBar.Visibility = Visibility.Collapsed;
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
                _formatBar.Visibility = Visibility.Visible;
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

        private string GetPlainText()
        {
            TextRange range = new TextRange(_editor.Document.ContentStart, _editor.Document.ContentEnd);
            return (range.Text ?? string.Empty).TrimEnd('\r', '\n');
        }

        private void LoadDocumentContent()
        {
            _editor.Document.Blocks.Clear();
            if (!string.IsNullOrEmpty(_note.RichContent))
            {
                try
                {
                    TextRange range = new TextRange(_editor.Document.ContentStart, _editor.Document.ContentEnd);
                    byte[] bytes = Encoding.UTF8.GetBytes(_note.RichContent);
                    using (MemoryStream ms = new MemoryStream(bytes))
                    {
                        range.Load(ms, DataFormats.Xaml);
                    }
                    _editor.Document.PagePadding = new Thickness(0);
                    return;
                }
                catch { }
            }

            string plain = _note.Content ?? string.Empty;
            string[] lines = plain.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                Paragraph p = new Paragraph(new Run(lines[i]));
                p.Margin = new Thickness(0);
                _editor.Document.Blocks.Add(p);
            }
        }

        private void SaveDocumentContent()
        {
            _note.Content = GetPlainText();
            try
            {
                TextRange range = new TextRange(_editor.Document.ContentStart, _editor.Document.ContentEnd);
                using (MemoryStream ms = new MemoryStream())
                {
                    range.Save(ms, DataFormats.Xaml);
                    _note.RichContent = Encoding.UTF8.GetString(ms.ToArray());
                }
            }
            catch { }
        }

        private void ApplySelectionColor(Color color)
        {
            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Freeze();
            _editor.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, brush);
            _editor.Focus();
            SaveDocumentContent();
            ScheduleSave();
        }

        private void ApplySelectionFontSize(double delta)
        {
            if (_editor.Selection.IsEmpty)
            {
                ChangeFontSize(delta);
                return;
            }

            object current = _editor.Selection.GetPropertyValue(TextElement.FontSizeProperty);
            double size = _note.FontSize;
            if (current != DependencyProperty.UnsetValue && current is double)
            {
                size = (double)current;
            }
            double next = Math.Max(8.0, Math.Min(48.0, size + delta));
            _editor.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, next);
            _editor.Focus();
            SaveDocumentContent();
            ScheduleSave();
        }

        private void InsertLinePrefix(string symbol)
        {
            TextPointer caret = _editor.CaretPosition;
            if (caret == null) return;
            string before = caret.GetTextInRun(LogicalDirection.Backward);
            bool atLineStart = string.IsNullOrEmpty(before);
            string insertText = atLineStart ? symbol + " " : "\r\n" + symbol + " ";
            caret.InsertTextInRun(insertText);
            _editor.CaretPosition = caret.GetPositionAtOffset(insertText.Length) ?? _editor.Document.ContentEnd;
            _editor.Focus();
        }

        private void InsertChecklistItem()
        {
            InsertLinePrefix("\u2610");
        }

        private void InsertHighPriorityMarker()
        {
            TextPointer caret = _editor.CaretPosition;
            if (caret == null) return;
            string before = caret.GetTextInRun(LogicalDirection.Backward);
            bool atLineStart = string.IsNullOrEmpty(before);

            _isBlinkingStars = true;
            try
            {
                if (!atLineStart)
                {
                    caret.InsertTextInRun("\r\n");
                    caret = caret.GetPositionAtOffset(2) ?? caret;
                }
                Run starRun = new Run("\u2605");
                starRun.Foreground = ThemePalette.Get(_note.Theme).TextBrush;
                starRun.Tag = "hp_star";

                Paragraph p = caret.Paragraph;
                if (p != null)
                {
                    TextPointer nextPos = caret.InsertTextInRun(" ");
                    Run spaceRun = new Run(" ");
                    Inline currentInline = caret.Parent as Inline;
                    if (currentInline != null && currentInline.Parent == p)
                    {
                        p.Inlines.InsertBefore(currentInline, starRun);
                    }
                    else
                    {
                        p.Inlines.Add(starRun);
                        p.Inlines.Add(spaceRun);
                    }
                    _editor.CaretPosition = (nextPos != null ? nextPos.GetPositionAtOffset(1) : null) ?? _editor.Document.ContentEnd;
                }
                else
                {
                    InsertLinePrefix("\u2605");
                }
            }
            catch
            {
                InsertLinePrefix("\u2605");
            }
            finally
            {
                _isBlinkingStars = false;
            }
            _editor.Focus();
            SaveDocumentContent();
            ScheduleSave();
        }

        private void OnStarBlinkTick(object sender, EventArgs e)
        {
            if (_editor == null || _editor.Document == null) return;

            string plain = GetPlainText();
            if (plain.IndexOf('\u2605') < 0) return;

            _starBlinkOn = !_starBlinkOn;
            Brush visibleBrush = ThemePalette.Get(_note.Theme).TextBrush;
            Brush targetBrush = _starBlinkOn ? visibleBrush : Brushes.Transparent;

            _isBlinkingStars = true;
            try
            {
                foreach (Block block in _editor.Document.Blocks)
                {
                    Paragraph p = block as Paragraph;
                    if (p == null) continue;

                    // Copy inline list before potential splitting
                    System.Collections.Generic.List<Inline> inlines = new System.Collections.Generic.List<Inline>(p.Inlines);
                    for (int i = 0; i < inlines.Count; i++)
                    {
                        Run run = inlines[i] as Run;
                        if (run == null) continue;
                        string t = run.Text;
                        if (string.IsNullOrEmpty(t) || t.IndexOf('\u2605') < 0) continue;

                        if (t == "\u2605")
                        {
                            run.Foreground = targetBrush;
                        }
                        else if (!_editor.IsKeyboardFocused || _note.IsLocked)
                        {
                            // Split mixed runs when not actively typing so only the star blinks
                            int idx = t.IndexOf('\u2605');
                            Inline anchor = run;
                            if (idx > 0)
                            {
                                Run before = new Run(t.Substring(0, idx));
                                before.Foreground = run.Foreground;
                                before.FontSize = run.FontSize;
                                before.FontWeight = run.FontWeight;
                                before.FontStyle = run.FontStyle;
                                before.TextDecorations = run.TextDecorations;
                                p.Inlines.InsertBefore(anchor, before);
                            }
                            Run star = new Run("\u2605");
                            star.Foreground = targetBrush;
                            star.FontSize = run.FontSize;
                            star.FontWeight = run.FontWeight;
                            star.Tag = "hp_star";
                            p.Inlines.InsertBefore(anchor, star);
                            if (idx + 1 < t.Length)
                            {
                                Run after = new Run(t.Substring(idx + 1));
                                after.Foreground = run.Foreground;
                                after.FontSize = run.FontSize;
                                after.FontWeight = run.FontWeight;
                                after.FontStyle = run.FontStyle;
                                after.TextDecorations = run.TextDecorations;
                                p.Inlines.InsertBefore(anchor, after);
                            }
                            p.Inlines.Remove(run);
                        }
                    }
                }
            }
            catch { }
            finally
            {
                _isBlinkingStars = false;
            }
        }

        private void OnEditorPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_note.IsLocked) return;

            // Allow clicking ☐ or ☑ characters in the note to toggle them!
            Point pt = e.GetPosition(_editor);
            TextPointer tp = _editor.GetPositionFromPoint(pt, false);
            if (tp != null)
            {
                string forward = tp.GetTextInRun(LogicalDirection.Forward);
                if (!string.IsNullOrEmpty(forward) && (forward[0] == '\u2610' || forward[0] == '\u2611'))
                {
                    char replacement = (forward[0] == '\u2610') ? '\u2611' : '\u2610';
                    TextPointer next = tp.GetPositionAtOffset(1);
                    if (next != null)
                    {
                        TextRange tr = new TextRange(tp, next);
                        tr.Text = replacement.ToString();
                        e.Handled = true;
                        SaveDocumentContent();
                        ScheduleSave();
                    }
                }
            }
        }

        private void RequestDelete()
        {
            if (string.IsNullOrWhiteSpace(GetPlainText()))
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
            _starBlinkTimer.Stop();
            _controller.DeleteNote(_note.Id);
            Close();
        }

        public void ForceCloseWithoutDeleting()
        {
            _isClosingCleanly = true;
            _saveTimer.Stop();
            _progmanRetryTimer.Stop();
            _starBlinkTimer.Stop();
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
            if (_isInitializing || _isBlinkingStars) return;
            SaveDocumentContent();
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
            _starBlinkTimer.Stop();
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
