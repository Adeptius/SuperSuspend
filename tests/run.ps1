# Збирає й запускає перевірки заморозки. Поки йдуть, на екрані блиматимуть тестові вікна.
# Запуск: powershell -ExecutionPolicy Bypass -File tests\run.ps1 [режими з Target.cs або tray]
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path -Parent $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$options = '/nologo', '/codepage:65001', '/platform:x64', "/win32manifest:$root\src\app.manifest",
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll'
New-Item -ItemType Directory -Force "$root\bin" | Out-Null

& $csc $options /target:winexe "/out:$root\bin\target.exe" "$root\tests\Target.cs"
if ($LASTEXITCODE -ne 0) { throw 'target.exe не зібрався.' }
$sources = Get-ChildItem "$root\src\*.cs" -Exclude Program.cs | ForEach-Object { $_.FullName }
& $csc $options /target:exe "/out:$root\bin\tests.exe" $sources "$root\tests\FreezerTest.cs"
if ($LASTEXITCODE -ne 0) { throw 'tests.exe не зібрався.' }

& "$root\bin\tests.exe" $args
exit $LASTEXITCODE
