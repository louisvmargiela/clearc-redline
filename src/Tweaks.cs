using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using Microsoft.Win32;

namespace Redline
{
    class Tweak
    {
        public string Id, Group, Title;
        public string What;    // what it does, in plain words
        public string Honest;  // what to really expect
        public string Rating;  // REAL, SMALL, DEPENDS, TASTE
        public bool Restart;
        public Func<List<Op>> On;
        public Func<List<Op>> Off; // Windows default. Null when there is no safe default to guess.

        public bool IsOn()
        {
            foreach (Op op in On()) if (!Exec.Matches(op, op.New)) return false;
            return true;
        }

        public string Turn(bool on)
        {
            if (on)
            {
                Change c = Journal.Apply(Title, Id, On());
                return c == null ? "Already on." : "On." + (Restart ? " Restart the PC to finish." : "");
            }
            Change mine = Journal.ActiveFor(Id);
            if (mine != null)
            {
                Journal.Undo(mine.Id);
                return "Put back to how it was." + (Restart ? " Restart the PC to finish." : "");
            }
            if (Off == null) return "This was already set before this app. Pick another power plan to change it.";
            Journal.Apply(Title + " (off)", Id + ".off", Off());
            return "Off. Set to the Windows default." + (Restart ? " Restart the PC to finish." : "");
        }
    }

    static class Tweaks
    {
        const string CU = "HKCU", LM = "HKLM";
        const string Cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
        const string Adv = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        const string SubCpu = "54533251-82be-4824-96c1-47b60b740d00";

        static List<Op> L(params Op[] ops) { return ops.ToList(); }

        static List<Op> CpuOps()
        {
            string s = Power.Active();
            return L(
                new Op("powerval", s + "|" + SubCpu + "|893dee8e-2bef-41e0-89c6-b55d0929964c", "100"),
                new Op("powerval", s + "|" + SubCpu + "|bc5038f7-23e0-4960-96da-33abaf5935ec", "100"),
                new Op("powerval", s + "|" + SubCpu + "|0cc5b647-c1df-4637-891a-dec35c318583", "100"),
                new Op("powerval", s + "|501a4d13-42af-4429-9fd1-a8218c268e20|ee12f906-d277-404b-b6da-e5fa1a576df5", "0"));
        }

        static List<Op> UsbOps(string v)
        {
            return L(new Op("powerval", Power.Active() + "|2a737441-1930-4402-8d77-b2bebba308a3|48e6b7a6-50f5-4782-a5d4-53bb8f07e226", v));
        }

