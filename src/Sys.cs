using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Redline
{
    // ---------- live numbers ----------

    static class Nvml
    {
        [StructLayout(LayoutKind.Sequential)] struct Util2 { public uint Gpu, Mem; }
        [StructLayout(LayoutKind.Sequential)] struct Mem { public ulong Total, Free, Used; }

        [DllImport("nvml.dll", EntryPoint = "nvmlInit_v2")] static extern int Init();
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")] static extern int Handle(uint i, out IntPtr d);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetUtilizationRates")] static extern int Usage(IntPtr d, out Util2 u);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetTemperature")] static extern int Temp(IntPtr d, int kind, out uint t);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetMemoryInfo")] static extern int Memory(IntPtr d, out Mem m);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetBAR1MemoryInfo")] static extern int Bar1(IntPtr d, out Mem m);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetPowerUsage")] static extern int Watts(IntPtr d, out uint mw);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetMaxPcieLinkWidth")] static extern int MaxWidth(IntPtr d, out uint w);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetCurrPcieLinkWidth")] static extern int CurWidth(IntPtr d, out uint w);

        static IntPtr dev;
        static int state; // 0 not tried, 1 ready, 2 not here

        static bool Ready()
        {
            if (state == 0)
            {
                try { state = Init() == 0 && Handle(0, out dev) == 0 ? 1 : 2; }
                catch (DllNotFoundException) { state = 2; }
                catch (EntryPointNotFoundException) { state = 2; }
            }
            return state == 1;
        }

        public static bool Read(LiveNow n)
        {
            if (!Ready()) return false;
            Util2 u; uint t, w; Mem m;
            if (Usage(dev, out u) != 0 || Temp(dev, 0, out t) != 0 || Memory(dev, out m) != 0) return false;
            n.Gpu = u.Gpu;
            n.GpuTemp = t;
            n.VramUsed = (long)m.Used;
            n.VramTotal = (long)m.Total;
            n.GpuWatts = Watts(dev, out w) == 0 ? w / 1000.0 : -1;
            return true;
        }

        public static string BigBar()
        {
            Mem b, m;
            if (!Ready() || Bar1(dev, out b) != 0 || Memory(dev, out m) != 0) return "Could not read";
            return b.Total >= m.Total * 9 / 10 ? "On" : "Off";
        }

        public static string Lanes()
        {
            uint a, b;
            if (!Ready() || CurWidth(dev, out a) != 0 || MaxWidth(dev, out b) != 0) return "Could not read";
            return "x" + a + " of x" + b;
        }
    }

    class LiveNow
    {
        public double Cpu, Gpu = -1, GpuTemp = -1, GpuWatts = -1, Ram;
        public long RamUsed, RamTotal, VramUsed, VramTotal;
    }

    class LiveReader
    {
        long idle, busy;

        public LiveNow Read()
        {
            LiveNow n = new LiveNow();
            long i, k, u;
            if (Native.GetSystemTimes(out i, out k, out u))
            {
                long total = k + u;
                if (busy != 0 && total > busy) n.Cpu = Math.Max(0, Math.Min(100, 100.0 * (1 - (double)(i - idle) / (total - busy))));
                idle = i;
                busy = total;
            }
            Native.MemStatus m = new Native.MemStatus();
            if (Native.GlobalMemoryStatusEx(m))
            {
                n.RamTotal = (long)m.TotalPhys;
                n.RamUsed = (long)(m.TotalPhys - m.AvailPhys);
                n.Ram = 100.0 * n.RamUsed / n.RamTotal;
            }
            Nvml.Read(n);
            return n;
        }
    }

    // ---------- startup ----------

    class StartupItem
    {
        public string Name, Command, Where, Hive, ApprovedKey, About;
        public bool On, Keep;
    }

    static class Startup
    {
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Run32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
        const string Ok = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        // name part, what it is, keep on?
        static readonly string[][] Known =
        {
            new[] { "SecurityHealth", "The Windows Security icon. It warns you about viruses.", "keep" },
            new[] { "Vanguard", "Riot's anti-cheat. Valorant will not start without it.", "keep" },
            new[] { "vgtray", "Riot's anti-cheat. Valorant will not start without it.", "keep" },
            new[] { "RtkAud", "Sound driver helper.", "keep" },
            new[] { "Focusrite", "Runs your Scarlett mic box.", "keep" },
            new[] { "Afterburner", "Loads your graphics card fan and overclock.", "keep" },
            new[] { "SteelSeries", "Runs your SteelSeries gear. Settings may not load without it.", "keep" },
            new[] { "Wootility", "Runs your Wooting keyboard app.", "" },
            new[] { "OneDrive", "Backs up files to Microsoft. Off means no backup until you open it.", "" },
            new[] { "Discord", "Opens Discord when the PC starts. You can open it yourself.", "" },
            new[] { "Steam", "Opens Steam when the PC starts. You can open it yourself.", "" },
            new[] { "Epic", "Opens Epic when the PC starts. You can open it yourself.", "" },
            new[] { "Riot", "Opens the Riot launcher. You can open it yourself.", "" },
            new[] { "Spotify", "Opens Spotify when the PC starts. You can open it yourself.", "" },
            new[] { "Edge", "Starts Edge early so it opens faster. Not needed.", "" },
            new[] { "Teams", "Opens Teams when the PC starts. You can open it yourself.", "" },
            new[] { "Lunar", "Opens Lunar Client (Minecraft). You can open it yourself.", "" },
            new[] { "Medal", "Opens the Medal clip recorder. It records in the background.", "" },
            new[] { "Overwolf", "Opens Overwolf. Uses memory while you play.", "" }
        };

        static void Describe(StartupItem i)
        {
            foreach (string[] k in Known)
                if (i.Name.IndexOf(k[0], StringComparison.OrdinalIgnoreCase) >= 0 || i.Command.IndexOf(k[0], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    i.About = k[1];
                    i.Keep = k[2] == "keep";
                    break;
                }
            if (i.About == null) i.About = "Not on our list. Look at the file path before you turn it off.";
            if (Redline.Keep.ProtectsProgram(i.Name)) i.Keep = true;
        }

        public static List<StartupItem> List()
        {
            List<StartupItem> r = new List<StartupItem>();
            FromKey("HKCU", Run, Ok + "Run", r);
            FromKey("HKLM", Run, Ok + "Run", r);
            FromKey("HKLM", Run32, Ok + "Run32", r);
            FromFolder("HKCU", Environment.GetFolderPath(Environment.SpecialFolder.Startup), r);
            FromFolder("HKLM", Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), r);
            foreach (StartupItem i in r)
            {
                i.On = IsOn(Reg.Get(i.Hive, i.ApprovedKey, i.Name));
                Describe(i);
            }
            return r.OrderByDescending(x => x.On).ThenBy(x => x.Name).ToList();
        }

        static void FromKey(string hive, string path, string ok, List<StartupItem> r)
        {
            using (RegistryKey k = Reg.Open(hive, path, false))
            {
                if (k == null) return;
                foreach (string n in k.GetValueNames())
                    if (n != "") r.Add(new StartupItem { Name = n, Command = (k.GetValue(n) ?? "").ToString(), Hive = hive, ApprovedKey = ok, Where = hive == "HKCU" ? "Just you" : "All users" });
            }
        }

        static void FromFolder(string hive, string dir, List<StartupItem> r)
        {
            if (!Directory.Exists(dir)) return;
            foreach (string f in Directory.GetFiles(dir))
                if (!f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase))
                    r.Add(new StartupItem { Name = Path.GetFileName(f), Command = f, Hive = hive, ApprovedKey = Ok + "StartupFolder", Where = "Startup folder" });
        }

        // Same switch that Task Manager uses. An even first number means on.
        public static bool IsOn(string state)
        {
            if (!state.StartsWith("binary:")) return true;
            byte[] b = Convert.FromBase64String(state.Substring(7));
            return b.Length == 0 || b[0] % 2 == 0;
        }

        public static void Turn(StartupItem i, bool on)
        {
            byte[] b = new byte[12];
            b[0] = (byte)(on ? 2 : 3);
            if (!on) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(b, 4);
            Journal.Apply("Startup " + (on ? "on: " : "off: ") + i.Name, "startup", new List<Op> { Op.R(i.Hive, i.ApprovedKey, i.Name, "binary:" + Convert.ToBase64String(b)) });
        }
    }

    // ---------- services ----------

    class ServiceInfo { public string Name, Title, What, Advice, Normal, Start; public bool Running; }

    static class ServiceList
    {
        // service, title, what it is, advice, Windows default
        static readonly string[][] Catalog =
        {
            new[] { "DiagTrack", "Usage data (telemetry)", "Sends usage data to Microsoft.", "Safe to turn off.", "auto" },
            new[] { "dmwappushservice", "Push message routing", "Helps send usage data.", "Safe to turn off.", "manual" },
            new[] { "MapsBroker", "Offline maps", "Updates maps you downloaded.", "Safe to turn off if you do not use Maps.", "delayed" },
            new[] { "RetailDemo", "Store demo mode", "For PCs on show in a shop.", "Safe to turn off.", "manual" },
            new[] { "Fax", "Fax", "Sends faxes.", "Safe to turn off.", "manual" },
            new[] { "RemoteRegistry", "Remote registry", "Lets other PCs change your settings.", "Best left off.", "disabled" },
            new[] { "RemoteAccess", "Remote routing", "Turns the PC into a router.", "Best left off.", "disabled" },
            new[] { "wisvc", "Windows Insider", "For test versions of Windows.", "Safe to turn off if you are not an Insider.", "manual" },
            new[] { "PhoneSvc", "Phone service", "Runs phone calls on the PC.", "Safe to turn off.", "manual" },
            new[] { "lfsvc", "Location", "Tells apps where you are.", "Off breaks Find My Device and local weather.", "manual" },
            new[] { "WbioSrvc", "Fingerprint and face login", "Runs Windows Hello.", "Do not turn off if you log in with face or finger.", "auto" },
            new[] { "TabletInputService", "Touch keyboard", "Touch keyboard and emoji panel.", "Leave on. Off can break typing in some apps.", "manual" },
            new[] { "WSearch", "Search index", "Makes Start search fast.", "Leave on. Game Mode can pause it for you.", "delayed" },
            new[] { "SysMain", "SysMain", "Loads apps early and runs memory compression.", "KEEP ON. Off can cause stutter when memory gets full.", "auto" }
        };

        public static List<ServiceInfo> List()
        {
            List<ServiceInfo> r = new List<ServiceInfo>();
            foreach (string[] c in Catalog)
                if (Svc.Exists(c[0]))
                    r.Add(new ServiceInfo { Name = c[0], Title = c[1], What = c[2], Advice = c[3], Normal = c[4], Start = Svc.StartType(c[0]), Running = Svc.Running(c[0]) });
            return r;
        }

        public static void Turn(ServiceInfo s, bool on)
        {
            string to = on ? (s.Normal == "disabled" ? "manual" : s.Normal) : "disabled";
            Journal.Apply("Service " + (on ? "on: " : "off: ") + s.Title, "service", new List<Op> { new Op("service", s.Name, to) });
        }
    }

    // ---------- programs and Store apps ----------

    class Program2 { public string Name, Publisher, Version, Uninstall; public long Bytes; public bool Keep; }

    static class Programs
    {
        public static List<Program2> List()
        {
            List<Program2> r = new List<Program2>();
            const string u = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", u32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";
            foreach (string[] h in new[] { new[] { "HKLM", u }, new[] { "HKLM", u32 }, new[] { "HKCU", u } })
                using (RegistryKey k = Reg.Open(h[0], h[1], false))
                {
                    if (k == null) continue;
                    foreach (string n in k.GetSubKeyNames())
                        using (RegistryKey s = k.OpenSubKey(n))
                        {
                            if (s == null) continue;
                            string name = Str(s, "DisplayName"), un = Str(s, "UninstallString");
                            if (name == "" || un == "" || Str(s, "SystemComponent") == "1" || Str(s, "ParentKeyName") != "") continue;
                            long kb;
                            long.TryParse(Str(s, "EstimatedSize"), out kb);
                            r.Add(new Program2 { Name = name, Publisher = Str(s, "Publisher"), Version = Str(s, "DisplayVersion"), Uninstall = un, Bytes = kb * 1024, Keep = Redline.Keep.ProtectsProgram(name) });
                        }
                }
            return r.GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static string Str(RegistryKey k, string n) { object v = k.GetValue(n); return v == null ? "" : v.ToString().Trim(); }

        // Opens the program's own uninstaller. It asks its own questions.
        public static void Uninstall(Program2 p)
        {
            if (p.Keep) throw new InvalidOperationException("That program is on your keep list.");
            string cmd = p.Uninstall;
            if (RegClean.Gone(RegClean.Target(cmd))) throw new InvalidOperationException("Its uninstaller is gone, so there is nothing to open. Look for it in CLEAN, REGISTRY.");
            if (cmd.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0) cmd = cmd.Replace("/I{", "/X{").Replace("/i{", "/X{");
            else if (!cmd.StartsWith("\""))
            {
                string exe = RegClean.Target(cmd);
                if (exe != null && exe.Contains(" ")) cmd = "\"" + exe + "\"" + cmd.Substring(Math.Min(cmd.Length, exe.Length));
            }
            Process.Start(new ProcessStartInfo(Paths.Sys("cmd.exe"), "/s /c \"" + cmd + "\"") { UseShellExecute = false, CreateNoWindow = true });
            Journal.Note("Opened uninstaller: " + p.Name, "To get it back, install it again.");
        }
    }

    class StoreApp { public string Id, Name, What, Full; }

    static class StoreApps
    {
        // Only extras are on this list. Nothing Windows or your games need.
        static readonly string[][] Catalog =
        {
            new[] { "Clipchamp.Clipchamp", "Clipchamp", "Microsoft's video editor." },
            new[] { "Microsoft.BingNews", "News", "News app with ads." },
            new[] { "Microsoft.BingWeather", "Weather", "Weather app." },
            new[] { "Microsoft.BingSearch", "Bing search", "Puts Bing in Start search." },
            new[] { "Microsoft.MicrosoftSolitaireCollection", "Solitaire", "Card games with ads." },
            new[] { "Microsoft.GetHelp", "Get Help", "Microsoft help chat. Some Windows fixers open in it." },
            new[] { "Microsoft.Getstarted", "Tips", "Windows tips." },
            new[] { "Microsoft.MicrosoftOfficeHub", "Office hub", "A page that sells Office. Not Office itself." },
            new[] { "Microsoft.PowerAutomateDesktop", "Power Automate", "Makes office robots. Most people never use it." },
            new[] { "Microsoft.Todos", "To Do", "Microsoft's to-do list." },
            new[] { "Microsoft.People", "People", "Old contacts app." },
            new[] { "Microsoft.WindowsFeedbackHub", "Feedback Hub", "Sends feedback to Microsoft." },
            new[] { "Microsoft.WindowsMaps", "Maps", "Microsoft's old maps app." },
            new[] { "Microsoft.YourPhone", "Phone Link", "Links your phone to the PC." },
            new[] { "Microsoft.MixedReality.Portal", "Mixed Reality", "For old VR headsets." },
            new[] { "Microsoft.Microsoft3DViewer", "3D Viewer", "Opens 3D models." },
            new[] { "Microsoft.SkypeApp", "Skype", "Skype has shut down." },
            new[] { "Microsoft.ZuneVideo", "Movies & TV", "Old video player." },
            new[] { "Microsoft.Windows.DevHome", "Dev Home", "For programmers." },
            new[] { "Microsoft.Copilot", "Copilot", "Microsoft's AI chat." },
            new[] { "Microsoft.OutlookForWindows", "New Outlook", "Microsoft's mail app." },
            new[] { "MSTeams", "Teams", "Microsoft's work chat." },
            new[] { "MicrosoftCorporationII.QuickAssist", "Quick Assist", "Lets a helper see your screen. Scammers like it too." },
            new[] { "7EE7776C.LinkedInforWindows", "LinkedIn", "LinkedIn app." }
        };

        public static List<StoreApp> List()
        {
            RunResult p = Util.PowerShell("Get-AppxPackage | ForEach-Object { $_.Name + '|' + $_.PackageFullName }", 60000);
            if (!p.Ok) throw new InvalidOperationException("Could not read the Store apps. " + p.Out);
            List<StoreApp> r = new List<StoreApp>();
            foreach (string line in p.Out.Split('\n'))
            {
                string[] a = line.Trim().Split('|');
                if (a.Length != 2) continue;
                foreach (string[] c in Catalog)
                    if (c[0].Equals(a[0], StringComparison.OrdinalIgnoreCase)) r.Add(new StoreApp { Id = c[0], Name = c[1], What = c[2], Full = a[1] });
            }
            return r.OrderBy(x => x.Name).ToList();
        }

        public static void Remove(StoreApp a)
        {
            string full = a.Full.Replace("'", "''");
            RunResult r = Util.PowerShell("$ErrorActionPreference='Stop'; Remove-AppxPackage -Package '" + full + "'; if (Get-AppxPackage | Where-Object { $_.PackageFullName -eq '" + full + "' }) { throw 'It is still installed.' }", 180000);
            if (!r.Ok) throw new InvalidOperationException("Windows would not remove " + a.Name + ". " + r.Out);
            Journal.Note("Removed Store app: " + a.Name, "To get it back, search \"" + a.Name + "\" in the Microsoft Store.");
        }
    }

    // ---------- game mode ----------

    class SessionData
    {
        public bool Active;
        public string PlanChange;          // id in the undo list
        public bool SearchPaused;
        public List<string> Closed = new List<string>();
        public DateTime Started;
    }

    static class GameMode
    {
        // app, what it is
        public static readonly string[][] Background =
        {
            new[] { "OneDrive", "OneDrive (file backup)" }, new[] { "PhoneExperienceHost", "Phone Link" }, new[] { "ms-teams", "Teams" }, new[] { "Teams", "Teams (old)" },
            new[] { "slack", "Slack" }, new[] { "Zoom", "Zoom" }, new[] { "Spotify", "Spotify" }, new[] { "Dropbox", "Dropbox (file backup)" }, new[] { "GoogleDriveFS", "Google Drive (file backup)" },
            new[] { "CCLibrary", "Adobe helper" }, new[] { "CCXProcess", "Adobe helper" }, new[] { "Skype", "Skype" }
        };

        public static readonly string[] BuiltIn =
        {
            "cs2", "csgo", "FortniteClient-Win64-Shipping", "VALORANT-Win64-Shipping", "RustClient", "r5apex", "r5apex_dx12", "RainbowSix", "RainbowSix_DX11", "GTA5", "GTA5_Enhanced",
            "RobloxPlayerBeta", "Cyberpunk2077", "eldenring", "RocketLeague", "Overwatch", "dota2", "RDR2", "DetroitBecomeHuman", "Minecraft.Windows", "javaw"
        };

        static SessionData data;
        public static SessionData Now { get { if (data == null) data = Store.Load<SessionData>("session.json"); return data; } }
        static void Save() { Store.Save("session.json", Now); }

        public static IEnumerable<string> Games { get { return BuiltIn.Concat(Settings.Current.Games).Distinct(StringComparer.OrdinalIgnoreCase); } }

        public static List<string> RunningGames()
        {
            HashSet<string> names = new HashSet<string>(Games, StringComparer.OrdinalIgnoreCase);
            List<string> r = new List<string>();
            foreach (Process p in Process.GetProcesses())
                using (p) if (names.Contains(p.ProcessName) && !r.Contains(p.ProcessName)) r.Add(p.ProcessName);
            return r;
        }

        public static List<string[]> RunningBackground()
        {
            return Background.Where(b => Util.AnyRunning(new[] { b[0] })).ToList();
        }

        public static List<string> Start(List<string> close)
        {
            List<string> did = new List<string>();
            if (Now.Active) return did;
            Now.Active = true;
            Now.Started = DateTime.UtcNow;
            Now.PlanChange = null;
            Now.SearchPaused = false;
            Now.Closed = new List<string>();
            Save();

            // Some PCs have no High Performance plan. The rest of Game Mode still works there.
            try
            {
                Change c = Journal.Apply("Game Mode: High Performance plan", "session", new List<Op> { new Op("powerplan", "", Power.High) });
                if (c != null) { Now.PlanChange = c.Id; Save(); did.Add("High Performance power plan is on."); }
                else did.Add("High Performance was already on.");
            }
            catch (InvalidOperationException) { did.Add("This PC would not take the High Performance plan, so it was left alone."); }

            if (Settings.Current.GamePausesSearch && Svc.Running("WSearch"))
            {
                Now.SearchPaused = true;
                Save();
                try { Svc.Stop("WSearch"); did.Add("Search indexing is paused."); }
                catch (InvalidOperationException) { did.Add("Search indexing would not pause."); }
            }
            foreach (string name in close)
            {
                string path = null;
                foreach (Process p in Process.GetProcessesByName(name))
                    using (p)
                    {
                        try { if (path == null) path = p.MainModule.FileName; } catch (Win32Exception) { } catch (InvalidOperationException) { }
                        try { p.Kill(); p.WaitForExit(3000); } catch (Win32Exception) { } catch (InvalidOperationException) { }
                    }
                if (path != null) Now.Closed.Add(path);
                Save();
                did.Add("Closed " + name + ".");
            }
            if (Settings.Current.GamePriority) did.AddRange(Boost());
            Log.Write("Game Mode on");
            return did;
        }

        // What the every-5-seconds check should do: 1 turn on, -1 turn off, 0 nothing.
        // "held" means the person turned it off by hand, so it stays off until the game closes.
        public static int Next(bool game, bool on, ref bool byApp, ref bool held, ref int quiet)
        {
            if (!game) held = false;
            if (game && !on && !held) { byApp = true; quiet = 0; return 1; }
            if (!game && on && byApp) { if (++quiet >= 2) { byApp = false; return -1; } }
            else quiet = 0;
            return 0;
        }

        // A small push only. "High" can starve your mic and mouse.
        public static List<string> Boost()
        {
            List<string> did = new List<string>();
            HashSet<string> names = new HashSet<string>(Games, StringComparer.OrdinalIgnoreCase);
            foreach (Process p in Process.GetProcesses())
                using (p)
                {
                    if (!names.Contains(p.ProcessName)) continue;
                    try
                    {
                        if (p.PriorityClass == ProcessPriorityClass.Normal) p.PriorityClass = ProcessPriorityClass.AboveNormal;
                        did.Add(p.ProcessName + " goes first for the processor.");
                    }
                    catch (Win32Exception) { did.Add(p.ProcessName + " is guarded by its anti-cheat, so it was left alone."); }
                    catch (InvalidOperationException) { }
                }
            return did;
        }

        public static List<string> Stop(bool reopen)
        {
            List<string> did = new List<string>();
            if (!Now.Active) return did;
            if (Now.PlanChange != null)
            {
                // If the plan was changed by hand in the meantime, leave it. Never trap the user in Game Mode.
                try { Journal.Undo(Now.PlanChange); did.Add("Power plan is back to " + Power.Name(Power.Active()) + "."); }
                catch (InvalidOperationException e) { did.Add("Power plan was left alone. " + e.Message); }
                Now.PlanChange = null;
                Save();
            }
            if (Now.SearchPaused)
            {
                // If it cannot start, say so and move on. Game Mode must always be able to turn off.
                try { Svc.Start("WSearch"); did.Add("Search indexing is back on."); }
                catch (InvalidOperationException) { did.Add("Search indexing did not start again. A restart of the PC fixes that, unless it is turned off in SERVICES."); }
                Now.SearchPaused = false;
                Save();
            }
            foreach (Process p in Process.GetProcesses())
                using (p)
                    if (Games.Contains(p.ProcessName, StringComparer.OrdinalIgnoreCase))
                    {
                        try { if (p.PriorityClass == ProcessPriorityClass.AboveNormal) p.PriorityClass = ProcessPriorityClass.Normal; }
                        catch (Win32Exception) { }
                        catch (InvalidOperationException) { }
                    }
            if (reopen)
                foreach (string f in Now.Closed)
                    if (File.Exists(f)) { Util.OpenAsUser(f); did.Add("Opened " + Path.GetFileNameWithoutExtension(f) + " again."); }
            Now.Closed = new List<string>();
            Now.Active = false;
            Save();
            Log.Write("Game Mode off");
            return did;
        }
    }

    static class RamTrim
    {
        static readonly HashSet<string> Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "System", "Idle", "csrss", "smss", "wininit", "services", "lsass", "svchost", "fontdrvhost", "dwm", "explorer", "Memory Compression", "Secure System", "Registry",
            "obs64", "audiodg", "vgc", "MsMpEng"
        };

        public static string Do()
        {
            HashSet<string> games = new HashSet<string>(GameMode.Games, StringComparer.OrdinalIgnoreCase);
            Native.MemStatus a = new Native.MemStatus(), b = new Native.MemStatus();
            Native.GlobalMemoryStatusEx(a);
            int n = 0;
            foreach (Process p in Process.GetProcesses())
                using (p)
                {
                    if (Skip.Contains(p.ProcessName) || games.Contains(p.ProcessName)) continue;
                    try { if (Native.EmptyWorkingSet(p.Handle)) n++; }
                    catch (Win32Exception) { }
                    catch (InvalidOperationException) { }
                }
            Thread.Sleep(600);
            Native.GlobalMemoryStatusEx(b);
            long gain = (long)b.AvailPhys - (long)a.AvailPhys;
            Settings.Current.LastTrim = DateTime.Now.ToString("g");
            Settings.Save();
            Log.Write("RAM trim " + Util.Size(Math.Max(0, gain)));
            return "Free memory went from " + Util.Size((long)a.AvailPhys) + " to " + Util.Size((long)b.AvailPhys) + ". Apps will take some of it back when you use them.";
        }
    }

    // ---------- internet ----------

    class NetResult
    {
        public double RouterMs = -1, RouterLoss, NetMs = -1, NetLoss, Jitter, BusyMs = -1, Down, Up;
        public long Used;
        public string Router = "";

        public string Verdict()
        {
            if (NetMs < 0) return "No answer from the internet. Check your cable or router.";
            // Some routers never answer, and one lost ping out of 25 happens. Neither one proves a problem.
            if (RouterMs >= 0 && RouterLoss > 5) return "Your PC is losing data on the way to your own router. Check the cable or wifi first.";
            if (NetLoss > 5) return RouterMs >= 0 ? "Your side is fine. Data is getting lost after your router." : "Data is getting lost. Your router does not answer tests, so we cannot say where.";
            if (BusyMs >= 0 && BusyMs - NetMs > 60) return "Big lag when the internet is busy. Downloads will hurt your game. Pause them while you play.";
            if (NetMs > 80) return "High delay. Fast shooters will feel late.";
            if (Jitter > 10) return "The delay jumps around. You may feel small lag spikes.";
            return "Good for online games.";
        }

        public string Grade()
        {
            if (BusyMs < 0) return "?";
            double d = BusyMs - NetMs;
            return d < 10 ? "A" : d < 30 ? "B" : d < 60 ? "C" : d < 150 ? "D" : "F";
        }
    }

    static class NetTest
    {
        const string DownUrl = "https://speed.cloudflare.com/__down?bytes=25000000";
        const string UpUrl = "https://speed.cloudflare.com/__up";

        static string Gateway()
        {
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (GatewayIPAddressInformation g in n.GetIPProperties().GatewayAddresses)
                    if (g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)) return g.Address.ToString();
            }
            return null;
        }

        static async Task<List<double>> Pings(string host, int count, int gapMs, CancellationToken ct)
        {
            List<double> r = new List<double>();
            for (int i = 0; i < count; i++)
            {
                ct.ThrowIfCancellationRequested();
                double ms = -1;
                using (Ping p = new Ping())
                {
                    try
                    {
                        PingReply a = await p.SendPingAsync(host, 1500);
                        if (a.Status == IPStatus.Success) ms = a.RoundtripTime;
                    }
                    catch (PingException) { }
                }
                r.Add(ms);
                await Task.Delay(gapMs, ct);
            }
            return r;
        }

        static double Mid(List<double> v)
        {
            List<double> ok = v.Where(x => x >= 0).OrderBy(x => x).ToList();
            return ok.Count == 0 ? -1 : ok[ok.Count / 2];
        }

        static double Loss(List<double> v) { return v.Count == 0 ? 0 : 100.0 * v.Count(x => x < 0) / v.Count; }

        public static async Task<NetResult> Run(Action<string> say, CancellationToken ct)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            ServicePointManager.DefaultConnectionLimit = 16;
            NetResult r = new NetResult();
            say("Checking your router and the internet...");
            r.Router = Gateway();
            Task<List<double>> router = r.Router == null ? Task.FromResult(new List<double>()) : Pings(r.Router, 25, 120, ct);
            Task<List<double>> net = Pings("1.1.1.1", 25, 120, ct);
            List<double> rp = await router, np = await net;
            r.RouterMs = Mid(rp);
            r.RouterLoss = Loss(rp);
            r.NetMs = Mid(np);
            r.NetLoss = Loss(np);
            List<double> ok = np.Where(x => x >= 0).ToList();
            for (int i = 1; i < ok.Count; i++) r.Jitter += Math.Abs(ok[i] - ok[i - 1]) / (ok.Count - 1);
            if (r.NetMs < 0) return r;

            say("Testing download...");
            Task<List<double>> busy = Pings("1.1.1.1", 24, 200, ct);
            Tuple<double, long> d = await Pump(true, 6, ct);
            r.BusyMs = Mid(await busy);
            say("Testing upload...");
            Tuple<double, long> u = await Pump(false, 6, ct);
            r.Down = d.Item1;
            r.Up = u.Item1;
            r.Used = d.Item2 + u.Item2;
            return r;
        }

        // 4 at once for a few seconds. The first second is warm-up and is not counted.
        static async Task<Tuple<double, long>> Pump(bool down, int seconds, CancellationToken ct)
        {
            long total = 0;
            Stopwatch w = Stopwatch.StartNew();
            using (CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                List<Task> jobs = new List<Task>();
                for (int i = 0; i < 4; i++)
                    jobs.Add(Task.Run(delegate
                    {
                        byte[] buf = new byte[65536];
                        while (!stop.IsCancellationRequested && w.ElapsedMilliseconds < seconds * 1000)
                        {
                            HttpWebRequest q = (HttpWebRequest)WebRequest.Create(down ? DownUrl : UpUrl);
                            q.UserAgent = "Mozilla/5.0";
                            q.Timeout = 8000;
                            q.ReadWriteTimeout = 8000;
                            q.Proxy = null;
                            if (down)
                            {
                                using (WebResponse a = q.GetResponse())
                                using (Stream s = a.GetResponseStream())
                                {
                                    int n;
                                    while (w.ElapsedMilliseconds < seconds * 1000 && !stop.IsCancellationRequested && (n = s.Read(buf, 0, buf.Length)) > 0) Interlocked.Add(ref total, n);
                                    q.Abort();
                                }
                            }
                            else
                            {
                                q.Method = "POST";
                                q.ContentType = "application/octet-stream";
                                q.AllowWriteStreamBuffering = false;
                                q.ContentLength = 4194304;
                                using (Stream s = q.GetRequestStream())
                                    for (int k = 0; k < 64; k++) { s.Write(buf, 0, buf.Length); Interlocked.Add(ref total, buf.Length); }
                                using (q.GetResponse()) { }
                            }
                        }
                    }));
                Task all = Task.WhenAll(jobs);
                await Task.WhenAny(all, Task.Delay(1000, ct));
                long mark = Interlocked.Read(ref total);
                double from = w.Elapsed.TotalSeconds;
                await Task.WhenAny(all, Task.Delay((seconds - 1) * 1000, ct));
                long end = Interlocked.Read(ref total);
                double took = w.Elapsed.TotalSeconds - from;
                try { await all; }
                catch (WebException) { if (end == 0) throw; }
                catch (IOException) { if (end == 0) throw; }
                return Tuple.Create(took <= 0 ? 0 : (end - mark) * 8 / took / 1e6, Interlocked.Read(ref total));
            }
        }
    }

    // ---------- hardware ----------

    class Spec { public string Name, Value, Tip; public bool Warn; }

    static class Hardware
    {
        static List<ManagementObject> Q(string sql, string scope)
        {
            using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, sql))
                return s.Get().Cast<ManagementObject>().ToList();
        }

        static string V(ManagementObject o, string p) { object v = o[p]; return v == null ? "" : v.ToString().Trim(); }

        public static List<Spec> Read()
        {
            List<Spec> r = new List<Spec>();
            Try(r, "Processor", delegate
            {
                ManagementObject c = Q("SELECT Name,NumberOfCores,NumberOfLogicalProcessors FROM Win32_Processor", @"root\cimv2")[0];
                r.Add(new Spec { Name = "Processor", Value = V(c, "Name"), Tip = V(c, "NumberOfCores") + " cores, " + V(c, "NumberOfLogicalProcessors") + " threads" });
            });
            Try(r, "Motherboard", delegate
            {
                ManagementObject b = Q("SELECT Manufacturer,Product FROM Win32_BaseBoard", @"root\cimv2")[0];
                ManagementObject f = Q("SELECT SMBIOSBIOSVersion FROM Win32_BIOS", @"root\cimv2")[0];
                r.Add(new Spec { Name = "Motherboard", Value = V(b, "Manufacturer") + " " + V(b, "Product"), Tip = "BIOS version " + V(f, "SMBIOSBIOSVersion") });
            });
            Try(r, "Memory", delegate
            {
                List<ManagementObject> m = Q("SELECT Capacity,Speed,ConfiguredClockSpeed FROM Win32_PhysicalMemory", @"root\cimv2");
                long total = m.Sum(x => long.Parse(V(x, "Capacity")));
                int rated = m.Max(x => ToInt(V(x, "Speed"))), runs = m.Min(x => ToInt(V(x, "ConfiguredClockSpeed")));
                bool slow = runs > 0 && rated > runs + 50;
                string tip = slow ? "The sticks can do " + rated + ". Turn on EXPO or XMP in the BIOS." : "Running at the speed the sticks report.";
                if (m.Count == 1) tip += " Only 1 stick, so memory runs at half width. Two matching sticks help games.";
                r.Add(new Spec { Name = "Memory", Value = Util.Size(total) + ", " + m.Count + (m.Count == 1 ? " stick" : " sticks") + ", " + runs + " MT/s", Tip = tip, Warn = slow || m.Count == 1 });
            });
            Try(r, "Graphics card", delegate
            {
                foreach (ManagementObject g in Q("SELECT Name,DriverVersion FROM Win32_VideoController", @"root\cimv2"))
                {
                    string n = V(g, "Name");
                    if (n == "" || n.Contains("Basic") || n.Contains("Remote")) continue;
                    string d = V(g, "DriverVersion");
                    if (n.Contains("NVIDIA"))
                    {
                        string x = d.Replace(".", "");
                        if (x.Length >= 5) { x = x.Substring(x.Length - 5); d = x.Substring(0, 3) + "." + x.Substring(3); }
                    }
                    r.Add(new Spec { Name = "Graphics card", Value = n, Tip = "Driver " + d });
                }
                string bar = Nvml.BigBar();
                r.Add(new Spec { Name = "Resizable BAR", Value = bar, Warn = bar == "Off", Tip = bar == "Off" ? "A BIOS switch that gives a few more FPS in some games." : "Lets the processor use all of the card's memory at once." });
                r.Add(new Spec { Name = "Graphics card slot", Value = Nvml.Lanes(), Tip = "The two numbers should match." });
            });
            Try(r, "Drives", delegate
            {
                foreach (ManagementObject d in Q("SELECT FriendlyName,MediaType,BusType,HealthStatus,Size FROM MSFT_PhysicalDisk", @"root\microsoft\windows\storage"))
                {
                    string media = V(d, "MediaType"), bus = V(d, "BusType"), h = V(d, "HealthStatus");
                    string kind = bus == "17" ? "NVMe SSD" : bus == "7" ? "USB drive" : media == "4" ? "SATA SSD" : media == "3" ? "Hard drive" : "Drive";
                    r.Add(new Spec { Name = kind, Value = V(d, "FriendlyName") + ", " + Util.Size(long.Parse(V(d, "Size"))), Tip = h == "0" ? "Windows says it is healthy." : "Windows sees a problem. Back up your files.", Warn = h != "0" });
                }
            });
            Try(r, "Windows", delegate
            {
                ManagementObject o = Q("SELECT Caption,BuildNumber,LastBootUpTime FROM Win32_OperatingSystem", @"root\cimv2")[0];
                TimeSpan up = DateTime.Now - ManagementDateTimeConverter.ToDateTime(V(o, "LastBootUpTime"));
                r.Add(new Spec { Name = "Windows", Value = V(o, "Caption").Replace("Microsoft ", "") + " build " + V(o, "BuildNumber"), Tip = "On for " + (int)up.TotalDays + " days, " + up.Hours + " hours." + (up.TotalDays > 7 ? " A restart can clear up slowdowns." : ""), Warn = up.TotalDays > 7 });
            });
            Try(r, "Power plan", delegate { r.Add(new Spec { Name = "Power plan", Value = Power.Name(Power.Active()), Tip = "Change it on the TWEAKS page." }); });
            Try(r, "Secure Boot", delegate
            {
                bool on = Reg.Get("HKLM", @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled") == "dword:1";
                r.Add(new Spec { Name = "Secure Boot", Value = on ? "On" : "Off", Tip = "Some games need it on, like Valorant and Battlefield.", Warn = !on });
            });
            r.Add(new Spec { Name = "Processor heat", Value = "Not shown", Tip = "Reading it needs a deep system driver. Those are a security risk, so we left it out. Use MSI Afterburner." });
            return r;
        }

        static int ToInt(string s) { int v; int.TryParse(s, out v); return v; }

        static void Try(List<Spec> r, string name, Action a)
        {
            try { a(); }
            catch (Exception e) { r.Add(new Spec { Name = name, Value = "Could not read", Tip = e.Message }); }
        }
    }

    static class RestorePoint
    {
        static uint Newest()
        {
            using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\default", "SELECT SequenceNumber FROM SystemRestore"))
                return s.Get().Cast<ManagementObject>().Select(o => Convert.ToUInt32(o["SequenceNumber"])).DefaultIfEmpty(0u).Max();
        }

        // Says it worked only after Windows shows a new one.
        public static string Make()
        {
            uint before = Newest();
            RunResult r = Util.PowerShell("$ErrorActionPreference='Stop'; Checkpoint-Computer -Description 'ClearC Redline' -RestorePointType MODIFY_SETTINGS", 180000);
            uint after = Newest();
            if (after > before) { Log.Write("Restore point " + after); return "Done. Restore point " + after + " is saved."; }
            if (!r.Ok) return "Windows did not make one. " + r.Out;
            return "No new one was made. Windows only allows one every 24 hours. Your last one is number " + before + ".";
        }
    }

    // ---------- safety look ----------

    static class SafetyLook
    {
        public static List<Spec> Read()
        {
            List<Spec> r = new List<Spec>();
            RunResult d = Util.PowerShell("$s=Get-MpComputerStatus -ErrorAction Stop; \"$($s.AntivirusEnabled)|$($s.RealTimeProtectionEnabled)|$($s.AntivirusSignatureAge)|$($s.IsTamperProtected)\"", 60000);
            string[] a = d.Out.Split('|');
            if (d.Ok && a.Length == 4)
            {
                bool on = a[0] == "True" && a[1] == "True";
                r.Add(new Spec { Name = "Defender", Value = on ? "On" : "OFF", Warn = !on, Tip = on ? "Virus list is " + a[2] + " days old." : "Turn it on in Windows Security, unless you use another antivirus." });
                r.Add(new Spec { Name = "Tamper protection", Value = a[3].Trim() == "True" ? "On" : "Off", Warn = a[3].Trim() != "True", Tip = "Stops programs from turning Defender off." });
            }
            else r.Add(new Spec { Name = "Defender", Value = "Could not read", Tip = "Open Windows Security to check.", Warn = true });

            RunResult f = Util.PowerShell("(Get-NetFirewallProfile -ErrorAction Stop | Where-Object { -not $_.Enabled }).Name -join ', '", 60000);
            r.Add(new Spec { Name = "Firewall", Value = !f.Ok ? "Could not read" : f.Out == "" ? "On" : "Off for: " + f.Out, Warn = !f.Ok || f.Out != "", Tip = "Blocks strangers from reaching your PC." });

            bool vbs = false;
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\Microsoft\Windows\DeviceGuard", "SELECT SecurityServicesRunning FROM Win32_DeviceGuard"))
                    foreach (ManagementObject o in s.Get()) vbs = ((uint[])o["SecurityServicesRunning"]).Contains(2u);
                r.Add(new Spec { Name = "Memory integrity", Value = vbs ? "On" : "Off", Tip = "Extra wall against hackers. Can cost some FPS. This app never changes it." });
            }
            catch (ManagementException) { r.Add(new Spec { Name = "Memory integrity", Value = "Could not read", Tip = "Look in Windows Security, Device security." }); }

            // Same name check the first ClearC had. A name proves nothing, so it only says "look".
            List<string> odd = new List<string>();
            foreach (Process p in Process.GetProcesses())
                using (p) if (new[] { "miner", "keylog", "stealer", "hacktool" }.Any(w => p.ProcessName.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) && !odd.Contains(p.ProcessName)) odd.Add(p.ProcessName);
            r.Add(new Spec { Name = "Odd app names", Value = odd.Count == 0 ? "None open now" : string.Join(", ", odd), Warn = odd.Count > 0, Tip = "Only checks names. It does not prove an app is good or bad." });

            foreach (StartupItem i in Startup.List().Where(x => x.On))
            {
                string p = RegClean.Target(i.Command);
                if (p != null && (Keep.IsUnder(p, Path.Combine(Paths.Local, "Temp")) || Keep.IsUnder(p, Path.Combine(Paths.Windows, "Temp"))))
                    r.Add(new Spec { Name = "Odd startup app", Value = i.Name, Warn = true, Tip = "It runs from a temp folder. Normal apps do not. " + p });
            }
            return r;
        }
    }

    // ---------- score ----------

    class ScoreLine { public string Text, Page; public int Lost; }

    static class Score
    {
        public static List<ScoreLine> Check(long junk, int startups, int old)
        {
            List<ScoreLine> r = new List<ScoreLine>();
            if (junk > 5L << 30) r.Add(new ScoreLine { Lost = 15, Page = "clean", Text = "More than 5 GB of junk" });
            else if (junk > 1L << 30) r.Add(new ScoreLine { Lost = 7, Page = "clean", Text = "More than 1 GB of junk" });
            DriveInfo c = new DriveInfo(Paths.SystemDrive);
            double free = 100.0 * c.AvailableFreeSpace / c.TotalSize;
            if (free < 10) r.Add(new ScoreLine { Lost = 20, Page = "space", Text = "Windows drive is almost full" });
            else if (free < 20) r.Add(new ScoreLine { Lost = 8, Page = "space", Text = "Windows drive is getting full" });
            Native.MemStatus m = new Native.MemStatus();
            if (Native.GlobalMemoryStatusEx(m) && m.Load > 85) r.Add(new ScoreLine { Lost = 15, Page = "game", Text = "Memory is " + m.Load + "% full right now" });
            if (startups > 12) r.Add(new ScoreLine { Lost = 12, Page = "apps", Text = startups + " apps start with Windows" });
            else if (startups > 7) r.Add(new ScoreLine { Lost = 6, Page = "apps", Text = startups + " apps start with Windows" });
            if (old > 0) r.Add(new ScoreLine { Lost = Math.Min(20, old * 3), Page = "tweaks", Text = old + " old tweak settings left behind" });
            if (!Tweaks.All.First(t => t.Id == "gamedvr").IsOn()) r.Add(new ScoreLine { Lost = 5, Page = "tweaks", Text = "Xbox background recording is on" });
            if (!Tweaks.All.First(t => t.Id == "gamemode").IsOn()) r.Add(new ScoreLine { Lost = 5, Page = "tweaks", Text = "Windows Game Mode is off" });
            return r;
        }
    }
}
