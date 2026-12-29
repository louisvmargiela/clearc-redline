# ClearC Redline

**A free Windows app that cleans your PC and tunes it for games.** These are PC tweaks only. The car names are just for fun.

![ClearC Redline home page](screenshot.png)

No ads, no account, no key, no paywall, no tracking.

## Download

Get the newest zip from [Releases](https://github.com/louisvmargiela/clearc-redline/releases). Unzip it and open `ClearC Redline.exe`. There is nothing to install.

- It asks for admin, because Windows settings need it.
- The app is not signed, so Windows may warn you the first time.
- Made for 64-bit Windows 10 and 11. So far it has only been tested on one Windows 11 PC.

## What it does

| Page | What it is for |
| --- | --- |
| Clean | Finds junk files. Nothing goes until you say yes. |
| Tweaks | Windows settings that help games. Each one says what it does, and each can be undone. |
| Game Mode | Quiets the PC before a match, then puts it all back. |
| KTuning | Tunes your graphics card in small steps and tests each one. NVIDIA only. It never raises voltage. |
| Internet | Helps find where lag comes from. |
| Apps | Startup apps, services, programs and Store apps. |
| My PC | Your parts, live numbers, a safety check and repair tools. |
| Undo | Every setting the app changed, so you can put it back. |

## Before you use it

- **Cleaned files are gone.** Undo works on settings, not on deleted files.
- **Overclocking has risk.** If you type in your own numbers or skip the test, that is your choice and your risk.
- To protect folders, add them in Options, or put a `KEEP-SAFE.txt` next to the app with one folder path per line.

## Build it yourself

Run this in PowerShell. It uses the compiler that comes with Windows and downloads nothing.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

## Credits

Made by Louis and Hayden ([zinpod](https://github.com/zinpod)).

Title font: Michroma, by The Michroma Project Authors, under the SIL Open Font License. The license is in `assets/font`.

## Not linked to Honda or KTuner

This is a computer app. It does not tune cars. It is not made by, approved by or linked to Honda or KTuner. VTEC, Type R, Si and Civic are Honda's names, used here only as fun names for PC settings.
