using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Redline
{
    // The Honda touches. All drawn here from scratch. No Honda badge or artwork is used.

    // A tach in the style of a K20 with a white face: 0 to 9, red from 8, and a VTEC light.
    // The number in the middle is the real PC score. The needle shows strain: idling is tuned, in the red needs a tune.
    class Tach : FrameworkElement
    {
        public const double Idle = 0.9, RedFrom = 8, Vtec = 5.8, Top = 9;
        const double From = 135, Sweep = 270;
        static readonly Brush Face = Look.Down(Color.FromRgb(0xFB, 0xFB, 0xF8), Color.FromRgb(0xD9, 0xD9, 0xD5));
        public static readonly DependencyProperty RpmProperty = DependencyProperty.Register("Rpm", typeof(double), typeof(Tach), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        string big = "";
        public ImageSource Logo;

        public Tach(double size)
        {
            Width = size;
            Height = size;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
            AutomationProperties.SetName(this, "PC score, not scanned yet");
        }

        public double Rpm { get { return (double)GetValue(RpmProperty); } }

        // Engine off, logo showing.
        public void Off()
        {
            big = "";
            AutomationProperties.SetName(this, "PC score, not scanned yet");
            Ease(0);
            InvalidateVisual();
        }

        public void Show(int score, bool limited, bool rev)
        {
            big = score.ToString();
            AutomationProperties.SetName(this, "PC score " + big + (limited ? ", needle in the red, needs a tune" : ", idling, tuned"));
            double rest = !limited ? Idle : score >= 70 ? 8.35 : 8.75;
            if (!rev || !SystemParameters.ClientAreaAnimation) Ease(rest);
            else
            {
                DoubleAnimationUsingKeyFrames a = new DoubleAnimationUsingKeyFrames();
                double at = 320;
                a.KeyFrames.Add(new LinearDoubleKeyFrame(limited ? Top : 8.2, TimeSpan.FromMilliseconds(at)));
                for (int i = 0; limited && i < 11; i++)
                {
                    a.KeyFrames.Add(new LinearDoubleKeyFrame(8.3, TimeSpan.FromMilliseconds(at += 40)));
                    a.KeyFrames.Add(new LinearDoubleKeyFrame(Top, TimeSpan.FromMilliseconds(at += 50)));
                }
                a.KeyFrames.Add(new EasingDoubleKeyFrame(rest, TimeSpan.FromMilliseconds(at + (limited ? 300 : 900)), new CubicEase { EasingMode = EasingMode.EaseOut }));
                BeginAnimation(RpmProperty, a);
            }
            InvalidateVisual();
        }

        void Ease(double to)
        {
            BeginAnimation(RpmProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 500 : 0)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        static Point On(double c, double r, double rpm)
        {
            double a = (From + Sweep * rpm / Top) * Math.PI / 180;
            return new Point(c + Math.Cos(a) * r, c + Math.Sin(a) * r);
        }

        static Geometry Arc(double c, double r, double a, double b)
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext k = g.Open())
            {
                k.BeginFigure(On(c, r, a), false, false);
                k.ArcTo(On(c, r, b), new Size(r, r), 0, Sweep * (b - a) / Top > 180, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            return g;
        }

        protected override void OnRender(DrawingContext d)
        {
            double c = Width / 2, r = c - 7, v = Rpm, hub = r * 0.55;
            Point mid = new Point(c, c);
            d.DrawEllipse(Look.Black, new Pen(Look.Line, 2), mid, c - 1, c - 1);
            d.DrawEllipse(Face, null, mid, c - 4, c - 4);
            d.DrawGeometry(null, new Pen(Look.Red, 8), Arc(c, r - 3, RedFrom, Top));
            for (int i = 0; i <= 45; i++)
            {
                double at = i / 5.0;
                bool main = i % 5 == 0;
                d.DrawLine(new Pen(Look.Black, main ? 2.5 : 1), On(c, r + 1, at), On(c, r - (main ? 10 : 5), at));
            }
            for (int i = 0; i <= 9; i++)
            {
                FormattedText n = Look.Text(i.ToString(), Width * 0.09, i >= RedFrom ? Look.RedDim : Look.Black, true);
                Point p = On(c, r - 20, i);
                d.DrawText(n, new Point(p.X - n.Width / 2, p.Y - n.Height / 2));
            }

            // The needle starts at the hub, so it never crosses the score.
            if (big != "") d.DrawLine(new Pen(Look.Black, 5) { EndLineCap = PenLineCap.Triangle }, On(c, hub - 2, v), On(c, r - 2, v));
            d.DrawEllipse(Look.Black, new Pen(Look.Red, 2), mid, hub, hub);
            if (big == "")
            {
                double s = hub * 1.72;
                if (Logo != null) d.DrawImage(Logo, new Rect(c - s / 2, c - s / 2, s, s));
                return;
            }
            FormattedText t = Look.Text(big, Width * 0.205, Look.White, true);
            d.DrawText(t, new Point(c - t.Width / 2, c - t.Height / 2 - 7));
            FormattedText l = Look.Text("PC SCORE", 11, Look.Gray, false);
            d.DrawText(l, new Point(c - l.Width / 2, c + 15));

            bool lit = v >= Vtec;
            FormattedText w = Look.Text("VTEC", 11, lit ? Look.White : Look.Dim, true);
            Rect lamp = new Rect(c - w.Width / 2 - 7, c + hub + 8, w.Width + 14, 18);
            d.DrawRoundedRectangle(lit ? Look.BtnRed : Look.Black, null, lamp, 3, 3);
            d.DrawText(w, new Point(lamp.X + 7, lamp.Y + (18 - w.Height) / 2));
        }
    }

    // A six speed shift pattern.
    static class Shifter
    {
        // 1 3 5 on top, 2 4 6 under, fits inside the box.
        public static void Gate(DrawingContext d, Rect box, Brush brush, double line)
        {
            Pen p = new Pen(brush, line) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            double size = box.Height * 0.24, top = box.Y + size * 1.12, low = box.Bottom - size * 1.12, mid = box.Y + box.Height / 2, side = size * 0.35;
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext k = g.Open())
            {
                for (int i = 0; i < 3; i++)
                {
                    double x = box.X + side + (box.Width - side * 2) * i / 2;
                    k.BeginFigure(new Point(x, top), false, false);
                    k.LineTo(new Point(x, low), true, false);
                }
                k.BeginFigure(new Point(box.X + side, mid), false, false);
                k.LineTo(new Point(box.Right - side, mid), true, false);
            }
            g.Freeze();
            // One shape and one pen, so a see-through brush does not get darker where the lines cross.
            d.DrawGeometry(null, p, g);
            for (int i = 0; i < 6; i++)
            {
                double x = box.X + side + (box.Width - side * 2) * (i / 2) / 2;
                FormattedText n = Look.Text((i + 1).ToString(), size, brush, true);
                d.DrawText(n, new Point(x - n.Width / 2, i % 2 == 0 ? box.Y - size * 0.18 : box.Bottom - n.Height + size * 0.18));
            }
        }
    }

    // The gearbox: 0 is neutral, 1 to 6 are gears. Each mode has its own.
    static class Gear
    {
        public const int Neutral = 0, Civic = 2, Si = 4, Own = 5, TypeR = 6;
        public static int Of(string mode) { return mode == "R" ? TypeR : mode == "SI" ? Si : mode == "CIVIC" ? Civic : mode == "OWN" ? Own : Neutral; }
        public static string Nth(int gear) { return gear == 0 ? "Neutral" : gear + (gear == 1 ? "st" : gear == 2 ? "nd" : gear == 3 ? "rd" : "th") + " gear"; }

        // Why each mode sits in the gear it does. One place, so every page tells the same story.
        public static string Story(int gear)
        {
            return gear == Civic ? "Your daily Civic. Rarely leaves 2nd gear."
                : gear == Si ? "The weekend Si. Cruising in 4th gear."
                : gear == Own ? "You are driving. 5th gear, no co-pilot."
                : gear == TypeR ? "The Type R. 6th gear, foot on the floor."
                : "Sitting in neutral.";
        }

        public static string Name(int gear) { return gear == 0 ? "neutral" : "gear " + gear; }

        // The pattern with the knob sitting in a gear. "at" is how far the shift got, 0 to 1.
        public static void Draw(DrawingContext d, Rect box, Brush lines, double line, int gear, double at)
        {
            Shifter.Gate(d, box, lines, line);
            double size = box.Height * 0.24, side = size * 0.35, mid = box.Y + box.Height / 2;
            Point p = new Point(box.X + box.Width / 2, mid);
            if (gear > 0)
            {
                // Across the gate first, then up or down into the gear.
                double x = box.X + side + (box.Width - side * 2) * ((gear - 1) / 2) / 2, y = gear % 2 == 1 ? box.Y + size / 2 : box.Bottom - size / 2;
                double a = Math.Min(1, at / 0.45), b = Math.Max(0, (at - 0.45) / 0.55);
                p = new Point(p.X + (x - p.X) * a, mid + (y - mid) * b);
            }
            double r = box.Height * 0.175;
            d.DrawEllipse(Look.Black, null, p, r + line * 0.9, r + line * 0.9);
            d.DrawEllipse(Look.Red, null, p, r, r);
            if (gear == 0) { d.DrawEllipse(Look.White, null, p, r * 0.5, r * 0.5); return; }
            FormattedText n = Look.Text(gear.ToString(), r * 1.5, Look.White, true);
            d.DrawText(n, new Point(p.X - n.Width / 2, p.Y - n.Height / 2));
        }
    }

    // The gearbox as a picture for the top of a page. It shifts into gear when the page opens.
    class GearChip : FrameworkElement
    {
        static readonly DependencyProperty AtProperty = DependencyProperty.Register("At", typeof(double), typeof(GearChip), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
        readonly int gear;
        public GearChip(double size, int gear)
        {
            this.gear = gear;
            Width = size;
            Height = size;
            VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(this, "Gearbox in " + Gear.Name(gear));
            if (gear > 0) Loaded += delegate
            {
                if (SystemParameters.ClientAreaAnimation) BeginAnimation(AtProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }, FillBehavior = FillBehavior.Stop });
            };
        }
        protected override void OnRender(DrawingContext d)
        {
            Geometry plate = Race.Cut(new Rect(0.5, 0.5, Width - 1, Height - 1), 10);
            d.DrawGeometry(Look.Black, new Pen(gear > 0 ? Look.Red : Look.Line, 1), plate);
            double h = Height * 0.80, w = h * 0.86;
            Gear.Draw(d, new Rect((Width - w) / 2, (Height - h) / 2, w, h), Look.White, Height * 0.035, gear, (double)GetValue(AtProperty));
        }
    }

    // The sticker in the middle of the top strip, laid out like a side decal on a car: a small outlined DOHC, a big solid VTEC,
    // silver vinyl, and door stripes running out to each side. The letters are our own shapes, not a font and not Honda's artwork.
    class Decal : FrameworkElement
    {
        const double Mid = 30, Tall = 24, Low = 13, Gap = 5, Between = 13;
        static readonly Brush Vinyl = MakeVinyl();
        static readonly Geometry Dohc = Word(Low / 24, 4, "M0,0 L30,0 38,7 38,17 30,24 0,24 Z M10,7 L10,17 27,17 29,15 29,9 27,7 Z", 38, "M8,0 L32,0 40,7 40,17 32,24 8,24 0,17 0,7 Z M12,7 L10,9 10,15 12,17 28,17 30,15 30,9 28,7 Z", 40, "M0,0 L10,0 10,8.5 28,8.5 28,0 38,0 38,24 28,24 28,15.5 10,15.5 10,24 0,24 Z", 38, C, 38);
        static readonly Geometry VtecWord = Word(1, Gap, "M0,0 L12,0 24,15.5 36,0 48,0 29.5,24 18.5,24 Z", 46, "M0,0 L42,0 42,6.5 26.5,6.5 26.5,24 15.5,24 15.5,6.5 0,6.5 Z", 42, "M0,0 L39,0 39,6 11,6 11,9 36,9 36,15 11,15 11,18 39,18 39,24 0,24 Z", 39, C, 38);
        const string C = "M8,0 L38,0 38,6.5 13,6.5 11,8.5 11,15.5 13,17.5 38,17.5 38,24 8,24 0,17 0,7 Z";

        public Decal() { Height = 60; IsHitTestVisible = false; AutomationProperties.SetName(this, "DOHC VTEC"); }

        // Light on top, a dark band where the door curves, then light again.
        static Brush MakeVinyl()
        {
            LinearGradientBrush b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            b.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xFF, 0xFF), 0));
            b.GradientStops.Add(new GradientStop(Color.FromRgb(0xD2, 0xD4, 0xDA), 0.46));
            b.GradientStops.Add(new GradientStop(Color.FromRgb(0x9C, 0x9F, 0xA8), 0.54));
            b.GradientStops.Add(new GradientStop(Color.FromRgb(0xE4, 0xE5, 0xEA), 1));
            b.Freeze();
            return b;
        }

        // Pairs of a letter shape (24 high) and its width.
        static Geometry Word(double scale, double gap, params object[] letters)
        {
            GeometryGroup g = new GeometryGroup { FillRule = FillRule.EvenOdd };
            double x = 0;
            for (int i = 0; i < letters.Length; i += 2)
            {
                Geometry one = Geometry.Parse("F0 " + letters[i]).Clone();
                one.Transform = new MatrixTransform(scale, 0, 0, scale, x, 0);
                g.Children.Add(one);
                x += Convert.ToDouble(letters[i + 1]) * scale + gap;
            }
            g.Freeze();
            return g;
        }

        // A stripe with slanted ends that fades away from the words.
        static void Stripe(DrawingContext d, double near, double far, double y, double h, Color c)
        {
            double lean = far > near ? h : -h;
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext k = g.Open())
            {
                k.BeginFigure(new Point(near + (lean > 0 ? h : 0), y), true, true);
                k.LineTo(new Point(far, y), true, false);
                k.LineTo(new Point(far, y + h), true, false);
                k.LineTo(new Point(near + (lean > 0 ? 0 : -h), y + h), true, false);
            }
            LinearGradientBrush b = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(near, 0), EndPoint = new Point(far, 0) };
            b.GradientStops.Add(new GradientStop(c, 0));
            b.GradientStops.Add(new GradientStop(c, 0.35));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
            d.DrawGeometry(b, null, g);
        }

        protected override void OnRender(DrawingContext d)
        {
            // A small window gets a smaller sticker instead of none.
            double full = Dohc.Bounds.Width + Between + VtecWord.Bounds.Width + 8, k = Math.Min(1, ActualWidth / full);
            if (k < 0.55) return;
            d.PushTransform(new ScaleTransform(k, k, 0, Mid));
            Paint(d, ActualWidth / k);
            d.Pop();
        }

        static void Paint(DrawingContext d, double w)
        {
            double dw = Dohc.Bounds.Width, vw = VtecWord.Bounds.Width, all = dw + Between + vw;
            double x = Math.Round((w - all) / 2), side = Math.Min(190, (w - all) / 2 - 14);
            d.PushTransform(new TranslateTransform(x, Mid - Low / 2));
            d.DrawGeometry(null, new Pen(Vinyl, 1.2) { LineJoin = PenLineJoin.Miter }, Dohc);
            d.Pop();
            d.PushTransform(new TranslateTransform(x + dw + Between, Mid - Tall / 2));
            d.DrawGeometry(Vinyl, null, VtecWord);
            d.Pop();
            if (side < 16) return;
            foreach (int way in new[] { -1, 1 })
            {
                double near = way < 0 ? x - 14 : x + all + 14, far = near + way * side;
                Stripe(d, near, far, Mid - 5, 6, Color.FromRgb(0xFF, 0x0A, 0x1E));
                Stripe(d, near + way * -3, far, Mid + 3, 2, Color.FromRgb(0xE4, 0xE5, 0xEA));
            }
        }
    }
}
