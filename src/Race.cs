using System;
using System.IO;
using System.Media;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Redline
{
    // The racing look: cut corners and checkered flags.
    static class Race
    {
        // A box with the top right and bottom left corners cut off.
        public static Geometry Cut(Rect r, double c)
        {
            c = Math.Max(0, Math.Min(c, Math.Min(r.Width, r.Height) / 2));
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext k = g.Open())
            {
                k.BeginFigure(r.TopLeft, true, true);
                k.LineTo(new Point(r.Right - c, r.Top), true, false);
                k.LineTo(new Point(r.Right, r.Top + c), true, false);
                k.LineTo(r.BottomRight, true, false);
                k.LineTo(new Point(r.Left + c, r.Bottom), true, false);
                k.LineTo(new Point(r.Left, r.Bottom - c), true, false);
            }
            g.Freeze();
            return g;
        }

        // White flag squares. "see" says how strong each column is: 0 is the left side, 1 is the right side.
        public static void Flag(DrawingContext d, Rect r, double cell, Func<double, double> see)
        {
            int cols = (int)Math.Ceiling(r.Width / cell), rows = (int)Math.Ceiling(r.Height / cell);
            for (int x = 0; x < cols; x++)
            {
                double o = Math.Max(0, Math.Min(1, see((x + 0.5) / cols)));
                if (o < 0.02) continue;
                d.PushOpacity(o);
                for (int y = x % 2; y < rows; y += 2)
                {
                    Rect q = Rect.Intersect(r, new Rect(r.X + x * cell, r.Y + y * cell, cell, cell));
                    if (!q.IsEmpty) d.DrawRectangle(Look.White, null, q);
                }
                d.Pop();
            }
        }

        // The flag that flies across something you just clicked. "at" goes from 0 to 1.
        public static void Wave(DrawingContext d, Geometry shape, double at)
        {
            if (at <= 0 || at >= 1) return;
            Rect r = shape.Bounds;
            double half = Math.Max(0.12, 50 / Math.Max(1, r.Width)), mid = -half + at * (1 + 2 * half);
            d.PushClip(shape);
            Flag(d, r, Math.Max(4, r.Height / 6), x => 0.55 * (1 - Math.Abs(x - mid) / half));
            d.Pop();
        }
    }

    // The finish line that runs over the bottom of the window when a job is done. It works with the sound off too.
    class FinishLine : FrameworkElement
    {
        public static readonly DependencyProperty AtProperty = DependencyProperty.Register("At", typeof(double), typeof(FinishLine), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public FinishLine() { Height = 6; IsHitTestVisible = false; VerticalAlignment = VerticalAlignment.Top; }

        public void Run()
        {
            if (!Settings.Current.Moves) return;
            BeginAnimation(AtProperty, new DoubleAnimation(0.001, 1, TimeSpan.FromMilliseconds(1500)) { FillBehavior = FillBehavior.Stop });
        }

        protected override void OnRender(DrawingContext d)
        {
            double at = (double)GetValue(AtProperty), w = ActualWidth;
            if (at <= 0 || w < 10) return;
            double front = Math.Min(1, at / 0.4), fade = at < 0.65 ? 1 : (1 - at) / 0.35;
            d.PushOpacity(fade);
            d.DrawRectangle(Look.Black, null, new Rect(0, 0, w * front, 6));
            Race.Flag(d, new Rect(0, 0, w, 6), 3, x => x <= front ? 1 : 0);
            if (front < 1) d.DrawRectangle(Look.Red, null, new Rect(Math.Max(0, w * front - 40), 0, 40, 6));
            d.Pop();
        }
    }

    // The engine sound. It was made from math by assets\sound\make-sound.ps1. It is not a recording.
    static class Rev
    {
        class Ready { public SoundPlayer Player; public int Volume; }
        static readonly System.Collections.Generic.Dictionary<string, Ready> players = new System.Collections.Generic.Dictionary<string, Ready>();
        public static bool Mute;   // the picture test stays silent
        public static int Count;
        public static string Last;

        // The sound file made louder or quieter. 16 bit samples start after the 44 byte header.
        public static byte[] Wave(string name, int volume)
        {
            byte[] b;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (MemoryStream m = new MemoryStream()) { s.CopyTo(m); b = m.ToArray(); }
            if (volume == 50) return b;
            for (int i = 44; i + 1 < b.Length; i += 2)
            {
                int v = Math.Max(-32768, Math.Min(32767, (short)(b[i] | b[i + 1] << 8) * volume / 50));
                b[i] = (byte)v;
                b[i + 1] = (byte)(v >> 8);
            }
            return b;
        }

        // redline.wav is a finished job. limiter.wav is a scan that found something to tune.
        public static void Play(string name = "redline.wav")
        {
            try
            {
                int volume = Math.Max(0, Math.Min(100, Settings.Current.Volume));
                Ready r;
                if (!players.TryGetValue(name, out r) || r.Volume != volume)
                {
                    r = new Ready { Player = new SoundPlayer(new MemoryStream(Wave(name, volume))), Volume = volume };
                    r.Player.Load();
                }
                Last = name;
                Count++;
                if (!Mute && volume > 0) r.Player.Play();
                // Swapped after Play, so the old sound is not thrown away while it is still playing.
                players[name] = r;
            }
            catch (Exception e) { Log.Write("Sound did not play: " + e.Message); }
        }
    }
}
