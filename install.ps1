# Meshmesh installer for Windows 10/11.
# Paste this into PowerShell:
#   irm https://raw.githubusercontent.com/MustafaAswany/meshmesh/main/install.ps1 | iex
#
# Installs to %LOCALAPPDATA%\Meshmesh (no admin needed), adds Start menu + desktop shortcuts,
# starts with Windows (you can turn that off from the pet's menu), and launches it.

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$dir = Join-Path $env:LOCALAPPDATA 'Meshmesh'
$exe = Join-Path $dir 'Meshmesh.exe'
$url = 'https://github.com/MustafaAswany/meshmesh/releases/latest/download/Meshmesh.exe'

New-Item -ItemType Directory -Force -Path $dir | Out-Null
Get-Process -Name Meshmesh -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

Write-Host 'Downloading Meshmesh...'
$tmp = "$exe.download"
Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $tmp
Move-Item -Force $tmp $exe

$ws = New-Object -ComObject WScript.Shell
foreach ($folder in @([Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop'))) {
    $lnk = $ws.CreateShortcut((Join-Path $folder 'Meshmesh.lnk'))
    $lnk.TargetPath = $exe
    $lnk.WorkingDirectory = $dir
    $lnk.IconLocation = "$exe,0"
    $lnk.Save()
}
Set-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'Meshmesh' -Value "`"$exe`""

# Show up in Settings > Apps so it can be uninstalled like any other app
$u = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Meshmesh'
New-Item -Path $u -Force | Out-Null
$ver = (Get-Item $exe).VersionInfo.ProductVersion
Set-ItemProperty -Path $u -Name DisplayName -Value 'Meshmesh'
Set-ItemProperty -Path $u -Name DisplayIcon -Value "$exe,0"
Set-ItemProperty -Path $u -Name Publisher -Value 'Mustafa Alaswany'
Set-ItemProperty -Path $u -Name InstallLocation -Value $dir
Set-ItemProperty -Path $u -Name UninstallString -Value "`"$exe`" --uninstall"
Set-ItemProperty -Path $u -Name URLInfoAbout -Value 'https://github.com/MustafaAswany/meshmesh'
Set-ItemProperty -Path $u -Name NoModify -Value 1 -Type DWord
Set-ItemProperty -Path $u -Name NoRepair -Value 1 -Type DWord

Start-Process $exe
Write-Host 'Done! Meshmesh is on your desktop. Right-click it for the menu.'
