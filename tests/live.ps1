# Натискає справжні Ctrl+F1 і F1 на піддослідному вікні: перевіряє запущену програму, а не її код усередині тесту.
# Потрібні запущений dist\SuperSuspend.exe і bin\target.exe (його збирає tests\run.ps1).
# Запуск: powershell -ExecutionPolicy Bypass -File tests\live.ps1
[Console]::OutputEncoding = [Text.Encoding]::UTF8
Add-Type -Name Win -Namespace Live -MemberDefinition @'
[DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, IntPtr extra);
[DllImport("user32.dll")] public static extern void mouse_event(uint flags, int x, int y, int data, IntPtr extra);
[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
[DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);
[DllImport("user32.dll")] public static extern bool IsIconic(IntPtr window);
'@
$root = Split-Path -Parent $PSScriptRoot
$ini = "$root\dist\SuperSuspend.ini"
$failed = 0

function Test-Frozen($process) { [bool](Select-String -Path $ini -Pattern "^frozen=$($process.Id)\|" -Quiet) }
function Send-Key([byte[]]$keys, [int]$holdMs) {
    foreach ($key in $keys) { [Live.Win]::keybd_event($key, 0, 0, 0) }
    Start-Sleep -Milliseconds $holdMs
    [array]::Reverse($keys)
    foreach ($key in $keys) { [Live.Win]::keybd_event($key, 0, 2, 0) }
}
function Assert-That([bool]$ok, [string]$what) {
    if (-not $ok) { $script:failed++ }
    '  ' + $(if ($ok) { '+ ' } else { '- ПОМИЛКА: ' }) + $what
}

if (-not (Get-Process SuperSuspend -ErrorAction SilentlyContinue)) { throw 'SuperSuspend не запущений.' }
foreach ($case in @('normal', 0), @('fullscreen', 80), @('slow', 80)) {
    $mode, $hold = $case
    "$mode, клавішу тримаємо $hold мс"
    $target = Start-Process "$root\bin\target.exe" $mode -PassThru
    try {
        Start-Sleep -Milliseconds 700
        $target.Refresh()
        $window = $target.MainWindowHandle
        [Live.Win]::mouse_event(1, 0, 0, 0, 0) # порожня подія: інакше Windows не дасть змінити активне вікно
        [void][Live.Win]::SetForegroundWindow($window)
        Start-Sleep -Milliseconds 200
        # Інакше заморозили б те, з чим зараз працює користувач
        if ([Live.Win]::GetForegroundWindow() -ne $window) { Assert-That $false 'вікно не активне, клавіш не натискаю'; continue }

        Send-Key (0x11, 0x70) $hold
        Start-Sleep -Milliseconds 700
        Assert-That ((Test-Frozen $target) -and -not [Live.Win]::IsWindowVisible($window)) 'Ctrl+F1 заморозив і сховав'
        if (-not (Test-Frozen $target)) { continue } # F1 дісталась би активній програмі

        Send-Key (, 0x70) $hold
        Start-Sleep -Milliseconds 1100
        Assert-That (-not (Test-Frozen $target)) 'F1 розморозила'
        Assert-That ([Live.Win]::IsWindowVisible($window) -and -not [Live.Win]::IsIconic($window)) 'вікно розгорнуте'
        Assert-That ([Live.Win]::GetForegroundWindow() -eq $window) 'вікно у фокусі'
    }
    finally { Stop-Process -Id $target.Id }
}
if ($failed) { "FAILED: $failed" } else { 'OK' }
exit $failed
