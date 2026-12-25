# Converts .webp images to PNG or JPG, next to the original. The original is kept.
# Used by the Explorer right-click entries. Usage: webp-convert.ps1 png|jpg <file> [<file> ...]
param(
    [Parameter(Mandatory)][ValidateSet('png', 'jpg')][string]$Format,
    [Parameter(ValueFromRemainingArguments)][string[]]$Files
)

Add-Type -AssemblyName PresentationCore, WindowsBase, System.Windows.Forms

function Get-FreeName([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return $path }
    $dir = [IO.Path]::GetDirectoryName($path)
    $base = [IO.Path]::GetFileNameWithoutExtension($path)
    $ext = [IO.Path]::GetExtension($path)
    $n = 2
    while (Test-Path -LiteralPath (Join-Path $dir "$base ($n)$ext")) { $n++ }
    Join-Path $dir "$base ($n)$ext"
}

function Convert-WithWic([string]$src, [string]$dst) {
    # Windows' own WebP codec (WebP Image Extensions)
    $in = [IO.File]::OpenRead($src)
    try {
        $dec = [Windows.Media.Imaging.BitmapDecoder]::Create($in,
            [Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat,
            [Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
        $frame = $dec.Frames[0]
        if ($Format -eq 'png') {
            $enc = New-Object Windows.Media.Imaging.PngBitmapEncoder
            $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($frame))
        } else {
            # JPG has no transparency: put the picture on white so clear areas don't turn black
            $w = $frame.PixelWidth; $h = $frame.PixelHeight
            $dv = New-Object Windows.Media.DrawingVisual
            $dc = $dv.RenderOpen()
            $rect = New-Object Windows.Rect 0, 0, $w, $h
            $dc.DrawRectangle([Windows.Media.Brushes]::White, $null, $rect)
            $dc.DrawImage($frame, $rect)
            $dc.Close()
            $rt = New-Object Windows.Media.Imaging.RenderTargetBitmap $w, $h, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
            $rt.Render($dv)
            $enc = New-Object Windows.Media.Imaging.JpegBitmapEncoder
            $enc.QualityLevel = 95
            $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($rt))
        }
    } finally { $in.Dispose() }
    $out = [IO.File]::Create($dst)
    try { $enc.Save($out) } finally { $out.Dispose() }
}

function Convert-WithFfmpeg([string]$src, [string]$dst) {
    $ff = Get-Command ffmpeg -ErrorAction SilentlyContinue
    if (-not $ff) { throw 'Windows could not read this WebP and ffmpeg is not installed.' }
    if ($Format -eq 'png') {
        & $ff.Source -hide_banner -loglevel error -n -i $src -frames:v 1 $dst
    } else {
        & $ff.Source -hide_banner -loglevel error -n -i $src -filter_complex `
            "color=white[bg];[bg][0:v]scale2ref[bg][img];[bg][img]overlay=shortest=1,format=yuvj444p" `
            -frames:v 1 -q:v 2 $dst
    }
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $dst)) { throw 'ffmpeg could not convert it.' }
}

$failed = @()
foreach ($f in $Files) {
    if (-not $f -or -not (Test-Path -LiteralPath $f)) { continue }
    $dst = Get-FreeName ([IO.Path]::ChangeExtension($f, $Format))
    try {
        try { Convert-WithWic $f $dst }
        catch {
            if (Test-Path -LiteralPath $dst) { Remove-Item -LiteralPath $dst -Force }
            Convert-WithFfmpeg $f $dst
        }
    } catch {
        $failed += "$([IO.Path]::GetFileName($f)): $($_.Exception.Message)"
    }
}

if ($failed) {
    [Windows.Forms.MessageBox]::Show(($failed -join "`n"), 'WebP convert failed', 'OK', 'Warning') | Out-Null
}
