"""Upscale every image in the clipboard and save it next to the original as upscale_<name>.

Copy image files in Explorer (Ctrl+C), then run this (or the .bat).
Uses waifu2x-ncnn-vulkan when it can find it, otherwise Pillow Lanczos.

If the clipboard holds a raw picture instead of files (e.g. a screenshot),
it is saved to your Desktop as upscale_clipboard_<time>.png.

You can also drag files onto the .bat, or pass paths as arguments.

Options:
  --scale N        upscale factor (default 2; waifu2x accepts 1/2/4/8/16/32)
  --method M       auto | waifu2x | lanczos   (default auto)
  --noise N        waifu2x denoise level -1..3 (default 1)
  --waifu2x PATH   path to waifu2x-ncnn-vulkan.exe (or set WAIFU2X_PATH)
"""
import argparse
import os
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path

try:
    from PIL import Image, ImageGrab
except ImportError:
    sys.exit("Pillow is missing. Install it with:  py -m pip install pillow")

IMAGE_EXTS = {".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif", ".tif", ".tiff"}
WAIFU_EXT_OK = {".png", ".jpg", ".jpeg", ".webp"}  # formats waifu2x can write
EXE = "waifu2x-ncnn-vulkan.exe" if os.name == "nt" else "waifu2x-ncnn-vulkan"
HERE = Path(__file__).resolve().parent


def find_waifu2x(explicit=None):
    candidates = [explicit, os.environ.get("WAIFU2X_PATH")]
    for c in candidates:
        if c:
            p = Path(c)
            if p.is_dir():
                p = p / EXE
            if p.is_file():
                return p.resolve()
    on_path = shutil.which("waifu2x-ncnn-vulkan")
    if on_path:
        return Path(on_path).resolve()
    # next to this script, or in a subfolder like waifu2x-ncnn-vulkan-20220728-windows\
    for p in [HERE / EXE, *HERE.glob("waifu2x*/" + EXE)]:
        if p.is_file():
            return p.resolve()
    return None


def upscale_waifu2x(exe, src, dst, scale, noise):
    # waifu2x reads png/jpg/webp only; convert anything else to a temp png first
    src, dst = src.resolve(), dst.resolve()
    tmp_in = None
    inp = src
    if src.suffix.lower() not in WAIFU_EXT_OK:
        tmp_in = Path(tempfile.mkstemp(suffix=".png")[1])
        Image.open(src).convert("RGBA").save(tmp_in)
        inp = tmp_in
    out = dst if dst.suffix.lower() in WAIFU_EXT_OK else dst.with_suffix(".png")
    try:
        cmd = [str(exe), "-i", str(inp), "-o", str(out), "-s", str(scale), "-n", str(noise)]
        r = subprocess.run(cmd, cwd=str(exe.parent), capture_output=True, text=True)
        if r.returncode != 0 or not out.is_file():
            raise RuntimeError((r.stderr or r.stdout or "unknown error").strip()[-500:])
    finally:
        if tmp_in:
            tmp_in.unlink(missing_ok=True)
    if out != dst:  # e.g. .bmp/.gif source: convert waifu2x's png back to the original format
        img = Image.open(out)
        img.load()
        save_pillow(img, dst)
        out.unlink()
    return dst


def save_pillow(img, dst):
    ext = dst.suffix.lower()
    if ext in (".jpg", ".jpeg"):
        img.convert("RGB").save(dst, quality=95, subsampling=0)
    elif ext == ".gif":
        img.convert("RGBA").convert("P", palette=Image.ADAPTIVE).save(dst)
    else:
        img.save(dst)


def upscale_lanczos(img_or_path, dst, scale):
    img = Image.open(img_or_path) if isinstance(img_or_path, Path) else img_or_path
    if img.mode not in ("RGB", "RGBA", "L", "LA"):
        img = img.convert("RGBA")
    big = img.resize((round(img.width * scale), round(img.height * scale)), Image.LANCZOS)
    save_pillow(big, dst)
    return dst


def unique(path):
    if not path.exists():
        return path
    i = 2
    while True:
        p = path.with_name(f"{path.stem}_{i}{path.suffix}")
        if not p.exists():
            return p
        i += 1


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("files", nargs="*", help="image files (default: whatever is in the clipboard)")
    ap.add_argument("--scale", type=float, default=2)
    ap.add_argument("--method", choices=["auto", "waifu2x", "lanczos"], default="auto")
    ap.add_argument("--noise", type=int, default=1, choices=[-1, 0, 1, 2, 3])
    ap.add_argument("--waifu2x", help="path to waifu2x-ncnn-vulkan executable or its folder")
    a = ap.parse_args()

    exe = None
    if a.method != "lanczos":
        exe = find_waifu2x(a.waifu2x)
        if exe and a.scale not in (1, 2, 4, 8, 16, 32):
            print(f"waifu2x can't do scale {a.scale}; using Lanczos instead.")
            exe = None
        if a.method == "waifu2x" and not exe:
            sys.exit("waifu2x-ncnn-vulkan not found (put it on PATH, next to this script, or set WAIFU2X_PATH).")
    print(f"Upscaler: {'waifu2x (' + str(exe) + ')' if exe else 'Pillow Lanczos'}, scale {a.scale:g}x\n")

    raw_image = None
    if a.files:
        files = [Path(f) for f in a.files]
    else:
        clip = ImageGrab.grabclipboard()
        if isinstance(clip, list):
            files = [Path(f) for f in clip]
        elif isinstance(clip, Image.Image):
            files, raw_image = [], clip
        else:
            print("Clipboard has no image files or image data. Copy some images in Explorer first.")
            return 1

    ok = fail = 0

    if raw_image is not None:
        desktop = Path.home() / "Desktop"
        folder = desktop if desktop.is_dir() else Path.cwd()
        dst = unique(folder / f"upscale_clipboard_{time.strftime('%Y%m%d_%H%M%S')}.png")
        src_tmp = Path(tempfile.mkstemp(suffix=".png")[1])
        try:
            raw_image.save(src_tmp)
            if exe:
                upscale_waifu2x(exe, src_tmp, dst, int(a.scale), a.noise)
            else:
                upscale_lanczos(raw_image, dst, a.scale)
            print(f"Clipboard held a picture, not files. Saved to {dst}")
            ok += 1
        except Exception as e:
            print(f"FAILED clipboard picture: {e}")
            fail += 1
        finally:
            src_tmp.unlink(missing_ok=True)

    for src in files:
        if src.is_dir() or src.suffix.lower() not in IMAGE_EXTS:
            print(f"skip    {src.name} (not an image)")
            continue
        dst = unique(src.with_name("upscale_" + src.name))
        try:
            if exe:
                try:
                    upscale_waifu2x(exe, src, dst, int(a.scale), a.noise)
                except Exception as e:
                    if a.method == "waifu2x":
                        raise
                    print(f"        waifu2x failed ({e}); falling back to Lanczos")
                    upscale_lanczos(src, dst, a.scale)
            else:
                upscale_lanczos(src, dst, a.scale)
            print(f"done    {src.name} -> {dst.name}")
            ok += 1
        except Exception as e:
            print(f"FAILED  {src.name}: {e}")
            fail += 1

    print(f"\n{ok} upscaled, {fail} failed.")
    return 1 if fail else 0


if __name__ == "__main__":
    sys.exit(main())
