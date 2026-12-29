using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Redline
{
    // Colors and fonts. All drawn by this app. No outside art.
    static class Look
    {
        public static readonly Brush Red = B(0xFF, 0xFF, 0x0A, 0x1E), RedDim = B(0xFF, 0x9A, 0x08, 0x14), RedSoft = B(0x38, 0xFF, 0x0A, 0x1E), RedGhost = B(0x1E, 0xFF, 0x0A, 0x1E),
            White = B(0xFF, 0xF6, 0xF6, 0xF8), Gray = B(0xFF, 0xBE, 0xBE, 0xC6), Dim = B(0xFF, 0x92, 0x92, 0x9C), Amber = B(0xFF, 0xFF, 0xB4, 0x2A),
            Panel2 = B(0xFF, 0x20, 0x20, 0x24), Line = B(0xFF, 0x34, 0x34, 0x3A), Black = B(0xFF, 0x0A, 0x0A, 0x0C), Clear = B(0x01, 0, 0, 0), Edge = B(0x30, 0xFF, 0xFF, 0xFF);

        public static readonly Brush CardFill = Down(Color.FromArgb(0xF4, 0x1B, 0x1B, 0x1E), Color.FromArgb(0xF4, 0x0D, 0x0D, 0x0F)),
            BtnRed = Down(Color.FromRgb(0xFF, 0x2A, 0x3A), Color.FromRgb(0xD8, 0x00, 0x14)),
            BtnDark = Down(Color.FromRgb(0x2C, 0x2C, 0x31), Color.FromRgb(0x1B, 0x1B, 0x1F)),
            GlowUp = Spot(0.5, 1.15, 0.75, 0.75, 0x9C), Dots = MakeDots(), DotFade = Down(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0xB0, 0, 0, 0));

        // Michroma is the blocky font from the user's stream song tag. It is inside the app, for titles, buttons and numbers.
        // It is wide, so it is drawn smaller. Bahnschrift comes with Windows and is kept for sentences, because it reads easier.
        public static readonly FontFamily Heads = LoadHeads();
        const double HeadScale = 0.8;
        static FontFamily LoadHeads()
        {
            Application now = Application.Current; // this makes WPF ready to look inside the app
            return new FontFamily(new Uri("pack://application:,,,/"), "./fonts/#Michroma, Bahnschrift");
        }
        public static double Fit(double size, bool bold) { return bold ? Math.Max(9.5, size * HeadScale) : size; }

        public static readonly FontFamily Font = new FontFamily("Bahnschrift");
        public static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        static Brush B(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush s = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            s.Freeze();
            return s;
        }

        public static Brush Down(Color top, Color bottom)
        {
            LinearGradientBrush b = new LinearGradientBrush(top, bottom, 90);
            b.Freeze();
            return b;
        }

        // A soft red light. x, y, w and h are parts of the shape it is drawn on.
        public static Brush Spot(double x, double y, double w, double h, byte strength)
        {
            RadialGradientBrush b = new RadialGradientBrush { Center = new Point(x, y), GradientOrigin = new Point(x, y), RadiusX = w, RadiusY = h };
            b.GradientStops.Add(new GradientStop(Color.FromArgb(strength, 0xFF, 0x0A, 0x1E), 0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(strength / 3), 0xE0, 0x06, 0x18), 0.5));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0xC0, 0, 0x10), 1));
            b.Freeze();
            return b;
        }

        static Brush MakeDots()
        {
            DrawingBrush b = new DrawingBrush(new GeometryDrawing(B(0x70, 0xFF, 0x50, 0x5C), null, new EllipseGeometry(new Point(1, 1), 0.8, 0.8)))
            {
                TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 6, 6), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 6, 6), ViewboxUnits = BrushMappingMode.Absolute
            };
            b.Freeze();
            return b;
        }

        public static Typeface Face(bool bold)
        {
            return new Typeface(bold ? Heads : Font, FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        }

        public static FormattedText Text(string s, double size, Brush b, bool bold)
        {
            return new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face(bold), Fit(size, bold), b, null, TextFormattingMode.Display, 1.0);
        }

        public static FormattedText Glyph(string s, double size, Brush b)
        {
            return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Icons, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, b, 1.0);
        }

        // The shared card shape: dark, rounded, with a red light at the bottom when it matters.
        public static void Card(DrawingContext d, double w, double h, double r, bool lit, bool hot, bool calm = false)
        {
            Rect box = new Rect(0.5, 0.5, Math.Max(1, w - 1), Math.Max(1, h - 1));
            r = Math.Min(r, 5);
            d.DrawRoundedRectangle(CardFill, null, box, r, r);
            if (lit || hot)
            {
                d.PushClip(new RectangleGeometry(box, r, r));
                if (hot) d.DrawRectangle(GlowUp, null, box);
                double dh = Math.Min(h * 0.45, 130);
                Rect low = new Rect(0, h - dh, w, dh);
                d.PushOpacityMask(DotFade);
                d.DrawRectangle(Dots, null, low);
                d.Pop();
                d.Pop();
            }
            d.DrawRoundedRectangle(null, new Pen(hot ? Red : lit && !calm ? RedDim : Line, hot ? 1.5 : 1), box, r, r);
            d.DrawLine(new Pen(Edge, 1), new Point(r, 1.5), new Point(Math.Max(r, w - r), 1.5));
        }

        // The small square an icon sits in.
        public static void Chip(DrawingContext d, Rect r, string icon, bool hot)
        {
            d.DrawRoundedRectangle(hot ? BtnRed : BtnDark, new Pen(hot ? Red : Line, 1), r, 4, 4);
            FormattedText t = Glyph(icon, r.Width * 0.46, hot ? White : Red);
            d.DrawText(t, new Point(r.X + (r.Width - t.Width) / 2, r.Y + (r.Height - t.Height) / 2));
        }

        // Real carbon fiber weave: bundles that go over two and under two, each row shifted by one.
        public static Brush Carbon()
        {
            const int cell = 5, n = cell * 4;
            byte[] px = new byte[n * n * 4];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int cx = x / cell, cy = y / cell;
                    int phase = (cx + cy) % 4;
                    bool up = phase < 2;
                    double along = up ? ((phase == 0 ? 0 : cell) + y % cell + 0.5) / (2.0 * cell) : ((phase == 2 ? 0 : cell) + x % cell + 0.5) / (2.0 * cell);
                    double shine = Math.Sin(Math.PI * along);
                    int edge = up ? x % cell : y % cell;
                    double v = (up ? 13 : 9) + shine * (up ? 27 : 15);
                    if (edge == 0) v *= 0.45;
                    if ((up ? x : y) % 2 == 1) v *= 0.9;
                    int i = (y * n + x) * 4;
                    px[i] = (byte)(v * 1.06);
                    px[i + 1] = (byte)v;
                    px[i + 2] = (byte)v;
                    px[i + 3] = 255;
                }
            BitmapSource bmp = BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, px, n * 4);
            ImageBrush b = new ImageBrush(bmp) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, n, n), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
            b.Freeze();
            return b;
        }

        public const string Scroll = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Style TargetType='ScrollBar'><Setter Property='Width' Value='10'/><Setter Property='MinWidth' Value='10'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
