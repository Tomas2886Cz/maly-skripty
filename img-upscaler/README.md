# img-upscaler

Two clipboard helpers for images. Copy image files in Explorer (Ctrl+C), or copy a picture such as a
screenshot, then double-click a `.bat`. You can also drag files onto a `.bat`.

| File | What it does |
| --- | --- |
| `UpscaleClipboard2x.bat` | Upscales 2x and saves `upscale_<name>` next to each original |
| `UpscaleClipboard4x.bat` | The same at 4x |
| `PhotoshopCutoutClipboard.bat` | Cuts the background out with Photoshop's Select Subject and saves `cutout_<name>.png` with transparency |

A copied picture that isn't a file is saved to your Desktop instead. Originals are never changed.

## Setup

1. Install [Python](https://www.python.org/downloads/) for Windows, then run `py -m pip install pillow pywin32`.
2. For good upscaling, download [waifu2x-ncnn-vulkan](https://github.com/nihui/waifu2x-ncnn-vulkan/releases)
   and unpack it into this folder (a subfolder named `waifu2x...` works too). Without it, images are
   enlarged with plain Lanczos resizing.
3. The cutout needs Adobe Photoshop 2020 or later installed. It opens Photoshop if it isn't running,
   and leaves the documents open so you can touch up the masks.

## Options

Run `py clipboard_upscale.py --help` or `py clipboard_cutout.py --help` for all of them, for example
`--scale 4 --method lanczos` for the upscaler, or `--trim --close` for the cutout.
