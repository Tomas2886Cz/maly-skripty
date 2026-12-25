# Removes the "Convert to PNG / JPG" right-click entries.
$root = 'HKCU:\Software\Classes\SystemFileAssociations\.webp\shell'
foreach ($k in 'WebpConvertPNG', 'WebpConvertJPG') {
    if (Test-Path "$root\$k") { Remove-Item "$root\$k" -Recurse -Force }
}
Write-Host 'Removed.'
