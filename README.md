# ledz

Syncs the RGB lights in your PC, in the style of SignalRGB, but light. One
program for Windows, with no account and no driver.

**[Download ledz](https://github.com/zivolabs/ledz/releases/latest/download/ledz.exe)** · [All versions](https://github.com/zivolabs/ledz/releases) · [Report a problem](https://github.com/zivolabs/ledz/issues) · [Português](README.pt.md)

![The Effects page in ledz, with the list of effects and their settings](imagens/effects.png)

## What it does

- **66 effects**, from basic ones to effects that follow your screen or your
  PC's audio.
- **Effect editor:** change the motion, size, direction and colors, and save
  your own version.
- **Layout:** place each strip where it sits in your PC, and the effect runs
  across all of them as if they were one panel.
- **Profiles** that switch on their own when a program opens.
- **Light:** about 22 MB of memory and up to 0.1% CPU with the window open,
  measured on its author's PC.
- In **English and Portuguese**.

![The effect editor](imagens/editor-en.png)

![The Layout page](imagens/layout-en.png)

## Does it work with my PC?

This is a beta, and only two devices have been tested on real hardware.

| Device | Status |
|---|---|
| Gigabyte boards with the IT5711 chip | **Tested** on the B850 AORUS ELITE WIFI7 |
| Wooting 80HE keyboard | **Tested** |
| Older Gigabyte boards with RGB Fusion 2 over USB | Untested |
| ASUS boards with Aura over USB | Untested |
| ASRock boards with Polychrome over USB | Untested |
| MSI boards with Mystic Light over USB | Recognized only, no control |

**Untested** means the commands were checked against the OpenRGB source code and
on simulated boards, but nobody has confirmed them on a real board yet. These
boards start switched off, and ledz only sends them anything after you turn them
on in Devices and accept the warning.

Whether your board works or not, please tell us in **Settings > Report a
problem**. That is how a board becomes "tested".

ledz does not control fans, RAM or graphics cards. Boards whose lights are not
connected over USB do not work either.

## Install

1. Download `ledz.exe` and open it. It needs Windows 10 or 11.
2. Windows may warn that it does not know the program, because ledz has no
   digital signature. If you want to continue, click **More info** and then
   **Run anyway**. If you prefer, read the code and build it yourself.
3. Close SignalRGB, OpenRGB or your board's lighting program.
4. Click **Install on this PC** to create the shortcuts. No administrator rights
   needed.

ledz starts in your Windows language: Portuguese if Windows is in Portuguese,
English otherwise. You can change it in **Settings > Language**.

## Safety and privacy

- ledz does not use the commands known to write to the board's memory.
- It only goes online to check for a new version here on GitHub. Nothing is
  installed until you click, and you can turn the check off in Settings.
- The problem report is put together on your PC, you read all of it first, and
  ledz does not send it. Anything you paste here on GitHub is public.
- Your screen and audio are only read while an effect that needs them is
  active. Nothing is recorded or sent.

## Build

Windows already includes the compiler. In the project folder, run this in
PowerShell:

```powershell
.\build.ps1
```

The result is `bin\ledz.exe`. The code comments are in Portuguese.

## License

Copyright (C) 2026 Zivo Labs

GPL-2.0-only, with no warranty: see [LICENSE](LICENSE). The protocols were
checked against [OpenRGB](https://openrgb.org) (GPL-2.0) and the Wooting RGB SDK
(MPL-2.0).

ledz is not affiliated with SignalRGB, OpenRGB, Gigabyte, ASUS, ASRock, MSI or
Wooting.
