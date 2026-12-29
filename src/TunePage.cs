using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Redline
{
    // The KTUNING page. The app picks the numbers. Picking your own sits behind a warning.
    partial class Shell
    {
        ICard card;
        int tuneTab, ownCore = -1, ownPower;
        bool ownRead;

        const string OwnRisk = "KTuning did not pick these numbers. If you change them yourself, or skip the test, that is your choice and your own risk.\n\nClearC Redline and the people who made it are not responsible for crashes, lost work, damage or a lost warranty that comes from it.";

        static string ModeName(string m) { return m == "R" ? "TYPE R" : m == "SI" ? "SI" : m == "CIVIC" ? "CIVIC" : "YOUR OWN NUMBERS"; }

        UIElement TunePage()
        {
            if (card == null) card = new NvCard();
            int t = tuneTab;
            return Tabs(new[] { "GRAPHICS CARD", "PROCESSOR", "MY OWN NUMBERS", "WHAT IT READ" }, new Func<UIElement>[] { () => { tuneTab = 0; return TuneCard(); }, () => { tuneTab = 1; return TuneCpu(); }, () => { tuneTab = 2; return TuneOwn(); }, () => { tuneTab = 3; return TuneRead(); } }, t);
        }

        // Runs a job, and shows a plain message when KTuning said no.
        async Task Tune(string what, Func<Tuner, string> job, string title)
        {
            bool done = false;
            string words = null, no = null;
            await Work(what, async delegate
            {
                Tuner t = new Tuner(card, SayFrom, cancel.Token, () => gameOpen());
                try { words = await Task.Run(delegate { return job(t); }); done = true; }
                catch (StopTune e) { no = e.Message; Log.Write("KTuning stopped: " + e.Message); }
                if (no != null) Say("KTuning stopped.");
                else { Say(title + ": done."); Finish(3, words != null && words.StartsWith("FAILED")); }
            });
            if (PageId == "tune") Again();
            if (no != null) Ask.Tell(this, "KTUNING STOPPED", no);
            else if (done && words != null) Ask.Tell(this, title, words);
        }

        UIElement TuneCard()
        {
            StackPanel p = new StackPanel();
            if (card.Why != null)
            {
                p.Children.Add(Hero("\uE7BA", Big("NOT FOR THIS CARD"), Small(card.Why)));
                return p;
            }
            TuneState s = TuneState.Current;
            bool on = Tuner.IsOn(card);
            string other = Tuner.Foreign(card);
            bool saved = s.Saved && !s.Untested && s.Card == card.Name && s.Driver == card.Driver;

            Btn main = on ? new Btn("BACK TO STOCK", true, async delegate { await Tune("Putting the card back to normal...", t => { t.ToStock(); return null; }, "BACK TO STOCK"); }) { Size = 17 }
                : saved && other == null ? new Btn("TURN IT ON", true, async delegate { await Tune("Turning your tune on...", t => { t.TurnOn(); return null; }, "YOUR TUNE IS ON"); }) { Size = 17 }
                : new Btn("TEST IT AS IT IS", false, async delegate
                {
                    if (Ask.Yes(this, "TEST YOUR CARD?", "This works your card hard for 1 minute and checks every answer. It changes nothing.\n\nSave your work and close games first.", "START")) await Tune("Testing your card...", t => t.TestNow(), "TEST RESULT");
                }) { Size = 17 };
            string big = on ? (s.Untested ? "ON, NOT TESTED: +" : "TUNED: +") + s.OnCore + " MHz" : other != null ? "ANOTHER APP IS TUNING" : saved ? "YOUR TUNE IS OFF" : "STOCK";
            string small = on ? (s.Untested ? Gear.Story(Gear.Own) + " You skipped the test. A restart clears it." : s.Mode == "OWN" ? Gear.Story(Gear.Own) + " A restart clears it." : ModeName(s.Mode) + ", " + Gear.Nth(Gear.Of(s.Mode)) + ", " + (s.Gain >= 0 ? "+" : "") + s.Gain.ToString("0.0") + "% in our test. A restart clears it.")
                : other ?? (saved ? "+" + s.Core + " MHz, tested " + s.When + ". A restart turned it off. One press puts it back." : card.Name + " at its normal speed. " + Gear.Story(0));
            p.Children.Add(Hero(new GearChip(76, on ? Gear.Of(s.Mode) : 0), Big(big), Small(small), main));

            if (other != null)
                p.Children.Add(U.Row(null, "Put that one back to normal first", U.Badge("DO THIS FIRST", Look.Amber), "KTuning never adds its own on top of another overclock.", "Two overclocks at once is how cards crash.", Look.Amber, new Btn("SHOW ME HOW", false, delegate
                {
                    Ask.Tell(this, "RESET IT IN MSI AFTERBURNER", "1.  Open MSI Afterburner.\n2.  Press the reset button (the round arrow). Everything goes back to normal, and so does a fan curve if you made one.\n3.  Turn off the Windows logo button at the top left, or it comes back at every start.\n4.  Close Afterburner, then come back here.\n\nYou do not have to uninstall it. Your saved slots (1 to 5) stay, so you can go back.\n\nDid you use another app, such as GIGABYTE Control Center? Reset it there.");
                })));

            string[][] modes =
            {
                new[] { "R", "\uE945", "TYPE R", "Most FPS. Higher clock and all the power the card's maker allows. Louder." },
                new[] { "SI", "\uE73E", "SI", "Higher clock, normal power. Best for every day." },
                new[] { "CIVIC", "\uE708", "CIVIC", "An undervolt. Same clock for less voltage. Cooler. Can cost a few FPS." }
            };
            Grid g = U.Even(16, modes.Select(m => (FrameworkElement)new Tile(m[1], m[2], m[3], "TUNE IT FOR ME", async delegate { await AutoTune(m[0]); }) { IsEnabled = other == null, Opacity = other == null ? 1 : 0.45, Note = on && s.Mode == m[0] ? "ON" : null, InGear = Gear.Of(m[0]) }).ToArray());
            g.Height = 262;
            p.Children.Add(U.M(g, 0, 8, 0, 14));
            p.Children.Add(U.Note("KTuning goes up in small steps, tests each one, then backs off. It never raises voltage."));
            return p;
        }

        async Task AutoTune(string mode)
        {
            if (!Ask.Yes(this, "TUNE IT FOR ME: " + ModeName(mode), "This takes about 6 minutes. Save your work and close games, videos and OBS first.\n\n\u2022  It goes up " + 15 + " MHz at a time, and never past +" + card.CoreMax + ".\n\u2022  It stops at " + card.HotLimit + "\u00B0C, or at the first mistake.\n\u2022  Then it backs off and tests for 3 more minutes.\n\nThe screen may flicker or go black for a moment. The PC could freeze. If it does, restart it. A restart always puts the card back to normal, and KTuning remembers to stay lower.\n\nOverclocking can affect your warranty, and no test catches everything.", "START")) return;
            await Tune("Tuning your card...", t => t.Auto(mode) ?? "Your card has no safe room to go faster.\n\nThat is luck of the chip, not something you did wrong. It is back at its normal speed.", "KTUNING: " + ModeName(mode));
        }

        // ---------- processor ----------

        UIElement TuneCpu()
        {
            CpuSpecs c = CpuSpecs.Read();
            TuneState s = TuneState.Current;
            StackPanel p = new StackPanel();
            int next = c.Curve ? CpuTest.Next(s) : -1;
            string at = s.CpuSet == 0 ? "normal" : "-" + s.CpuSet;
            bool failed = s.CpuFailed >= 0 && s.CpuFailed <= s.CpuSet, passed = !failed && s.CpuPassed >= s.CpuSet;
            string big, small;
            if (s.CpuFailed == 0) { big = "FAILED AT NORMAL"; small = "Do not tune it. Memory (EXPO) or heat is the usual cause. Fix that first."; }
            else if (failed) { big = "FAILED AT -" + s.CpuSet; small = "Go back to " + (s.CpuPassed > 0 ? "-" + s.CpuPassed : "0") + " in the BIOS. That one is yours."; }
            else if (!passed) { big = "TEST IT AT " + at.ToUpperInvariant(); small = "About " + Math.Max(1, (int)Math.Ceiling((c.Cores * 20 + 60) / 60.0)) + " minutes. It checks one core at a time, then all of them."; }
            else if (next > 0) { big = "PASSED. NEXT: -" + next; small = "Set it in the BIOS, then pick -" + next + " below and test again."; }
            else { big = c.Curve ? "DONE. STAY ON " + at.ToUpperInvariant() : "PASSED"; small = c.Curve ? "This is as low as KTuning goes." : "Your processor is stable at its normal settings."; }
            p.Children.Add(Hero("\uE950", Big(big), Small(small), new Btn("TEST", true, async delegate
            {
                if (!Ask.Yes(this, "TEST YOUR PROCESSOR?", "It works hard for a few minutes and checks every answer. It changes nothing.\n\nSave your work first. If the voltage is too low, the PC can freeze or restart. KTuning remembers that as failed.", "START")) return;
                await Tune("Testing your processor...", t =>
                {
                    string bad = CpuTest.Judge(c, SayFrom, cancel.Token, () => gameOpen());
                    return bad == null ? "PASSED.\n\nNo wrong answers and no hardware errors. Play on it for a few days too, because a short test cannot catch everything." : "FAILED.\n\n" + bad;
                }, "PROCESSOR TEST");
            }) { Size = 17 }));

            if (!c.Curve)
            {
                p.Children.Add(U.Row(null, c.Name, null, "KTuning has no safe numbers for this one, so it only tests it. It will not guess.", null, null));
                return p;
            }
            StackPanel pick = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (int n in CpuTest.Steps)
            {
                int k = n;
                pick.Children.Add(new Btn(n == 0 ? "NORMAL" : "-" + n, s.CpuSet == n, delegate { TuneState.Current.CpuSet = k; TuneState.Save(); Again(); }) { IsEnabled = n <= Math.Max(s.CpuSet, Math.Max(0, next)) || n <= s.CpuPassed });
            }
            p.Children.Add(U.Row(null, "What is set in your BIOS now?", null, "KTuning cannot see this from Windows, so tell it.", null, null, pick));
            p.Children.Add(U.Row(null, "How to undervolt your " + c.Name.Replace("AMD ", ""), U.Badge("BY HAND", Look.Amber), "Less voltage, less heat, so it can hold its top speed longer.", "Done in the BIOS. It can end AMD's warranty. Go one step at a time.", Look.Amber, new Btn("SHOW ME HOW", false, delegate
            {
                string v = next > 0 ? next.ToString() : s.CpuPassed > 0 ? s.CpuPassed.ToString() : "10";
                Ask.Tell(this, "SET IT IN THE BIOS", "Test at NORMAL first.\n\n1.  Restart, and tap Delete to get into the BIOS.\n2.  " + (c.Msi ? "Press F7 for Advanced if you see the simple screen. Go to Overclocking > Advanced CPU Configuration > AMD Overclocking > Precision Boost Overdrive, and pick Advanced." : "Find Precision Boost Overdrive and pick Advanced. Your board's manual says where it is.") + "\n3.  Open Curve Optimizer and pick All Cores.\n4.  Sign: Negative. Magnitude: " + v + ".\n5.  Change nothing else. Save and exit.\n6.  Come back here, pick -" + v + ", and press TEST.\n\nNames can differ a little between BIOS versions.\n\nTo undo it: set Curve Optimizer back to Auto. If the PC will not start, clear the CMOS (your board's manual shows how).\n\nAMD says using Precision Boost Overdrive ends its product warranty.");
            })));
            p.Children.Add(U.Row(null, "Why not one button?", null, "Changing it from Windows needs a deep system driver. We will not put one on your PC.", "The driver many tools use for this (WinRing0) has a known security hole, and Microsoft Defender flags it. Anti-cheats can also block drivers like it.\n\nThe BIOS way needs no driver at all.", Look.Dim));
            return p;
        }

        // ---------- your own numbers ----------

        UIElement TuneOwn()
        {
            StackPanel p = new StackPanel();
            if (card.Why != null) { p.Children.Add(U.Row(null, "Not for this card", null, card.Why, null, null)); return p; }
            if (ownCore < 0) { ownCore = 0; ownPower = card.PowerStock; }
            string other = Tuner.Foreign(card);
            Tick read = new Tick("I read this, and it is on me", ownRead);
            p.Children.Add(Hero("\uE7BA", U.T("AT YOUR OWN RISK", 24, Look.Amber, true), Small(OwnRisk)));
            p.Children.Add(U.Row(read, "I read this, and it is on me", null, "Not sure? Use GRAPHICS CARD and let KTuning pick.", null, null));

            List<Btn> all = new List<Btn>();
            Func<string, Action, Btn> small = (t, a) => { Btn b = new Btn(t, false, a) { Size = 16 }; all.Add(b); return b; };
            TextBlock core = U.T("", 20, Look.White, true), power = U.T("", 20, Look.White, true);
            core.Width = power.Width = 130;
            core.TextAlignment = power.TextAlignment = TextAlignment.Center;
            Action show = delegate { core.Text = "+" + ownCore + " MHz"; power.Text = ownPower + " watts"; };
            show();
            p.Children.Add(U.Row(null, "Core clock", null, "0 to +" + card.CoreMax + ". Held to that range.", null, null, small("\u2212", delegate { ownCore = Math.Max(0, ownCore - 15); show(); }), core, small("+", delegate { ownCore = Math.Min(card.CoreMax, ownCore + 15); show(); })));
            p.Children.Add(U.Row(null, "Power limit", null, card.PowerMin + " to " + card.PowerMax + ", set by the card's maker. Normal is " + card.PowerStock + ".", null, null, small("\u2212", delegate { ownPower = Math.Max(card.PowerMin, ownPower - 5); show(); }), power, small("+", delegate { ownPower = Math.Min(card.PowerMax, ownPower + 5); show(); })));

            Btn test = new Btn("TEST IT, THEN KEEP IT", true, async delegate { int c = ownCore, w = ownPower; await Tune("Testing your numbers...", t => { t.Manual(c, w, true); return "It passed 1 minute, so it is on.\n\nThese are your numbers, not ours. Press BACK TO STOCK if a game crashes."; }, "YOUR NUMBERS ARE ON"); }) { Size = 16 };
            Btn skip = new Btn("SKIP THE TEST", false, async delegate
            {
                int c = ownCore, w = ownPower;
                if (!Ask.Yes(this, "SKIP THE TEST?", "Nothing has checked +" + c + " MHz at " + w + " watts on your card. It can freeze the PC in the middle of a game.\n\n" + OwnRisk + "\n\nIf it freezes, restart. A restart clears it.", "I TAKE THE RISK")) return;
                await Tune("Setting your numbers...", t => { t.Manual(c, w, false); return null; }, "YOUR NUMBERS ARE ON, NOT TESTED");
            }) { Size = 16 };
            all.Add(test);
            all.Add(skip);
            Action gate = delegate { foreach (Btn b in all) b.IsEnabled = ownRead && other == null; };
            gate();
            read.Click += delegate { ownRead = read.IsChecked == true; gate(); };
            p.Children.Add(U.M(U.H(test, skip), 0, 8, 0, 10));
            if (other != null) p.Children.Add(U.T(other + " Reset it first.", 14, Look.Amber, false));
            return p;
        }

        // ---------- what it read ----------

        UIElement TuneRead()
        {
            CpuSpecs c = CpuSpecs.Read();
            List<string[]> r = new List<string[]>();
            r.Add(new[] { "Graphics card", card.Name + (card.Driver == "" ? "" : ", driver " + card.Driver) });
            if (card.Why != null) r.Add(new[] { "Can KTuning tune it?", card.Why });
            else
            {
                int? curve = card.Curve();
                int core = card.CoreNow();
                r.Add(new[] { "Clock added now", curve == null ? "Could not read" : (core != 0 ? core : curve.Value).ToString("+0;-0;0") + " MHz" });
                r.Add(new[] { "Power limit", card.PowerNow() + " watts now, " + card.PowerStock + " normal, " + card.PowerMax + " most" });
                r.Add(new[] { "Our clock limit", "+" + card.CoreMax + " MHz" });
                r.Add(new[] { "Our heat limit", card.HotLimit + "\u00B0C" });
            }
            r.Add(new[] { "Processor", c.Name + ", " + c.Cores + " cores" });
            r.Add(new[] { "Motherboard", c.Board });
            r.Add(new[] { "Graphics memory", "Left alone. Bad memory clocks can slow a card down without crashing it, and our test cannot see that." });
            r.Add(new[] { "Voltage", "Never raised. The app has no button for it." });
            return U.V(U.Note("If a part cannot be read, KTuning does not touch it."), U.Cards(2, r.Select(x => (FrameworkElement)U.Row(null, x[0], null, x[1], null, null))));
        }

        // Runs once when the app opens.
        void TuneCheck()
        {
            TuneState s = TuneState.Current;
            if (s.Trying == 0 && !s.CpuTrying) return;
            if (card == null) card = new NvCard();
            string r;
            try { r = Tuner.Recover(card); }
            catch (StopTune e) { r = "The last test stopped in the middle, and the card did not go back to normal. Restart the PC. " + e.Message; }
            if (r != null) Ask.Tell(this, "KTUNING: LAST TEST STOPPED", r);
        }
    }
}