<Grid Background='#01000000'><Track x:Name='PART_Track' IsDirectionReversed='True'>
<Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>
<Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>
<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border x:Name='b' Background='#55555C' CornerRadius='3' Margin='2,0'/><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#FF0A1E'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
</Track></Grid></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ToolTip'><Setter Property='Background' Value='#17171A'/><Setter Property='Foreground' Value='#F6F6F8'/><Setter Property='BorderBrush' Value='#55555C'/><Setter Property='FontFamily' Value='Bahnschrift'/><Setter Property='FontSize' Value='14'/></Style>
</ResourceDictionary>";
        public static ResourceDictionary Styles() { return (ResourceDictionary)XamlReader.Parse(Scroll); }
    }

    // A rounded card that holds other things.
    class Box : Decorator
    {
        public bool Lit;
        public double Corner = 14;
        public Thickness Pad = new Thickness(18, 14, 18, 14);

        protected override Size MeasureOverride(Size s)
        {
            double w = Pad.Left + Pad.Right, h = Pad.Top + Pad.Bottom;
            if (Child == null) return new Size(w, h);
            Child.Measure(new Size(Math.Max(0, s.Width - w), Math.Max(0, s.Height - h)));
            return new Size(Child.DesiredSize.Width + w, Child.DesiredSize.Height + h);
        }

        protected override Size ArrangeOverride(Size s)
        {
            if (Child != null) Child.Arrange(new Rect(Pad.Left, Pad.Top, Math.Max(0, s.Width - Pad.Left - Pad.Right), Math.Max(0, s.Height - Pad.Top - Pad.Bottom)));
            return s;
        }

        protected override void OnRender(DrawingContext d)
        {
            if (ActualWidth < 2 || ActualHeight < 2) return;
            Look.Card(d, ActualWidth, ActualHeight, Math.Min(Corner, ActualHeight / 2), Lit, false);
        }
    }

    // Everything you can press. It redraws itself when the mouse or keyboard is on it.
    abstract class Press : Button
    {
        protected Press(string name, Action click)
        {
            Template = null;
            Cursor = Cursors.Hand;
            FocusVisualStyle = null;
            AutomationProperties.SetName(this, name);
            Click += delegate
            {
                if (Settings.Current.Moves) BeginAnimation(WaveProperty, new DoubleAnimation(0.001, 1, TimeSpan.FromMilliseconds(380)) { FillBehavior = FillBehavior.Stop });
                click();
            };
        }

        // Moves from 0 to 1 while the checkered flag flies over a click.
        public static readonly DependencyProperty WaveProperty = DependencyProperty.Register("Wave", typeof(double), typeof(Press), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        protected double Wave { get { return (double)GetValue(WaveProperty); } }

        protected bool Hot { get { return IsEnabled && (IsMouseOver || IsKeyboardFocused); } }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == IsMouseOverProperty || e.Property == IsPressedProperty || e.Property == IsKeyboardFocusedProperty || e.Property == IsEnabledProperty) InvalidateVisual();
        }

        protected override Size ArrangeOverride(Size s) { return s; }
    }

    class Btn : Press
    {
        string text;
        bool strong;
        public double Size = 14;

        public Btn(string text, bool strong, Action click) : base(text, click)
        {
            this.text = text;
            this.strong = strong;
            Margin = new Thickness(0, 0, 8, 0);
            VerticalAlignment = VerticalAlignment.Center;
            HorizontalAlignment = HorizontalAlignment.Left;
        }

        public void Set(string t, bool s)
        {
            text = t;
            strong = s;
            AutomationProperties.SetName(this, t);
            InvalidateMeasure();
            InvalidateVisual();
        }

        protected override Size MeasureOverride(Size s)
        {
            FormattedText t = Look.Text(text, Size, Look.White, true);
            return new Size(Math.Ceiling(t.Width) + Size * 2.6, Math.Ceiling(t.Height) + Size * 1.2);
        }

        protected override void OnRender(DrawingContext d)
        {
            Brush fill = !IsEnabled ? Look.Panel2 : strong ? (IsPressed ? Look.RedDim : Look.BtnRed) : IsPressed ? Look.RedSoft : Look.BtnDark;
            Pen edge = new Pen(Hot ? (strong ? Look.White : Look.Red) : strong && IsEnabled ? Look.Red : Look.Line, 1);
            double cut = Math.Min(10, ActualHeight / 4), cell = ActualHeight / 7;
            Geometry shape = Race.Cut(new Rect(0.5, 0.5, Math.Max(1, ActualWidth - 1), Math.Max(1, ActualHeight - 1)), cut);
            d.DrawGeometry(fill, null, shape);
            if (Hot)
            {
                d.PushClip(shape);
                Race.Flag(d, new Rect(ActualWidth - cell * 2, 0, cell * 2, ActualHeight), cell, x => 0.2 + 0.4 * x);
                d.Pop();
            }
            Race.Wave(d, shape, Wave);
            d.DrawGeometry(null, edge, shape);
            FormattedText t = Look.Text(text, Size, IsEnabled ? Look.White : Look.Dim, true);
            d.DrawText(t, new Point((ActualWidth - t.Width) / 2, (ActualHeight - t.Height) / 2));
        }
    }

    // The small "i". Long explanations live behind it.
    class InfoDot : Press
    {
        public InfoDot(string title, string text) : base("About " + title, delegate { })
        {
            Width = 26;
            Height = 26;
            VerticalAlignment = VerticalAlignment.Center;
            ToolTip = "Tell me more";
            Click += delegate { Ask.Tell(Window.GetWindow(this), title.ToUpperInvariant(), text); };
        }

        protected override void OnRender(DrawingContext d)
        {
            d.DrawRectangle(Look.Clear, null, new Rect(0, 0, Width, Height));
            FormattedText t = Look.Glyph("\uE946", 15, Hot ? Look.Red : Look.Dim);
            d.DrawText(t, new Point((Width - t.Width) / 2, (Height - t.Height) / 2));
        }
    }

    // A big card with one job.
    class Tile : Press
    {
        readonly string icon, title, what, label;
        string note;

        public Tile(string icon, string title, string what, string label, Action click) : base(title + ". " + what, click)
        {
            this.icon = icon;
            this.title = title;
            this.what = what;
            this.label = label;
            MinHeight = 218;
        }

        public string Note { set { note = value; InvalidateVisual(); } }
        public bool Gate;   // a six speed shift pattern in the back in place of the big icon
        // 1 to 6: the gearbox sits in that gear, in place of the icons, with a line that says why.
        public int InGear { get { return gear; } set { gear = value; AutomationProperties.SetName(this, title + ". " + Gear.Story(value) + " " + what); InvalidateVisual(); } }
        int gear;

        protected override Size MeasureOverride(Size s) { return new Size(200, 218); }

        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 60 || h < 60) return;
            Look.Card(d, w, h, 16, true, Hot, true);

            const double pad = 20, bar = 44;
            FormattedText story = InGear > 0 ? Look.Text(Gear.Story(InGear), 15, Look.Red, false) : null;
            if (story != null) { story.MaxTextWidth = w - pad * 2; story.MaxLineCount = 2; }
            double down = story == null ? 0 : story.Height + 5, from = 158 + down, free = h - from - bar - pad;
            if (free > 60 && InGear > 0)
            {
                double gh = Math.Min(140, free * 0.76), gw = gh * 0.95;
                Gear.Draw(d, new Rect((w - gw) / 2, from + (free - gh) / 2, gw, gh), Look.RedGhost, gh * 0.055, InGear, 1);
            }
            else if (free > 60 && Gate)
            {
                double gh = Math.Min(140, free * 0.8), gw = gh * 0.95;
                Shifter.Gate(d, new Rect((w - gw) / 2, from + (free - gh) / 2, gw, gh), Look.RedGhost, gh * 0.055);
            }
            else if (free > 60)
            {
                FormattedText g = Look.Glyph(icon, Math.Min(150, free * 0.85), Look.RedGhost);
                d.DrawText(g, new Point((w - g.Width) / 2, from + (free - g.Height) / 2));
            }

            if (InGear > 0)
            {
                d.DrawGeometry(Look.Black, new Pen(Hot ? Look.Red : Look.Line, 1), Race.Cut(new Rect(pad + 0.5, pad - 5.5, 56, 56), 8));
                Gear.Draw(d, new Rect(pad + 9, pad + 0.5, 39, 45), Look.White, 1.8, InGear, 1);
            }
            else Look.Chip(d, new Rect(pad, pad, 46, 46), icon, Hot);
            if (!string.IsNullOrEmpty(note))
            {
                FormattedText n = Look.Text(note, 13, Look.White, true);
                Rect r = new Rect(w - pad - n.Width - 20, pad + 9, n.Width + 20, 28);
                d.DrawRoundedRectangle(Look.RedSoft, new Pen(Look.Red, 1), r, 3, 3);
                d.DrawText(n, new Point(r.X + 10, r.Y + (r.Height - n.Height) / 2));
            }
            d.DrawText(Look.Text(title, 23, Look.White, true), new Point(pad, pad + 56));
            FormattedText t = Look.Text(what, 15, Look.Gray, false);
            t.MaxTextWidth = w - pad * 2;
            t.MaxLineCount = 2;
            if (story != null) d.DrawText(story, new Point(pad, pad + 87));
            d.DrawText(t, new Point(pad, pad + 88 + down));

            Rect b = new Rect(pad, h - pad - bar, w - pad * 2, bar);
            Geometry shape = Race.Cut(b, 10);
            d.DrawGeometry(Hot ? Look.BtnRed : Look.BtnDark, null, shape);
            if (Hot)
            {
                d.PushClip(shape);
                Race.Flag(d, new Rect(b.Right - 88, b.Y, 48, bar), bar / 6, x => 0.6 * x);
                d.Pop();
            }
            Race.Wave(d, shape, Wave);
            d.DrawGeometry(null, new Pen(Hot ? Look.Red : Look.Line, 1), shape);
            FormattedText l = Look.Text(label, 15, Look.White, true);
            d.DrawText(l, new Point(b.X + 16, b.Y + (bar - l.Height) / 2));
            FormattedText a = Look.Glyph("\uE76C", 13, Hot ? Look.White : Look.Red);
            d.DrawText(a, new Point(b.Right - 16 - a.Width, b.Y + (bar - a.Height) / 2));
        }
    }

    class Switch : ToggleButton
    {
        public Switch(string name, bool on)
        {
            IsChecked = on;
            Template = null;
            Width = 54;
            Height = 28;
            Cursor = Cursors.Hand;
            FocusVisualStyle = null;
            VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(this, name);
        }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == IsCheckedProperty)
            {
                bool on = IsChecked == true;
                ToolTip = on ? "On" : "Off";
                BeginAnimation(SlideProperty, new DoubleAnimation(on ? 1 : 0, TimeSpan.FromMilliseconds(130)));
            }
            if (e.Property == SlideProperty || e.Property == IsMouseOverProperty || e.Property == IsEnabledProperty || e.Property == IsKeyboardFocusedProperty) InvalidateVisual();
        }

        public static readonly DependencyProperty SlideProperty = DependencyProperty.Register("Slide", typeof(double), typeof(Switch), new PropertyMetadata(0.0));

        protected override void OnRender(DrawingContext d)
        {
            double at = (double)GetValue(SlideProperty);
            bool on = IsChecked == true;
            Pen edge = new Pen(IsMouseOver || IsKeyboardFocused ? Look.White : on ? Look.Red : Look.Dim, 1);
            d.PushOpacity(IsEnabled ? 1 : 0.4);
            d.DrawRoundedRectangle(on ? Look.BtnRed : Look.Black, edge, new Rect(0.5, 0.5, Width - 1, Height - 1), 4, 4);
            // The I and O marks mean you do not have to go by color alone.
            if (on) d.DrawRectangle(Look.White, null, new Rect(13, 9, 2.5, 10));
            else d.DrawEllipse(null, new Pen(Look.Dim, 1.8), new Point(39, 14), 4.5, 4.5);
            d.DrawRoundedRectangle(on ? Look.White : Look.Dim, null, new Rect(4 + at * 25, 4, 21, 20), 2, 2);
            d.Pop();
        }
    }

    // A throttle bar from 0 to 100. Click it, drag it, or use the arrow keys.
    class Throttle : Slider
    {
        const double Bar = 190;
        public event Action Moved, Done; // while it moves, and when you let go

        public Throttle(string name, int value)
        {
            Template = null;
            Minimum = 0;
            Maximum = 100;
            SmallChange = 5;
            LargeChange = 10;
            Value = value;
            Width = Bar + 62;
            Height = 30;
            Cursor = Cursors.Hand;
            FocusVisualStyle = null;
            VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(this, name);
        }

        void To(MouseEventArgs e) { Value = Math.Round(Math.Max(0, Math.Min(1, (e.GetPosition(this).X - 1) / Bar)) * 20) * 5; }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); CaptureMouse(); To(e); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (IsMouseCaptured) To(e); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!IsMouseCaptured) return;
            ReleaseMouseCapture();
            e.Handled = true;
            if (Done != null) Done();
        }
        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            bool moves = e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Up || e.Key == Key.Down || e.Key == Key.Home || e.Key == Key.End || e.Key == Key.PageUp || e.Key == Key.PageDown;
            if (moves && Done != null) Done();
        }
        protected override void OnValueChanged(double was, double now) { base.OnValueChanged(was, now); InvalidateVisual(); if (Moved != null) Moved(); }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == IsMouseOverProperty || e.Property == IsEnabledProperty || e.Property == IsKeyboardFocusedProperty) InvalidateVisual();
        }

        protected override void OnRender(DrawingContext d)
        {
            double at = Value / 100;
            Rect r = new Rect(1, 5, Bar, 20);
            Geometry shape = Race.Cut(r, 7);
            d.PushOpacity(IsEnabled ? 1 : 0.4);
            d.DrawRectangle(Look.Clear, null, new Rect(0, 0, Width, Height));
            d.DrawGeometry(Look.Black, null, shape);
            d.PushClip(shape);
            d.DrawRectangle(Look.BtnRed, null, new Rect(r.X, r.Y, r.Width * at, r.Height));
            for (int i = 1; i < 10; i++) d.DrawRectangle(i / 10.0 < at ? Look.Black : Look.Line, null, new Rect(r.X + r.Width * i / 10 - 0.5, r.Bottom - (i == 5 ? 12 : 6), 1.5, 12));
            d.Pop();
            d.DrawGeometry(null, new Pen(IsMouseOver || IsKeyboardFocused ? Look.White : Look.Dim, 1), shape);
            d.DrawRectangle(Look.White, null, new Rect(Math.Max(0, Math.Min(Bar - 2, r.X + r.Width * at - 2)), 2, 4, 26));
            FormattedText t = Look.Text(Value.ToString("0") + "%", 14, Look.White, true);
            d.DrawText(t, new Point(Width - t.Width - 2, (Height - t.Height) / 2));
            d.Pop();
        }
    }

    class Tick : CheckBox
    {
        public Tick(string name, bool on)
        {
            IsChecked = on;
            Template = null;
            Width = 26;
            Height = 26;
            Cursor = Cursors.Hand;
            FocusVisualStyle = null;
            VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(this, name);
        }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == IsCheckedProperty || e.Property == IsMouseOverProperty || e.Property == IsEnabledProperty || e.Property == IsKeyboardFocusedProperty) InvalidateVisual();
        }

        protected override void OnRender(DrawingContext d)
        {
            bool on = IsChecked == true;
            d.DrawRoundedRectangle(on ? Look.BtnRed : Look.Black, new Pen(IsMouseOver || IsKeyboardFocused ? Look.White : on ? Look.Red : Look.Dim, 1.5), new Rect(1, 1, 24, 24), 3, 3);
            if (!on) return;
            Pen p = new Pen(Look.White, 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            d.DrawLine(p, new Point(7.5, 13.5), new Point(11.5, 17.5));
            d.DrawLine(p, new Point(11.5, 17.5), new Point(18.5, 9));
        }
    }

    // A round meter with a red light behind it.
    class Gauge : FrameworkElement
    {
        static readonly Brush Back = Look.Spot(0.5, 0.5, 0.5, 0.5, 0x4A);
        public static readonly DependencyProperty ShownProperty = DependencyProperty.Register("Shown", typeof(double), typeof(Gauge), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        readonly string small;
        string big = "";

        public Gauge(string label, double size)
        {
            small = label;
            Width = size;
            Height = size;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        }

        public void Set(double percent, string text)
        {
            big = text;
            AutomationProperties.SetName(this, small + " " + text);
            BeginAnimation(ShownProperty, new DoubleAnimation(Math.Max(0, Math.Min(100, percent)), TimeSpan.FromMilliseconds(500)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            InvalidateVisual();
        }

        static Geometry Arc(double c, double r, double sweep)
        {
            const double from = 135;
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext k = g.Open())
            {
                double a = from * Math.PI / 180, b = (from + sweep) * Math.PI / 180;
                k.BeginFigure(new Point(c + Math.Cos(a) * r, c + Math.Sin(a) * r), false, false);
                k.ArcTo(new Point(c + Math.Cos(b) * r, c + Math.Sin(b) * r), new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            return g;
        }

        static Pen P(Brush b, double w) { return new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; }

        protected override void OnRender(DrawingContext d)
        {
            double c = Width / 2, thick = Width * 0.062, r = c - thick - 2, v = (double)GetValue(ShownProperty);
            d.DrawEllipse(Back, null, new Point(c, c), c, c);
            d.DrawGeometry(null, P(Look.Panel2, thick), Arc(c, r, 270));
            if (v > 0.5)
            {
                Geometry a = Arc(c, r, 270 * v / 100);
                d.DrawGeometry(null, P(Look.RedSoft, thick * 2), a);
                d.DrawGeometry(null, P(Look.Red, thick), a);
            }
            FormattedText t = Look.Text(big == "" ? "--" : big, Width * 0.25, Look.White, true);
            d.DrawText(t, new Point(c - t.Width / 2, c - t.Height / 2 - 2));
            FormattedText l = Look.Text(small, Math.Max(12, Width * 0.09), Look.Gray, true);
            d.DrawText(l, new Point(c - l.Width / 2, Height - l.Height - 1));
        }
    }

    class Meter : FrameworkElement
    {
        double value;
        public Meter(double percent) { value = percent; Height = 6; }
        public double Value { set { this.value = value; InvalidateVisual(); } }
        protected override void OnRender(DrawingContext d)
        {
            d.DrawRoundedRectangle(Look.Panel2, null, new Rect(0, 0, ActualWidth, 6), 3, 3);
            double w = ActualWidth * Math.Max(0, Math.Min(100, value)) / 100;
            if (w >= 1) d.DrawRoundedRectangle(Look.Red, null, new Rect(0, 0, Math.Max(w, 6), 6), 3, 3);
        }
    }

    // Two live lines over the last 90 seconds.
    class Graph : FrameworkElement
    {
        const int Keep = 60;
        static readonly Brush Under = Look.Down(Color.FromArgb(0x70, 0xFF, 0x0A, 0x1E), Color.FromArgb(0, 0xFF, 0x0A, 0x1E));
        readonly List<double> a = new List<double>(), b = new List<double>();
        readonly string nameA, nameB;

        public Graph(string red, string white) { nameA = red; nameB = white; Height = 210; }

        public void Add(double x, double y)
        {
            a.Add(x);
            b.Add(y);
            if (a.Count > Keep) { a.RemoveAt(0); b.RemoveAt(0); }
            InvalidateVisual();
        }

        static Geometry Path(List<double> v, Rect r, bool closed)
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext k = g.Open())
            {
                double step = r.Width / (Keep - 1), x = r.Right - step * (v.Count - 1);
                if (closed) k.BeginFigure(new Point(x, r.Bottom), true, true);
                for (int i = 0; i < v.Count; i++)
                {
                    Point p = new Point(x + i * step, r.Bottom - r.Height * Math.Max(0, Math.Min(100, v[i])) / 100);
                    if (i == 0 && !closed) k.BeginFigure(p, false, false); else k.LineTo(p, true, true);
                }
                if (closed) k.LineTo(new Point(r.Right, r.Bottom), true, true);
            }
            g.Freeze();
            return g;
        }

        protected override void OnRender(DrawingContext d)
        {
            if (ActualWidth < 120) return;
            Rect r = new Rect(44, 32, ActualWidth - 48, ActualHeight - 42);
            for (int i = 0; i <= 4; i++)
            {
                double y = Math.Round(r.Bottom - r.Height * i / 4) + 0.5;
                d.DrawLine(new Pen(Look.Panel2, 1), new Point(r.X, y), new Point(r.Right, y));
                FormattedText t = Look.Text(i * 25 + "%", 12, Look.Dim, false);
                d.DrawText(t, new Point(r.X - t.Width - 8, y - t.Height / 2));
            }
            double at = r.X;
            foreach (string[] n in new[] { new[] { nameA, "r" }, new[] { nameB, "w" } })
            {
                Brush c = n[1] == "r" ? Look.Red : Look.White;
                d.DrawRoundedRectangle(c, null, new Rect(at, 8, 14, 5), 2, 2);
                FormattedText t = Look.Text(n[0], 13, Look.Gray, true);
                d.DrawText(t, new Point(at + 20, 10.5 - t.Height / 2));
                at += t.Width + 44;
            }
            if (a.Count < 2) return;
            d.DrawGeometry(Under, null, Path(a, r, true));
            d.DrawGeometry(null, new Pen(Look.White, 1.6), Path(b, r, false));
            d.DrawGeometry(null, new Pen(Look.Red, 2.2), Path(a, r, false));
        }
    }

    // A section that stays shut until you open it. It remembers.
    class Fold : StackPanel
    {
        static readonly HashSet<string> open = new HashSet<string>();

        public Fold(string icon, string title, string note, UIElement inside)
        {
            Margin = new Thickness(0, 0, 0, 8);
            Border hold = new Border { Child = inside, Margin = new Thickness(0, 8, 0, 6), Visibility = open.Contains(title) ? Visibility.Visible : Visibility.Collapsed };
            Header h = null;
            h = new Header(icon, title, note, delegate
            {
                bool now = !open.Contains(title);
                if (now) open.Add(title); else open.Remove(title);
                hold.Visibility = now ? Visibility.Visible : Visibility.Collapsed;
                h.InvalidateVisual();
            });
            Children.Add(h);
            Children.Add(hold);
        }

        public static void Start(string title) { open.Add(title); }

        public class Header : Press
        {
            readonly string icon, title, note;
            public Header(string icon, string title, string note, Action click) : base(title, click)
            {
                this.icon = icon;
                this.title = title;
                this.note = note;
                Height = 58;
            }
            protected override Size MeasureOverride(Size s) { return new Size(200, 58); }
            protected override void OnRender(DrawingContext d)
            {
                double w = ActualWidth;
                Look.Card(d, w, 58, 14, false, false);
                if (Hot) d.DrawRoundedRectangle(null, new Pen(Look.Red, 1), new Rect(0.5, 0.5, Math.Max(1, w - 1), 57), 5, 5);
                Race.Wave(d, new RectangleGeometry(new Rect(1, 1, Math.Max(1, w - 2), 56), 5, 5), Wave);
                Look.Chip(d, new Rect(14, 12, 34, 34), icon, false);
                FormattedText t = Look.Text(title, 17, Look.White, true);
                d.DrawText(t, new Point(62, (58 - t.Height) / 2));
                FormattedText a = Look.Glyph(open.Contains(title) ? "\uE70E" : "\uE70D", 14, Hot ? Look.White : Look.Red);
                d.DrawText(a, new Point(w - 20 - a.Width, (58 - a.Height) / 2));
                if (string.IsNullOrEmpty(note)) return;
                FormattedText n = Look.Text(note, 15, Look.Gray, false);
                d.DrawText(n, new Point(w - 50 - a.Width - n.Width, (58 - n.Height) / 2));
            }
        }
    }

    // Short helpers that build the pages.
    static class U
    {
        public static TextBlock T(string s, double size, Brush b, bool bold)
        {
            TextBlock t = new TextBlock { Text = s, FontFamily = bold ? Look.Heads : Look.Font, FontSize = Look.Fit(size, bold), Foreground = b, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            // The font only comes in one weight. A copy right behind it makes big titles properly thick.
            SolidColorBrush c = b as SolidColorBrush;
            if (bold && size >= 20 && c != null) t.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 0, ShadowDepth = size >= 28 ? 1 : 0.7, Direction = 0, Opacity = 1, Color = c.Color };
            return t;
        }

        public static StackPanel V(params UIElement[] kids) { StackPanel p = new StackPanel(); foreach (UIElement k in kids) if (k != null) p.Children.Add(k); return p; }
        public static WrapPanel H(params UIElement[] kids) { WrapPanel p = new WrapPanel(); foreach (UIElement k in kids) if (k != null) p.Children.Add(k); return p; }

        public static T M<T>(T e, double l, double t, double r, double b) where T : FrameworkElement { e.Margin = new Thickness(l, t, r, b); return e; }

        public static Box Panel(UIElement child) { return new Box { Child = child, Margin = new Thickness(0, 0, 0, 10) }; }

        // One quiet line of help. No box around it.
        public static UIElement Note(string s) { return M(T(s, 15, Look.Gray, false), 2, 0, 0, 14); }

        public static UIElement Head(string s) { return M(T(s, 15, Look.Dim, true), 2, 12, 0, 8); }

        public static UIElement Badge(string s, Brush b)
        {
            return new Border { BorderBrush = b, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Padding = new Thickness(8, 1, 8, 2), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = T(s, 11.5, b, true) };
        }

        // One line in a list: left control, name, plain words, right controls. "more" hides behind the small i, unless it is a warning.
        public static Box Row(FrameworkElement left, string title, UIElement badge, string what, string more, Brush moreColor, params UIElement[] right)
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (left != null) { left.Margin = new Thickness(0, 0, 14, 0); g.Children.Add(left); }
            DockPanel top = new DockPanel { LastChildFill = false };
            top.Children.Add(T(title, 16, Look.White, true));
            if (badge != null) top.Children.Add(badge);
            bool warn = moreColor == Look.Amber;
            StackPanel mid = V(top);
            if (!string.IsNullOrEmpty(what)) mid.Children.Add(M(T(what, 14, Look.Gray, false), 0, 2, 10, 0));
            if (warn && !string.IsNullOrEmpty(more)) mid.Children.Add(M(T(more, 13, moreColor, false), 0, 2, 10, 0));
            mid.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(mid, 1);
            g.Children.Add(mid);
            StackPanel r = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (!warn && !string.IsNullOrEmpty(more)) r.Children.Add(M(new InfoDot(title, string.IsNullOrEmpty(what) ? more : what + "\n\n" + more), 0, 0, 10, 0));
            foreach (UIElement e in right) if (e != null) r.Children.Add(e);
            Grid.SetColumn(r, 2);
            g.Children.Add(r);
            return new Box { Child = g, Corner = 12, Pad = new Thickness(16, 11, 14, 11), Margin = new Thickness(0, 0, 0, 6) };
        }

        // Same-size cards side by side.
        public static Grid Even(double gap, params FrameworkElement[] kids)
        {
            Grid g = new Grid();
            for (int i = 0; i < kids.Length; i++)
            {
                if (i > 0) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gap) });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                Grid.SetColumn(kids[i], i * 2);
                g.Children.Add(kids[i]);
            }
            return g;
        }

        // Cards in rows. The outer edges line up with everything else.
        public static UniformGrid Cards(int across, IEnumerable<FrameworkElement> kids)
        {
            UniformGrid g = new UniformGrid { Columns = across, Margin = new Thickness(-5, 0, -5, 0), VerticalAlignment = VerticalAlignment.Top };
            foreach (FrameworkElement k in kids) { k.Margin = new Thickness(5, 0, 5, 10); g.Children.Add(k); }
            return g;
        }
    }

    // Pop-up box in the same style.
    class Ask : Window
    {
        bool yes;

        Ask(Window owner, string title, string text, string ok, string no)
        {
            Owner = owner;
            Title = title;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            SizeToContent = SizeToContent.Height;
            Width = 600;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            Resources.MergedDictionaries.Add(Look.Styles());
            ScrollViewer s = new ScrollViewer { MaxHeight = 420, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = U.T(text, 16, Look.Gray, false), Margin = new Thickness(0, 12, 0, 20), Focusable = false };
            Btn a = new Btn(ok, true, delegate { yes = true; Close(); }) { Size = 15 };
            Btn b = no == null ? null : new Btn(no, false, delegate { Close(); }) { Size = 15 };
            // Solid black under the card, because this window has no carbon behind it.
            Content = new Border { Background = Look.Black, CornerRadius = new CornerRadius(6), Child = new Box { Lit = true, Corner = 16, Pad = new Thickness(26, 22, 26, 22), Child = U.V(U.T(title, 22, Look.White, true), s, U.H(a, b)) } };
            PreviewKeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Escape) Close(); };
            MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            Loaded += delegate { (b ?? a).Focus(); };
        }

        public static bool Yes(Window owner, string title, string text, string ok)
        {
            Ask a = new Ask(owner, title, text, ok, "CANCEL");
            a.ShowDialog();
            return a.yes;
        }

        public static void Tell(Window owner, string title, string text) { new Ask(owner, title, text, "OK", null).ShowDialog(); }
    }
}
