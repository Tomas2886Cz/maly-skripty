# malý skripty

Small Windows scripts and tools, one folder each. Every folder has its own README with install steps.

| Folder | What it does |
| --- | --- |
| [freebie](freebie) | Taskbar present that counts free-to-keep games on Epic and Steam |
| [img-upscaler](img-upscaler) | Upscale copied images, or cut their background out with Photoshop |
| [spigot](spigot) | Your internet download and upload speed on the taskbar |
| [webp-convert](webp-convert) | Right-click a `.webp` image and convert it to PNG or JPG |
| [yt-clip](yt-clip) | Download a copied YouTube link, shrink it to a size limit or keep the audio, and put it on the clipboard |

## Adding a script

Give it its own folder with a short `README.md`, and keep paths relative to the script
(`$PSScriptRoot` in PowerShell, `%~dp0` in batch) so it runs on any PC.
