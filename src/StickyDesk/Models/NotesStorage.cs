using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows;

namespace StickyDesk.Models
{
    internal static class NotesStorage
    {
        private static readonly object SyncRoot = new object();

        public static string DataDirectory
        {
            get
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(appData, "StickyDesk");
            }
        }

        public static string NotesFilePath
        {
            get { return Path.Combine(DataDirectory, "notes.json"); }
        }

        public static string BackupFilePath
        {
            get { return Path.Combine(DataDirectory, "notes.json.bak"); }
        }

        public static AppState Load()
        {
            lock (SyncRoot)
            {
                AppState state = TryReadFile(NotesFilePath);
                if (state == null)
                {
                    state = TryReadFile(BackupFilePath);
                }
                if (state == null)
                {
                    state = CreateDefaultState();
                    Save(state);
                }

                if (state.Notes == null)
                {
                    state.Notes = new List<NoteItem>();
                }
                if (string.IsNullOrWhiteSpace(state.DefaultTheme))
                {
                    state.DefaultTheme = "Yellow";
                }
                if (state.DefaultOpacity < 0.35 || state.DefaultOpacity > 1.0)
                {
                    state.DefaultOpacity = 0.96;
                }

                for (int i = 0; i < state.Notes.Count; i++)
                {
                    SanitizeNote(state.Notes[i]);
                }

                return state;
            }
        }

        public static void Save(AppState state)
        {
            if (state == null) return;
            lock (SyncRoot)
            {
                try
                {
                    Directory.CreateDirectory(DataDirectory);
                    string tmpPath = NotesFilePath + ".tmp";

                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(AppState));
                    using (FileStream fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                    {
                        using (var writer = JsonReaderWriterFactory.CreateJsonWriter(fs, Encoding.UTF8, false, true, "  "))
                        {
                            serializer.WriteObject(writer, state);
                            writer.Flush();
                        }
                        fs.Flush(true);
                    }

                    if (File.Exists(NotesFilePath))
                    {
                        try
                        {
                            File.Copy(NotesFilePath, BackupFilePath, true);
                        }
                        catch { }
                        File.Replace(tmpPath, NotesFilePath, BackupFilePath, true);
                    }
                    else
                    {
                        File.Move(tmpPath, NotesFilePath);
                    }
                }
                catch (Exception ex)
                {
                    try
                    {
                        File.AppendAllText(
                            Path.Combine(DataDirectory, "error.log"),
                            DateTime.UtcNow.ToString("o") + " Save error: " + ex.ToString() + Environment.NewLine);
                    }
                    catch { }
                }
            }
        }

        private static AppState TryReadFile(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length == 0) return null;
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(AppState));
                    return serializer.ReadObject(fs) as AppState;
                }
            }
            catch
            {
                return null;
            }
        }

        private static void SanitizeNote(NoteItem n)
        {
            if (string.IsNullOrWhiteSpace(n.Id)) n.Id = Guid.NewGuid().ToString("N");
            if (n.Content == null) n.Content = string.Empty;
            if (n.Width < 180) n.Width = 260;
            if (n.Height < 140) n.Height = 230;
            if (n.Opacity < 0.35 || n.Opacity > 1.0) n.Opacity = 0.96;
            if (n.FontSize < 10 || n.FontSize > 32) n.FontSize = 14.5;
            if (string.IsNullOrWhiteSpace(n.Theme)) n.Theme = "Yellow";

            // Only relocate if the note is completely outside the current virtual desktop (e.g. unplugged monitor)
            double vLeft = SystemParameters.VirtualScreenLeft;
            double vTop = SystemParameters.VirtualScreenTop;
            double vRight = vLeft + SystemParameters.VirtualScreenWidth;
            double vBottom = vTop + SystemParameters.VirtualScreenHeight;

            bool visibleHorizontally = (n.Left + n.Width > vLeft + 40) && (n.Left < vRight - 40);
            bool visibleVertically = (n.Top + 40 > vTop) && (n.Top < vBottom - 40);

            if (!visibleHorizontally || !visibleVertically)
            {
                n.Left = Math.Max(vLeft + 40, Math.Min(n.Left, vRight - n.Width - 20));
                n.Top = Math.Max(vTop + 40, Math.Min(n.Top, vBottom - n.Height - 20));
            }
        }

        private static AppState CreateDefaultState()
        {
            AppState state = new AppState();
            double rightEdge = SystemParameters.WorkArea.Right;
            double topEdge = SystemParameters.WorkArea.Top;

            NoteItem welcome = new NoteItem();
            welcome.Left = Math.Max(60, rightEdge - 340);
            welcome.Top = topEdge + 60;
            welcome.Width = 300;
            welcome.Height = 270;
            welcome.Theme = "Yellow";
            welcome.Content =
                "Welcome to StickyDesk!\r\n\r\n" +
                "• Type anywhere here to edit your note\r\n" +
                "• Drag the top bar to move, edges to resize\r\n" +
                "• Click the Lock icon (🔒) to pin this note onto your Desktop behind all other apps\r\n" +
                "• Notes auto-save & stay in the exact same spot after PC reboot\r\n" +
                "• Right-click the Tray icon for more options";
            state.Notes.Add(welcome);
            return state;
        }
    }
}
