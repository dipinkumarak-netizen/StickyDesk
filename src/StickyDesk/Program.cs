using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using StickyDesk.Interop;
using StickyDesk.Models;
using StickyDesk.UI;
using Forms = System.Windows.Forms;

namespace StickyDesk
{
    public sealed class AppController
    {
        private const int HotkeyNewNoteId = 0x5101;
        private const int HotkeyToggleLockAllId = 0x5102;
        private const uint VkN = 0x4E;
        private const uint VkL = 0x4C;

        private readonly Application _app;
        private readonly AppState _state;
        private readonly List<NoteWindow> _windows = new List<NoteWindow>();
        private readonly bool _startedWithAutostart;

        private Forms.NotifyIcon _trayIcon;
        private Forms.ToolStripMenuItem _clickThroughMenuItem;
        private Forms.ToolStripMenuItem _startupMenuItem;
        private ManagerWindow _managerWindow;
        private System.Drawing.Icon _appIcon;
        private HwndSource _hotkeySink;

        public AppState State { get { return _state; } }

        public AppController(Application app, bool startedWithAutostart)
        {
            _app = app;
            _startedWithAutostart = startedWithAutostart;
            _state = NotesStorage.Load();
        }

        public System.Drawing.Icon GetAppIcon()
        {
            if (_appIcon != null) return _appIcon;
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("StickyDesk.ico"))
                {
                    if (s != null)
                    {
                        _appIcon = new System.Drawing.Icon(s);
                        return _appIcon;
                    }
                }
            }
            catch { }

            try
            {
                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                string icoPath = Path.Combine(exeDir, "StickyDesk.ico");
                if (File.Exists(icoPath))
                {
                    _appIcon = new System.Drawing.Icon(icoPath);
                    return _appIcon;
                }
            }
            catch { }