        public static readonly List<Tweak> All = new List<Tweak>
        {
            new Tweak { Id = "gamemode", Group = "GAMING", Title = "Windows Game Mode", Rating = "SMALL",
                What = "Windows puts your game first and holds back updates while you play.",
                Honest = "Fewer random stutters. Not a big FPS jump.",
                On = () => L(Op.R(CU, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", "dword:1"), Op.R(CU, @"Software\Microsoft\GameBar", "AllowAutoGameMode", "dword:1")),
                Off = () => L(Op.R(CU, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", "dword:0")) },
            new Tweak { Id = "gamedvr", Group = "GAMING", Title = "Turn off Xbox background recording", Rating = "REAL",
                What = "Stops Windows from recording your games in the background.",
                Honest = "Helps if it was recording. OBS is not affected.",
                On = () => L(Op.R(CU, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", "dword:0"), Op.R(CU, @"System\GameConfigStore", "GameDVR_Enabled", "dword:0")),
                Off = () => L(Op.R(CU, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", "dword:1"), Op.R(CU, @"System\GameConfigStore", "GameDVR_Enabled", "dword:1")) },
            new Tweak { Id = "hags", Group = "GAMING", Title = "GPU scheduling (HAGS)", Rating = "DEPENDS", Restart = true,
                What = "Lets the graphics card manage its own work list.",
                Honest = "Some games run better, some worse. If a game stutters, turn it off.",
                On = () => L(Op.R(LM, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", "dword:2")),
                Off = () => L(Op.R(LM, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", "dword:1")) },
            new Tweak { Id = "windowed", Group = "GAMING", Title = "Faster borderless games", Rating = "REAL",
                What = "Gives older games in windowed or borderless mode a faster way to draw.",
                Honest = "Less delay in DirectX 10 and 11 games. Does nothing in true fullscreen.",
                On = () => L(new Op("dxflag", "SwapEffectUpgradeEnable", "1")),
                Off = () => L(new Op("dxflag", "SwapEffectUpgradeEnable", "0")) },
            new Tweak { Id = "mouse", Group = "GAMING", Title = "Turn off mouse acceleration", Rating = "TASTE",
                What = "The same hand move always moves the cursor the same distance.",
                Honest = "Good for aim. Many shooters already ignore this setting. Your desktop mouse will feel different.",
                On = () => L(new Op("mouse", "", "0,0,0")),
                Off = () => L(new Op("mouse", "", "6,10,1")) },
            new Tweak { Id = "sticky", Group = "GAMING", Title = "Stop the Sticky Keys pop-up", Rating = "REAL",
                What = "Tapping Shift 5 times will not kick you out of your game.",
                Honest = "No speed change. It just stops an annoying pop-up.",
                On = () => L(Op.R(CU, @"Control Panel\Accessibility\StickyKeys", "Flags", "string:506")),
                Off = () => L(Op.R(CU, @"Control Panel\Accessibility\StickyKeys", "Flags", "string:510")) },

            new Tweak { Id = "powerplan", Group = "POWER", Title = "High Performance power plan", Rating = "SMALL",
                What = "Keeps the processor at high speed instead of slowing down to save power.",
                Honest = "Smoother in some games. Uses more power and runs a bit warmer.",
                On = () => L(new Op("powerplan", "", Power.High)),
                Off = () => L(new Op("powerplan", "", Power.Balanced)) },
            new Tweak { Id = "cpu", Group = "POWER", Title = "Keep every CPU core awake", Rating = "SMALL",
                What = "Sets the processor to 100% and stops cores and the graphics card link from napping.",
                Honest = "High Performance already does most of this. Tiny gain at best, and more heat.",
                On = CpuOps },
            new Tweak { Id = "usb", Group = "POWER", Title = "Stop USB devices from sleeping", Rating = "DEPENDS",
                What = "Windows will not turn off USB ports to save power.",
                Honest = "Can fix a mic, mouse or USB drive that drops out. No FPS change.",
                On = () => UsbOps("0"),
                Off = () => UsbOps("1") },

            new Tweak { Id = "transparency", Group = "WINDOWS", Title = "Turn off see-through effects", Rating = "SMALL",
                What = "Makes the taskbar and menus solid instead of blurry glass.",
                Honest = "Saves a little graphics power on the desktop. Almost nothing in games.",
                On = () => L(Op.R(CU, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", "dword:0")),
                Off = () => L(Op.R(CU, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", "dword:1")) },
            new Tweak { Id = "animations", Group = "WINDOWS", Title = "Turn off window animations", Rating = "TASTE",
                What = "Windows open and close right away, with no slide.",
                Honest = "The PC feels faster. It is not really faster.",
                On = () => L(new Op("animation", "", "0")),
                Off = () => L(new Op("animation", "", "1")) },
            new Tweak { Id = "hibernate", Group = "WINDOWS", Title = "Turn off hibernation", Rating = "DEPENDS",
                What = "Deletes the big file Windows uses to save your session when it hibernates.",
                Honest = "Frees some GB on your Windows drive. Startup can be a bit slower. Sleep still works. No FPS change.",
                On = () => L(new Op("hibernate", "", "0")),
                Off = () => L(new Op("hibernate", "", "1")) },
            new Tweak { Id = "delivery", Group = "WINDOWS", Title = "Stop sharing updates with other PCs", Rating = "REAL",
                What = "Windows can upload its updates to strangers' PCs. This stops that.",
                Honest = "Frees upload speed when it was sharing. Your own updates still work.",
                On = () => L(Op.R(LM, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", "dword:0")),
                Off = () => L(Op.R(LM, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", "none")) },
            new Tweak { Id = "edge", Group = "WINDOWS", Title = "Stop Edge running in the background", Rating = "REAL",
                What = "Edge will not start by itself or stay open after you close it.",
                Honest = "Saves some memory. Edge still works. It opens a bit slower.",
                On = () => L(Op.R(LM, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", "dword:0"), Op.R(LM, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", "dword:0")),
                Off = () => L(Op.R(LM, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", "none"), Op.R(LM, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", "none")) },

            new Tweak { Id = "ads", Group = "ADS AND TRACKING", Title = "Turn off Windows ads and tips", Rating = "REAL",
                What = "No app ads in Start, no tips, and no surprise app installs.",
                Honest = "Less junk. No FPS change.",
                On = () => L(
                    Op.R(CU, Cdm, "SilentInstalledAppsEnabled", "dword:0"), Op.R(CU, Cdm, "SystemPaneSuggestionsEnabled", "dword:0"),
                    Op.R(CU, Cdm, "SoftLandingEnabled", "dword:0"), Op.R(CU, Cdm, "SubscribedContent-338388Enabled", "dword:0"),
                    Op.R(CU, Cdm, "SubscribedContent-338389Enabled", "dword:0"), Op.R(CU, Cdm, "SubscribedContent-338393Enabled", "dword:0"),
                    Op.R(CU, Adv, "Start_IrisRecommendations", "dword:0"), Op.R(CU, Adv, "ShowSyncProviderNotifications", "dword:0")),
                Off = () => L(
                    Op.R(CU, Cdm, "SilentInstalledAppsEnabled", "dword:1"), Op.R(CU, Cdm, "SystemPaneSuggestionsEnabled", "dword:1"),
                    Op.R(CU, Cdm, "SoftLandingEnabled", "dword:1"), Op.R(CU, Cdm, "SubscribedContent-338388Enabled", "dword:1"),
                    Op.R(CU, Cdm, "SubscribedContent-338389Enabled", "dword:1"), Op.R(CU, Cdm, "SubscribedContent-338393Enabled", "dword:1"),
                    Op.R(CU, Adv, "Start_IrisRecommendations", "dword:1"), Op.R(CU, Adv, "ShowSyncProviderNotifications", "dword:1")) },
            new Tweak { Id = "adid", Group = "ADS AND TRACKING", Title = "Turn off the ad ID", Rating = "REAL",
                What = "Apps cannot use a Windows ID to aim ads at you.",
                Honest = "More private. No FPS change.",
                On = () => L(Op.R(CU, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", "dword:0"), Op.R(CU, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", "dword:0")),
                Off = () => L(Op.R(CU, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", "dword:1"), Op.R(CU, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", "dword:1")) },
            new Tweak { Id = "websearch", Group = "ADS AND TRACKING", Title = "No web results in Start search", Rating = "REAL", Restart = true,
                What = "Start search shows only your own apps and files.",
                Honest = "Cleaner search that opens faster. No FPS change.",
                On = () => L(Op.R(CU, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", "dword:1")),
                Off = () => L(Op.R(CU, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", "none")) }
        };

        public class Preset { public string Name, What; public string[] Ids; }

        // Same three as ClearC, minus the parts that did harm or nothing.
        public static readonly Preset[] Presets =
        {
            new Preset { Name = "COMPETITIVE", What = "Lowest delay for shooters.", Ids = new[] { "gamemode", "gamedvr", "windowed", "mouse", "sticky", "powerplan", "delivery", "edge", "transparency" } },
            new Preset { Name = "BALANCED", What = "Quick, and good for every day.", Ids = new[] { "gamemode", "gamedvr", "windowed", "sticky", "delivery", "ads" } },
            new Preset { Name = "QUIET", What = "Light touch only.", Ids = new[] { "gamemode", "ads" } }
        };

        // Popular tweaks this app will not do, and why.
        public static readonly string[][] LeftOut =
        {
            new[] { "Turning off Defender or the firewall", "Opens your PC to hackers. The FPS gain is tiny." },
            new[] { "Turning off memory integrity", "Can add some FPS, but it removes a real security wall. Some anti-cheats want it on." },
            new[] { "Turning off SysMain", "ClearC did this. It also turns off memory compression, which helps a 16 GB PC. So it is only in Services, with a warning." },
            new[] { "Network throttling and SystemResponsiveness", "ClearC did this. It is made for media apps. No solid proof it helps games." },
            new[] { "GPU Priority registry numbers", "ClearC did this. Games do not normally use that setting." },
            new[] { "TCP \"no delay\" registry hacks", "Most online shooters use UDP, so it does nothing for them." },
            new[] { "Timer and boot clock hacks", "Can cause stutter and clock problems on new PCs." },
            new[] { "Turning off the page file", "Games crash when memory fills up." },
            new[] { "Stripping Windows down", "Breaks updates, the Store and anti-cheat. This is where \"more harm than good\" comes from." },
            new[] { "Raising the voltage", "It can kill parts. KTuning goes up in small tested steps and never adds voltage." }
        };
    }

    // Finds settings that old tweak tools left behind.
    class Leftover
    {
        public string Title, Why, Now, Normal;
        public Op Fix; // null = look only
        public bool Security;
    }

    static class OldTweaks
    {
        const string Mm = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
        const string Sp = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
        const string Tcp = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters";

        static void Check(List<Leftover> r, string title, string why, string path, string name, string normal, bool noneOk, bool security)
        {
            string now = Reg.Get("HKLM", path, name);
            if (now == normal || (noneOk && now == "none")) return;
            r.Add(new Leftover { Title = title, Why = why, Now = Show(now), Normal = Show(normal), Security = security, Fix = Op.R("HKLM", path, name, normal) });
        }

        public static string Show(string s)
        {
            if (s == "none") return "not set";
            int c = s.IndexOf(':');
            return c < 0 ? s : s.Substring(c + 1);
        }

        public static List<Leftover> Find()
        {
            List<Leftover> r = new List<Leftover>();
            Check(r, "Network throttling index", "A \"faster internet\" hack. Does nothing useful for games.", Sp, "NetworkThrottlingIndex", "dword:10", true, false);
            Check(r, "System responsiveness", "Takes CPU time away from sound and video apps, like OBS.", Sp, "SystemResponsiveness", "dword:20", true, false);
            Check(r, "Games: GPU priority", "A popular hack that games do not normally use.", Sp + @"\Tasks\Games", "GPU Priority", "dword:8", true, false);
            Check(r, "Games: CPU priority", "A popular hack that games do not normally use.", Sp + @"\Tasks\Games", "Priority", "dword:2", true, false);
            Check(r, "Games: scheduling group", "A popular hack that games do not normally use.", Sp + @"\Tasks\Games", "Scheduling Category", "string:Medium", true, false);
            Check(r, "Program priority split", "Changes how Windows shares the CPU. The default works well for games.", @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", "dword:2", true, false);
            Check(r, "Keep Windows core in memory", "Uses up memory you need for games.", Mm, "DisablePagingExecutive", "dword:0", true, false);
            Check(r, "Large system cache", "Made for file servers. Bad for a gaming PC.", Mm, "LargeSystemCache", "dword:0", true, false);
            Check(r, "Wipe page file at shutdown", "Makes every shutdown slow.", Mm, "ClearPageFileAtShutdown", "dword:0", true, false);
            // 3 means "off". Other numbers can turn MORE protection on, so those are left alone.
            if (Reg.Get("HKLM", Mm, "FeatureSettingsOverride") == "dword:3")
                Check(r, "CPU security fixes turned off", "An old tweak turned off protection against CPU attacks.", Mm, "FeatureSettingsOverride", "none", false, true);
            Check(r, "Defender turned off by a rule", "An old tweak tried to turn off your antivirus.", @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware", "none", false, true);
            Check(r, "Admin prompts turned off", "Any program can take over the PC without asking you.", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA", "dword:1", true, true);
            Check(r, "Global timer hack", "Makes the CPU work harder for a tiny or zero gain.", @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", "GlobalTimerResolutionRequests", "none", false, false);
            Check(r, "Power throttling off", "Background apps use more CPU because of this.", @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", "none", false, false);
            foreach (string n in new[] { "TcpTimedWaitDelay", "MaxUserPort", "DefaultTTL", "Tcp1323Opts", "TcpMaxDupAcks", "SackOpts" })
                Check(r, "Network hack: " + n, "Windows tunes this by itself now.", Tcp, n, "none", false, false);

            using (RegistryKey k = Reg.Open("HKLM", Tcp + @"\Interfaces", false))
            {
                if (k != null)
                    foreach (string id in k.GetSubKeyNames())
                        foreach (string n in new[] { "TcpAckFrequency", "TCPNoDelay", "TcpDelAckTicks" })
                            Check(r, "Network card hack: " + n, "On " + CardName(id) + ". Most shooters use UDP, so this does nothing for them.", Tcp + @"\Interfaces\" + id, n, "none", false, false);
            }

            foreach (string[] s in new[] {
                new[] { "SysMain", "auto", "Memory compression is off without it. That hurts on 16 GB." },
                new[] { "WSearch", "delayed", "Start search is slow or broken without it." },
                new[] { "BITS", "manual", "Windows and game launchers use it to download." },
                new[] { "XboxGipSvc", "manual", "Xbox controllers may not work without it." },
                new[] { "BthServ", "manual", "Bluetooth will not work without it." } })
            {
                if (Reg.Sandbox == null && Svc.StartType(s[0]) == "disabled")
                    r.Add(new Leftover { Title = "Service turned off: " + s[0], Why = s[2], Now = "disabled", Normal = s[1], Fix = new Op("service", s[0], s[1]) });
            }
            return r;
        }

        static string CardName(string id)
        {
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
                if (string.Equals(n.Id, id, StringComparison.OrdinalIgnoreCase)) return n.Name;
            return "an old network card";
        }
    }
}
