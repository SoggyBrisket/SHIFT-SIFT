// Ordinary keyboard and mouse input, sent only while the chosen window is in front.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace ShiftKey
{
    // Ends the run. The message is shown to the person.
    public class StopRun : Exception { public StopRun(string message) : base(message) { } }

    public class Target
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MouseInput { public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }

        [StructLayout(LayoutKind.Sequential)]
        struct KeyInput { public ushort Key, Scan; public uint Flags, Time; public IntPtr Extra; }

        [StructLayout(LayoutKind.Explicit)]
        struct Union { [FieldOffset(0)] public MouseInput Mouse; [FieldOffset(0)] public KeyInput Key; }

        [StructLayout(LayoutKind.Sequential)]
        struct Input { public uint Type; public Union Data; }

        [StructLayout(LayoutKind.Sequential)] struct Dot { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct Box { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint count, Input[] inputs, int size);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window, out Box box);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window, ref Dot dot);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "VkKeyScanW")] static extern short VkKeyScan(char letter);
        [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")] static extern uint MapVirtualKey(uint key, uint kind);

        const uint Extended = 1, Up = 2, Unicode = 4, LeftDown = 2, LeftUp = 4;
        const ushort Shift = 0x10, Enter = 0x0D, Back = 0x08, End = 0x23, Home = 0x24;

        // Long enough for a game that reads the keyboard once per frame.
        const int Hold = 30;

        readonly IntPtr window;
        public readonly string ProcessName = "";
        readonly string path = "";

        Target(IntPtr window)
        {
            this.window = window;
            uint id;
            GetWindowThreadProcessId(window, out id);
            try
            {
                using (var process = Process.GetProcessById((int)id))
                {
                    ProcessName = process.ProcessName;
                    path = process.MainModule.FileName;
                }
            }
            catch (Exception) { } // the window closed, or it belongs to a protected process
        }

        public static Target Current()
        {
            var front = GetForegroundWindow();
            return front == IntPtr.Zero ? null : new Target(front);
        }

        public bool IsBrowser
        {
            get
            {
                return new[] { "chrome", "msedge", "firefox", "opera", "brave", "vivaldi" }
                    .Any(b => ProcessName.Equals(b, StringComparison.OrdinalIgnoreCase));
            }
        }

        // The store this copy of the game came from, or null when its folder does not tell.
        public string Store
        {
            get
            {
                var p = path.ToLowerInvariant();
                return p.Contains("steamapps") ? "steam" : p.Contains("epic") ? "epic" : null;
            }
        }

        public bool InFront { get { return GetForegroundWindow() == window; } }

        // ---- Positions are kept as a share of the window, so moving it or changing resolution does not matter.

        public Rectangle Area()
        {
            Box box;
            var corner = new Dot();
            if (!GetClientRect(window, out box) || !ClientToScreen(window, ref corner) || box.Right <= 0 || box.Bottom <= 0)
                throw new StopRun("The game window could not be measured.");
            return new Rectangle(corner.X, corner.Y, box.Right, box.Bottom);
        }

        // Where a step's box is on the screen now.
        public Rectangle ToScreen(Step step)
        {
            var area = Area();
            var box = step.In(area.Size);
            box.Offset(area.Location);
            return box;
        }

        // ---- Looking at the screen

        public static Bitmap Look(Rectangle area)
        {
            var picture = new Bitmap(area.Width, area.Height);
            using (var g = Graphics.FromImage(picture)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
            return picture;
        }

        public Colours ColoursAt(Step step)
        {
            using (var picture = Look(ToScreen(step))) return Colours.Of(picture, new Rectangle(Point.Empty, picture.Size));
        }

        // ---- Input

        public async Task Click(Point at, CancellationToken stop)
        {
            await WaitForRelease(stop);
            Check(stop);
            SetCursorPos(at.X, at.Y);
            Send(Mouse(1, 0, 1), Mouse(-1, 0, 1)); // a nudge, so the game notices the pointer
            await Task.Delay(100, stop);
            Check(stop);
            Send(Mouse(0, 0, LeftDown));
            await Task.Delay(Hold);
            Send(Mouse(0, 0, LeftUp));
        }

        // For a text box on a web page: replaces the line, then types.
        public async Task TypeInPage(string text, CancellationToken stop)
        {
            await WaitForRelease(stop);
            Check(stop);
            Send(Key(End, Extended), Key(End, Extended | Up),
                Key(Shift, 0), Key(Home, Extended), Key(Home, Extended | Up), Key(Shift, Up));
            foreach (var letter in text)
            {
                await Task.Delay(15, stop);
                Check(stop);
                Send(Letter(letter, 0), Letter(letter, Up));
            }
        }

        // For a game: empties the box with Backspace, then presses real keys.
        public async Task TypeInGame(string text, CancellationToken stop)
        {
            await WaitForRelease(stop);
            await Press(End, Extended, stop);
            for (var i = 0; i < 30; i++) await Press(Back, 0, stop);
            foreach (var letter in text)
            {
                var scan = VkKeyScan(letter);
                var shift = scan >> 8;
                if (scan == -1 || shift > 1)
                {
                    Check(stop);
                    Send(Letter(letter, 0), Letter(letter, Up));
                    await Task.Delay(Hold, stop);
                    continue;
                }
                Check(stop);
                if (shift == 1) Send(Key(Shift, 0));
                try { await Press((ushort)(scan & 0xFF), 0, stop); }
                finally { if (shift == 1) Send(Key(Shift, Up)); }
            }
        }

        public async Task PressEnter(CancellationToken stop)
        {
            await WaitForRelease(stop);
            await Press(Enter, 0, stop);
        }

        async Task Press(ushort key, uint flags, CancellationToken stop)
        {
            Check(stop);
            Send(Key(key, flags));
            await Task.Delay(Hold); // never cancelled, so no key is left held down
            Send(Key(key, flags | Up));
            await Task.Delay(Hold, stop);
        }

        // The hotkey's own Ctrl, Alt or Shift would turn typed letters into shortcuts.
        static async Task WaitForRelease(CancellationToken stop)
        {
            for (var i = 0; i < 200; i++)
            {
                if (!new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(k => GetAsyncKeyState(k) < 0)) return;
                await Task.Delay(25, stop);
            }
            throw new StopRun("Let go of the hotkey so the code can be typed.");
        }

        public void Check(CancellationToken stop)
        {
            stop.ThrowIfCancellationRequested();
            if (!InFront) throw new StopRun("You switched windows, so everything stopped. Go back and press the hotkey to carry on.");
        }

        public async Task Wait(decimal seconds, CancellationToken stop)
        {
            for (var left = (int)(seconds * 1000); left > 0; left -= 100)
            {
                Check(stop);
                await Task.Delay(Math.Min(left, 100), stop);
            }
            Check(stop);
        }

        static Input Key(ushort key, uint flags)
        {
            return Make(new KeyInput { Key = key, Scan = (ushort)MapVirtualKey(key, 0), Flags = flags });
        }
        static Input Letter(char letter, uint flags) { return Make(new KeyInput { Scan = letter, Flags = Unicode | flags }); }
        static Input Make(KeyInput key) { return new Input { Type = 1, Data = new Union { Key = key } }; }
        static Input Mouse(int x, int y, uint flags)
        {
            return new Input { Type = 0, Data = new Union { Mouse = new MouseInput { X = x, Y = y, Flags = flags } } };
        }

        static void Send(params Input[] inputs)
        {
            if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Input))) != inputs.Length)
                throw new StopRun("Windows blocked the input. If the game runs as administrator, run ShiftKey as administrator too.");
        }
    }
}
