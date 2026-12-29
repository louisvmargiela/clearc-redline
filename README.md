# ClearC Redline

**A free Windows app that cleans your PC and tunes it for games.**

### [⬇ Download the newest version](https://github.com/louisvmargiela/clearc-redline/releases/latest)

![The home page, with a score, one clean button and three big choices](screenshot.png)

Free. No ads, no key, no paywall, no tracking. These are PC tweaks only. The car names are just for fun.

> [!IMPORTANT]
> ## We will never ask for your info
> **The app and the people who made it will never ask for your:**
> - passwords or login codes
> - Discord, Steam, Epic, Riot, email or any other account
> - card, bank or payment info
> - name, address or ID
>
> There is no sign in, and nowhere in the app to type any of that. **If someone asks you for it and says they are us, it is a scam.** Do not answer them. [Tell us here](https://github.com/louisvmargiela/clearc-redline/issues).

## See what you are getting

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

### What we left out on purpose

Many tweak apps turn off your protection or sell tricks that do nothing. We skip those, and the app tells you why.

![The list of tweaks we left out, such as turning off Defender or the firewall](images/left-out.png)

## How to get it

1. Open the [download page](https://github.com/louisvmargiela/clearc-redline/releases/latest) and click the **ClearC-Redline** zip.
2. Right-click the zip and pick **Extract All**.
3. Open **ClearC Redline.exe**. There is nothing to install.

**Only download it from this page.** A copy from anywhere else may not be safe.

**Windows will ask you two things:**

- **"Allow this app to make changes?"** The app needs admin to change Windows settings. If your PC wants its own PIN or password here, that is Windows asking. The app never sees it.
- **"Windows protected your PC."** This can show up because the app is not signed. All the code is on this page, so anyone can check it.

## Good to know

- **Cleaned files are gone.** Undo works on settings, not on deleted files.
- **Overclocking has risk.** If you type in your own numbers or skip the test, that is your choice and your risk.
- **It is new.** It is made for 64-bit Windows 10 and 11, but has only been tested on one Windows 11 PC. The graphics card tune and the admin switches are not fully tested yet.
- **Protect a folder:** add it in Options, or put a `KEEP-SAFE.txt` next to the app with one folder path per line.
- **Internet use:** the app goes online only when you run the internet test or open a link. The speed test uses Cloudflare and sends blank filler, never your files.

## Get help

Open an [issue](https://github.com/louisvmargiela/clearc-redline/issues) and say what happened. Anyone can read issues, so keep private info out of them.

A ClearC Redline Discord is planned. **The only real link will be on this page.** Until you see it here, any server using our name is not ours.

## Build it yourself

This uses the compiler that comes with Windows. It downloads nothing.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

## Credits

Made by Louis and Hayden ([zinpod](https://github.com/zinpod)).

Title font: Michroma, by The Michroma Project Authors, under the SIL Open Font License. The license is in `assets/font`.

**Not linked to Honda or KTuner.** This is a computer app. It does not tune cars. It is not made by, approved by or linked to Honda or KTuner. VTEC, Type R, Si and Civic are Honda's names, used here only as fun names for PC settings.
