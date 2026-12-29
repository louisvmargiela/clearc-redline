using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Redline
{
    // Home, Clean, Big files and Tweaks. The rule here: show one thing first, and the rest only when asked.
    partial class Shell
    {
        // The lit card at the top of a page: icon, big words, one line, then buttons.
        static Box Hero(string icon, TextBlock big, TextBlock small, params UIElement[] buttons) { return Hero(new IconChip(icon, 60), big, small, buttons); }

        static Box Hero(FrameworkElement chip, TextBlock big, TextBlock small, params UIElement[] buttons)
        {
            DockPanel p = new DockPanel { LastChildFill = true };
            StackPanel b = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (UIElement e in buttons) b.Children.Add(e);
            DockPanel.SetDock(b, Dock.Right);
            p.Children.Add(chip);
            p.Children.Add(b);
            StackPanel w = U.V(big, U.M(small, 0, 3, 0, 0));
            w.VerticalAlignment = VerticalAlignment.Center;
            w.Margin = new Thickness(20, 0, 16, 0);
            p.Children.Add(w);
            return new Box { Lit = true, Corner = 16, Pad = new Thickness(22, 20, 16, 20), Margin = new Thickness(0, 0, 0, 14), Child = p };
        }

        static TextBlock Big(string s) { return U.T(s, 24, Look.White, true); }
        static TextBlock Small(string s) { return U.T(s, 15, Look.Gray, false); }

        // ---------- HOME ----------

        Tach gScore;
        TextBlock homeBig, homeSmall;
        StackPanel found;
        Btn scanBtn, fixBtn, seeBtn;
        Tile tClean, tTweaks, tGame;
        Action<bool> homeDetails;
        readonly Dictionary<CleanTarget, Tick> homeTicks = new Dictionary<CleanTarget, Tick>();

        void RefreshGameBtn() { if (tGame != null) tGame.Note = GameMode.Now.Active ? "ON" : null; }

        // One small live number for the strip at the bottom.
        static FrameworkElement Mini(string name, out TextBlock value, out Meter bar)
        {
            value = U.T("--", 14, Look.White, true);
            value.HorizontalAlignment = HorizontalAlignment.Right;
            bar = new Meter(0) { Margin = new Thickness(0, 6, 0, 0) };
            Grid g = new Grid();
            g.Children.Add(U.T(name, 13, Look.Dim, true));
            g.Children.Add(value);
            return U.V(g, bar);
        }

        UIElement Home()
        {
            gScore = new Tach(176) { Logo = Logo() };
            homeBig = U.T("READY WHEN YOU ARE", 32, Look.White, true);
            homeSmall = U.T("One scan checks your whole PC. It only looks.", 16, Look.Gray, false);
            scanBtn = new Btn("SCAN MY PC", true, async delegate { await HomeScan(); }) { Size = 18 };
            fixBtn = new Btn("CLEAN", true, async delegate { await HomeFix(); }) { Size = 18, Visibility = Visibility.Collapsed };
            bool details = false;
            seeBtn = new Btn("DETAILS", false, delegate { homeDetails(!details); }) { Size = 18, Visibility = Visibility.Collapsed };
            StackPanel words = U.V(homeBig, U.M(homeSmall, 0, 4, 0, 18), U.H(fixBtn, seeBtn, scanBtn));
            words.VerticalAlignment = VerticalAlignment.Center;
            words.Margin = new Thickness(30, 0, 0, 0);
            DockPanel top = new DockPanel { LastChildFill = true };
            top.Children.Add(gScore);
            top.Children.Add(words);
            Box hero = new Box { Lit = true, Corner = 18, Pad = new Thickness(26, 14, 26, 14), Child = top };

            tClean = new Tile("\uE74D", "CLEAN", "Free up space. Your own files stay safe.", "FIND JUNK", delegate { Go("clean"); });
            tTweaks = new Tile("\uE945", "BOOST", "Settings that help games. All can be undone.", "PICK A SETUP", delegate { Go("tweaks"); });
            tGame = new Tile("\uE7FC", "PLAY", "Quiet the PC before a match. It goes back after.", "GAME MODE", delegate { Go("game"); }) { Gate = true };
            RefreshGameBtn();
            Grid cards = U.Even(16, tClean, tTweaks, tGame);
            found = new StackPanel();
            ScrollViewer list = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Border { Child = found, Padding = new Thickness(0, 0, 8, 0) }, Visibility = Visibility.Collapsed, Focusable = false };
            homeDetails = delegate(bool on)
            {
                details = on;
                cards.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
                list.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                seeBtn.Set(on ? "BACK" : "DETAILS", false);
            };

            TextBlock v1, v2, v3, v4;
            Meter m1, m2, m3, m4;
            Grid strip = U.Even(40, Mini("PROCESSOR", out v1, out m1), Mini("GRAPHICS", out v2, out m2), Mini("MEMORY", out v3, out m3), Mini("GPU HEAT", out v4, out m4));
            homeLive = delegate(LiveNow n)
            {
                v1.Text = Pct(n.Cpu); m1.Value = n.Cpu;
                v2.Text = Pct(n.Gpu); m2.Value = n.Gpu;
                v3.Text = Pct(n.Ram); m3.Value = n.Ram;
                v4.Text = Heat(n); m4.Value = n.GpuTemp;
            };

            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition());
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.Children.Add(hero);
            Grid mid = new Grid { Margin = new Thickness(0, 16, 0, 16) };
            mid.Children.Add(cards);
            mid.Children.Add(list);
            Grid.SetRow(mid, 1);
            g.Children.Add(mid);
            strip.Margin = new Thickness(4, 0, 4, 4);
            Grid.SetRow(strip, 2);
            g.Children.Add(strip);
            return g;
        }

        static string Heat(LiveNow n) { return n.GpuTemp < 0 ? "--" : n.GpuTemp.ToString("0") + "\u00B0C"; }

        async Task HomeScan()
        {
            await Work("Scanning. Nothing is being changed.", async delegate(CancellationToken ct)
            {
                List<CleanTarget> targets = Cleaner.Targets().Where(t => t.Tick).ToList();
                List<RegIssue> reg = null;
                List<Leftover> old = null;
                int startups = 0;
                List<ScoreLine> lines = null;
                await Task.Run(delegate
                {
                    foreach (CleanTarget t in targets) { SayFrom("Looking at " + t.Name + "..."); Cleaner.Measure(t, ct); }
                    SayFrom("Looking at the registry...");
                    reg = RegClean.Scan(ct);
                    startups = Startup.List().Count(x => x.On);
                    old = OldTweaks.Find();
                    lines = Score.Check(targets.Sum(t => t.Bytes), startups, old.Count);
                });
                // Leftovers under 100 KB are not worth showing or counting.
                targets = targets.Where(x => x.Bytes >= 102400).OrderByDescending(x => x.Bytes).ToList();
                long junk = targets.Sum(t => t.Bytes);
                int score = Math.Max(0, 100 - lines.Sum(l => l.Lost));
                bool limited = ShowTune(score, junk, old.Count, lines);

                found.Children.Clear();
                homeTicks.Clear();
                if (lines.Count > 0)
                {
                    found.Children.Add(U.Head("WHAT NEEDS A TUNE. YOUR SCORE IS " + score));
                    foreach (ScoreLine l in lines) found.Children.Add(U.M(U.T("-" + l.Lost + "   " + l.Text, 15, Look.Gray, false), 2, 0, 0, 4));
                    found.Children.Add(U.M(U.T("This is a checklist, not an FPS score. Needle in the red means it needs a tune. Idling means it is tuned.", 13, Look.Dim, false), 2, 2, 0, 0));
                }
                found.Children.Add(U.Head("JUNK"));
                foreach (CleanTarget t in targets)
                {
                    Tick k = new Tick(t.Name, true);
                    k.Click += delegate { FixLabel(); };
                    homeTicks[t] = k;
                    found.Children.Add(U.Row(k, t.Name, null, null, t.What, null, U.T(Util.Size(t.Bytes), 16, Look.White, true)));
                }
                if (targets.Count == 0) found.Children.Add(U.Note("No junk worth cleaning."));
                found.Children.Add(U.Head("WORTH A LOOK"));
                if (old.Count > 0) found.Children.Add(U.Row(null, old.Count + (old.Count == 1 ? " old tweak setting" : " old tweak settings"), old.Any(x => x.Security) ? U.Badge("SECURITY", Look.Amber) : null, null, "Left behind by old tweak apps. Look before you change them.", null, new Btn("LOOK", false, delegate { tweakTab = 2; Go("tweaks"); })));
                int dead = reg.Count(x => !x.LookOnly);
                if (dead > 0) found.Children.Add(U.Row(null, dead + (dead == 1 ? " dead registry entry" : " dead registry entries"), null, null, "They point to files that are gone. They do not slow you down.", null, new Btn("LOOK", false, delegate { Go("registry"); })));
                found.Children.Add(U.Row(null, startups + (startups == 1 ? " app starts" : " apps start") + " with Windows", null, null, "Fewer means a faster start and more free memory.", null, new Btn("LOOK", false, delegate { appsTab = 0; Go("apps"); })));

                tClean.Note = junk > 0 ? Util.Size(junk) : null;
                tTweaks.Note = old.Count > 0 ? old.Count + " OLD" : null;
                scanBtn.Set("SCAN AGAIN", false);
                fixBtn.Visibility = targets.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                FixLabel();
                seeBtn.Visibility = Visibility.Visible;
                Log.Write("Scan: junk " + Util.Size(junk) + ", score " + score);
                Say(limited ? "Scan done. It needs a tune." : "Scan done. All tuned.");
                Finish(0, limited);
            });
        }

        // Less junk than this is normal and comes right back, so it is not called a problem.
        const long TuneJunk = 50L << 20;

        // On the limiter means the scan found something to clean or fix. Says what, and tags those pages.
        bool ShowTune(int score, long junk, int old, List<ScoreLine> lines)
        {
            List<string> why = new List<string>();
            if (junk >= TuneJunk) why.Add(Util.Size(junk) + " of junk");
            if (old > 0) why.Add(old + (old == 1 ? " old tweak" : " old tweaks"));
            int more = lines.Count(l => l.Page != "clean" && !(l.Page == "tweaks" && l.Text.Contains("old tweak")));
            if (more > 0) why.Add(more + (why.Count > 0 ? " more" : more == 1 ? " thing" : " things") + " in DETAILS");
            bool limited = why.Count > 0;

            gScore.Show(score, limited, !hush);
            homeBig.Text = !limited ? "TUNED AND READY" : score >= 70 ? "ON THE LIMITER" : "STUCK ON THE LIMITER";
            homeSmall.Text = limited ? "Needs a tune: " + string.Join(", ", why) + ". Nothing has been changed." : "Idling smooth. Nothing needs work." + (junk > 0 ? " " + Util.Size(junk) + " of junk is normal." : "");

            HashSet<string> tag = new HashSet<string>(lines.Select(l => l.Page == "space" ? "clean" : l.Page));
            if (junk >= TuneJunk) tag.Add("clean");
            foreach (KeyValuePair<string, NavItem> n in navs) n.Value.Tune = tag.Contains(n.Key);
            return limited;
        }

        // Something was cleaned or changed on another page, so the last scan is out of date.
        void OldScan()
        {
            if (seeBtn == null || seeBtn.Visibility != Visibility.Visible) return;
            homeDetails(false);
            homeBig.Text = "SCAN AGAIN";
            homeSmall.Text = "You changed something. Scan again to see if it is tuned.";
            gScore.Off();
            fixBtn.Visibility = seeBtn.Visibility = Visibility.Collapsed;
            scanBtn.Set("SCAN MY PC", true);
            tClean.Note = tTweaks.Note = null;
            foreach (NavItem n in navs.Values) n.Tune = false;
        }

        // The clean button always says how much is ticked right now.
        void FixLabel()
        {
            long n = homeTicks.Where(x => x.Value.IsChecked == true).Sum(x => x.Key.Bytes);
            fixBtn.Set(n > 0 ? "CLEAN " + Util.Size(n) : "NOTHING TICKED", true);
            fixBtn.IsEnabled = n > 0;
        }

        // ---------- CLEAN ----------

        int cleanTab;
        UIElement CleanTabs()
        {
            int t = cleanTab;
            cleanTab = 0;
            return Tabs(new[] { "JUNK", "BIG FILES", "COPIES", "REGISTRY" }, new Func<UIElement>[] { CleanPage, Folders, DupePage, RegistryPage }, t, true);
        }

        static string GroupIcon(string group) { return group == "GAMING" || group == "GAMES" ? "\uE7FC" : group == "POWER" ? "\uE945" : group == "WINDOWS" ? "\uE770" : group == "APPS" ? "\uE71D" : "\uE72E"; }

        UIElement CleanPage()
        {
            StackPanel list = new StackPanel();
            Dictionary<CleanTarget, Tick> ticks = new Dictionary<CleanTarget, Tick>();
            TextBlock big = Big("FIND YOUR JUNK"), small = Small("The scan only measures. It does not delete.");
            Btn go = null, look = null;
            Action total = delegate
            {
                long n = ticks.Where(x => x.Value.IsChecked == true).Sum(x => x.Key.Bytes);
                big.Text = ticks.Count == 0 ? "NO JUNK FOUND" : Util.Size(n) + " READY TO CLEAN";
                small.Text = ticks.Count == 0 ? "Nothing to do here." : "Open a group to see or change what goes.";
                go.Visibility = ticks.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                go.IsEnabled = n > 0;
            };
            Func<Task> scan = async delegate
            {
                await Work("Measuring. Nothing is being deleted.", async delegate(CancellationToken ct)
                {
                    List<CleanTarget> all = Cleaner.Targets();
                    await Task.Run(delegate { foreach (CleanTarget t in all) { SayFrom("Measuring " + t.Name + "..."); Cleaner.Measure(t, ct); } });
                    list.Children.Clear();
                    ticks.Clear();
                    foreach (IGrouping<string, CleanTarget> g in all.Where(x => x.Bytes > 0).GroupBy(x => x.Group))
                    {
                        StackPanel inside = new StackPanel();
                        foreach (CleanTarget t in g.OrderByDescending(x => x.Bytes))
                        {
                            CleanTarget c = t;
                            Tick k = new Tick(t.Name, t.Tick);
                            k.Click += delegate { total(); };
                            ticks[t] = k;
                            inside.Children.Add(U.Row(k, t.Name, t.Tick ? null : U.Badge("YOUR CHOICE", Look.Amber), t.What, null, null,
                                U.M(U.T(Util.Size(t.Bytes), 16, Look.White, true), 0, 0, 14, 0),
                                t.Folders.Count == 0 ? null : new Btn("SHOW", false, delegate { ShowFiles(c); }) { Size = 12 }));
                        }
                        list.Children.Add(new Fold(GroupIcon(g.Key), g.Key + " JUNK", Util.Size(g.Sum(x => x.Bytes)) + " found", inside));
                    }
                    look.Set("SCAN AGAIN", false);
                    total();
                    Say("Only the safe ones are ticked.");
                    Finish(0, ticks.Where(x => x.Value.IsChecked == true).Sum(x => x.Key.Bytes) >= TuneJunk);
                });
            };
            go = new Btn("CLEAN", true, async delegate
            {
                if (await CleanThese(ticks.Where(x => x.Value.IsChecked == true).Select(x => x.Key).ToList())) { OldScan(); await Quietly(scan); }
            }) { Size = 17, Visibility = Visibility.Collapsed };
            look = new Btn("SCAN", true, async delegate { await scan(); }) { Size = 17 };
            return U.V(Hero("\uE74D", big, small, go, look), list);
        }

        // ---------- BIG FILES ----------

        UIElement Folders()
        {
            StackPanel list = new StackPanel(), drives = new StackPanel();
            TextBlock where = U.M(U.T("Pick a place to look.", 16, Look.White, true), 2, 0, 0, 12);
            string now = null;
            Btn up = null;
            Func<string, Task> scan = null;
            scan = async delegate(string path)
            {
                await Work("Measuring " + path, async delegate(CancellationToken ct)
                {
                    List<SpaceRow> rows = await Task.Run(delegate { return Space.Scan(path, SayFrom, ct); });
                    now = path;
                    where.Text = path;
                    up.Visibility = Visibility.Visible;
                    drives.Visibility = Visibility.Collapsed;
                    list.Children.Clear();
                    long top = Math.Max(1, rows.Count == 0 ? 1 : rows[0].Bytes);
                    foreach (SpaceRow r in rows.Take(80))
                    {
                        SpaceRow x = r;
                        bool loose = r.Path == path;
                        string no = loose ? "" : Space.WhyNot(r.Path);
                        list.Children.Add(U.Row(null, r.Name, r.Folder ? null : U.Badge("FILE", Look.Dim), null, string.IsNullOrEmpty(no) ? null : no, Look.Dim,
                            new Meter(100.0 * r.Bytes / top) { Width = 120, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center },
                            U.M(U.T(Util.Size(r.Bytes), 16, Look.White, true), 0, 0, 14, 0),
                            r.Folder ? new Btn("GO IN", false, async delegate { await scan(x.Path); }) { Size = 12 } : null,
                            loose ? null : new Btn("OPEN", false, delegate { Util.OpenAsUser(x.Folder ? x.Path : Path.GetDirectoryName(x.Path)); }) { Size = 12 },
                            loose || no != null ? null : new Btn("BIN IT", false, async delegate { await BinIt(x.Path, x.Bytes, scan, path); }) { Size = 12 }));
                    }
                    if (rows.Count == 0) list.Children.Add(U.Row(null, "Nothing here", null, "Empty, or Windows will not let us look.", null, null));
                    Say("Done. " + Util.Size(rows.Sum(r => r.Bytes)) + " in " + path);
                    Finish(3);
                });
            };

            List<FrameworkElement> cards = new List<FrameworkElement>();
            foreach (DriveInfo d in DriveInfo.GetDrives().Where(x => x.IsReady && x.DriveType == DriveType.Fixed))
            {
                string p = d.Name;
                double used = 100.0 * (d.TotalSize - d.AvailableFreeSpace) / d.TotalSize;
                Gauge g = new Gauge("FULL", 108);
                g.Set(used, used.ToString("0") + "%");
                StackPanel say = U.V(U.T("DRIVE " + p.Substring(0, 2), 20, Look.White, true), U.M(U.T(Util.Size(d.AvailableFreeSpace) + " free of " + Util.Size(d.TotalSize), 14, Look.Gray, false), 0, 2, 0, 10), new Btn("LOOK INSIDE", false, async delegate { await scan(p); }));
                say.VerticalAlignment = VerticalAlignment.Center;
                say.Margin = new Thickness(18, 0, 0, 0);
                DockPanel row = new DockPanel();
                row.Children.Add(g);
                row.Children.Add(say);
                cards.Add(new Box { Child = row });
            }
            drives.Children.Add(U.Cards(2, cards));

            up = new Btn("UP", false, async delegate
            {
                if (now == null) return;
                DirectoryInfo u = new DirectoryInfo(now).Parent;
                if (u != null) { await scan(u.FullName); return; }
                now = null;
                list.Children.Clear();
                where.Text = "Pick a place to look.";
                up.Visibility = Visibility.Collapsed;
                drives.Visibility = Visibility.Visible;
            }) { Visibility = Visibility.Collapsed };
            WrapPanel w = U.M(U.H(up), 0, 0, 0, 14);
            foreach (string[] q in new[] { new[] { "DOWNLOADS", Path.Combine(Paths.Profile, "Downloads") }, new[] { "VIDEOS", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos) }, new[] { "APP DATA", Paths.Local } })
            {
                string p = q[1];
                if (Directory.Exists(p)) w.Children.Add(new Btn(q[0], false, async delegate { await scan(p); }));
            }
            return U.V(where, w, drives, list);
        }

        // ---------- TWEAKS ----------

        int tweakTab;
        UIElement TweaksPage()
        {
            int t = tweakTab;
            tweakTab = 0;
            return Tabs(new[] { "QUICK SETUP", "SWITCHES", "OLD TWEAK FINDER", "WHAT WE LEFT OUT" }, new Func<UIElement>[] { Presets, Switches, OldPage, LeftOutPage }, t);
        }

        static bool OnNow(Tweak t) { try { return t.IsOn(); } catch (Exception) { return false; } }

        UIElement Presets()
        {
            string[] icons = { "\uE945", "\uE73E", "\uE708" };
            List<FrameworkElement> tiles = new List<FrameworkElement>();
            for (int i = 0; i < Tweaks.Presets.Length; i++)
            {
                Tweaks.Preset q = Tweaks.Presets[i];
                int on = q.Ids.Count(id => OnNow(Tweaks.All.First(t => t.Id == id)));
                tiles.Add(new Tile(icons[i], q.Name, q.What, on == q.Ids.Length ? "ALREADY SET" : "SEE THE LIST", async delegate { await UsePreset(q); }) { Note = on + " of " + q.Ids.Length + " on", InGear = new[] { Gear.TypeR, Gear.Si, Gear.Civic }[i] });
            }
            Grid g = U.Even(16, tiles.ToArray());
            g.Height = 370;
            return U.V(U.Note("Pick one. You see the full list before anything changes."), g);
        }

        UIElement Switches()
        {
            StackPanel p = new StackPanel();
            foreach (IGrouping<string, Tweak> g in Tweaks.All.GroupBy(t => t.Group))
                p.Children.Add(new Fold(GroupIcon(g.Key), g.Key, g.Count(OnNow) + " of " + g.Count() + " on", U.Cards(3, g.Select(t => TweakCard(t)))));
            return p;
        }

        FrameworkElement TweakCard(Tweak t)
        {
            bool on = false;
            string problem = null;
            try { on = t.IsOn(); } catch (Exception e) { problem = "Could not read this one: " + e.Message; }
            Switch s = new Switch(t.Title, on) { IsEnabled = problem == null };
            Box box = new Box { Lit = on, MinHeight = 150 };
            s.Click += async delegate
            {
                bool want = s.IsChecked == true;
                await Work(t.Title + "...", async delegate { Say(t.Title + ": " + await Task.Run(delegate { return t.Turn(want); })); OldScan(); });
                bool now = await Task.Run(delegate { return t.IsOn(); });
                s.IsChecked = now;
                box.Lit = now;
                box.InvalidateVisual();
            };
            DockPanel low = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 10, 0, 0) };
            DockPanel.SetDock(s, Dock.Right);
            low.Children.Add(s);
            low.Children.Add(U.T(RateWord(t.Rating), 12.5, RateColor(t.Rating), true));
            low.Children.Add(U.M(new InfoDot(t.Title, t.What + "\n\nThe truth: " + t.Honest + (t.Restart ? "\n\nNeeds a restart." : "")), 4, 0, 0, 0));
            StackPanel words = U.V(U.T(t.Title, 17, Look.White, true), U.M(U.T(problem ?? t.What, 14, problem == null ? Look.Gray : Look.Amber, false), 0, 5, 0, 0));
            words.VerticalAlignment = VerticalAlignment.Top;
            DockPanel d = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(low, Dock.Bottom);
            d.Children.Add(low);
            d.Children.Add(words);
            box.Child = d;
            return box;
        }

        // ---------- LIVE ----------

        UIElement LiveTab()
        {
            Gauge c = new Gauge("PROCESSOR", 136), g = new Gauge("GRAPHICS", 136), r = new Gauge("MEMORY", 136), h = new Gauge("GPU HEAT", 136);
            foreach (Gauge x in new[] { c, g, r, h }) x.HorizontalAlignment = HorizontalAlignment.Center;
            Graph line = new Graph("GRAPHICS", "PROCESSOR");
            TextBlock text = U.M(U.T("Reading...", 14, Look.Dim, false), 4, 0, 0, 0);
            partsLive = delegate(LiveNow n)
            {
                c.Set(n.Cpu, Pct(n.Cpu));
                g.Set(n.Gpu, Pct(n.Gpu));
                r.Set(n.Ram, Pct(n.Ram));
                h.Set(n.GpuTemp, Heat(n));
                line.Add(Math.Max(0, n.Gpu), n.Cpu);
                text.Text = "Memory " + Util.Size(n.RamUsed) + " of " + Util.Size(n.RamTotal) + (n.VramTotal > 0 ? "     Graphics memory " + Util.Size(n.VramUsed) + " of " + Util.Size(n.VramTotal) : "") + (n.GpuWatts >= 0 ? "     Graphics power " + n.GpuWatts.ToString("0") + " watts" : "");
            };
            return U.V(U.Panel(U.Even(8, c, g, r, h)), U.Panel(line), text);
        }
    }

    // A still icon square, for page tops.
    class IconChip : FrameworkElement
    {
        readonly string icon;
        public IconChip(string icon, double size) { this.icon = icon; Width = size; Height = size; VerticalAlignment = VerticalAlignment.Center; }
        protected override void OnRender(DrawingContext d) { Look.Chip(d, new Rect(0.5, 0.5, Width - 1, Height - 1), icon, true); }
    }
}
