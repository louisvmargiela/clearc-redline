using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Redline
{
    // The car that races past when you change pages, pulling the new page in behind it. Each page has its own run.
    // It is drawn from the shapes below. No pictures, no video, and nothing runs once it has gone by.
    class Racer : FrameworkElement
    {
        // One small hatch, 260 wide and 81 high, nose to the right. Our own drawing, with no badge on it.
        public const string Body = "M12,69 L9,66 L5,50 Q4,42 11,40 L26,36 L56,18 Q62,14 72,13.5 L116,13 Q129,13 139,18 L176,37 L234,44 Q250,47 253,54 L257,64 Q257,69 252,69 L225.3,69 A19,19 0 1 0 188.7,69 L74.3,69 A19,19 0 1 0 37.7,69 Z";
        public const string Glass = "M41,36 L63,20.5 Q68,18 75,18 L94,17.8 L94,37 Z M99,17.8 L117,17.8 Q127,18 135,22 L163,37.5 L99,37 Z";
        public const string Seams = "M96.5,38 L97,66 M166,40 L161,66 M22,51 L240,56 M106,44 L117,44.4";
        public const string Front = "M233,45.5 L249,48.5 L253,55 L237,53 Z";
        public const string Back = "M7,43 L19,40.5 L20,48.5 L6.5,51 Z";
        public const string Wing = "M12,20 L42,17.5 L43,21.5 L13,24.5 Z M26,22 L31,21.5 L37,31 L31,34 Z";
        public const string Lip = "M75,67 L188,67 L188,71 L75,71 Z M226,67 L258,65.5 L261,70 L226,71 Z M6,66 L37,67 L37,71 L9,71 Z";
        const double Long = 260, Ground = 81, WheelR = 17, RearX = 56, FrontX = 207, WheelY = 64;

        static readonly Geometry body = Geometry.Parse(Body), glass = Geometry.Parse(Glass), seams = Geometry.Parse(Seams), front = Geometry.Parse(Front), back = Geometry.Parse(Back), wing = Geometry.Parse(Wing), lip = Geometry.Parse(Lip);
        static readonly Brush redPaint = Look.Down(Color.FromRgb(0xFF, 0x2A, 0x3A), Color.FromRgb(0xA8, 0x06, 0x14)), whitePaint = Look.Down(Color.FromRgb(0xFF, 0xFF, 0xFF), Color.FromRgb(0xB9, 0xBB, 0xC2)),
            blackPaint = Look.Down(Color.FromRgb(0x4A, 0x4A, 0x50), Color.FromRgb(0x12, 0x12, 0x14)), silverPaint = Look.Down(Color.FromRgb(0xC9, 0xCB, 0xD1), Color.FromRgb(0x74, 0x76, 0x7E)), tint = Look.Down(Color.FromRgb(0x33, 0x35, 0x3B), Color.FromRgb(0x0B, 0x0B, 0x0D));
        static readonly Brush flameOut = Solid(0xFF, 0x3C, 0x0A), flameIn = Solid(0xFF, 0xD2, 0x5A), foam = Solid(0xF2, 0xF6, 0xFA);

        public static readonly DependencyProperty AtProperty = DependencyProperty.Register("At", typeof(double), typeof(Racer), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static bool Still; // the picture test turns the races off

        // Every page that has its own run.
        public static readonly string[] Pages = { "home", "clean", "tweaks", "game", "tune", "net", "apps", "hardware", "undo", "options" };
        string page = "";
        public int Runs;

        public Racer() { IsHitTestVisible = false; ClipToBounds = true; }

        static Brush Solid(byte r, byte g, byte b) { SolidColorBrush s = new SolidColorBrush(Color.FromRgb(r, g, b)); s.Freeze(); return s; }

        // Slow PCs with no graphics help skip it, and so does anyone who turned motion off.
        public static bool Can { get { return !Still && Settings.Current.Moves && RenderCapability.Tier >> 16 > 0; } }

        public static int Time(string page) { return page == "game" ? 420 : page == "options" || page == "undo" ? 640 : 540; }

        public bool Run(string to)
        {
            if (!Can) return false;
            page = to;
            Runs++;
            BeginAnimation(AtProperty, new DoubleAnimation(0.001, 1, TimeSpan.FromMilliseconds(Time(to))) { EasingFunction = new PowerEase { Power = 1.35, EasingMode = EasingMode.EaseIn }, FillBehavior = FillBehavior.Stop });
            return true;
        }

        // For the picture test: hold one moment of one run.
        public void Hold(string to, double at)
        {
            page = to;
            BeginAnimation(AtProperty, null);
            SetValue(AtProperty, at);
            InvalidateVisual();
        }

        // The same "random" numbers every time, so the sparks do not flicker.
        static double Rnd(int i) { double v = Math.Sin(i * 12.9898) * 43758.5453; return v - Math.Floor(v); }

        protected override void OnRender(DrawingContext d)
        {
            double at = (double)GetValue(AtProperty), w = ActualWidth, h = ActualHeight;
            if (at <= 0 || at >= 1 || w < 50 || h < 50) return;
            double k = Math.Max(1, Math.Min(2.4, h * 0.25 / Ground)), len = Long * k, edge = -len * 0.6 + at * (w + len * 1.9), ground = h * 0.72;
            bool reverse = page == "undo";

            // Undo goes backwards: same car, but it reverses across from the right.
            if (reverse) d.PushTransform(new ScaleTransform(-1, 1, w / 2, 0));

            // The road ahead is still dark. The page shows up behind the finish line.
            double dark = Math.Max(0, edge);
            if (dark < w)
            {
                d.DrawRectangle(Look.Black, null, new Rect(dark, 0, w - dark, h));
                d.DrawLine(new Pen(Look.Line, 2), new Point(dark, ground), new Point(w, ground));
                for (double x = dark - (dark % 120) + 120; x < w; x += 120) d.DrawRectangle(Look.Line, null, new Rect(x, ground + 28, 60, 4));
            }
            if (edge > -18 && edge < w + 18)
            {
                d.DrawRectangle(Look.Black, null, new Rect(edge - 16, 0, 16, h));
                Race.Flag(d, new Rect(edge - 16, 0, 16, h), 8, x => 1);
                d.DrawRectangle(Look.Red, null, new Rect(edge, 0, 3, h));
            }

            if (page == "apps")
            {
                // A pack of three, for the page about many programs.
                One(d, edge - len * 0.62, ground - 78 * k, k * 0.72, whitePaint, false, at);
                One(d, edge - len * 0.28, ground - 34 * k, k * 0.84, blackPaint, false, at);
                One(d, edge - len * 0.5, ground + 12 * k, k, redPaint, false, at);
            }
            else
            {
                double x = edge - len * 0.5;
                Trail(d, x, ground, k, at);
                if (reverse)
                {
                    d.PushTransform(new ScaleTransform(-1, 1, x + len / 2, 0));
                    One(d, x, ground, k, whitePaint, false, -at);
                    // The white reverse light.
                    d.DrawEllipse(Look.White, null, new Point(x + 7 * k, ground - 33 * k), 3.5 * k, 3.5 * k);
                    d.Pop();
                }
                else One(d, x, ground, k, page == "clean" || page == "game" ? whitePaint : page == "tune" || page == "net" ? blackPaint : page == "options" ? silverPaint : redPaint, page == "game" || page == "tune", at);
            }
            if (reverse) d.Pop();
        }

        // One car. "x" is its back bumper and "ground" is the road.
        void One(DrawingContext d, double x, double ground, double k, Brush paint, bool withWing, double at)
        {
            d.PushTransform(new MatrixTransform(k, 0, 0, k, x, ground - Ground * k));
            bool xray = page == "hardware";
            Pen line = new Pen(xray ? Look.Red : Look.Black, 1.6) { LineJoin = PenLineJoin.Round };
            if (withWing) d.DrawGeometry(paint, line, wing);
            // Black under the arches, so the page never shows through the car.
            d.DrawRectangle(Look.Black, null, new Rect(36, 52, 192, 16));
            d.DrawGeometry(xray ? Look.Black : paint, line, body);
            d.DrawGeometry(xray ? null : paint == redPaint ? Look.Black : Look.Red, null, lip);
            d.DrawGeometry(xray ? null : tint, xray ? new Pen(Look.RedDim, 1) : null, glass);
            d.DrawGeometry(null, new Pen(xray ? Look.RedDim : Look.Black, 1), seams);
            d.DrawGeometry(Look.White, new Pen(Look.Black, 0.8), front);
            d.DrawGeometry(xray ? Look.RedDim : Look.Red, new Pen(Look.Black, 0.6), back);
            Wheel(d, RearX, at);
            Wheel(d, FrontX, at);
            if (xray)
            {
                // My PC sees inside: engine, gearbox, shaft and tank.
                Pen p = new Pen(Look.White, 1.4);
                d.DrawRectangle(null, p, new Rect(191, 44, 33, 17));
                for (int i = 0; i < 4; i++) d.DrawRectangle(Look.Red, null, new Rect(194 + i * 7.3, 47, 5, 8));
                d.DrawRectangle(null, p, new Rect(169, 48, 20, 12));
                d.DrawLine(p, new Point(169, 56), new Point(104, 56));
                d.DrawRectangle(null, p, new Rect(78, 46, 26, 14));
            }
            d.Pop();
        }

        static void Wheel(DrawingContext d, double x, double at)
        {
            Point c = new Point(x, WheelY);
            d.DrawEllipse(Look.Black, null, c, WheelR, WheelR);
            d.DrawEllipse(null, new Pen(whitePaint, 2.2), c, WheelR - 5, WheelR - 5);
            Pen spoke = new Pen(whitePaint, 2.4);
            for (int i = 0; i < 5; i++)
            {
                double a = i * Math.PI * 2 / 5 + at * 26;
                d.DrawLine(spoke, c, new Point(x + Math.Cos(a) * (WheelR - 5), WheelY + Math.Sin(a) * (WheelR - 5)));
            }
            d.DrawEllipse(Look.Red, null, c, 2.6, 2.6);
        }

        // What the car leaves behind, or throws ahead. "x" is the back bumper.
        void Trail(DrawingContext d, double x, double ground, double k, double at)
        {
            if (page == "home" || page == "hardware") Lines(d, x, ground, k, 7, Look.Red, 220);
            else if (page == "game") { Lines(d, x, ground, k, 16, Look.Red, 420); Lines(d, x - 30, ground - 6 * k, k, 9, Look.White, 300); }
            else if (page == "options") Lines(d, x, ground, k, 3, Look.Gray, 110);
            else if (page == "undo") Lines(d, x, ground, k, 6, Look.White, 160);
            else if (page == "clean")
            {
                // Fresh out of the wash.
                for (int i = 0; i < 34; i++)
                {
                    double back = Rnd(i) * 230 * k, r = (2 + Rnd(i + 50) * 7) * k * (1 - back / (300 * k));
                    d.PushOpacity(0.85 * (1 - back / (240 * k)));
                    d.DrawEllipse(null, new Pen(foam, 1.5), new Point(x + 30 * k - back, ground - Rnd(i + 99) * 66 * k), r, r);
                    d.Pop();
                }
            }
            else if (page == "tweaks")
            {
                // Sparks off the road, like a grinder.
                for (int i = 0; i < 40; i++)
                {
                    double back = Rnd(i) * 210 * k, up = Rnd(i + 31) * 46 * k * Math.Sin(Math.Min(1, back / (150 * k)) * Math.PI), dash = (5 + Rnd(i + 7) * 12) * k;
                    d.PushOpacity(1 - back / (225 * k));
                    d.DrawLine(new Pen(i % 3 == 0 ? Look.White : i % 3 == 1 ? Look.Amber : Look.Red, 2), new Point(x + 40 * k - back, ground - up), new Point(x + 40 * k - back - dash, ground - up * 0.86));
                    d.Pop();
                }
            }
            else if (page == "tune")
            {
                // Two step: fire out of the pipe.
                Lines(d, x, ground, k, 6, Look.Red, 200);
                Flame(d, x + 6 * k, ground - 14 * k, (62 + 26 * Math.Sin(at * 90)) * k, 10 * k, flameOut);
                Flame(d, x + 6 * k, ground - 14 * k, (34 + 14 * Math.Sin(at * 90 + 1)) * k, 5.5 * k, flameIn);
            }
            else if (page == "net")
            {
                // Lights: a beam ahead and long tail lights behind.
                Beam(d, x + 246 * k, ground - 34 * k, 330 * k, 46 * k, Color.FromArgb(0xB0, 0xFF, 0xFF, 0xF0));
                Beam(d, x + 8 * k, ground - 38 * k, -520 * k, 4 * k, Color.FromArgb(0xFF, 0xFF, 0x0A, 0x1E));
            }
        }

        static void Lines(DrawingContext d, double x, double ground, double k, int many, Brush b, double reach)
        {
            for (int i = 0; i < many; i++)
            {
                double y = ground - (8 + 62 * (i + 0.5) / many) * k, from = x - Rnd(i + 3) * 30 * k, long1 = (0.35 + 0.65 * Rnd(i + 11)) * reach * k;
                d.PushOpacity(0.35 + 0.55 * Rnd(i + 23));
                d.DrawRectangle(b, null, new Rect(from - long1, y, long1, 2.2));
                d.Pop();
            }
        }

        static void Flame(DrawingContext d, double x, double y, double reach, double half, Brush b)
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(new Point(x, y - half * 0.5), true, true);
                c.QuadraticBezierTo(new Point(x - reach * 0.4, y - half * 1.5), new Point(x - reach, y - half * 0.3), true, true);
                c.QuadraticBezierTo(new Point(x - reach * 0.4, y + half * 1.2), new Point(x, y + half * 0.5), true, true);
            }
            g.Freeze();
            d.DrawGeometry(b, null, g);
        }

        static void Beam(DrawingContext d, double x, double y, double reach, double half, Color c)
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext s = g.Open())
            {
                s.BeginFigure(new Point(x, y - 3), true, true);
                s.LineTo(new Point(x + reach, y - half), true, false);
                s.LineTo(new Point(x + reach, y + half), true, false);
                s.LineTo(new Point(x, y + 3), true, false);
            }
            g.Freeze();
            LinearGradientBrush b = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(x, 0), EndPoint = new Point(x + reach, 0) };
            b.GradientStops.Add(new GradientStop(c, 0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
            b.Freeze();
            d.DrawGeometry(b, null, g);
        }
    }
}
