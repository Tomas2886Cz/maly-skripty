"""Cut the background out of every image in the clipboard using Photoshop's Select Subject.

Copy image files in Explorer (Ctrl+C), or copy a picture (e.g. Win+Shift+S),
then run this (or the .bat). For each image, Photoshop:
  1. opens it,
  2. runs Select > Subject,
  3. turns the selection into a layer mask (background hidden, nothing destroyed),
  4. saves a transparent PNG next to the original as cutout_<name>.png.
The documents stay open in Photoshop so you can touch up the masks.
The last result is also copied to the clipboard (as PNG with transparency).

A raw clipboard picture (not a file) is saved to your Desktop as
cutout_clipboard_<time>.png.

You can also drag files onto the .bat, or pass paths as arguments.

Options:
  --delete     delete the background pixels instead of using a layer mask
  --trim       crop away the transparent border around the subject
  --close      close each document in Photoshop after saving
  --no-save    don't write PNG files (only leave the documents open / copy)
  --no-copy    don't copy the result back to the clipboard
"""
import argparse
import io
import json
import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path

try:
    from PIL import Image, ImageGrab
except ImportError:
    sys.exit("Pillow is missing. Install it with:  py -m pip install pillow pywin32")

try:
    import win32com.client  # pywin32
except ImportError:
    win32com = None

IMAGE_EXTS = {".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif", ".tif", ".tiff", ".psd"}

# ExtendScript run inside Photoshop for each image. __ARGS__ is replaced with a JSON object.
JSX = r"""
(function () {
    var a = __ARGS__;
    var oldDialogs = app.displayDialogs;
    app.displayDialogs = DialogModes.NO;
    var doc = null;
    try {
        doc = app.open(new File(a.src));
        if (doc.mode != DocumentMode.RGB) doc.changeMode(ChangeMode.RGB);
        if (doc.layers.length > 1) doc.flatten();
        var layer = doc.activeLayer;
        if (layer.isBackgroundLayer) layer.isBackgroundLayer = false;

        // Select > Subject
        var d = new ActionDescriptor();
        d.putBoolean(stringIDToTypeID("sampleAllLayers"), false);
        executeAction(stringIDToTypeID("autoCutout"), d, DialogModes.NO);

        var hasSel = true;
        try { doc.selection.bounds; } catch (e) { hasSel = false; }
        if (!hasSel) throw new Error("Select Subject found nothing");

        if (a.delete_bg) {
            doc.selection.invert();
            doc.selection.clear();
            doc.selection.deselect();
        } else {
            // Layer > Layer Mask > Reveal Selection
            var m = new ActionDescriptor();
            m.putClass(charIDToTypeID("Nw  "), charIDToTypeID("Chnl"));
            var r = new ActionReference();
            r.putEnumerated(charIDToTypeID("Chnl"), charIDToTypeID("Chnl"), charIDToTypeID("Msk "));
            m.putReference(charIDToTypeID("At  "), r);
            m.putEnumerated(charIDToTypeID("Usng"), charIDToTypeID("UsrM"), charIDToTypeID("RvlS"));
            executeAction(charIDToTypeID("Mk  "), m, DialogModes.NO);
        }

        if (a.trim) doc.trim(TrimType.TRANSPARENT, true, true, true, true);

        if (a.dst) {
            var o = new PNGSaveOptions();
            o.compression = 6;
            o.interlaced = false;
            doc.saveAs(new File(a.dst), o, true, Extension.LOWERCASE);  // asCopy: doc keeps its name
        }
        if (a.close) doc.close(SaveOptions.DONOTSAVECHANGES);
        return "OK";
    } catch (e) {
        if (doc && a.close) { try { doc.close(SaveOptions.DONOTSAVECHANGES); } catch (e2) {} }
        return "ERR " + e.message + (e.line ? " (line " + e.line + ")" : "");
    } finally {
        app.displayDialogs = oldDialogs;
    }
})();
"""


def build_jsx(**args):
    # ensure_ascii turns non-ASCII path characters into \uXXXX escapes, safe for any encoding
    return JSX.replace("__ARGS__", json.dumps(args, ensure_ascii=True))


class Photoshop:
    """Talks to Photoshop over COM: pywin32 if installed, otherwise PowerShell."""

    def __init__(self):
        self.app = None
        if win32com is not None:
            print("Connecting to Photoshop (it is started if it isn't running; that can take a while)...")
            self.app = win32com.client.Dispatch("Photoshop.Application")
        else:
            print("pywin32 not installed; talking to Photoshop through PowerShell (slower).")

    def run(self, code):
        if self.app is not None:
            return str(self.app.DoJavaScript(code))
        fd, jsx_path = tempfile.mkstemp(suffix=".jsx")
        with os.fdopen(fd, "w", encoding="ascii") as f:
            f.write(code)
        try:
            ps = ("$ErrorActionPreference='Stop';"
                  "$p = New-Object -ComObject Photoshop.Application;"
                  f"Write-Output ($p.DoJavaScriptFile('{jsx_path}'))")
            r = subprocess.run(["powershell", "-NoProfile", "-NonInteractive", "-Command", ps],
                               capture_output=True, text=True)
            if r.returncode != 0:
                raise RuntimeError((r.stderr or r.stdout).strip()[-500:])
            return r.stdout.strip()
        finally:
            Path(jsx_path).unlink(missing_ok=True)


