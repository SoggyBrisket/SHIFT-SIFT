// Reads the game's answer from the colour on screen: by default red means the code failed and blue means it passed.
using System;
using System.Drawing;
using System.Linq;

namespace ShiftKey
{
    public static class Result
    {
        // NotRead: nobody looked, as on the website. Unknown: ShiftKey looked and saw no colour it knows.
        public const string NotRead = "", Passed = "passed", Failed = "failed", Unknown = "unknown", Skipped = "skipped";
        public static readonly string[] All = { Passed, Failed, Unknown, Skipped };
    }

    // How much of a part of the screen has each hue. Grey, white and nearly black count as no colour.
    public class Colours
    {
        const int Slices = 36;

        // The share of the box that must change colour. Low, because thin letters cover little of it.
        public const double Least = 0.05;

        readonly double[] share = new double[Slices];

        public static Colours Of(Bitmap picture, Rectangle area)
        {
            area.Intersect(new Rectangle(Point.Empty, picture.Size));
            var found = new Colours();
            if (area.IsEmpty) return found;
            // At most about 60 by 60 points, so that a large box is still quick to read.
            int across = (area.Width + 59) / 60, down = (area.Height + 59) / 60, points = 0;
            for (var y = area.Top; y < area.Bottom; y += down)
                for (var x = area.Left; x < area.Right; x += across)
                {
                    points++;
                    var c = picture.GetPixel(x, y);
                    var most = Math.Max(c.R, Math.Max(c.G, c.B));
                    var least = Math.Min(c.R, Math.Min(c.G, c.B));
                    if (most < 60 || most - least < 0.4 * most) continue;
                    found.share[(int)(c.GetHue() / 10) % Slices]++;
                }
            for (var i = 0; i < Slices; i++) found.share[i] /= points;
            return found;
        }

        // The most of each hue seen in either, so that a flickering background is not taken for an answer.
        public Colours Most(Colours other)
        {
            var both = new Colours();
            for (var i = 0; i < Slices; i++) both.share[i] = Math.Max(share[i], other.share[i]);
            return both;
        }

        // How much of the box has a hue that the test accepts.
        public double Total(Func<double, bool> accepts)
        {
            return Enumerable.Range(0, Slices).Where(i => accepts(i * 10 + 5)).Sum(i => share[i]);
        }

        // The hue that clearly appeared since an earlier look, or null.
        public double? NewHue(Colours before)
        {
            var best = Enumerable.Range(0, Slices).Select(i => i * 10 + 5.0)
                .Select(hue => new { hue, rise = Total(h => Apart(h, hue) <= 10) - before.Total(h => Apart(h, hue) <= 10) })
                .OrderByDescending(x => x.rise).First();
            return best.rise >= Least ? best.hue : (double?)null;
        }

        // Degrees between two hues on the colour circle.
        public static double Apart(double a, double b)
        {
            var gap = Math.Abs(a - b) % 360;
            return Math.Min(gap, 360 - gap);
        }
    }

    // Which hues mean what in one game. Hues that the person explained come before red and blue.
    public class Meaning
    {
        public double? PassHue, FailHue;

        public string Of(double hue)
        {
            var pass = PassHue.HasValue ? Colours.Apart(hue, PassHue.Value) : 360;
            var fail = FailHue.HasValue ? Colours.Apart(hue, FailHue.Value) : 360;
            if (Math.Min(pass, fail) <= 20) return pass < fail ? Result.Passed : Result.Failed;
            if (Colours.Apart(hue, 0) <= 20) return Result.Failed;
            return Colours.Apart(hue, 220) <= 40 ? Result.Passed : null;
        }

        public bool Shows(Colours look, string result) { return look.Total(h => Of(h) == result) >= Colours.Least; }

        // Passed, failed, or null when neither colour appeared since the earlier look.
        public string Read(Colours before, Colours now)
        {
            var pass = now.Total(h => Of(h) == Result.Passed) - before.Total(h => Of(h) == Result.Passed);
            var fail = now.Total(h => Of(h) == Result.Failed) - before.Total(h => Of(h) == Result.Failed);
            if (Math.Max(pass, fail) < Colours.Least) return null;
            return pass > fail ? Result.Passed : Result.Failed;
        }
    }
}
