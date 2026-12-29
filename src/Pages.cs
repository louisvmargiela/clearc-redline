using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Redline
{
    partial class Shell
    {
        static Brush RateColor(string r) { return r == "REAL" ? Look.Red : r == "SMALL" ? Look.Gray : r == "DEPENDS" ? Look.Amber : Look.Dim; }
        static string RateWord(string r) { return r == "REAL" ? "WORKS" : r == "SMALL" ? "SMALL HELP" : r == "DEPENDS" ? "DEPENDS" : "YOUR TASTE"; }

        async Task HomeFix()
        {
            List<CleanTarget> pick = homeTicks.Where(x => x.Value.IsChecked == true).Select(x => x.Key).ToList();
            if (await CleanThese(pick)) await Quietly(HomeScan);
        }

        async Task<bool> CleanThese(List<CleanTarget> pick)
        {
            if (pick.Count == 0) { Say("Nothing is ticked."); return false; }
            string list = string.Join("\n", pick.Select(t => "\u2022  " + t.Name + "   " + Util.Size(t.Bytes)));
            if (!Ask.Yes(this, "DELETE THESE?", list + "\n\nThese files cannot be brought back. Files in use and files on your keep list stay.", "DELETE")) return false;
            StringBuilder report = new StringBuilder();
            bool done = false;
            await Work("Cleaning...", async delegate(CancellationToken ct)
            {
                long freed = 0;
                foreach (CleanTarget t in pick)
                {
                    Say("Cleaning " + t.Name + "...");
                    CleanResult r;
                    try { r = await Task.Run(delegate { return Cleaner.Clean(t, ct); }); }
                    catch (InvalidOperationException e) { r = new CleanResult { Note = e.Message }; }
                    catch (UnauthorizedAccessException) { r = new CleanResult { Note = "Windows said no." }; }
                    freed += r.Freed;
                    report.AppendLine("\u2022  " + t.Name + ":  " + Util.Size(r.Freed) + (r.Note == "" ? "" : "   " + r.Note));
                    Log.Write("Clean " + t.Name + " | " + Util.Size(r.Freed) + " | " + r.Deleted + " files | " + r.Note);
                }
                Journal.Note("Cleaned " + Util.Size(freed) + " of junk", "Deleted files cannot be brought back.");
                Say("Freed " + Util.Size(freed) + ".");
                Finish();
                Ask.Tell(this, "FREED " + Util.Size(freed).ToUpperInvariant(), report.ToString());
                done = true;
            });
            return done;
        }

        async void ShowFiles(CleanTarget t)
        {
            await Work("Listing files...", async delegate(CancellationToken ct)
            {
                List<string> lines = await Task.Run(delegate
                {
                    return t.Folders.SelectMany(f => Disk.Files(f, ct)).Where(f => Cleaner.CanDelete(f, t)).OrderByDescending(f => Disk.Length(f)).Take(150).Select(f => Util.Size(Disk.Length(f)) + "   " + f.FullName).ToList();
                });
                Say("Ready.");
                Ask.Tell(this, t.Name.ToUpperInvariant(), "Folders:\n" + string.Join("\n", t.Folders) + "\n\nBiggest files that would go:\n" + (lines.Count == 0 ? "None" : string.Join("\n", lines)));
            });
        }

        async Task BinIt(string path, long bytes, Func<string, Task> scan, string back)
        {
            if (!Ask.Yes(this, "SEND TO RECYCLE BIN?", path + "\n" + Util.Size(bytes) + "\n\nIf an app or game uses this, it will break. If it is too big for the bin, Windows will ask before it deletes it for good.", "BIN IT")) return;
            bool ok = false;
            await Work("Moving to the Recycle Bin...", async delegate
            {
                TaskCompletionSource<bool> done = new TaskCompletionSource<bool>();
                Thread th = new Thread(delegate() { try { Space.Bin(path); done.SetResult(true); } catch (Exception e) { done.SetException(e); } });
                th.SetApartmentState(ApartmentState.STA);
                th.Start();
                await done.Task;
                ok = true;
                Say("It is in the Recycle Bin.");
                Finish();
            });
            if (ok) await Quietly(delegate { return scan(back); });
        }

        UIElement DupePage()
        {
            StackPanel list = new StackPanel();
            Btn pick = new Btn("PICK A FOLDER", true, async delegate
            {
                string root = PickFolder("Pick a folder to check for files you have twice");
                if (root == null) return;
                await Work("Looking for copies...", async delegate(CancellationToken ct)
                {
                    List<DupGroup> gs = await Task.Run(delegate { return Dupes.Find(root, SayFrom, ct); });
                    list.Children.Clear();
                    foreach (DupGroup g in gs.Take(100))
                    {
                        StackPanel files = new StackPanel();
                        DupGroup gg = g;
                        foreach (string p in g.Paths)
                        {
                            string f = p;
                            Box row = null;
                            row = U.Row(null, Path.GetFileName(f), null, Path.GetDirectoryName(f), null, null,
                                new Btn("OPEN", false, delegate { Util.OpenAsUser(Path.GetDirectoryName(f)); }) { Size = 12 },
                                new Btn("BIN THIS COPY", false, delegate
                                {
                                    if (gg.Paths.Count(File.Exists) < 2) { Say("That is the last copy, so it stays."); return; }
                                    if (!Ask.Yes(this, "BIN THIS COPY?", f + "\n\nAnother copy stays on your PC. If a game or app needs this one in this spot, keep it.", "BIN IT")) return;
                                    try { Space.Bin(f); } catch (OperationCanceledException) { }
                                    if (File.Exists(f)) { Say("Nothing was moved."); return; }
                                    gg.Paths.Remove(f);
                                    files.Children.Remove(row);
                                    Say("Copy moved to the Recycle Bin.");
                                }) { Size = 12 });
                            files.Children.Add(row);
                        }
                        list.Children.Add(U.Head(g.Paths.Count + " COPIES, " + Util.Size(g.Size) + " EACH"));
                        list.Children.Add(files);
                    }
                    Say(gs.Count == 0 ? "No copies found." : gs.Count + " files are saved more than once. " + Util.Size(gs.Sum(g => g.Size * (g.Paths.Count - 1))) + " could be freed.");
                    if (gs.Count == 0) list.Children.Add(U.Row(null, "No copies found", null, "Only files over 256 KB are checked.", null, null));
                    Finish();
                });
            });
            return U.V(Hero("\uE8C8", Big("FILES YOU HAVE TWICE"), Small("Do not remove copies inside game folders."), pick), list);
        }

        static string PickFolder(string text)
        {
            using (System.Windows.Forms.FolderBrowserDialog d = new System.Windows.Forms.FolderBrowserDialog { Description = text, ShowNewFolderButton = false })
                return d.ShowDialog() == System.Windows.Forms.DialogResult.OK ? d.SelectedPath : null;
        }

        async Task UsePreset(Tweaks.Preset p)
        {
            List<Tweak> todo = p.Ids.Select(i => Tweaks.All.First(t => t.Id == i)).Where(t => !t.IsOn()).ToList();
            if (todo.Count == 0) { Say(p.Name + " is already set."); return; }
            if (!Ask.Yes(this, "USE " + p.Name + "?", p.What + "\n\nThis flips these switches on:\n" + string.Join("\n", todo.Select(t => "\u2022  " + t.Title)) + "\n\nYour other switches stay how they are. You can put it all back on the UNDO page.", "DO IT")) return;
            await Work("Setting " + p.Name + "...", async delegate
            {
                List<string> bad = new List<string>();
                await Task.Run(delegate
                {
                    foreach (Tweak t in todo) { try { t.Turn(true); } catch (Exception e) { bad.Add(t.Title + ": " + e.Message); } }
                });
                Say(p.Name + ": " + (todo.Count - bad.Count) + " of " + todo.Count + " are on.");
                OldScan();
                if (bad.Count == 0) Finish();
                if (bad.Count > 0) Ask.Tell(this, "SOME DID NOT WORK", string.Join("\n", bad));
            });
            Again();
        }

        UIElement OldPage()
        {
            StackPanel p = new StackPanel();
            List<Leftover> old = OldTweaks.Find();
            p.Children.Add(U.Note("Hidden settings that other tweak apps left behind. Every change can be undone."));
            if (old.Count == 0) p.Children.Add(U.Row(null, "All clear", null, "None of the known old tweaks are set on this PC.", null, null));
            foreach (Leftover l in old)
            {
                Leftover x = l;
                Btn b = null;
                b = new Btn("BACK TO NORMAL", false, async delegate
                {
                    await Work("Changing " + x.Title + "...", async delegate
                    {
                        await Task.Run(delegate { Journal.Apply("Back to normal: " + x.Title, "old", new List<Op> { x.Fix }); });
                        b.IsEnabled = false;
                        Say(x.Title + " is back to normal. Restart the PC to finish.");
                        OldScan();
                        Finish();
                    });
                }) { Size = 12 };
                p.Children.Add(U.Row(null, l.Title, l.Security ? U.Badge("SECURITY", Look.Amber) : null, "Now: " + l.Now + "     Normal: " + l.Normal, l.Why, Look.Dim, b));
            }
            return p;
        }

        UIElement LeftOutPage()
        {
            StackPanel p = new StackPanel();
            p.Children.Add(U.Note("Other tweak apps sell these. We skip them. Press the i to see why."));
            foreach (string[] x in Tweaks.LeftOut) p.Children.Add(U.Row(null, x[0], null, null, x[1], null));
            return p;
        }

        // ---------- GAME MODE ----------

        UIElement GamePage()
        {
            StackPanel p = new StackPanel();
            bool on = GameMode.Now.Active;
            Btn main = new Btn(on ? "TURN OFF" : "TURN ON", true, async delegate { if (GameMode.Now.Active) { autoHeld = true; await GameOff(); } else await GameOn(); }) { Size = 22 };
            p.Children.Add(Hero(new GearChip(76, on ? Gear.TypeR : Gear.Neutral), Big(on ? "GAME MODE IS ON" : "GAME MODE IS OFF"), Small(on ? "VTEC just kicked in. 6th gear, foot on the floor. Turn it off after and it all goes back." : Gear.Story(0) + " Turn it on for full power and fewer things in the background."),
                U.M(new InfoDot("Game Mode", "It does 4 things:\n\n\u2022  Sets the High Performance power plan\n\u2022  Pauses search indexing\n\u2022  Closes the apps you ticked\n\u2022  Puts your game first in line\n\nTurning it off puts it all back."), 0, 0, 12, 0), main));

            StackPanel how = new StackPanel();
            how.Children.Add(OptionRow("Turn on by itself", "Turns on when a game on your list starts, and off when it closes.", "Only while this app is open. You can minimize it.", Settings.Current.AutoGameMode, v =>
            {
                Settings.Current.AutoGameMode = v;
                if (v) auto.Start(); else auto.Stop();
            }));
            how.Children.Add(OptionRow("Pause search indexing", "Windows stops reading your files while you play.", "Truth: small help. Search is slower until you turn Game Mode off.", Settings.Current.GamePausesSearch, v => Settings.Current.GamePausesSearch = v));
            how.Children.Add(OptionRow("Put the game first", "Your game gets the processor before other apps.", "Truth: helps when a lot is open. Games with strong anti-cheat block this, and that is fine.", Settings.Current.GamePriority, v => Settings.Current.GamePriority = v));

            p.Children.Add(new Fold("\uE713", "SETTINGS", Settings.Current.AutoGameMode ? "Turns on by itself" : "You turn it on", how));

            StackPanel shut = new StackPanel();
            List<string[]> running = GameMode.RunningBackground();
            foreach (string[] b in GameMode.Background.Where(b => running.Contains(b) || Settings.Current.CloseApps.Contains(b[0])))
            {
                string[] x = b;
                Tick k = new Tick(b[1], Settings.Current.CloseApps.Contains(b[0]));
                k.Click += delegate
                {
                    Settings.Current.CloseApps.Remove(x[0]);
                    if (k.IsChecked == true) Settings.Current.CloseApps.Add(x[0]);
                    Settings.Save();
                };
                shut.Children.Add(U.Row(k, b[1], running.Contains(b) ? U.Badge("OPEN NOW", Look.Red) : null, "Save your work in it first. It opens again after.", null, null));
            }
            if (shut.Children.Count == 0) shut.Children.Add(U.Row(null, "Nothing to close", null, "None of the usual background apps are open. OBS and Discord are never closed.", null, null));
            p.Children.Add(new Fold("\uE711", "CLOSE THESE WHEN I PLAY", Settings.Current.CloseApps.Count + " picked", shut));

            TextBlock last = U.T(Settings.Current.LastTrim == "" ? "Not used yet." : "Last used " + Settings.Current.LastTrim, 13, Look.Dim, false);
            Box memory = U.Row(null, "Free up memory now", U.Badge("SHORT HELP", Look.Amber), "Asks apps to give back memory they are not using.", "Truth: only useful when memory is almost full. Closing apps works better.", Look.Dim, last, U.M(new Btn("FREE UP", false, async delegate
            {
                await Work("Freeing memory...", async delegate { Say(await Task.Run(delegate { return RamTrim.Do(); })); Finish(); });
                last.Text = "Last used " + Settings.Current.LastTrim;
            }), 12, 0, 0, 0));

            StackPanel games = new StackPanel();
            List<string> now = GameMode.RunningGames();
            games.Children.Add(U.Row(null, "Add a game", null, "The common shooters are already on the list.", null, null, new Btn("ADD A GAME", false, delegate
            {
                Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog { Filter = "Games (*.exe)|*.exe", Title = "Pick the game's .exe file" };
                if (d.ShowDialog(this) != true) return;
                string n = Path.GetFileNameWithoutExtension(d.FileName);
                if (!GameMode.Games.Contains(n, StringComparer.OrdinalIgnoreCase)) { Settings.Current.Games.Add(n); Settings.Save(); }
                Again();
                Say(n + " is on the list.");
            })));
            foreach (string n in now) games.Children.Add(U.Row(null, n, U.Badge("RUNNING", Look.Red), "On your list.", null, null));
            foreach (string n in Settings.Current.Games.ToList())
            {
                string x = n;
                games.Children.Add(U.Row(null, n, null, "You added this.", null, null, new Btn("REMOVE", false, delegate { Settings.Current.Games.Remove(x); Settings.Save(); Again(); }) { Size = 12 }));
            }
            p.Children.Add(new Fold("\uE8FD", "MY GAMES", now.Count > 0 ? now[0] + " is open" : Settings.Current.Games.Count + " added by you", games));
            p.Children.Add(new Fold("\uE950", "MEMORY", null, memory));
            return p;
        }

        UIElement OptionRow(string title, string what, string more, bool on, Action<bool> set)
        {
            Switch s = new Switch(title, on);
            s.Click += delegate { set(s.IsChecked == true); Settings.Save(); Say(title + (s.IsChecked == true ? ": on." : ": off.")); };
            return U.Row(null, title, null, what, more, Look.Dim, s);
        }

        // ---------- INTERNET ----------

        UIElement NetPage()
        {
            StackPanel res = new StackPanel();
            TextBlock big = Big("IS IT YOUR INTERNET?"), small = Small("Takes about 20 seconds. On fast internet it can use over 1 GB of data." + (Settings.Current.LastSpeed == "" ? "" : "\nLast test " + Settings.Current.LastSpeed));
            Btn go = new Btn("START TEST", true, async delegate
            {
                List<string> g = GameMode.RunningGames();
                if (g.Count > 0 && !Ask.Yes(this, "A GAME IS OPEN", g[0] + " is running. This test fills your internet and will lag your match.", "TEST ANYWAY")) return;
                await Work("Testing...", async delegate(CancellationToken ct)
                {
                    NetResult r = await NetTest.Run(SayFrom, ct);
                    res.Children.Clear();
                    big.Text = r.Verdict();
                    small.Text = "A good guess, not a lab test. It used " + Util.Size(r.Used) + " of data.";
                    if (r.NetMs >= 0)
                    {
                        res.Children.Add(U.M(U.Even(12, Cell("DOWNLOAD", r.Down.ToString("0"), "Mbps"), Cell("UPLOAD", r.Up.ToString("0"), "Mbps"), Cell("DELAY", r.NetMs.ToString("0"), "ms. Lower is better"), Cell("LAG WHEN BUSY", r.Grade(), r.BusyMs < 0 ? "Could not measure" : r.BusyMs.ToString("0") + " ms while downloading")), 0, 0, 0, 14));
                        res.Children.Add(new Fold("\uE9D9", "MORE NUMBERS", r.NetLoss > 0 || (r.RouterMs >= 0 && r.RouterLoss > 0) ? "Some data was lost" : "Nothing was lost", U.Even(12, Cell("ROUTER DELAY", r.RouterMs < 0 ? "--" : r.RouterMs.ToString("0"), r.RouterMs < 0 ? "Router did not answer" : "ms"), Cell("LOST TO ROUTER", r.RouterMs < 0 ? "--" : r.RouterLoss.ToString("0") + "%", "Should be 0"), Cell("LOST TO INTERNET", r.NetLoss.ToString("0") + "%", "Should be 0"), Cell("DELAY JUMPS", r.Jitter.ToString("0.0"), "ms. Under 5 is great"))));
                        Settings.Current.LastSpeed = DateTime.Now.ToString("g") + ":  " + r.Down.ToString("0") + " down, " + r.Up.ToString("0") + " up, " + r.NetMs.ToString("0") + " ms";
                        Settings.Save();
                        Log.Write("Internet " + Settings.Current.LastSpeed);
                    }
                    Say("Test done.");
                    if (r.NetMs >= 0) Finish();
                });
            }) { Size = 17 };
            return U.V(Hero("\uE968", big, small, go), res, new Fold("\uE90F", "QUICK FIX", "For websites that will not load", U.Row(null, "Clear the address memory (DNS)", null, "Helps when some websites will not load.", "Truth: it does not make games faster.", Look.Dim, new Btn("CLEAR", false, async delegate
                {
                    await Work("Clearing...", async delegate
                    {
                        RunResult r = await Task.Run(delegate { return Util.Run(Paths.Sys("ipconfig.exe"), "/flushdns", 20000); });
                        if (!r.Ok) throw new InvalidOperationException(r.Out);
                        Log.Write("DNS cleared");
                        Say("Done.");
                        Finish();
                    });
                }) { Size = 12 })));
        }

        static FrameworkElement Cell(string name, string big, string small)
        {
            return new Box { Child = U.V(U.T(name, 13, Look.Dim, true), U.T(big, 32, Look.White, true), U.T(small, 13, Look.Dim, false)) };
        }

        // ---------- APPS ----------

        int appsTab;
        UIElement AppsPage()
        {
            int t = appsTab;
            appsTab = 0;
            return Tabs(new[] { "STARTUP", "SERVICES", "PROGRAMS", "STORE APPS" }, new Func<UIElement>[] { StartupTab, ServicesTab, ProgramsTab, StoreTab }, t);
        }

        UIElement StartupTab()
        {
            StackPanel p = new StackPanel();
            p.Children.Add(U.Note("These open when the PC starts. Turning one off does not uninstall it."));
            foreach (StartupItem i in Startup.List())
            {
                StartupItem x = i;
                Switch s = new Switch(i.Name, i.On);
                s.Click += async delegate
                {
                    bool want = s.IsChecked == true;
                    if (!want && x.Keep && !Ask.Yes(this, "KEEP THIS ONE?", x.Name + "\n\n" + x.About + "\n\nWe suggest you leave it on.", "TURN OFF ANYWAY")) { s.IsChecked = true; return; }
                    await Work("Changing " + x.Name + "...", async delegate
                    {
                        await Task.Run(delegate { Startup.Turn(x, want); });
                        Say(x.Name + (want ? " will start with Windows." : " will not start with Windows."));
                        OldScan();
                    });
                    s.IsChecked = Startup.IsOn(Reg.Get(x.Hive, x.ApprovedKey, x.Name));
                };
                p.Children.Add(U.Row(null, System.Text.RegularExpressions.Regex.Replace(i.Name, "_[0-9A-F]{16,}$", ""), i.Keep ? U.Badge("KEEP ON", Look.Red) : null, i.About, i.Command, Look.Dim, s));
            }
            return p;
        }

        UIElement ServicesTab()
        {
            StackPanel p = new StackPanel();
            p.Children.Add(U.Note("Background helpers. Most use almost nothing, so do not expect more FPS."));
            foreach (ServiceInfo i in ServiceList.List())
            {
                ServiceInfo x = i;
                bool keep = i.Advice.StartsWith("KEEP") || i.Advice.StartsWith("Leave on") || i.Advice.StartsWith("Do not");
                Switch s = new Switch(i.Title, i.Start != "disabled");
                s.Click += async delegate
                {
                    bool want = s.IsChecked == true;
                    if (!want && keep && !Ask.Yes(this, "KEEP THIS ONE?", x.Title + "\n\n" + x.Advice, "TURN OFF ANYWAY")) { s.IsChecked = true; return; }
                    await Work("Changing " + x.Title + "...", async delegate
                    {
                        await Task.Run(delegate { ServiceList.Turn(x, want); });
                        Say(x.Title + (want ? " is allowed to run." : " is off."));
                    });
                    s.IsChecked = Svc.StartType(x.Name) != "disabled";
                };
                p.Children.Add(U.Row(null, i.Title, keep ? U.Badge("KEEP ON", Look.Red) : i.Running ? U.Badge("RUNNING", Look.Dim) : null, i.What, i.Advice, Look.Dim, s));
            }
            return p;
        }

        UIElement ProgramsTab()
        {
            StackPanel list = new StackPanel();
            List<Program2> all = Programs.List();
            TextBox find = new TextBox { Width = 300, FontSize = 15, Padding = new Thickness(8, 6, 8, 6), Background = Look.Black, Foreground = Look.White, CaretBrush = Look.Red, BorderBrush = Look.Line, FontFamily = Look.Font };
            System.Windows.Automation.AutomationProperties.SetName(find, "Find a program");
            Action draw = delegate
            {
                list.Children.Clear();
                foreach (Program2 i in all.Where(x => x.Name.IndexOf(find.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    Program2 x = i;
                    list.Children.Add(U.Row(null, i.Name, i.Keep ? U.Badge("ON YOUR KEEP LIST", Look.Red) : null, null, (i.Publisher + "   " + i.Version + (i.Bytes > 0 ? "   " + Util.Size(i.Bytes) : "")).Trim(), Look.Dim,
                        i.Keep ? null : new Btn("UNINSTALL", false, delegate
                        {
                            if (!Ask.Yes(this, "UNINSTALL?", x.Name + "\n\nThis opens the program's own uninstaller. To get it back you must install it again.", "OPEN UNINSTALLER")) return;
                            Programs.Uninstall(x);
                            Say("Uninstaller opened for " + x.Name + ".");
                        }) { Size = 12 }));
                }
            };
            find.TextChanged += delegate { draw(); };
            draw();
            return U.V(U.M(U.H(U.M(U.T("FIND", 14, Look.White, true), 2, 0, 10, 0), find, U.M(U.T(all.Count + " programs", 14, Look.Dim, false), 14, 0, 0, 0)), 0, 0, 0, 14), list);
        }

        UIElement StoreTab()
        {
            StackPanel list = new StackPanel();
            Btn load = new Btn("FIND EXTRA APPS", true, async delegate
            {
                await Work("Looking for extra apps...", async delegate
                {
                    List<StoreApp> apps = await Task.Run(delegate { return StoreApps.List(); });
                    list.Children.Clear();
                    foreach (StoreApp a in apps)
                    {
                        StoreApp x = a;
                        Box row = null;
                        row = U.Row(null, a.Name, null, a.What, null, null, new Btn("REMOVE", false, async delegate
                        {
                            if (!Ask.Yes(this, "REMOVE " + x.Name.ToUpperInvariant() + "?", x.What + "\n\nAnything saved inside this app goes too. You can get the app back from the Microsoft Store.", "REMOVE")) return;
                            await Work("Removing " + x.Name + "...", async delegate
                            {
                                await Task.Run(delegate { StoreApps.Remove(x); });
                                list.Children.Remove(row);
                                Say(x.Name + " is gone.");
                                Finish();
                            });
                        }) { Size = 12 });
                        list.Children.Add(row);
                    }
                    if (apps.Count == 0) list.Children.Add(U.Row(null, "No extra apps", null, "None of the usual Windows extras are installed.", null, null));
                    Say(apps.Count + " extra apps found.");
                    Finish();
                });
            });
            return U.V(Hero("\uE719", Big("EXTRA WINDOWS APPS"), Small("Apps that Windows and your games do not need."), load), list);
        }

        // ---------- REGISTRY ----------

        UIElement RegistryPage()
        {
            StackPanel list = new StackPanel();
            Dictionary<RegIssue, Tick> ticks = new Dictionary<RegIssue, Tick>();
            Btn fix = null;
            Func<Task> scan = async delegate
            {
                await Work("Looking for dead entries...", async delegate(CancellationToken ct)
                {
                    List<RegIssue> all = await Task.Run(delegate { return RegClean.Scan(ct); });
                    list.Children.Clear();
                    ticks.Clear();
                    foreach (RegIssue i in all)
                    {
                        Tick k = null;
                        if (!i.LookOnly) ticks[i] = k = new Tick(i.Title, false);
                        list.Children.Add(U.Row(k, i.Title, U.Badge(i.Kind.ToUpperInvariant(), Look.Dim), i.Why, i.Hive == null ? null : i.Hive + "\\" + i.Path, Look.Dim));
                    }
                    if (all.Count == 0) list.Children.Add(U.Row(null, "No dead entries", null, "Your registry looks tidy.", null, null));
                    fix.Visibility = ticks.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                    Say(all.Count + " found. Nothing is ticked for you.");
                    Finish();
                });
            };
            fix = new Btn("BACK UP AND REMOVE TICKED", false, async delegate
            {
                List<RegIssue> pick = ticks.Where(x => x.Value.IsChecked == true).Select(x => x.Key).ToList();
                if (pick.Count == 0) { Say("Nothing is ticked."); return; }
                if (!Ask.Yes(this, "REMOVE " + pick.Count + " ENTRIES?", string.Join("\n", pick.Select(x => "\u2022  " + x.Title)) + "\n\nEach one is backed up first. You can put it back on the UNDO page.", "REMOVE")) return;
                List<string> bad = new List<string>();
                await Work("Backing up and removing...", async delegate
                {
                    await Task.Run(delegate { foreach (RegIssue i in pick) { try { RegClean.Fix(i); } catch (Exception e) { bad.Add(i.Title + ": " + e.Message); } } });
                    Say("Removed " + (pick.Count - bad.Count) + " of " + pick.Count + ".");
                    if (bad.Count == 0) Finish();
                    if (bad.Count > 0) Ask.Tell(this, "SOME DID NOT WORK", string.Join("\n", bad));
                });
                await Quietly(scan);
            }) { Visibility = Visibility.Collapsed };
            return U.V(Hero("\uE8F1", Big("DEAD REGISTRY ENTRIES"), Small("This will not make your PC faster. Not sure? Leave it."), new Btn("SCAN", true, async delegate { await scan(); }) { Size = 17 }), U.M(U.H(fix, RestoreBtn()), 0, 0, 0, 14), list);
        }

        Btn RestoreBtn()
        {
            return new Btn("MAKE A RESTORE POINT", false, async delegate
            {
                await Work("Making a restore point. This can take a minute...", async delegate { string s = await Task.Run(delegate { return RestorePoint.Make(); }); Say(s); if (s.StartsWith("Done.")) Finish(); Ask.Tell(this, "RESTORE POINT", s); });
            });
        }

        // ---------- HARDWARE ----------

        UIElement HardwarePage() { return Tabs(new[] { "LIVE", "MY PARTS", "SAFETY CHECK", "REPAIR", "BIOS TIPS" }, new Func<UIElement>[] { LiveTab, PartsTab, SafetyTab, RepairTab, BiosTab }, 0, true); }

        static void Fill(StackPanel p, List<Spec> specs)
        {
            p.Children.Clear();
            p.Children.Add(U.Cards(2, specs.Select(s => (FrameworkElement)U.Row(null, s.Name, s.Warn ? U.Badge("NEEDS A TUNE", Look.Amber) : null, s.Value, s.Tip, s.Warn ? Look.Amber : Look.Dim))));
        }

        UIElement PartsTab()
        {
            StackPanel list = new StackPanel();
            List<Spec> specs = null;
            Btn copy = new Btn("COPY SPECS", false, delegate
            {
                Clipboard.SetText(string.Join(Environment.NewLine, specs.Where(s => s.Value != "Not shown").Select(s => s.Name + ": " + s.Value + (s.Name == "Graphics card" ? " (" + s.Tip + ")" : ""))));
                Say("Copied. Paste it in Discord. It has no name, address or serial number in it.");
            }) { IsEnabled = false };
            list.Children.Add(U.T("Reading your parts...", 15, Look.Gray, false));
            Task load = LoadInto(list, copy, delegate { return specs = Hardware.Read(); });
            return U.V(U.M(U.H(copy), 0, 0, 0, 14), list);
        }

        async Task LoadInto(StackPanel list, Btn after, Func<List<Spec>> read)
        {
            List<Spec> r;
            try { r = await Task.Run(read); }
            catch (Exception e) { r = new List<Spec> { new Spec { Name = "Could not read", Value = e.Message, Warn = true } }; }
            Fill(list, r);
            if (after != null) after.IsEnabled = true;
        }

        UIElement SafetyTab()
        {
            StackPanel list = new StackPanel();
            list.Children.Add(U.T("Checking...", 15, Look.Gray, false));
            Task load = LoadInto(list, null, SafetyLook.Read);
            return U.V(U.Note("This only looks. It never turns protection off. It is not an antivirus."), list, U.M(U.H(new Btn("OPEN WINDOWS SECURITY", false, delegate { Util.OpenAsUser("windowsdefender:"); })), 0, 6, 0, 0));
        }

        void OpenConsole(string title, string command)
        {
            Process.Start(new ProcessStartInfo(Paths.Sys("cmd.exe"), "/k title " + title + " & " + command) { UseShellExecute = true });
            Log.Write("Opened: " + title);
            Say(title + " opened in its own window. Leave it open until it says it is done.");
        }

        UIElement RepairTab()
        {
            return U.V(
                U.Head("REPAIR WINDOWS"),
                U.Row(null, "Check Windows files", null, "Finds broken Windows files and fixes them.", "Use it if Windows crashes or acts weird. Takes about 10 minutes.", Look.Dim, new Btn("RUN", false, delegate { OpenConsole("Windows file check", "sfc /scannow"); })),
                U.Row(null, "Repair the Windows image", null, "Fixes the spare parts that the file check uses.", "Run this if the file check could not fix something. Uses the internet.", Look.Dim, new Btn("RUN", false, delegate { OpenConsole("Windows repair", "DISM /Online /Cleanup-Image /RestoreHealth"); })),
                U.Row(null, "Restore point", null, "Saves your Windows settings so you can go back.", null, null, RestoreBtn()),
                U.Row(null, "Disk Cleanup", null, "Microsoft's own cleaner. Use it to remove an old copy of Windows after a big update.", null, null, new Btn("OPEN", false, delegate { Process.Start(new ProcessStartInfo(Paths.Sys("cleanmgr.exe"), "/d " + Paths.SystemDrive.Substring(0, 1)) { UseShellExecute = true }); })),
                U.Head("OFFICIAL PAGES"),
                U.Row(null, "NVIDIA drivers", null, "Get drivers only from NVIDIA. Never from a \"driver updater\".", null, null, new Btn("OPEN", false, delegate { Util.OpenAsUser("https://www.nvidia.com/en-us/drivers/"); })),
                U.Row(null, "MSI Afterburner", null, "For your graphics card fan and overclock.", null, null, new Btn("OPEN", false, delegate { Util.OpenAsUser("https://www.msi.com/Landing/afterburner"); })));
        }

        UIElement BiosTab()
        {
            StackPanel p = new StackPanel();
            p.Children.Add(U.Note("You do these by hand. Tap Delete while the PC starts to get into the BIOS."));
            foreach (string[] x in new[] {
                new[] { "EXPO or XMP", "Runs your memory at the speed you paid for. Often the best free boost. Look at MY PARTS to see if you need it." },
                new[] { "Resizable BAR", "A few more FPS in some games. Turn on Above 4G Decoding too." },
                new[] { "Secure Boot", "Some games need it on. Do not turn it off." },
                new[] { "Voltage", "Do not raise it. It can kill parts. For a safe undervolt, see KTUNING." } })
                p.Children.Add(U.Row(null, x[0], null, x[1], null, null));
            return p;
        }

        // ---------- UNDO ----------

        UIElement UndoPage()
        {
            StackPanel p = new StackPanel();
            List<Change> all = Journal.All();
            int active = all.Count(c => c.Status == "active");
            p.Children.Add(U.M(U.H(new Btn("UNDO EVERYTHING", true, async delegate
            {
                if (!Ask.Yes(this, "UNDO EVERYTHING?", "This puts back all " + active + " changes, newest first. Deleted junk files do not come back.", "UNDO ALL")) return;
                await Work("Putting everything back...", async delegate
                {
                    List<string> bad = await Task.Run(delegate { return Journal.UndoAll(); });
                    Say(bad.Count == 0 ? "Everything is back. Restart the PC to finish." : bad.Count + " would not go back.");
                    OldScan();
                    if (bad.Count == 0) Finish();
                    if (bad.Count > 0) Ask.Tell(this, "SOME WOULD NOT GO BACK", string.Join("\n", bad));
                });
                Again();
            }) { IsEnabled = active > 0 }, RestoreBtn()), 0, 0, 0, 14));
            if (TuneState.Current.On && card == null) card = new NvCard();
            if (TuneState.Current.On && Tuner.IsOn(card)) p.Children.Add(U.Row(null, "KTuning: +" + TuneState.Current.OnCore + " MHz", U.Badge("ON NOW", Look.Red), "Your graphics card tune. UNDO EVERYTHING does not cover this one.", null, null, new Btn("BACK TO STOCK", false, delegate { tuneTab = 0; Go("tune"); })));
            if (all.Count == 0) p.Children.Add(U.Row(null, "No changes yet", null, "When you change something, it shows up here.", null, null));
            foreach (Change c in all.Take(200))
            {
                Change x = c;
                string word = c.Status == "active" ? "ON NOW" : c.Status == "undone" ? "PUT BACK" : c.Status == "failed" ? "DID NOT WORK" : "NOTE";
                p.Children.Add(U.Row(null, c.Title, U.Badge(word, c.Status == "active" ? Look.Red : c.Status == "failed" ? Look.Amber : Look.Dim), c.Time.ToLocalTime().ToString("g"), c.Note == "" ? null : c.Note, Look.Dim,
                    c.Status != "active" ? null : new Btn("UNDO", false, async delegate
                    {
                        await Work("Putting it back...", async delegate { await Task.Run(delegate { Journal.Undo(x.Id); }); Say("Put back: " + x.Title); OldScan(); Finish(); });
                        Again();
                    })));
            }
            return p;
        }

        // ---------- OPTIONS ----------

        UIElement OptionsPage()
        {
            Keep.Reload();
            StackPanel p = new StackPanel();
            p.Children.Add(U.Head("NEVER TOUCH THESE FOLDERS"));
            p.Children.Add(U.Row(null, "Protect a folder", null, "This app will not clean, bin or measure it.", null, null, new Btn("ADD A FOLDER", false, delegate
            {
                string f = PickFolder("Pick a folder this app must never touch");
                if (f == null) return;
                if (!Settings.Current.Excluded.Contains(f, StringComparer.OrdinalIgnoreCase)) Settings.Current.Excluded.Add(f);
                Settings.Save();
                Again();
            })));
            foreach (string e in Settings.Current.Excluded.ToList())
            {
                string x = e;
                p.Children.Add(U.Row(null, e, null, null, null, null, new Btn("REMOVE", false, delegate { Settings.Current.Excluded.Remove(x); Settings.Save(); Again(); }) { Size = 12 }));
            }
            string file = Keep.FindFile();
            p.Children.Add(U.Row(null, "Your KEEP-SAFE list", file == null ? U.Badge("NOT FOUND", Look.Amber) : U.Badge("ACTIVE", Look.Red),
                file == null ? "Put KEEP-SAFE.txt next to this app to protect programs and folders." : "Protects " + (Keep.PathList.Count - 1 - Settings.Current.Excluded.Count) + " places and " + Keep.ProgramList.Count + " programs.", file, Look.Dim,
                file == null ? null : new Btn("OPEN", false, delegate { Util.OpenAsUser(file); })));
            p.Children.Add(U.Head("SOUND AND MOTION"));
            Switch rev = new Switch("Redline sound", Settings.Current.FinishSound);
            rev.Click += delegate { Settings.Current.FinishSound = rev.IsChecked == true; Settings.Save(); Say("Redline sound" + (rev.IsChecked == true ? ": on." : ": off.")); };
            p.Children.Add(U.Row(null, "Redline sound", null, "A full pull means the job is done. Stuck on the limiter means it needs a tune.", "It stays quiet while a game on your list is open, and when a job fails or you stop it. Small on and off switches do not make a sound.", Look.Dim, new Btn("DONE", false, delegate { finish.Run(); Rev.Play(); }) { Size = 12 }, new Btn("LIMITER", false, delegate { Rev.Play("limiter.wav"); }) { Size = 12 }, rev));
            Throttle loud = new Throttle("Redline sound volume", Settings.Current.Volume) { IsEnabled = Settings.Current.FinishSound };
            loud.Moved += delegate { Settings.Current.Volume = (int)loud.Value; Say("Sound volume: " + loud.Value.ToString("0") + "%."); };
            loud.Done += delegate { Settings.Save(); Rev.Play(); };
            rev.Click += delegate { loud.IsEnabled = Settings.Current.FinishSound; };
            p.Children.Add(U.Row(null, "How loud", null, "Slide it and let go to hear it. 50% is the normal sound.", "0% is silent. 100% is twice as strong as normal. It only changes this app, not your games or music.", Look.Dim, loud));
            Switch pass = new Switch("Race past and motion", Settings.Current.Moves);
            pass.Click += delegate { Settings.Current.Motion = pass.IsChecked == true ? "on" : "off"; Settings.Save(); Say("Motion" + (pass.IsChecked == true ? ": on." : ": off.")); };
            p.Children.Add(U.Row(null, "Race past and motion", null, "A car pulls each page in when you change tabs. Every tab has its own run.", "This also moves the flags and the needle. A run lasts about half a second, then nothing is left running. If animations are off in Windows, this starts off too.", Look.Dim, pass));
            p.Children.Add(U.Head("LINKS AND LOG"));
            p.Children.Add(U.Row(null, "Action log", null, "Everything this app did, with the time.", null, null, new Btn("OPEN", false, delegate { Log.Write("Log opened"); Util.OpenAsUser(Log.File); })));
            p.Children.Add(U.Row(null, "Get help on Discord", null, "Ask a question, report a bug or share an idea. We will never ask for your passwords, codes, account or card info.", "If someone asks for any of that and says they are us, it is a scam. This button opens the only real ClearC Redline server.", Look.Dim, new Btn("JOIN", false, delegate { Util.OpenAsUser("https://discord.gg/TwXh898TuZ"); })));
            p.Children.Add(U.Row(null, "Our page on GitHub", null, "The only real download, and all the code.", null, null, new Btn("OPEN", false, delegate { Util.OpenAsUser("https://github.com/louisvmargiela/clearc-redline"); })));
            p.Children.Add(U.Row(null, "Tron script (Reddit)", U.Badge("STRONG STUFF", Look.Amber), "A deep virus cleanup other people made. The first ClearC links to it.", "Only for a badly infected PC. It changes a lot and this app cannot undo it.", Look.Amber, new Btn("OPEN", false, delegate { Util.OpenAsUser("https://www.reddit.com/r/TronScript/"); })));
            p.Children.Add(U.Head("ABOUT"));
            p.Children.Add(U.Row(Mark("redline.png", 64, "ClearC Redline logo"), "ClearC Redline " + System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString(2), null, "Free. No ads, no account, no key, no tracking.", "It never runs in the background by itself. Close it and it is gone. Title font: Michroma, by The Michroma Project Authors, free under the SIL Open Font License.\n\nIt only uses the internet when you test your internet or open a link.", Look.Dim));
            p.Children.Add(U.Row(null, "PC tweaks only", null, "Everything here changes settings on your computer. Nothing here tunes a car. Not made by or linked to Honda or KTuner.", "VTEC, Type R, Si and Civic are Honda's names. We use them as fun names for PC settings, because we love the cars.", Look.Dim));
            p.Children.Add(U.Row(Mark("logo.png", 64, "Louis's logo"), "Louis", null, "Made ClearC with Hayden. Came up with Redline.", null, null));
            p.Children.Add(U.Row(Mark("zinpod.png", 64, "zinpod, Hayden's logo"), "Hayden", U.Badge("ZINPOD", Look.Red), "This app was built with his idea. He made the first ClearC with Louis.  github.com/zinpod", null, null, new Btn("GITHUB", false, delegate { Util.OpenAsUser("https://github.com/zinpod"); })));
            return p;
        }
    }
}
