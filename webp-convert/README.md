# webp-convert

Right-click any `.webp` file in Explorer and pick **Convert to PNG** or **Convert to JPG**.
Works on several selected files at once. On Windows 11 the entries are under **Show more options**.

- The new file is saved next to the original, which is kept. If the name is taken, it becomes `name (2).png`.
- JPG has no transparency, so clear areas turn white. Use PNG to keep them.
- Uses Windows' own WebP codec. If Windows can't read a file (for example an animated WebP), it falls back to `ffmpeg` when that is installed.

## Install

1. Put this folder somewhere it can stay, such as `C:\Tools\webp-convert`. The menu entries point at it, so moving or deleting it breaks them.
2. Double-click `install.cmd`.

Only your own Windows account is changed and no admin rights are needed.

## Uninstall

Double-click `uninstall.cmd`, then delete the folder.
