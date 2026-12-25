// Start-up, settings and shared paths.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("ShiftKey")]
[assembly: AssemblyVersion("3.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.7.2")]

namespace ShiftKey
{
    public class Settings
    {
        public List<string> Games = new List<string> { "oak2" };
        public List<string> Platforms = new List<string> { "steam" };
        public Keys Hotkey = Keys.Control | Keys.Shift | Keys.F9;
        public Keys MenuHotkey = Keys.Control | Keys.Shift | Keys.F10;
        public bool InGame = true, TryOldCodes, PressEnter = true;
        public string Game = "oak2";
        public decimal EnterDelay = 1, AnswerWait = 5;
        public Dictionary<string, MenuSteps> Menus = new Dictionary<string, MenuSteps>();

        static string FilePath { get { return Path.Combine(App.DataDir, "settings.json"); } }
        [ScriptIgnore] public bool Exists { get { return File.Exists(FilePath); } }

        public static Settings Load()
        {
            try { return new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings(); }
            catch (Exception) { return new Settings(); }
        }

        public void Save() { App.WriteText(FilePath, new JavaScriptSerializer().Serialize(this)); }

        public static string Describe(Keys keys)
        {
            return ((keys & Keys.Control) != 0 ? "Ctrl+" : "") + ((keys & Keys.Alt) != 0 ? "Alt+" : "")
                + ((keys & Keys.Shift) != 0 ? "Shift+" : "") + (keys & Keys.KeyCode);
        }
    }

    public static class App
    {
        public const string UserAgent = "ShiftKey/3.0";
        public static readonly string AppDir = AppDomain.CurrentDomain.BaseDirectory;
        public static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShiftKey");
        public static readonly string CsvPath = Path.Combine(AppDir, "codes.csv");

        // Development only: read the code lists from this computer.
        static readonly string testBase = LoopbackOnly(Environment.GetEnvironmentVariable("SHIFTKEY_TEST_BASE"));
        public static bool Testing { get { return testBase != null; } }
        public static string SourceUrl(string url, string name) { return Testing ? testBase + "/lists/" + name : url; }

        static string LoopbackOnly(string url)
        {
            Uri parsed;
            return Uri.TryCreate(url, UriKind.Absolute, out parsed) && parsed.IsLoopback ? url : null;
        }

        static readonly object logLock = new object();

        public static void Log(string line)
        {
            try
            {
                lock (logLock)
                {
                    var path = Path.Combine(DataDir, "log.txt");
                    if (File.Exists(path) && new FileInfo(path).Length > 1000000) File.Delete(path);
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + line + Environment.NewLine);
                }
            }
            catch (IOException) { }
        }

        public static void WriteText(string path, string text)
        {
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, text);
            File.Delete(path);
            File.Move(temporary, path);
        }

        // Version 1 kept a SHiFT sign-in. This version never signs in, so clear it away.
        static void RemoveOldSignIn()
        {
            try
            {
                File.Delete(Path.Combine(DataDir, "session.dat"));
                var profile = Path.Combine(DataDir, "browser");
                if (Directory.Exists(profile)) Directory.Delete(profile, true);
            }
            catch (Exception e) { Log("Removing the old sign-in: " + e.Message); }
        }

        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            bool first;
            using (new Mutex(true, "ShiftKey-single-instance", out first))
            {
                if (!first)
                {
                    MessageBox.Show("ShiftKey is already running. Look for the key icon near the clock.", "ShiftKey");
                    return;
                }
                Directory.CreateDirectory(DataDir);
                RemoveOldSignIn();
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                if (!Testing) SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new Tray());
            }
        }
    }
}
