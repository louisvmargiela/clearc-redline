using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

[assembly: AssemblyTitle("ClearC Redline")]
[assembly: AssemblyProduct("ClearC Redline")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace Redline
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
#if TEST
            int code;
            if (Tests.Handle(args, out code)) return code;
#endif
            bool first;
            using (new Mutex(true, "ClearCRedline.One", out first))
            {
                if (!first) { Ask.Tell(null, "ALREADY OPEN", "ClearC Redline is already open. Look on your taskbar."); return 0; }
                Application app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
                {
                    Log.Write("ERROR " + e.Exception);
                    e.Handled = true;
                    Ask.Tell(app.MainWindow, "THAT DID NOT WORK", e.Exception.Message);
                };
                Log.Write("Opened");
                app.Run(new Shell());
            }
            return 0;
        }
    }

    class Page
    {
        public string Id, Title, What, Icon;
        public Func<UIElement> Build;
        public bool Fresh; // build again every time it is opened
        public bool Full;  // draws its own top and fills the window
    }

    partial class Shell : Window
    {
        readonly ContentControl body = new ContentControl();
        readonly Grid nav = new Grid();
        readonly TextBlock status = U.T("Ready.", 14, Look.Gray, false);
        readonly ProgressBar busyBar = new ProgressBar { IsIndeterminate = true, Height = 3, Foreground = Look.Red, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Visibility = Visibility.Collapsed };
        readonly Btn stop;
        readonly Dictionary<string, UIElement> built = new Dictionary<string, UIElement>();
        readonly Dictionary<string, NavItem> navs = new Dictionary<string, NavItem>();
        readonly List<Page> pages = new List<Page>();
        readonly DispatcherTimer live = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        readonly DispatcherTimer auto = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        readonly LiveReader reader = new LiveReader();
        CancellationTokenSource cancel;
        readonly FinishLine finish = new FinishLine();
        readonly Racer racer = new Racer();
        DateTime began;
        bool busy, autoStarted, autoHeld, reading, hush;
        int quiet;
        public string PageId;

        public Shell()
        {
            Title = "ClearC Redline";
            Width = 1260;
            Height = 820;
            MinWidth = 1040;
            MinHeight = 680;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Look.Black;
            FontFamily = Look.Font;
            UseLayoutRounding = true;
            Resources.MergedDictionaries.Add(Look.Styles());
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 54, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            Icon = Logo("redline.png");
            stop = new Btn("STOP", false, delegate { if (cancel != null) cancel.Cancel(); }) { Visibility = Visibility.Collapsed, Size = 12 };

            pages.Add(new Page { Id = "home", Icon = "\uE80F", Title = "HOME", What = "Scan your PC.", Build = Home, Full = true });
            pages.Add(new Page { Id = "clean", Icon = "\uE74D", Title = "CLEAN", What = "Free up space. Nothing goes until you say yes.", Build = CleanTabs });
            pages.Add(new Page { Id = "tweaks", Icon = "\uE9E9", Title = "TWEAKS", What = "Make Windows better for games. You can undo it all.", Build = TweaksPage, Fresh = true });
            pages.Add(new Page { Id = "game", Icon = "\uE7FC", Title = "GAME MODE", What = "One button before you play. It all goes back after.", Build = GamePage, Fresh = true });
            pages.Add(new Page { Id = "tune", Icon = "\uEC4A", Title = "KTUNING", What = "Tunes your PC's graphics card and processor, not a car. It tests every step.", Build = TunePage, Fresh = true });
            pages.Add(new Page { Id = "net", Icon = "\uE968", Title = "INTERNET", What = "Find out where lag comes from.", Build = NetPage });
            pages.Add(new Page { Id = "apps", Icon = "\uE71D", Title = "APPS", What = "Pick what runs on your PC.", Build = AppsPage, Fresh = true });
            pages.Add(new Page { Id = "hardware", Icon = "\uE950", Title = "MY PC", What = "Your parts, your safety and repair tools.", Build = HardwarePage });
            pages.Add(new Page { Id = "undo", Icon = "\uE7A7", Title = "UNDO", What = "Every change this app made. Put any of them back.", Build = UndoPage, Fresh = true });
            pages.Add(new Page { Id = "options", Icon = "\uE713", Title = "OPTIONS", What = "Folders to never touch, links and the log.", Build = OptionsPage, Fresh = true });

            Content = Frame();
            Go("home");

            live.Tick += async delegate { await LiveTick(); };
            live.Start();
            StateChanged += delegate { if (WindowState == WindowState.Minimized) live.Stop(); else live.Start(); };
            auto.Tick += delegate { AutoTick(); };
            if (Settings.Current.AutoGameMode) auto.Start();
            Closing += OnClose;
            Loaded += delegate { TuneCheck(); if (GameMode.Now.Active) Leftover(); };
        }

        public static BitmapSource Logo(string name = "logo.png")
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                BitmapImage b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.DecodePixelWidth = 256;
                b.StreamSource = s;
                b.EndInit();
                b.Freeze();
                return b;
            }
        }

        // logo.png is the user's AL, zinpod.png is Hayden's can, redline.png is this app.
        static Image Mark(string file, double size, string name)
        {
            Image i = new Image { Source = Logo(file), Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            AutomationProperties.SetName(i, name);
            return i;
        }

        UIElement Frame()
        {
            Grid g = new Grid { Background = Look.Carbon() };
            RenderOptions.SetBitmapScalingMode(g, BitmapScalingMode.NearestNeighbor);
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(60) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition());
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Carbon stays, but quiet, so words are easy to read on top of it.
            Border quietCarbon = new Border { Background = new SolidColorBrush(Color.FromArgb(0x70, 6, 6, 8)), IsHitTestVisible = false };
            Grid.SetRowSpan(quietCarbon, 4);
            g.Children.Add(quietCarbon);

            // Top line: this app on the left, who made it and the window buttons on the right.
            Image logo = Mark("redline.png", 52, "ClearC Redline logo");
            logo.Margin = new Thickness(0, 0, 10, 0);
            TextBlock name1 = U.T("CLEARC", 26, Look.White, true), name2 = U.T("REDLINE", 26, Look.Red, true);
            name1.VerticalAlignment = name2.VerticalAlignment = VerticalAlignment.Center;
            name2.Margin = new Thickness(9, 0, 0, 0);
            StackPanel brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(22, 0, 0, 0) };
            brand.Children.Add(logo);
            brand.Children.Add(name1);
            brand.Children.Add(name2);
            StackPanel win = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Height = 40 };
            win.Children.Add(WinBtn("\uE921", "Minimize", delegate { WindowState = WindowState.Minimized; }));
            win.Children.Add(WinBtn("\uE922", "Maximize", delegate { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; }));
            win.Children.Add(WinBtn("\uE8BB", "Close", Close));
            Image al = Mark("logo.png", 46, "Louis's logo"), puck = Mark("zinpod.png", 54, "zinpod, Hayden's logo");
            puck.Margin = new Thickness(10, 0, 26, 0);
            TextBlock by = U.T("MADE BY", 12, Look.Dim, true);
            by.VerticalAlignment = VerticalAlignment.Center;
            by.Margin = new Thickness(0, 0, 12, 0);
            StackPanel right = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (UIElement e in new UIElement[] { by, al, puck, win }) right.Children.Add(e);
            DockPanel top = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(right, Dock.Right);
            top.Children.Add(right);
            top.Children.Add(brand);
            top.Children.Add(new Decal { Margin = new Thickness(18, 0, 18, 0) });
            top.Background = Look.Black;
            g.Children.Add(top);

            // The menu goes all the way across, like the top of a BIOS. Long names get more room.
            foreach (Page p in pages)
            {
                Page q = p;
                NavItem n = new NavItem(p.Icon, p.Title, p.What, delegate { Go(q.Id); });
                navs[p.Id] = n;
                nav.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(n.Need, GridUnitType.Star) });
                Grid.SetColumn(n, nav.Children.Count);
                nav.Children.Add(n);
            }
            Border bar = new Border { Background = new SolidColorBrush(Color.FromArgb(0xD8, 6, 6, 7)), BorderBrush = Look.Line, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(16, 0, 16, 0), Child = U.V(new Border { Height = 2, Background = Look.Red, Margin = new Thickness(-16, 0, -16, 0) }, nav) };
            Grid.SetRow(bar, 1);
            g.Children.Add(bar);
            Grid.SetRow(body, 2);
            g.Children.Add(body);
            Grid.SetRow(racer, 2);
            g.Children.Add(racer);

            DockPanel foot = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(busyBar, Dock.Top);
            foot.Children.Add(busyBar);
            if (!Util.IsAdmin())
            {
                TextBlock admin = U.M(U.T("NOT ADMIN: some switches will not work", 13, Look.Amber, false), 10, 0, 16, 0);
                DockPanel.SetDock(admin, Dock.Right);
                foot.Children.Add(admin);
            }
            DockPanel.SetDock(stop, Dock.Right);
            foot.Children.Add(stop);
            status.Margin = new Thickness(28, 7, 10, 9);
            AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
            foot.Children.Add(status);
            Border f = new Border { Background = new SolidColorBrush(Color.FromArgb(0x90, 6, 6, 7)), Child = new Grid { Children = { foot, finish } } };
            Grid.SetRow(f, 3);
            g.Children.Add(f);

            // A maximized borderless window hangs over the screen edge a little. This pulls it back in.
            Border outer = new Border { Child = g };
            StateChanged += delegate { outer.Padding = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0); };
            return outer;
        }

        UIElement WinBtn(string icon, string name, Action a)
        {
            TopBtn b = new TopBtn(icon, name, a);
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            return b;
        }

        // ---------- moving around ----------

        public void Go(string id)
        {
            if (id == "registry") { cleanTab = 3; id = "clean"; built.Remove(id); }
            Page p = pages.First(x => x.Id == id);
            bool moved = PageId != id, opened = PageId != null;
            if (!busy && PageId != null && PageId != id) Say("Ready.");
            PageId = id;
            foreach (KeyValuePair<string, NavItem> n in navs) n.Value.Pick(n.Key == id);
            if (p.Fresh || !built.ContainsKey(id))
            {
                if (p.Full) built[id] = new Border { Child = p.Build(), Padding = new Thickness(28, 16, 28, 8) };
                else
                {
                    StackPanel head = U.V(U.T(p.Title, 30, Look.White, true), U.M(U.T(p.What, 16, Look.Gray, false), 0, 0, 0, 16));
                    DockPanel d = new DockPanel { Margin = new Thickness(28, 16, 12, 0) };
                    DockPanel.SetDock(head, Dock.Top);
                    d.Children.Add(head);
                    d.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Border { Child = p.Build(), Padding = new Thickness(0, 0, 16, 20) }, Focusable = false });
                    built[id] = d;
                }
            }
            body.Content = built[id];
            // No race while a job is running, so it can never get in the way of a test.
            if (moved && opened && !busy && racer.Run(id)) return;
            if (moved && Settings.Current.Moves) body.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(160)));
        }

        void Again() { Go(PageId); }

        public void Say(string s) { status.Text = s; }

        // Runs slow work off the screen thread, one job at a time.
        public async Task Work(string what, Func<CancellationToken, Task> job)
        {
            if (busy) { Say("Still working on the last thing. Wait for it, or press STOP."); return; }
            busy = true;
            cancel = new CancellationTokenSource();
            busyBar.Visibility = stop.Visibility = Visibility.Visible;
            Say(what);
            began = DateTime.Now;
            string error = null;
            try { await job(cancel.Token); }
            catch (OperationCanceledException) { Say("Stopped."); }
            catch (Exception e) { error = e.Message; Log.Write("ERROR " + what + " | " + e); }
            busy = false;
            cancel.Dispose();
            cancel = null;
            busyBar.Visibility = stop.Visibility = Visibility.Collapsed;
            if (error != null) { Say("That did not work."); Ask.Tell(this, "THAT DID NOT WORK", error); }
        }

        static Func<bool> gameOpen = () => GameMode.RunningGames().Count > 0;

        // Call this when a real job worked. "least" skips jobs that were over in a blink.
        void Finish(double least = 0, bool limiter = false)
        {
            if (hush || (DateTime.Now - began).TotalSeconds < least) return;
            finish.Run();
            if (Settings.Current.FinishSound && !gameOpen()) Rev.Play(limiter ? "limiter.wav" : "redline.wav");
        }

        void SayFrom(string s) { Dispatcher.BeginInvoke(new Action(delegate { if (busy) Say(s); })); }

        UIElement Tabs(string[] names, Func<UIElement>[] make, int start, bool keep = false)
        {
            ContentControl c = new ContentControl();
            WrapPanel w = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            List<TabItem2> all = new List<TabItem2>();
            UIElement[] made = new UIElement[names.Length];
            // "keep" holds on to a tab, so a finished scan is still there when you come back.
            Func<int, UIElement> get = i => keep && made[i] != null ? made[i] : made[i] = make[i]();
            for (int i = 0; i < names.Length; i++)
            {
                int k = i;
                TabItem2 t = new TabItem2(names[i], delegate
                {
                    for (int j = 0; j < all.Count; j++) all[j].Pick(j == k);
                    c.Content = get(k);
                });
                all.Add(t);
                w.Children.Add(t);
            }
            all[start].Pick(true);
            c.Content = get(start);
            return U.V(w, c);
        }

        // ---------- live numbers ----------

        Action<LiveNow> homeLive, partsLive;

        async Task LiveTick()
        {
            Action<LiveNow> show = PageId == "home" ? homeLive : PageId == "hardware" ? partsLive : null;
            if (reading || show == null) return;
            reading = true;
            try { show(await Task.Run(delegate { return reader.Read(); })); }
            finally { reading = false; }
        }

        static string Pct(double v) { return v < 0 ? "--" : v.ToString("0") + "%"; }

        // ---------- game mode ----------

        void AutoTick()
        {
            if (busy) return;
            int next = GameMode.Next(GameMode.RunningGames().Count > 0, GameMode.Now.Active, ref autoStarted, ref autoHeld, ref quiet);
            if (next != 0) { Task t = Quietly(next > 0 ? (Func<Task>)GameOn : GameOff); }
        }

        // For jobs nobody clicked, and for the second scan right after a clean.
        async Task Quietly(Func<Task> job)
        {
            hush = true;
            try { await job(); }
            finally { hush = false; }
        }

        async Task GameOn()
        {
            await Work("Turning Game Mode on...", async delegate
            {
                List<string> did = await Task.Run(delegate { return GameMode.Start(Settings.Current.CloseApps); });
                Say("Game Mode is ON. " + string.Join(" ", did));
                Finish();
            });
            if (PageId == "game") Again();
            RefreshGameBtn();
        }

        async Task GameOff()
        {
            await Work("Putting everything back...", async delegate
            {
                List<string> did = await Task.Run(delegate { return GameMode.Stop(true); });
                Say("Game Mode is OFF. " + string.Join(" ", did));
                Finish();
            });
            if (PageId == "game") Again();
            RefreshGameBtn();
        }

        async void Leftover()
        {
            if (Ask.Yes(this, "GAME MODE IS STILL ON", "The app closed last time before Game Mode was turned off. Put everything back now?", "PUT IT BACK")) await GameOff();
        }

        bool leaving;
        async void OnClose(object s, System.ComponentModel.CancelEventArgs e)
        {
            if (leaving) { return; }
            if (busy)
            {
                e.Cancel = true;
                Ask.Tell(this, "STILL WORKING", "Let it finish, or press STOP first.");
                return;
            }
            if (!GameMode.Now.Active) return;
            e.Cancel = true;
            await Dispatcher.Yield();
            if (!Ask.Yes(this, "GAME MODE IS ON", "Closing the app will put your power plan and search back to normal first.", "TURN OFF AND CLOSE")) return;
            await Quietly(GameOff);
            if (GameMode.Now.Active) return;
            leaving = true;
            Close();
        }
    }

    // Minimize, maximize and close. Real buttons, so the keyboard and screen readers can use them.
    class TopBtn : Press
    {
        readonly string icon;
        public TopBtn(string icon, string name, Action a) : base(name, a) { this.icon = icon; Width = 48; Height = 40; Cursor = Cursors.Arrow; ToolTip = name; }
        protected override void OnRender(DrawingContext d)
        {
            d.DrawRectangle(Hot ? Look.Red : Look.Clear, null, new Rect(0, 0, Width, Height));
            FormattedText t = Look.Glyph(icon, 12, Look.White);
            d.DrawText(t, new Point((Width - t.Width) / 2, (Height - t.Height) / 2));
        }
    }

    class NavItem : Press
    {
        readonly string icon, text;
        bool on;
        public NavItem(string icon, string text, string tip, Action go) : base(text, go)
        {
            this.icon = icon;
            this.text = text;
            Height = 58;
            ToolTip = tip;
        }
        public void Pick(bool v) { on = v; InvalidateVisual(); }

        // A small TUNE tag, for a page the last scan found something on.
        public bool Tune
        {
            get { return tune; }
            set { tune = value; AutomationProperties.SetName(this, value ? text + ", needs a tune" : text); InvalidateVisual(); }
        }
        bool tune;

        public double Need { get { return Look.Text(text, 15, Look.White, true).Width + 44; } }

        protected override Size MeasureOverride(Size s) { return new Size(60, 58); }
        protected override void OnRender(DrawingContext d)
        {
            d.DrawRectangle(Look.Clear, null, new Rect(0, 0, ActualWidth, ActualHeight));
            Rect r = new Rect(2.5, 4.5, Math.Max(1, ActualWidth - 5), 49);
            Geometry shape = Race.Cut(r, 11);
            if (on || Hot) d.DrawGeometry(on ? Look.BtnRed : Look.BtnDark, null, shape);
            if (on)
            {
                // The page you are on sits on the finish line.
                d.PushClip(shape);
                d.DrawRectangle(Look.Black, null, new Rect(r.X, r.Bottom - 6, r.Width, 6));
                Race.Flag(d, new Rect(r.X, r.Bottom - 6, r.Width, 6), 3, x => 0.95);
                d.Pop();
            }
            Race.Wave(d, shape, Wave);
            if (Hot && !on) d.DrawGeometry(null, new Pen(Look.Red, 1), shape);

            double c = ActualWidth / 2;
            FormattedText i = Look.Glyph(icon, 16, on ? Look.White : Look.Red);
            FormattedText t = Look.Text(text, 15, on || Hot ? Look.White : Look.Gray, true);
            bool tag = tune && !on;
            FormattedText u = Look.Text("TUNE", 11, Look.White, true);
            double wide = i.Width + (tag ? u.Width + 18 : 0), x0 = c - wide / 2;
            d.DrawText(i, new Point(x0, 19 - i.Height / 2));
            d.DrawText(t, new Point(c - t.Width / 2, 36.5 - t.Height / 2));
            if (!tag) return;
            Rect box = new Rect(x0 + i.Width + 6, 10, u.Width + 12, 18);
            d.DrawGeometry(Look.BtnRed, null, Race.Cut(box, 5));
            d.DrawText(u, new Point(box.X + 6, box.Y + (18 - u.Height) / 2));
        }
    }

    class TabItem2 : Press
    {
        readonly string text;
        bool on;
        public TabItem2(string text, Action go) : base(text, go)
        {
            this.text = text;
            Margin = new Thickness(0, 0, 4, 0);
        }
        public void Pick(bool v) { on = v; InvalidateVisual(); }
        protected override Size MeasureOverride(Size s) { return new Size(Math.Ceiling(Look.Text(text, 15, Look.White, true).Width) + 32, 42); }
        protected override void OnRender(DrawingContext d)
        {
            Rect r = new Rect(0.5, 0.5, ActualWidth - 1, ActualHeight - 1);
            Geometry shape = Race.Cut(r, 11);
            d.DrawGeometry(on ? Look.BtnDark : Hot ? Look.RedGhost : Look.Clear, null, shape);
            if (on)
            {
                // The tab you are on sits on the finish line.
                d.PushClip(shape);
                d.DrawRectangle(Look.Black, null, new Rect(0, ActualHeight - 8, ActualWidth, 8));
                Race.Flag(d, new Rect(0, ActualHeight - 8, ActualWidth, 8), 4, x => 0.95);
                d.DrawRectangle(Look.Red, null, new Rect(0, ActualHeight - 10, ActualWidth, 2));
                d.Pop();
            }
            Race.Wave(d, shape, Wave);
            if (on) d.DrawGeometry(null, new Pen(Look.RedDim, 1), shape);
            FormattedText t = Look.Text(text, 15, on || Hot ? Look.White : Look.Dim, true);
            d.DrawText(t, new Point((ActualWidth - t.Width) / 2, (ActualHeight - 8 - t.Height) / 2));
        }
    }
}