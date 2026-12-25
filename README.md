# malý skripty

Small Windows scripts and tools, one folder each. Every folder has its own README with install steps.

| Folder | What it does |
| --- | --- |
| [webp-convert](webp-convert) | Right-click a `.webp` image and convert it to PNG or JPG |

## Adding a script

Give it its own folder with a short `README.md`, and keep paths relative to the script
(`$PSScriptRoot` in PowerShell, `%~dp0` in batch) so it runs on any PC.
