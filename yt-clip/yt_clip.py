"""Download the YouTube link on the clipboard, optionally shrink it or keep only the audio as .mp3,
and put the file on the clipboard.

Usage: yt_clip.py [url] [1-5]    With no arguments it reads the clipboard and shows the menu.
"""
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent


def find_tool(name):
    """Use the .exe next to this script if it is there, otherwise the one on PATH."""
    local = HERE / f"{name}.exe"
    if local.exists():
        return local
    found = shutil.which(name)
    return Path(found) if found else local


YT_DLP = find_tool("yt-dlp")
FFMPEG = find_tool("ffmpeg")
FFPROBE = find_tool("ffprobe")
# Where downloads go: set YT_CLIP_OUT to choose a folder, otherwise your Downloads folder.
OUT_DIR = Path(os.environ.get("YT_CLIP_OUT") or Path.home() / "Downloads")

URL_RE = re.compile(
    r"https?://(?:[\w-]+\.)?(?:youtube\.com|youtube-nocookie\.com|youtu\.be)/\S+", re.IGNORECASE
)
# Menu key -> size limit in MB, None keeps the original.
CHOICES = {"1": None, "2": 48, "3": 23, "4": 9}
MP3_CHOICE = "5"

# Minimum video kbps for each size of the short side, biggest first.
RESOLUTION_LADDER = [(4000, 1080), (1800, 720), (1000, 540), (400, 360), (150, 240), (0, 144)]
MIN_VIDEO_KBPS = 25
HEADROOM = 0.97  # Leaves room for the mp4 container.
MAX_ATTEMPTS = 3


def powershell(command, **env):
    return subprocess.run(
        ["powershell", "-NoProfile", "-NonInteractive", "-STA", "-Command", command],
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        env={**os.environ, **env},
    )


def read_clipboard_text():
    result = powershell(
        "[Console]::OutputEncoding = [Text.Encoding]::UTF8; Get-Clipboard -Raw"
    )
    return result.stdout.strip() if result.returncode == 0 else ""


def copy_file_to_clipboard(path):
    # The path goes through the environment so quotes and brackets in titles stay literal.
    result = powershell(
        "Set-Clipboard -LiteralPath $env:YT_CLIP_FILE -ErrorAction Stop; "
        "(Get-Clipboard -Format FileDropList)[0].FullName",
        YT_CLIP_FILE=str(path),
    )
    if result.returncode != 0 or result.stdout.strip().lower() != str(path).lower():
        raise RuntimeError(f"Could not copy the file to the clipboard. {result.stderr.strip()}")


def find_url(text):
    match = URL_RE.search(text or "")
    return match.group(0) if match else None


def ask_url():
    url = find_url(read_clipboard_text())
    if url:
        return url
    print("No YouTube link on the clipboard.")
    return find_url(input("Paste a link (or press Enter to quit): "))


def ask_choice(url):
    print(f"\nLink: {url}\n")
    print("  1) Download as it is")
    print("  2) Recompress to under 48 MB")
    print("  3) Recompress to under 23 MB")
    print("  4) Recompress to under 9 MB")
    print("  5) Audio only (.mp3)")
    print("  Q) Quit\n")
    while True:
        choice = input("Choice: ").strip().lower()
        if choice in CHOICES or choice in (MP3_CHOICE, "q"):
            return choice
        print("Pick 1, 2, 3, 4, 5 or Q.")


def download(url, audio_only=False):
    """Download at the best quality, preferring H.264/AAC when the resolution is the same.

    With audio_only, keep only the best audio track and convert it to .mp3.
    """
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="yt_clip_") as tmp:
        path_file = Path(tmp) / "path.txt"
        cmd = [
            str(YT_DLP),
            "--no-playlist",
            "--ffmpeg-location", str(FFMPEG.parent),
            "-P", str(OUT_DIR),
            "-o", "%(title).150B [%(id)s].%(ext)s",
            "--print-to-file", "after_move:filepath", str(path_file),
        ]
        if audio_only:
            cmd += ["-f", "bestaudio/best", "-x", "--audio-format", "mp3", "--audio-quality", "0", "--embed-metadata"]
        else:
            cmd += ["-S", "res,vcodec:h264,acodec:aac", "--merge-output-format", "mp4", "--remux-video", "mp4"]
        # YouTube needs a JavaScript runtime for the full format list, and yt-dlp only tries Deno by default.
        if shutil.which("node"):
            cmd += ["--js-runtimes", "node"]
        cmd.append(url)
        subprocess.run(cmd, check=True)
        lines = path_file.read_text(encoding="utf-8").splitlines()
    return Path(lines[-1].strip())


def probe(path):
    result = subprocess.run(
        [str(FFPROBE), "-v", "error", "-print_format", "json", "-show_format", "-show_streams", str(path)],
        capture_output=True,
        text=True,
        encoding="utf-8",
        check=True,
    )
    data = json.loads(result.stdout)
    video = next(s for s in data["streams"] if s["codec_type"] == "video")
    num, _, den = video.get("avg_frame_rate", "30/1").partition("/")
    return {
        "duration": float(data["format"]["duration"]),
        "width": int(video["width"]),
        "height": int(video["height"]),
        "fps": float(num) / float(den or 1) if float(den or 1) else 30.0,
        "has_audio": any(s["codec_type"] == "audio" for s in data["streams"]),
    }


