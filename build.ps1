# Збирає dist\SuperSuspend.exe компілятором, який уже є в кожній Windows 10/11. Ставити нічого не треба.
# Запуск: powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$exe = "$PSScriptRoot\dist\SuperSuspend.exe"

$running = Get-Process SuperSuspend -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
if ($running) { throw 'SuperSuspend запущений з dist: спершу вийти з нього через меню в треї.' }

New-Item -ItemType Directory -Force "$PSScriptRoot\dist" | Out-Null
& "$framework\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /warn:4 /warnaserror+ `
    "/win32manifest:$PSScriptRoot\src\app.manifest" "/win32icon:$PSScriptRoot\assets\app.ico" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    "/out:$exe" "$PSScriptRoot\src\*.cs"
if ($LASTEXITCODE -ne 0) { throw 'Збірка не вдалася.' }
"Готово: $exe, $([Math]::Round((Get-Item $exe).Length / 1KB)) КБ"