def copy_png_to_clipboard(png_path):
    """Put the PNG on the clipboard as 'PNG' (keeps transparency) plus a DIB fallback."""
    try:
        import win32clipboard
    except ImportError:
        print("(pywin32 not installed, so the result was not copied to the clipboard)")
        return False
    img = Image.open(png_path).convert("RGBA")
    png = io.BytesIO()
    img.save(png, "PNG")
    # DIB fallback for apps that don't read PNG: white background, since plain DIB loses alpha
    flat = Image.new("RGB", img.size, (255, 255, 255))
    flat.paste(img, mask=img.split()[3])
    bmp = io.BytesIO()
    flat.save(bmp, "BMP")
    win32clipboard.OpenClipboard()
    try:
        win32clipboard.EmptyClipboard()
        win32clipboard.SetClipboardData(win32clipboard.RegisterClipboardFormat("PNG"), png.getvalue())
        win32clipboard.SetClipboardData(win32clipboard.CF_DIB, bmp.getvalue()[14:])  # strip BMP file header
    finally:
        win32clipboard.CloseClipboard()
    return True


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
    ap.add_argument("--delete", action="store_true", help="delete background pixels instead of masking")
    ap.add_argument("--trim", action="store_true", help="crop transparent edges around the subject")
    ap.add_argument("--close", action="store_true", help="close documents in Photoshop after saving")
    ap.add_argument("--no-save", action="store_true", help="don't write PNG files")
    ap.add_argument("--no-copy", action="store_true", help="don't copy the result to the clipboard")
    a = ap.parse_args()
    if a.no_save and a.close:
        sys.exit("--no-save with --close would throw the result away.")

    jobs = []  # (source path, output path, label, temp source to delete)
    if a.files:
        files = [Path(f) for f in a.files]
    else:
        clip = ImageGrab.grabclipboard()
        if isinstance(clip, list):
            files = [Path(f) for f in clip]
        elif isinstance(clip, Image.Image):
            files = []
            stamp = time.strftime("%Y%m%d_%H%M%S")
            tmp = Path(tempfile.gettempdir()) / f"clipboard_{stamp}.png"
            clip.save(tmp)
            desktop = Path.home() / "Desktop"
            folder = desktop if desktop.is_dir() else Path.cwd()
            jobs.append((tmp, unique(folder / f"cutout_clipboard_{stamp}.png"), "clipboard picture", tmp))
        else:
            print("Clipboard has no image files or image data. Copy some images first.")
            return 1

    for src in files:
        if src.is_dir() or src.suffix.lower() not in IMAGE_EXTS:
            print(f"skip    {src.name} (not an image)")
            continue
        jobs.append((src.resolve(), unique(src.resolve().with_name(f"cutout_{src.stem}.png")), src.name, None))

    if not jobs:
        print("Nothing to do.")
        return 1

    try:
        ps = Photoshop()
    except Exception as e:
        print(f"Could not reach Photoshop: {e}")
        return 1

    ok = fail = 0
    last_saved = None
    for src, dst, label, tmp in jobs:
        print(f"working {label} ...", end="", flush=True)
        try:
            code = build_jsx(src=str(src).replace("\\", "/"),
                             dst=None if a.no_save else str(dst).replace("\\", "/"),
                             delete_bg=a.delete, trim=a.trim, close=a.close)
            res = ps.run(code)
            if not res.startswith("OK"):
                raise RuntimeError(res[4:] if res.startswith("ERR ") else res or "no answer from Photoshop")
            if a.no_save:
                print(" done (left open in Photoshop)")
            else:
                print(f" done -> {dst}")
                last_saved = dst
            ok += 1
        except Exception as e:
            print(f" FAILED: {e}")
            fail += 1
        finally:
            if tmp is not None:  # Photoshop has already loaded it
                Path(tmp).unlink(missing_ok=True)

    if last_saved and not a.no_copy and last_saved.is_file():
        if copy_png_to_clipboard(last_saved):
            print(f"\nCopied {last_saved.name} to the clipboard.")

    print(f"\n{ok} cut out, {fail} failed.")
    return 1 if fail else 0


if __name__ == "__main__":
    sys.exit(main())