def plan_encode(info, budget_bytes):
    """Split the size budget into audio and video bitrates, and pick a resolution that suits them."""
    total_kbps = budget_bytes * HEADROOM * 8 / 1000 / info["duration"]
    audio_kbps = 0
    if info["has_audio"]:
        audio_kbps = 128 if total_kbps >= 1000 else 96 if total_kbps >= 400 else 64 if total_kbps >= 150 else 40
    video_kbps = int(total_kbps - audio_kbps)
    if video_kbps < MIN_VIDEO_KBPS:
        minutes = info["duration"] / 60
        raise RuntimeError(f"A {minutes:.0f} minute video won't fit in that size at a watchable quality.")

    short_side = next(side for kbps, side in RESOLUTION_LADDER if video_kbps >= kbps)
    filters = []
    if short_side < min(info["width"], info["height"]):
        landscape = info["width"] >= info["height"]
        filters.append(f"scale=-2:{short_side}" if landscape else f"scale={short_side}:-2")
    if video_kbps < 2500 and info["fps"] > 31:
        filters.append("fps=30")
    return {"video_kbps": video_kbps, "audio_kbps": audio_kbps, "filters": filters}


def encode(source, dest, info, plan, workdir):
    """Two-pass x264, since that lands close to a bitrate target."""
    base = [str(FFMPEG), "-y", "-hide_banner", "-loglevel", "error", "-stats", "-i", str(source)]
    video = [
        "-c:v", "libx264", "-preset", "medium", "-pix_fmt", "yuv420p",
        "-b:v", f"{plan['video_kbps']}k", "-passlogfile:v", str(workdir / "pass"),
    ]
    if plan["filters"]:
        video += ["-vf", ",".join(plan["filters"])]

    print("Pass 1 of 2")
    subprocess.run(base + video + ["-pass:v", "1", "-an", "-f", "null", "NUL"], check=True)
    print("Pass 2 of 2")
    # Downmix to stereo, since surround AAC runs well over the requested bitrate when it's this low.
    audio = ["-c:a", "aac", "-ac", "2", "-b:a", f"{plan['audio_kbps']}k"] if info["has_audio"] else ["-an"]
    subprocess.run(base + video + ["-pass:v", "2"] + audio + ["-movflags", "+faststart", str(dest)], check=True)


def compress(source, limit_mb):
    limit_bytes = limit_mb * 1000 * 1000
    if source.stat().st_size < limit_bytes:
        print(f"Already under {limit_mb} MB, so there's nothing to recompress.")
        return source

    info = probe(source)
    dest = source.with_name(f"{source.stem}_{limit_mb}MB.mp4")
    budget = limit_bytes
    with tempfile.TemporaryDirectory(prefix="yt_clip_") as tmp:
        workdir = Path(tmp)
        temp_out = workdir / "out.mp4"
        for attempt in range(1, MAX_ATTEMPTS + 1):
            plan = plan_encode(info, budget)
            print(
                f"\nRecompressing, attempt {attempt}: video {plan['video_kbps']} kbps, "
                f"audio {plan['audio_kbps']} kbps {' '.join(plan['filters'])}"
            )
            encode(source, temp_out, info, plan, workdir)
            size = temp_out.stat().st_size
            if size < limit_bytes:
                shutil.move(str(temp_out), str(dest))
                return dest
            # Aim lower by however much this attempt went over.
            budget = int(budget * limit_bytes / size * 0.97)
            print(f"Came out at {size / 1e6:.1f} MB, which is too big. Trying again.")
    raise RuntimeError(f"Could not get the video under {limit_mb} MB.")


def run():
    args = sys.argv[1:]
    url = find_url(args[0]) if args else ask_url()
    if not url:
        print("No YouTube link to download.")
        return 1

    choice = args[1] if len(args) > 1 else ask_choice(url)
    if choice == "q":
        return 0
    if choice == MP3_CHOICE:
        final = download(url, audio_only=True)
    elif choice in CHOICES:
        original = download(url)
        limit_mb = CHOICES[choice]
        final = compress(original, limit_mb) if limit_mb else original
    else:
        print(f"Unknown choice: {choice}")
        return 1

    copy_file_to_clipboard(final)
    print(f"\nOn the clipboard: {final.name} ({final.stat().st_size / 1e6:.1f} MB)")
    print(f"Saved in: {OUT_DIR}")
    return 0


def main():
    for tool in (YT_DLP, FFMPEG, FFPROBE):
        if not tool.exists():
            print(f"Missing {tool.name}. Put it next to this script or install it so it is on PATH.")
            return 1
    try:
        return run()
    except (RuntimeError, OSError) as error:
        print(f"\nError: {error}")
    except subprocess.CalledProcessError as error:
        print(f"\nError: {Path(error.cmd[0]).name} failed with exit code {error.returncode}.")
    except (KeyboardInterrupt, EOFError):
        print("\nCancelled.")
    return 1


if __name__ == "__main__":
    sys.exit(main())