            _appIcon = System.Drawing.SystemIcons.Application;
            return _appIcon;
        }

        public void Initialize()
        {
            try
            {
                SetupTrayIcon();
                SetupHotkeyWindow();
                UpdateHotkeys();

                SystemEvents.SessionEnding += OnSystemSessionEnding;
                SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

                if (_state.Notes.Count == 0)
                {
                    // Always start with at least one note if empty on first launch
                    NoteItem fresh = new NoteItem();
                    fresh.Theme = _state.DefaultTheme;
                    fresh.Opacity = _state.DefaultOpacity;
                    _state.Notes.Add(fresh);
                    NotesStorage.Save(_state);
                }

                for (int i = 0; i < _state.Notes.Count; i++)
                {
                    OpenNoteWindow(_state.Notes[i]);
                }

                if (!_startedWithAutostart)
                {
                    // Show a gentle tray balloon only on first/manual start if all notes are locked
                    bool anyLocked = false;
                    for (int i = 0; i < _state.Notes.Count; i++)
                    {
                        if (_state.Notes[i].IsLocked) { anyLocked = true; break; }
                    }
                    if (anyLocked && _trayIcon != null)
                    {
                        _trayIcon.ShowBalloonTip(
                            2500,
                            "StickyDesk is running",
                            "Right-click this tray icon to create notes, unlock, or open Notes Manager.",
                            Forms.ToolTipIcon.Info);
                    }
                }
            }
            catch (Exception ex)
            {
                LogError("Initialize", ex);
                throw;
            }
        }

        public static void LogError(string where, Exception ex)
        {
            try
            {
                Directory.CreateDirectory(NotesStorage.DataDirectory);
                File.AppendAllText(
                    Path.Combine(NotesStorage.DataDirectory, "error.log"),
                    DateTime.UtcNow.ToString("o") + " [" + where + "] " + ex.ToString() + Environment.NewLine);
            }
            catch { }
        }

        private void SetupTrayIcon()
        {
            _trayIcon = new Forms.NotifyIcon();
            _trayIcon.Icon = GetAppIcon();
            _trayIcon.Text = "StickyDesk — Desktop Sticky Notes";
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate { ShowManagerWindow(); };

            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();

            Forms.ToolStripMenuItem newNoteItem = new Forms.ToolStripMenuItem("New Sticky Note (Ctrl+Alt+N)");
            newNoteItem.Font = new System.Drawing.Font(menu.Font, System.Drawing.FontStyle.Bold);
            newNoteItem.Click += delegate { CreateNewNote(); };

            Forms.ToolStripMenuItem managerItem = new Forms.ToolStripMenuItem("Notes Manager && Settings...");
            managerItem.Click += delegate { ShowManagerWindow(); };

            Forms.ToolStripMenuItem lockAllItem = new Forms.ToolStripMenuItem("Lock All to Desktop");
            lockAllItem.Click += delegate { SetAllLocked(true); };

            Forms.ToolStripMenuItem unlockAllItem = new Forms.ToolStripMenuItem("Unlock All Notes");
            unlockAllItem.Click += delegate { SetAllLocked(false); };

            _clickThroughMenuItem = new Forms.ToolStripMenuItem("Click-Through When Locked");
            _clickThroughMenuItem.CheckOnClick = false;
            _clickThroughMenuItem.Checked = _state.ClickThroughWhenLocked;
            _clickThroughMenuItem.Click += delegate
            {
                SetClickThroughWhenLocked(!_state.ClickThroughWhenLocked);
            };

            _startupMenuItem = new Forms.ToolStripMenuItem("Start Automatically on Windows Boot");
            _startupMenuItem.CheckOnClick = false;
            _startupMenuItem.Checked = StartupManager.IsStartupEnabled();
            _startupMenuItem.Click += delegate
            {
                bool next = !StartupManager.IsStartupEnabled();
                StartupManager.SetStartupEnabled(next);
                NotifyStateChanged();
            };

            Forms.ToolStripMenuItem exitItem = new Forms.ToolStripMenuItem("Exit StickyDesk");
            exitItem.Click += delegate { ShutdownCleanly(); };

            menu.Items.Add(newNoteItem);
            menu.Items.Add(managerItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(lockAllItem);
            menu.Items.Add(unlockAllItem);
            menu.Items.Add(_clickThroughMenuItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(_startupMenuItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(exitItem);

            menu.Opening += delegate
            {
                _clickThroughMenuItem.Checked = _state.ClickThroughWhenLocked;
                _startupMenuItem.Checked = StartupManager.IsStartupEnabled();
            };

            _trayIcon.ContextMenuStrip = menu;
        }

        private void SetupHotkeyWindow()
        {
            HwndSourceParameters p = new HwndSourceParameters("StickyDeskHotkeySink");
            p.Width = 0;
            p.Height = 0;
            p.WindowStyle = 0;
            _hotkeySink = new HwndSource(p);
            _hotkeySink.AddHook(HotkeyWndProc);
        }

        private void UpdateHotkeys()
        {
            if (_hotkeySink == null) return;
            IntPtr hwnd = _hotkeySink.Handle;
            Win32.UnregisterHotKey(hwnd, HotkeyNewNoteId);
            Win32.UnregisterHotKey(hwnd, HotkeyToggleLockAllId);

            if (_state.HotkeysEnabled)
            {
                Win32.RegisterHotKey(hwnd, HotkeyNewNoteId, Win32.MOD_CONTROL | Win32.MOD_ALT | Win32.MOD_NOREPEAT, VkN);
                Win32.RegisterHotKey(hwnd, HotkeyToggleLockAllId, Win32.MOD_CONTROL | Win32.MOD_ALT | Win32.MOD_NOREPEAT, VkL);
            }
        }

        private IntPtr HotkeyWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Win32.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == HotkeyNewNoteId)
                {
                    CreateNewNote();
                    handled = true;
                }
                else if (id == HotkeyToggleLockAllId)
                {
                    ToggleLockAll();
                    handled = true;
                }
            }
            return IntPtr.Zero;
        }

        private void OpenNoteWindow(NoteItem note)
        {
            NoteWindow nw = new NoteWindow(note, this);
            _windows.Add(nw);
            nw.Show();
        }

        public IReadOnlyList<NoteWindow> GetNoteWindows()
        {
            return _windows.AsReadOnly();
        }

        public void CreateNewNote()
        {
            NoteItem note = new NoteItem();
            note.Theme = _state.DefaultTheme;
            note.Opacity = _state.DefaultOpacity;

            double baseLeft = SystemParameters.WorkArea.Right - 340;
            double baseTop = SystemParameters.WorkArea.Top + 80;
            int offset = (_windows.Count % 6) * 28;
            note.Left = Math.Max(SystemParameters.WorkArea.Left + 40, baseLeft - offset);
            note.Top = Math.Min(SystemParameters.WorkArea.Bottom - 280, baseTop + offset);

            _state.Notes.Add(note);
            SaveNow();
            OpenNoteWindow(note);
            _windows[_windows.Count - 1].BringToFrontForEdit();
            NotifyStateChanged();
        }

        public void CreateNewNoteNear(NoteWindow source)
        {
            NoteItem note = new NoteItem();
            note.Theme = source.Model.Theme;
            note.Opacity = source.Model.Opacity;
            note.FontSize = source.Model.FontSize;

            double vRight = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth;
            double vBottom = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight;

            double candidateLeft = source.Left + 36;
            double candidateTop = source.Top + 36;
            if (candidateLeft + note.Width > vRight) candidateLeft = Math.Max(40, source.Left - note.Width - 20);
            if (candidateTop + note.Height > vBottom) candidateTop = Math.Max(40, source.Top - 40);

            note.Left = candidateLeft;
            note.Top = candidateTop;

            _state.Notes.Add(note);
            SaveNow();
            OpenNoteWindow(note);
            _windows[_windows.Count - 1].BringToFrontForEdit();
            NotifyStateChanged();
        }

        public void DeleteNote(string noteId)
        {
            for (int i = _windows.Count - 1; i >= 0; i--)
            {
                if (_windows[i].NoteId == noteId)
                {
                    _windows.RemoveAt(i);
                }
            }
            for (int i = _state.Notes.Count - 1; i >= 0; i--)
            {
                if (_state.Notes[i].Id == noteId)
                {
                    _state.Notes.RemoveAt(i);
                }
            }
            SaveNow();
            NotifyStateChanged();
        }

        public void DeleteNoteAndCloseWindow(NoteWindow nw)
        {
            string id = nw.NoteId;
            nw.ForceCloseWithoutDeleting();
            DeleteNote(id);
        }

        public void CenterNote(NoteWindow nw)
        {
            Rect area = SystemParameters.WorkArea;
            nw.Left = area.Left + (area.Width - nw.Width) / 2.0;
            nw.Top = area.Top + (area.Height - nw.Height) / 2.0;
            nw.BringToFrontForEdit();
            SaveNow();
            NotifyStateChanged();
        }

        public bool HasUnlockPin()
        {
            return !string.IsNullOrEmpty(_state.UnlockPin) && _state.UnlockPin.Length == 4;
        }

        public bool VerifyUnlockPin(Window owner)
        {
            if (!HasUnlockPin()) return true;

            string entered = PinDialog.Prompt(owner, "Enter Unlock PIN", "Enter your 4-digit PIN to unlock:");
            if (entered == null) return false;

            if (entered == _state.UnlockPin)
            {
                return true;
            }

            MessageBox.Show(owner, "Incorrect PIN. Please try again.", "StickyDesk", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        public void SetUnlockPin(string pin)
        {
            _state.UnlockPin = pin ?? string.Empty;
            SaveNow();
            NotifyStateChanged();
        }

        public void SetAllLocked(bool locked)
        {
            if (!locked && !VerifyUnlockPin(_managerWindow))
            {
                return;
            }
            for (int i = 0; i < _windows.Count; i++)
            {
                _windows[i].SetLocked(locked);
            }
            SaveNow();
            NotifyStateChanged();
        }

        public void ToggleLockAll()
        {
            bool anyUnlocked = false;
            for (int i = 0; i < _windows.Count; i++)
            {
                if (!_windows[i].Model.IsLocked)
                {
                    anyUnlocked = true;
                    break;
                }
            }
            SetAllLocked(anyUnlocked);
        }

        public void SetClickThroughWhenLocked(bool enabled)
        {
            _state.ClickThroughWhenLocked = enabled;
            for (int i = 0; i < _windows.Count; i++)
            {
                _windows[i].RefreshClickThroughAndDesktopLayer();
            }
            SaveNow();
            NotifyStateChanged();
        }

        public void SetHotkeysEnabled(bool enabled)
        {
            _state.HotkeysEnabled = enabled;
            UpdateHotkeys();
            SaveNow();
            NotifyStateChanged();
        }

        public void ShowManagerWindow()
        {
            if (_managerWindow == null)
            {
                _managerWindow = new ManagerWindow(this);
                _managerWindow.Closed += delegate { _managerWindow = null; };
                _managerWindow.Show();
            }
            else
            {
                if (_managerWindow.WindowState == WindowState.Minimized)
                {
                    _managerWindow.WindowState = WindowState.Normal;
                }
                _managerWindow.RefreshView();
                _managerWindow.Show();
                _managerWindow.Activate();
            }
        }

        public void NotifyStateChanged()
        {
            if (_managerWindow != null)
            {
                _managerWindow.RefreshView();
            }
        }

        public void SaveNow()
        {
            NotesStorage.Save(_state);
        }

        private void OnSystemSessionEnding(object sender, SessionEndingEventArgs e)
        {
            SaveNow();
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            _app.Dispatcher.BeginInvoke(new Action(delegate
            {
                for (int i = 0; i < _windows.Count; i++)
                {
                    _windows[i].ApplyWin32DesktopState();
                }
            }));
        }

        public void ShutdownCleanly()
        {
            SaveNow();

            SystemEvents.SessionEnding -= OnSystemSessionEnding;
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;

            if (_hotkeySink != null)
            {
                Win32.UnregisterHotKey(_hotkeySink.Handle, HotkeyNewNoteId);
                Win32.UnregisterHotKey(_hotkeySink.Handle, HotkeyToggleLockAllId);
                _hotkeySink.Dispose();
                _hotkeySink = null;
            }

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }

            if (_managerWindow != null)
            {
                _managerWindow.Close();
            }

            for (int i = _windows.Count - 1; i >= 0; i--)
            {
                _windows[i].ForceCloseWithoutDeleting();
            }
            _windows.Clear();

            _app.Shutdown();
        }
    }

    internal static class Program
    {
        private const string MutexName = @"Local\StickyDesk_SingleInstance_Mutex_v1";
        private const string ActivateEventName = @"Local\StickyDesk_Activate_Event_v1";

        [STAThread]
        public static void Main(string[] args)
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    try
                    {
                        using (EventWaitHandle ev = EventWaitHandle.OpenExisting(ActivateEventName))
                        {
                            ev.Set();
                        }
                    }
                    catch { }
                    return;
                }

                bool isAutostart = false;
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--autostart", StringComparison.OrdinalIgnoreCase))
                    {
                        isAutostart = true;
                    }
                }

                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

                app.DispatcherUnhandledException += delegate(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs exArgs)
                {
                    try
                    {
                        Directory.CreateDirectory(NotesStorage.DataDirectory);
                        File.AppendAllText(
                            Path.Combine(NotesStorage.DataDirectory, "error.log"),
                            DateTime.UtcNow.ToString("o") + " DispatcherUnhandledException: " + exArgs.Exception.ToString() + Environment.NewLine);
                    }
                    catch { }
                };

                AppController controller = new AppController(app, isAutostart);

                app.SessionEnding += delegate
                {
                    controller.SaveNow();
                };

                using (EventWaitHandle activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName))
                {
                    Thread listenerThread = new Thread(delegate()
                    {
                        while (true)
                        {
                            activateEvent.WaitOne();
                            try
                            {
                                app.Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    controller.ShowManagerWindow();
                                }));
                            }
                            catch
                            {
                                break;
                            }
                        }
                    });
                    listenerThread.IsBackground = true;
                    listenerThread.Start();

                    app.Startup += delegate
                    {
                        controller.Initialize();
                    };

                    app.Run();
                }
            }
        }
    }
}
