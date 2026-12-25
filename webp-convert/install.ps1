# Adds "Convert to PNG" and "Convert to JPG" to the right-click menu of .webp files.
# Current user only, no admin needed. Run uninstall.ps1 to take them away again.
# The entries point at this folder, so keep it where it is after installing.
$script = Join-Path $PSScriptRoot 'webp-convert.ps1'
$root = 'HKCU:\Software\Classes\SystemFileAssociations\.webp\shell'

foreach ($fmt in 'png', 'jpg') {
    $key = "$root\WebpConvert$($fmt.ToUpper())"
    New-Item -Path "$key\command" -Force | Out-Null
    Set-ItemProperty -Path $key -Name '(default)' -Value "Convert to $($fmt.ToUpper())"
    Set-ItemProperty -Path $key -Name 'Icon' -Value 'imageres.dll,-72'
    # Keep the entry when more than 15 files are selected (Explorer runs it once per file)
    Set-ItemProperty -Path $key -Name 'MultiSelectModel' -Value 'Player'
    # conhost --headless keeps a console window from flashing up
    $cmd = "conhost.exe --headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$script`" $fmt `"%1`""
    Set-ItemProperty -Path "$key\command" -Name '(default)' -Value $cmd
}
Write-Host 'Done. Right-click a .webp file (Show more options on Windows 11) to see Convert to PNG / JPG.'
