// What the person sees: the overlay, the settings window and the tray icon.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ShiftKey
{
    public class Overlay : Floating
    {
        static readonly Color Back = Color.FromArgb(24, 26, 31), Ink = Color.FromArgb(240, 240, 236), Muted = Color.FromArgb(160, 164, 172),
            Track = Color.FromArgb(52, 56, 64), Gold = Color.FromArgb(246, 190, 60), Red = Color.FromArgb(240, 112, 100);

        class Hit { public Rectangle Area; public string Name; }

        readonly Settings settings;
        readonly Action<string> command;
        readonly List<Hit> buttons = new List<Hit>();
        Progress shown = new Progress();
        Point grab;
        bool dragging, placed;

        // command receives the name of the button that was clicked.
        public Overlay(Settings settings, Action<string> command)
        {
            this.settings = settings;
            this.command = command;
            BackColor = Back;
            Opacity = 0.94;
            Text = "ShiftKey overlay";
            Size = new Size(S(420), S(352));
        }

        public void Show(Progress progress)
        {
            shown = progress;
            if (!placed)
            {
                var area = Screen.FromPoint(Cursor.Position).WorkingArea;
                Location = new Point(area.Right - Width - S(20), area.Top + S(20));
                placed = true;
            }
            if (!Visible) Show();
            Invalidate();
        }

        // Moves to the corner of the screen that leaves a part of the game free, when it covers that part.
        public void MoveOff(Rectangle part)
        {
            part.Inflate(S(8), S(8));
            if (!Visible || !Bounds.IntersectsWith(part)) return;
            var area = Rectangle.Inflate(Screen.FromRectangle(part).WorkingArea, -S(20), -S(20));
            Location = new[] { area.Right - Width, area.Left }
                .SelectMany(x => new[] { new Point(x, area.Top), new Point(x, area.Bottom - Height) })
                .OrderBy(p => { var both = Rectangle.Intersect(new Rectangle(p, Size), part); return both.Width * both.Height; }).First();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            var hit = buttons.FirstOrDefault(b => b.Area.Contains(e.Location));
            if (hit != null)
            {
                Capture = false; // the button may hide this window before the mouse is let go
                command(hit.Name);
            }
            else { dragging = true; grab = e.Location; }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging) Location = new Point(Left + e.X - grab.X, Top + e.Y - grab.Y);
            else Cursor = buttons.Any(b => b.Area.Contains(e.Location)) ? Cursors.Hand : Cursors.SizeAll;
        }

        protected override void OnMouseUp(MouseEventArgs e) { dragging = false; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            buttons.Clear();
            int left = S(18), width = Width - S(36);
            using (var big = new Font("Segoe UI", 15 * scale, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var normal = new Font("Segoe UI", 13 * scale, GraphicsUnit.Pixel))
            using (var small = new Font("Segoe UI", 12 * scale, GraphicsUnit.Pixel))
            {
                Line(g, shown.Headline, big, shown.Problem ? Red : Ink, left, S(14), width - S(108), S(22));
                Button(g, small, "hide", "Hide", Width - S(120), S(12), S(48), false);
                Button(g, small, "close", "Close", Width - S(66), S(12), S(48), false);
                Line(g, shown.Detail, normal, Ink, left, S(42), width, S(38), true);

                using (var brush = new SolidBrush(Track)) g.FillRectangle(brush, left, S(88), width, S(8));
                if (shown.Total > 0)
                    using (var brush = new SolidBrush(Gold)) g.FillRectangle(brush, left, S(88), width * shown.Done / shown.Total, S(8));
                if (shown.Total > 0)
                    Line(g, shown.Done + " entered    " + (shown.Total - shown.Done) + " left" + (settings.InGame ? "    " + shown.Passed + " passed    "
                        + shown.Failed + " failed    " + shown.Unknown + " unknown" : ""), small, Ink, left, S(102), width, S(18));

                var y = S(124);
                foreach (var item in shown.Recent)
                {
                    Line(g, item, small, Muted, left, y, width, S(18));
                    y += S(19);
                }
                if (shown.Recent.Count == 0) Line(g, shown.Note, small, Muted, left, y, width, S(18));
                Line(g, shown.Help, small, Gold, left, S(168), width, S(18));

                using (var pen = new Pen(Track)) g.DrawLine(pen, left, S(194), left + width, S(194));
                if (shown.Busy)
                {
                    Button(g, small, "start", "Pause", left, S(206), S(90), true);
                    return;
                }

                Button(g, small, "game-mode", "In the game", left, S(206), S(92), settings.InGame);
                Button(g, small, "web-mode", "Website", left + S(98), S(206), S(74), !settings.InGame);
                Button(g, small, "previous", "<", left + S(180), S(206), S(24), false);
                Line(g, settings.Choice, small, Ink, left + S(208), S(211), width - S(236), S(18), false, true);
                Button(g, small, "next", ">", left + width - S(24), S(206), S(24), false);

                var boxes = shown.Teaching == Teach.Box || shown.Teaching == Teach.Submit || shown.Teaching == Teach.Answer || shown.Teaching == Teach.Close;
                if (boxes) Button(g, small, "start", "Drag a box", left, S(240), S(84), true);
                if (shown.Teaching == Teach.Submit) Button(g, small, "use-enter", "Enter does it", left + S(90), S(240), S(104), false);
                else if (shown.Teaching == Teach.Answer) Button(g, small, "use-none", "It shows no colour", left + S(90), S(240), S(130), false);
                else if (shown.Teaching == Teach.Colour)
                {
                    Button(g, small, "use-passed", "It passed", left, S(240), S(90), false);
                    Button(g, small, "use-failed", "It failed", left + S(96), S(240), S(90), false);
                }
                else if (shown.Teaching == Teach.Close)
                {
                    Button(g, small, "use-none", "Nothing to close", left + S(90), S(240), S(120), false);
                    Button(g, small, "use-enter", "Enter does it", left + S(216), S(240), S(104), false);
                }
                else if (shown.Teaching == Teach.Done)
                {
                    Button(g, small, "start", "Start", left, S(240), S(70), true);
                    Button(g, small, "skip", "Skip next", left + S(76), S(240), S(80), false);
                    Button(g, small, "repeat", "Repeat last", left + S(162), S(240), S(90), false);
                    Button(g, small, "update", "Update codes", left + S(258), S(240), S(126), false);
                }
                Button(g, small, "used", "Used codes", left, S(274), S(90), false);
                if (settings.InGame)
                {
                    Button(g, small, "teach", "Teach menu again", left + S(96), S(274), S(120), false);
                    Button(g, small, "retry", "Retry failed", left + S(222), S(274), S(82), false);
                }
                if (settings.InGame && shown.Teaching == Teach.Done)
                    Button(g, small, "others", "Other games' codes: " + (settings.OtherGames ? "on" : "off"), left, S(308), S(180), settings.OtherGames);
                Button(g, small, "settings", "Settings", left + width - S(74), S(274), S(74), false);
            }
        }

        void Button(Graphics g, Font font, string name, string text, int x, int y, int w, bool strong)
        {
            var area = new Rectangle(x, y, w, S(26));
            using (var brush = new SolidBrush(strong ? Gold : Track)) g.FillRectangle(brush, area);
            TextRenderer.DrawText(g, text, font, area, strong ? Back : Ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            buttons.Add(new Hit { Area = area, Name = name });
        }

        static void Line(Graphics g, string text, Font font, Color color, int x, int y, int w, int h, bool wrap = false, bool center = false)
        {
            var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding
                | (wrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine) | (center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left);
            TextRenderer.DrawText(g, text, font, new Rectangle(x, y, w, h), color, flags);
        }
    }

    public class SettingsWindow : Form
    {
        readonly CheckedListBox games = new CheckedListBox { CheckOnClick = true, IntegralHeight = false };
        readonly CheckedListBox platforms = new CheckedListBox { CheckOnClick = true, IntegralHeight = false };
        readonly TextBox hotkey = new TextBox { ReadOnly = true }, menuHotkey = new TextBox { ReadOnly = true };
        readonly CheckBox old = new CheckBox { Text = "Also try old codes that are probably expired (slower)" };
        readonly CheckBox enter = new CheckBox { Text = "On the website, press Enter after typing the code" };
        readonly NumericUpDown enterDelay = Seconds(0.2m, 10), answerWait = Seconds(1, 60);
        readonly NumericUpDown missLimit = new NumericUpDown { Minimum = 0, Maximum = 100 };
        readonly Settings settings;

        public SettingsWindow(Settings settings)
        {
            this.settings = settings;
            Text = "ShiftKey settings";
            Font = new Font("Segoe UI", 9f);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            TopMost = true;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(460, 528);

            Put(new Label { Text = "Start, pause and point" }, 16, 14, 210, 18);
            Put(new Label { Text = "Show or hide the overlay" }, 240, 14, 210, 18);
            Put(hotkey, 16, 34, 206, 24);
            Put(menuHotkey, 240, 34, 204, 24);
            Bind(hotkey, settings.Hotkey);
            Bind(menuHotkey, settings.MenuHotkey);
            Put(new Label { ForeColor = SystemColors.GrayText, Text = "Click a box, then press the keys you want." }, 16, 60, 428, 18);

            Put(new Label { Text = "Pause before a typed code is submitted, in seconds" }, 16, 90, 330, 18);
            Put(enterDelay, 384, 87, 60, 24);
            Put(new Label { Text = "Wait for the game's answer, in seconds" }, 16, 118, 330, 18);
            Put(answerWait, 384, 115, 60, 24);
            enterDelay.Value = Math.Max(enterDelay.Minimum, Math.Min(enterDelay.Maximum, settings.EnterDelay));
            answerWait.Value = Math.Max(answerWait.Minimum, Math.Min(answerWait.Maximum, settings.AnswerWait));
            Put(new Label { Text = "Pause after this many codes in a row without a pass, 0 for never" }, 16, 146, 364, 18);
            Put(missLimit, 384, 143, 60, 24);
            missLimit.Value = Math.Max(missLimit.Minimum, Math.Min(missLimit.Maximum, settings.MissLimit));
            Put(old, 16, 172, 428, 24);
            old.Checked = settings.TryOldCodes;

            Put(new Label { Text = "On the website: games" }, 16, 208, 210, 18);
            Put(new Label { Text = "On the website: platforms" }, 258, 208, 190, 18);
            Put(games, 16, 228, 230, 140);
            Put(platforms, 258, 228, 186, 140);
            foreach (var g in Catalog.Games) games.Items.Add(g, settings.Games.Contains(g.Id));
            foreach (var p in Catalog.Platforms) platforms.Items.Add(p, settings.Platforms.Contains(p.Id));
            Put(enter, 16, 374, 428, 24);
            enter.Checked = settings.PressEnter;

            Put(new Label { ForeColor = Color.FromArgb(150, 60, 20), Text = "Good to know: Take-Two's terms, which cover its games and SHiFT, restrict scripts and "
                + "bots and let them suspend accounts. Typed codes are no exception, so this is at your own risk." }, 16, 412, 428, 50);

            var ok = new Button { Text = "Save" };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
            Put(ok, 268, 482, 84, 30);
            Put(cancel, 360, 482, 84, 30);
            ok.Click += Save;
            AcceptButton = ok;
            CancelButton = cancel;
        }

        static NumericUpDown Seconds(decimal least, decimal most)
        {
            return new NumericUpDown { Minimum = least, Maximum = most, DecimalPlaces = 1, Increment = 0.5m };
        }

        void Put(Control c, int x, int y, int w, int h) { c.SetBounds(x, y, w, h); Controls.Add(c); }

        static void Bind(TextBox box, Keys keys)
        {
            box.Tag = keys;
            box.Text = Settings.Describe(keys);
            box.KeyDown += ReadKeys;
        }

        static void ReadKeys(object sender, KeyEventArgs e)
        {
            var box = (TextBox)sender;
            e.SuppressKeyPress = true;
            var key = e.KeyCode;
            if (key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu || key == Keys.LWin || key == Keys.RWin) return;
            // A plain letter would fire while typing, so only function keys may stand alone.
            if (e.Modifiers == Keys.None && !(key >= Keys.F1 && key <= Keys.F24)) { box.Text = "Add Ctrl, Alt or Shift"; return; }
            box.Tag = e.KeyData;
            box.Text = Settings.Describe(e.KeyData);
        }

        void Save(object sender, EventArgs e)
        {
            if (games.CheckedItems.Count == 0 || platforms.CheckedItems.Count == 0)
            {
                MessageBox.Show(this, "Pick at least one game and one platform for the website.", Text);
                return;
            }
            if (hotkey.Tag.Equals(menuHotkey.Tag))
            {
                MessageBox.Show(this, "The two hotkeys must be different.", Text);
                return;
            }
            settings.Hotkey = (Keys)hotkey.Tag;
            settings.MenuHotkey = (Keys)menuHotkey.Tag;
            settings.EnterDelay = enterDelay.Value;
            settings.AnswerWait = answerWait.Value;
            settings.MissLimit = (int)missLimit.Value;
            settings.TryOldCodes = old.Checked;
            settings.Games = games.CheckedItems.Cast<Named>().Select(n => n.Id).ToList();
            settings.Platforms = platforms.CheckedItems.Cast<Named>().Select(n => n.Id).ToList();
            settings.PressEnter = enter.Checked;
            settings.Save();
            DialogResult = DialogResult.OK;
        }
    }

    // Lists what was entered, so that codes the game turned down can be put back.
    public class UsedWindow : Form
    {
        readonly CheckedListBox list = new CheckedListBox { CheckOnClick = true, IntegralHeight = false, HorizontalScrollbar = true };

        public UsedWindow(List<UsedCode> used)
        {
            Text = "Used codes";
            Font = new Font("Segoe UI", 9f);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            TopMost = true;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(640, 420);
            Put(new Label { Text = used.Count == 0 ? "Nothing has been entered yet."
                : "ShiftKey skips these. Tick the ones the game did not accept to enter them again." }, 16, 12, 608, 20);
            Put(list, 16, 36, 608, 330);
            foreach (var code in used) list.Items.Add(code);
            var all = new Button { Text = "Tick all" };
            var again = new Button { Text = "Enter ticked codes again", DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
            Put(all, 16, 376, 84, 30);
            Put(again, 354, 376, 180, 30);
            Put(cancel, 540, 376, 84, 30);
            all.Click += delegate { for (var i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, true); };
            CancelButton = cancel;
        }

        void Put(Control c, int x, int y, int w, int h) { c.SetBounds(x, y, w, h); Controls.Add(c); }

        public List<UsedCode> Picked { get { return list.CheckedItems.Cast<UsedCode>().ToList(); } }
    }

    // The hidden window that owns the hotkeys, the tray icon and the current run.
    public class Tray : Form
    {
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);

        const int StartKey = 1, MenuKey = 2;
        readonly Settings settings = Settings.Load();
        readonly Overlay overlay;
        readonly Typist typist;
        readonly NotifyIcon icon = new NotifyIcon();
        CancellationTokenSource run;
        Picker picker;
        bool choosing;

        public Tray()
        {
            ShowInTaskbar = false;
            Text = "ShiftKey";
            CreateHandle();
            overlay = new Overlay(settings, Command);
            var unused = overlay.Handle; // created now so that progress can be posted to this thread
            typist = new Typist(settings, p => overlay.BeginInvoke((Action)(() => overlay.Show(p))),
                part => overlay.Invoke((Action)(() => overlay.MoveOff(part))), Pick);

            var menu = new ContextMenuStrip();
            menu.Items.Add("Show the overlay", null, delegate { ShowOverlay(); });
            menu.Items.Add("Open the SHiFT website", null, delegate { Process.Start("https://shift.gearboxsoftware.com/rewards"); });
            menu.Items.Add("Open the code list", null, delegate { OpenList(); });
            menu.Items.Add("Settings", null, delegate { Choose(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, delegate { Exit(); });
            icon.ContextMenuStrip = menu;
            icon.Icon = DrawIcon();
            icon.Text = "ShiftKey";
            icon.DoubleClick += delegate { ShowOverlay(); };
            icon.Visible = true;

            BeginInvoke((Action)delegate
            {
                if (settings.Exists) Bind();
                else Choose();
                ShowOverlay();
                Run(stop => typist.Preview(stop));
                if (App.Testing) PressRepeatedly();
            });
        }

        protected override void SetVisibleCore(bool value) { base.SetVisibleCore(false); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && !choosing) // WM_HOTKEY
            {
                if (picker != null) { if (m.WParam.ToInt32() == StartKey) picker.Accept(); }
                else if (m.WParam.ToInt32() == StartKey) Toggle(null);
                else if (overlay.Visible) overlay.Hide();
                else ShowOverlay();
            }
            base.WndProc(ref m);
        }

        void Bind()
        {
            var failed = new[] { Register(StartKey, settings.Hotkey), Register(MenuKey, settings.MenuHotkey) }.Where(name => name != null).ToList();
            if (failed.Count > 0)
                icon.ShowBalloonTip(8000, "Hotkey already in use", string.Join(" and ", failed) + " belongs to another program. Pick another one in Settings.",
                    ToolTipIcon.Warning);
        }

        // Returns the hotkey's name when it could not be registered.
        string Register(int id, Keys keys)
        {
            UnregisterHotKey(Handle, id);
            uint mods = 0x4000; // no repeat while held
            if ((keys & Keys.Alt) != 0) mods |= 1;
            if ((keys & Keys.Control) != 0) mods |= 2;
            if ((keys & Keys.Shift) != 0) mods |= 4;
            return RegisterHotKey(Handle, id, mods, (uint)(keys & Keys.KeyCode)) ? null : Settings.Describe(keys);
        }

        // Development only: stands in for the hotkey.
        async void PressRepeatedly()
        {
            var presses = int.Parse(Environment.GetEnvironmentVariable("SHIFTKEY_TEST_PRESSES") ?? "0");
            for (var i = 0; i < presses; i++)
            {
                await Task.Delay(1000);
                while (run != null) await Task.Delay(200);
                Toggle(null);
            }
        }

        // Lets the person drag a box over a picture of the game. Runs on this thread, whichever thread asks.
        Task<Picked> Pick(Target game, string text, Step start, CancellationToken stop)
        {
            return ((Task<Picked>)overlay.Invoke((Func<Task<Picked>>)(() => PickHere(game, text, start, stop))));
        }

        async Task<Picked> PickHere(Target game, string text, Step start, CancellationToken stop)
        {
            overlay.Hide();
            await Task.Delay(250, stop); // so the overlay is not in the picture
            game.Check(stop);
            var area = game.Area();
            var picture = Target.Look(area);
            Rectangle? box = null;
            try
            {
                using (picker = new Picker(area, picture, text, start == null ? Rectangle.Empty : start.In(area.Size)))
                    box = await picker.Ask(game, stop);
                return box == null ? null : new Picked { Picture = picture, Box = Step.Around(box.Value, area.Size) };
            }
            finally
            {
                picker = null;
                if (box == null) picture.Dispose();
            }
        }

        void ShowOverlay()
        {
            if (picker != null) return;
            if (run == null) typist.ShowMenu();
            else overlay.Show();
        }

        void Choose()
        {
            if (choosing || run != null) return;
            choosing = true;
            using (var window = new SettingsWindow(settings)) window.ShowDialog();
            choosing = false;
            Bind();
            typist.Changed();
        }

        void Command(string name)
        {
            if (name == "hide") { overlay.Hide(); return; }
            if (name == "close") { Exit(); return; }
            if (name == "start") { Toggle(null); return; }
            if (run != null) return;
            if (name.StartsWith("use-")) Toggle(name.Substring(4)); // enter, none, passed or failed
            else if (name == "retry") typist.RetryFailed();
            else if (name == "skip") typist.Skip();
            else if (name == "repeat") typist.Repeat();
            else if (name == "teach") typist.TeachAgain();
            else if (name == "settings") Choose();
            else if (name == "used") PickUsed();
            else if (name == "update") Run(stop => typist.Update(stop));
            else
            {
                if (name == "game-mode") settings.InGame = true;
                else if (name == "web-mode") settings.InGame = false;
                else if (name == "others") settings.ToggleOtherGames();
                else
                {
                    settings.Turn(name == "next" ? 1 : -1);
                    typist.ChosenByHand = settings.InGame && !settings.OtherGames;
                }
                settings.Save();
                typist.Changed();
            }
        }

        void PickUsed()
        {
            if (choosing) return;
            choosing = true;
            using (var window = new UsedWindow(typist.Used))
                if (window.ShowDialog() == DialogResult.OK) typist.EnterAgain(window.Picked);
            choosing = false;
        }

        void Toggle(string choice)
        {
            if (run != null) run.Cancel();
            else Run(stop => typist.Press(choice, stop));
        }

        async void Run(Func<CancellationToken, Task> work)
        {
            run = new CancellationTokenSource();
            var token = run.Token;
            await Task.Run(() => work(token));
            run.Dispose();
            run = null;
        }

        async void OpenList()
        {
            try
            {
                if (run == null)
                {
                    var list = await Task.Run(() => CodeSource.Load(false, CancellationToken.None));
                    CodeSource.WriteCsv(list, new History());
                }
            }
            catch (Exception e) { App.Log("Refreshing codes.csv: " + e.Message); }
            if (File.Exists(App.CsvPath)) Process.Start(App.CsvPath);
            else icon.ShowBalloonTip(5000, "No code list yet", "The community lists could not be reached.", ToolTipIcon.Warning);
        }

        // Quits. A run is stopped first, so that no key is left held down and the last code is saved.
        async void Exit()
        {
            overlay.Hide();
            if (run != null) run.Cancel();
            for (var i = 0; i < 30 && run != null; i++) await Task.Delay(100);
            icon.Visible = false;
            Application.Exit();
        }

        static Icon DrawIcon()
        {
            using (var picture = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(picture))
                using (var pen = new Pen(Color.FromArgb(246, 190, 60), 5))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawEllipse(pen, 3, 9, 13, 13);
                    g.DrawLine(pen, 16, 16, 30, 16);
                    g.DrawLine(pen, 27, 16, 27, 24);
                }
                return Icon.FromHandle(picture.GetHicon());
            }
        }
    }
}
