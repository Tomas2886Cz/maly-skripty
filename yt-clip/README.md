# yt-clip

Copy a YouTube link, double-click `yt_clip.bat`, and pick what you want:

1. Download as it is
2. Recompress to under 48 MB
3. Recompress to under 23 MB
4. Recompress to under 9 MB
5. Audio only (.mp3)

When it's done, the file is on your clipboard, ready to paste into a chat or a folder.
The size limits fit common upload caps, such as Discord's.

## Setup

1. Install [Python](https://www.python.org/downloads/) for Windows.
2. Get [yt-dlp](https://github.com/yt-dlp/yt-dlp/releases) and [ffmpeg](https://ffmpeg.org/download.html)
   (both `ffmpeg.exe` and `ffprobe.exe`). Either put the three `.exe` files in this folder, or install them
   so they are on PATH, for example `winget install yt-dlp.yt-dlp Gyan.FFmpeg`.
3. Optional: install [Node.js](https://nodejs.org/). yt-dlp uses it to see every format YouTube offers.

Files are saved to your Downloads folder. To use another folder, set the environment variable
`YT_CLIP_OUT` to it.

You can also run it with arguments: `yt_clip.bat <link> <1-5>`.

Only download videos you have the right to keep.
