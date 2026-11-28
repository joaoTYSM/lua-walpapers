@echo off
title lua_walpapers - instalador
powershell -NoProfile -ExecutionPolicy Bypass -Command "iex ((Get-Content -LiteralPath '%~f0' -Raw) -split '(?m)^#PS#\r?$')[1]"
pause
exit /b
#PS#
$ErrorActionPreference='Stop'
[Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
$base=Join-Path $env:LOCALAPPDATA 'lua_walpapers'
$tmp=Join-Path $env:TEMP 'lua_walpapers_src'
Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $tmp,$base | Out-Null
$zip=Join-Path $tmp 'repo.zip'
$ok=$false
foreach($br in 'main','master'){
  try{ Write-Host "Baixando joaoTYSM/lua-walpapers ($br)..."
    Invoke-WebRequest "https://github.com/joaoTYSM/lua-walpapers/archive/refs/heads/$br.zip" -OutFile $zip -UseBasicParsing; $ok=$true; break }catch{}
}
if(-not $ok){ throw 'Nao consegui baixar o repositorio.' }
Expand-Archive $zip $tmp -Force
$src=(Get-ChildItem $tmp -Directory | Select-Object -First 1).FullName
Write-Host 'Compilando...'
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $src 'build.ps1')
$dist=Join-Path $src 'dist'
if(-not (Test-Path "$dist\lua_walpapers.exe")){ throw 'Falha na compilacao.' }
Get-Process lua_walpapers -ErrorAction SilentlyContinue | Stop-Process -Force
Copy-Item "$dist\*" $base -Recurse -Force
Copy-Item (Join-Path $src 'icon.ico') $base -Force
$sh=New-Object -ComObject WScript.Shell
$l=$sh.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) 'lua_walpapers.lnk'))
$l.TargetPath="$base\lua_walpapers.exe"; $l.WorkingDirectory=$base; $l.IconLocation="$base\icon.ico"; $l.Save()
Write-Host 'Instalado! Abrindo...' -ForegroundColor Green
Start-Process "$base\lua_walpapers.exe"
