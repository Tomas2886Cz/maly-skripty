# Spigot

Your internet speed, on the Windows taskbar.

Download and upload speed sit next to the system tray, updated every second. Click them for the last minute as a graph. They hide with the taskbar behind full-screen games.

![The taskbar readout on a dark and a light taskbar](docs/taskbar.png)

![The panel with the graph and settings](docs/panel.png)

## Install

Needs 64-bit Windows 10 (version 1903 or later) or Windows 11. There is nothing else to install.

1. Build `Spigot.exe` with `build.cmd` (see Build below), or download the zip from Releases if there is one. Put it in a folder where it can stay.
2. Run `Spigot.exe`. It needs no administrator rights.
3. Click the speeds and turn on **Start with Windows** if you want them there every time.

The program is not signed, so Windows may say it protected your PC. Choose **More info**, then **Run anyway**, or build it yourself from the source.

To remove it, turn off **Start with Windows**, choose **Quit** and delete the folder. Its few settings are in the registry under `HKEY_CURRENT_USER\Software\Spigot`.

## Settings

- **Internet only:** leaves out traffic inside your home network, such as game streaming to another room or copying files to a NAS.
- **Mbps or MB/s:** 8 Mbps is 1 MB/s.

**Internet only** needs a packet driver, because Windows itself only reports the total. Install [Npcap](https://npcap.com/), which is free for personal use on up to five PCs, and leave "Restrict Npcap driver's access to Administrators only" off. The older WinPcap works too. Without a driver the switch is greyed out and everything else works.

Some connections, such as inside certain VPNs, cannot be told apart. Spigot then says so in the panel and counts everything.

Spigot shows the speed of the connection that Windows uses to reach the internet. It measures and does not limit anything.

## Privacy

Spigot sends nothing anywhere. It reads the byte counters that Windows keeps. With **Internet only** on, the driver reports totals to it, never the contents of your traffic.

## Build

Install the .NET SDK, version 9 or later, and run `build.cmd`. Tests: `dotnet run --project tests`. Add `-- --live` to compare the meter with the network card on real traffic. `dotnet run --project tools/Shots -- docs` makes the pictures above again.
