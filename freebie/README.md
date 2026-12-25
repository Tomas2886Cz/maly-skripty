# Freebie

Free games to keep, on your Windows taskbar.

A small present sits next to the system tray and counts the games you can claim right now and keep for good. It turns green when there is one you have not seen yet. Click it for the list, click a game to open its store page, and tick **Got it** once you have claimed it.

- **Epic Games Store:** the current free games, and when the next ones start.
- **Steam:** paid games that Steam marks "free to keep" for a limited time, and free DLCs for games you own. Free weekends and free-to-play games are left out.

![The list of free games](docs/list.png)

![The taskbar icon: something new, one left to claim, nothing left](docs/taskbar.png)

## Install

Needs 64-bit Windows 10 (version 1903 or later) or Windows 11. There is nothing else to install.

1. Build `Freebie.exe` with `build.cmd` (see Build below), or download the zip from Releases if there is one. Put it in a folder where it can stay.
2. Run `Freebie.exe`.
3. Right-click the present and choose **Start with Windows** if you want it there every time.

The program is not signed, so Windows may say it protected your PC. Choose **More info**, then **Run anyway**, or build it yourself from the source.

To remove it, turn off **Start with Windows**, choose **Quit Freebie** and delete the folder. Its few settings are in the registry under `HKEY_CURRENT_USER\Software\Freebie`.

## Accounts

Right-click the present to set them. Freebie never asks for a password and never claims anything for you.

- **Steam account:** decides which library counts. Games and DLCs already in it are hidden, and free DLCs are listed only for games in it. You can choose any account that has signed in to Steam on this PC, follow whichever is signed in, or use none, which hides DLCs.
- **Epic account:** decides where Epic pages open, in your browser or in the Epic Games Launcher, so you claim with the account signed in there. Epic offers no safe way for a program like this to look up what an account owns, so tick those games off yourself.

![The Steam account menu](docs/menu-steam.png)

![The Epic account menu](docs/menu-epic.png)

## Privacy

Freebie sends nothing about you anywhere. It asks Epic and Steam for their public lists of offers, for the country set in Windows, and downloads the pictures. The Steam library is read from files that Steam keeps on your PC (`loginusers.vdf`, `packageinfo.vdf` and `licensecache`), and it stays there.

It checks every 30 minutes, right after a giveaway starts or ends, and every 3 minutes when a store could not be reached.

## Build

Install the .NET SDK, version 9 or later, and run `build.cmd`. Tests: `dotnet run --project tests`. Add `-- --live` to also print what the stores answer right now. `dotnet run --project tools/Shots -- docs` makes the pictures above again.

Freebie is not affiliated with Valve or Epic Games.
