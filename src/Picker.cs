// The box that the person drags over a part of the game while teaching a menu.
using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ShiftKey
{
    // A window that floats over the game and never takes keyboard focus from it, not even when it is clicked.
    public class Floating : Form
    {
        protected readonly float scale;

        public Floating()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
        }

        protected int S(float value) { return (int)Math.Round(value * scale); }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008; // no-activate, tool window, topmost
                return p;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0021) { m.Result = (IntPtr)3; return; } // WM_MOUSEACTIVATE: MA_NOACTIVATE
            base.WndProc(ref m);
        }
    }

    // Covers the game with a still picture of itself, so an answer that fades away can still be boxed.
    public class Picker : Floating
    {
        static readonly Color Back = Color.FromArgb(24, 26, 31), Ink = Color.FromArgb(240, 240, 236), Gold = Color.FromArgb(246, 190, 60),
            Track = Color.FromArgb(52, 56, 64);

        readonly TaskCompletionSource<Rectangle?> answer = new TaskCompletionSource<Rectangle?>();
        readonly Bitmap picture;
        readonly string text;
        Rectangle box;
        Point anchor, grab;
        enum Drag { None, Size, Move }
        Drag drag;
        bool barOnTop;

        // area is the game window on screen. start is relative to it, and can be empty.
        public Picker(Rectangle area, Bitmap picture, string text, Rectangle start)
        {
            this.picture = picture;
            this.text = text;
            box = start;
            Text = "ShiftKey box";
            Bounds = area;
            Cursor = Cursors.Cross;
            barOnTop = start.Bottom > area.Height / 2;
        }

        // The box, or null when the person cancels or leaves the game.
        public async Task<Rectangle?> Ask(Target game, CancellationToken stop)
        {
            using (stop.Register(() => answer.TrySetCanceled()))
            using (var watch = new System.Windows.Forms.Timer { Interval = 300 })
            {
                watch.Tick += delegate { if (!game.InFront) answer.TrySetResult(null); };
                watch.Start();
                Show();
                try { return await answer.Task; }
                finally { Close(); }
            }
        }

        public void Accept() { if (box.Width >= 4 && box.Height >= 4) answer.TrySetResult(box); }

        Rectangle Bar
        {
            get
            {
                var width = Math.Min(S(560), ClientSize.Width);
                return new Rectangle((ClientSize.Width - width) / 2, barOnTop ? S(12) : ClientSize.Height - S(96), width, S(84));
            }
        }

        Rectangle ButtonAt(int index) { return new Rectangle(Bar.Left + S(14) + index * S(134), Bar.Bottom - S(38), S(126), S(26)); }

        Point[] Corners
        {
            get
            {
                return new[] { box.Location, new Point(box.Right, box.Top), new Point(box.Right, box.Bottom), new Point(box.Left, box.Bottom) };
            }
        }

        bool Near(Point a, Point b) { return Math.Abs(a.X - b.X) <= S(9) && Math.Abs(a.Y - b.Y) <= S(9); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (Bar.Contains(e.Location))
            {
                if (ButtonAt(0).Contains(e.Location)) Accept();
                else if (ButtonAt(1).Contains(e.Location)) { barOnTop = !barOnTop; Invalidate(); }
                else if (ButtonAt(2).Contains(e.Location)) answer.TrySetResult(null);
                return;
            }
            var corner = box.IsEmpty ? -1 : Array.FindIndex(Corners, c => Near(c, e.Location));
            if (corner < 0 && box.Contains(e.Location))
            {
                drag = Drag.Move;
                grab = new Point(e.X - box.X, e.Y - box.Y);
                return;
            }
            drag = Drag.Size;
            anchor = corner < 0 ? e.Location : Corners[(corner + 2) % 4];
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (drag == Drag.None) return;
            var old = box;
            var x = Math.Max(0, Math.Min(ClientSize.Width, e.X));
            var y = Math.Max(0, Math.Min(ClientSize.Height, e.Y));
            if (drag == Drag.Size) box = Rectangle.FromLTRB(Math.Min(anchor.X, x), Math.Min(anchor.Y, y), Math.Max(anchor.X, x), Math.Max(anchor.Y, y));
            else
                box.Location = new Point(Math.Max(0, Math.Min(ClientSize.Width - box.Width, e.X - grab.X)),
                    Math.Max(0, Math.Min(ClientSize.Height - box.Height, e.Y - grab.Y)));
            Invalidate(Rectangle.Inflate(old, S(8), S(8)));
            Invalidate(Rectangle.Inflate(box, S(8), S(8)));
            Invalidate(Bar);
        }

        protected override void OnMouseUp(MouseEventArgs e) { drag = Drag.None; }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.DrawImage(picture, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (!box.IsEmpty)
            {
                using (var pen = new Pen(Color.Black, S(4))) g.DrawRectangle(pen, box);
                using (var pen = new Pen(Gold, S(2))) g.DrawRectangle(pen, box);
                using (var brush = new SolidBrush(Gold))
                    foreach (var c in Corners) g.FillRectangle(brush, c.X - S(4), c.Y - S(4), S(8), S(8));
            }
            var ready = box.Width >= 4 && box.Height >= 4;
            using (var font = new Font("Segoe UI", 13 * scale, GraphicsUnit.Pixel))
            {
                using (var brush = new SolidBrush(Back)) g.FillRectangle(brush, Bar);
                var line = new Rectangle(Bar.Left + S(14), Bar.Top + S(12), Bar.Width - S(28), S(22));
                TextRenderer.DrawText(g, text, font, line, Ink, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                var names = new[] { "Use this box", "Move this bar", "Cancel" };
                for (var i = 0; i < names.Length; i++)
                {
                    var strong = i == 0 && ready;
                    using (var brush = new SolidBrush(strong ? Gold : Track)) g.FillRectangle(brush, ButtonAt(i));
                    TextRenderer.DrawText(g, names[i], font, ButtonAt(i), strong ? Back : Ink,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
            }
        }
    }
}
