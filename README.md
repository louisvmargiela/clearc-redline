<p align="center"><img src="images/banner.svg" width="100%" alt="ClearC Redline. Clean it. Tune it. Undo it. Free, no ads, no account, no bloat."></p>

<p align="center"><b>A free Windows app that cleans your PC and tunes it for games.</b></p>

<p align="center"><a href="https://github.com/louisvmargiela/clearc-redline/releases/latest"><img src="images/download.svg" height="58" alt="Download free"></a></p>

<p align="center"><b>Need help or have an idea? <a href="https://discord.gg/TwXh898TuZ">Join the Discord</a></b></p>

<p align="center"><img src="images/race.png" width="760" alt="A white car races across the app and pulls the Clean page in behind it, then a black car with fire out of the exhaust pulls in the KTuning page"></p>

<p align="center"><b>Every tab has its own car.</b> It takes about half a second, and you can turn it off.<br>These are PC tweaks only. The car names are just for fun.</p>

<h2><img src="images/head-we-never-ask.svg" width="100%" alt="We never ask for your info"></h2>

> [!IMPORTANT]
> **The app and the people who made it will never ask for your:**
> - passwords or login codes
> - Discord, Steam, Epic, Riot, email or any other account
> - card, bank or payment info
> - name, address or ID
>
> There is no sign in, and nowhere in the app to type any of that. **If someone asks you for it and says they are us, it is a scam.** Do not answer them. [Tell us here](https://github.com/louisvmargiela/clearc-redline/issues).

<h2><img src="images/head-the-pages.svg" width="100%" alt="What you get"></h2>

![The home page, with a score, one clean button and three big choices](screenshot.png)

<table>
<tr>
<td width="50%"><b>Clean</b><br>Finds junk files and shows you each group. Nothing goes until you say yes.<br><br><img src="images/clean.png" alt="The Clean page with a list of junk and its size"></td>
<td width="50%"><b>Tweaks</b><br>Every switch says what it does and if it really helps. You can undo them all.<br><br><img src="images/tweaks.png" alt="The Tweaks page with six gaming switches"></td>
</tr>
<tr>
<td><b>Game Mode</b><br>One button quiets the PC before a match. It all goes back after.<br><br><img src="images/game-mode.png" alt="The Game Mode page with a big Turn On button"></td>
<td><b>KTuning</b><br>Tunes your NVIDIA card in small, tested steps. It never raises voltage. Here it stopped, because another app had already overclocked the card.<br><br><img src="images/ktuning.png" alt="The KTuning page warning that another app is tuning the card"></td>
</tr>
<tr>
<td><b>Internet</b><br>Helps find where your lag comes from.<br><br><img src="images/internet.png" alt="The Internet page with a Start Test button"></td>
<td><b>My PC</b><br>Live numbers, your parts, a safety check and repair tools.<br><br><img src="images/my-pc.png" alt="The My PC page with four live gauges"></td>
</tr>
</table>

There is also an **Apps** page for startup apps, services and programs, and an **Undo** page that lists every setting the app changed.

<h2><img src="images/head-zero-bloat.svg" width="100%" alt="Zero bloat, measured"></h2>

| | ClearC Redline |
|---|---|
| **Download** | Under 1 MB |
| **Install** | None. It is one file |
| **When it is closed** | Nothing is left running |
| **Open and doing nothing** | About 0.1% of the processor |
| **Memory while open** | About 115 MB. It goes up a little as you use it |
| **While cars race past nonstop** | About 2% of the processor, then back to almost nothing |
| **Ads, accounts, keys, tracking** | None |

We measured this on one Windows 11 gaming PC with a 12-thread processor. Yours may be a little different.

<h2><img src="images/head-left-out.svg" width="100%" alt="What we left out"></h2>

Many tweak apps turn off your protection or sell tricks that do nothing. We skip those, and the app tells you why.

![The list of tweaks we left out, such as turning off Defender or the firewall](images/left-out.png)

<h2><img src="images/head-get-it.svg" width="100%" alt="How to get it"></h2>

1. Open the [download page](https://github.com/louisvmargiela/clearc-redline/releases/latest) and click the **ClearC-Redline** zip.
2. Right-click the zip and pick **Extract All**.
3. Open **ClearC Redline.exe**. There is nothing to install.

**Only download it from this page.** A copy from anywhere else may not be safe.

**Windows will ask you two things:**

- **"Allow this app to make changes?"** The app needs admin to change Windows settings. If your PC wants its own PIN or password here, that is Windows asking. The app never sees it.
- **"Windows protected your PC."** This can show up because the app is not signed. All the code is on this page, so anyone can check it.

<h2><img src="images/head-good-to-know.svg" width="100%" alt="Good to know"></h2>

- **Cleaned files are gone.** Undo works on settings, not on deleted files.
- **Overclocking has risk.** If you type in your own numbers or skip the test, that is your choice and your risk.
- **It is new.** It is made for 64-bit Windows 10 and 11, but has only been tested on one Windows 11 PC. The graphics card tune and the admin switches are not fully tested yet.
- **No cars racing past?** Animations are off in your Windows settings. Turn on **Race past and motion** in the app's Options.
- **Engine sound too loud or too quiet?** Slide **How loud** in Options, or turn the sound off there.
- **Protect a folder:** add it in Options, or put a `KEEP-SAFE.txt` next to the app with one folder path per line.
- **Internet use:** the app goes online only when you run the internet test or open a link. The speed test uses Cloudflare and sends blank filler, never your files.

<h2><img src="images/head-get-help.svg" width="100%" alt="Get help"></h2>

**[Join the ClearC Redline Discord](https://discord.gg/TwXh898TuZ)** and ask in the **help** channel. You can also share ideas and your before and after there.

No Discord? Open an [issue](https://github.com/louisvmargiela/clearc-redline/issues) and say what happened. Anyone can read both, so keep private info out.

**The link above is the only real one.** Any other server using our name is not ours.

<h2><img src="images/head-build-it.svg" width="100%" alt="Build it yourself"></h2>

This uses the compiler that comes with Windows. It downloads nothing.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

<h2><img src="images/head-credits.svg" width="100%" alt="Credits"></h2>

Made by Louis and Hayden ([zinpod](https://github.com/zinpod)).

Title font: Michroma, by The Michroma Project Authors, under the SIL Open Font License. The license is in `assets/font`.

**Not linked to Honda or KTuner.** This is a computer app. It does not tune cars. It is not made by, approved by or linked to Honda or KTuner. VTEC, Type R, Si and Civic are Honda's names, used here only as fun names for PC settings. The cars are our own drawings.
