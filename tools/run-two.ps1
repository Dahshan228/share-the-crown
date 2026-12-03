# Two real game instances on this PC, host + client over 127.0.0.1 (Test\LocalLink.cs), running Test\TestDriver.cs.
#   powershell -File tools\run-two.ps1 [-Scenario fake] [-TimeoutSec 900]
# Results: BepInEx\tfmp-test-results-{host,client}.log. Saves are never written in test mode. The game must not be
# running (the DLL can't be replaced while it is) and nobody should be playing.
#
# Launching thronefall.exe a second time goes through GameLaunchHelper, which hands off to the running copy and exits.
# Invoke-CommandInDesktopPackage starts the exe inside the package directly, so a second copy really runs.
param([string]$Scenario = '', [int]$TimeoutSec = 900)
$pkg = Get-AppxPackage Mythwright.Thronefall
$bep = 'C:\XboxGames\Thronefall\Content\BepInEx'
Remove-Item "$bep\tfmp-test-results-*.log" -ErrorAction SilentlyContinue

function Start-Copy([string]$role) {
    $a = "-screen-width 640 -screen-height 360 -screen-fullscreen 0 -window-mode windowed -tfmp-role $role"
    if ($Scenario) { $a += " -tfmp-scenario $Scenario" }
    Invoke-CommandInDesktopPackage -PackageFamilyName $pkg.PackageFamilyName -AppId Game `
        -Command (Join-Path $pkg.InstallLocation 'thronefall.exe') -Args $a -PreventBreakaway
}

function Get-Copies { Get-CimInstance Win32_Process -Filter "Name='thronefall.exe'" | Where-Object { $_.CommandLine -like '*-tfmp-role*' } }

# Unity's "single-instance=" in boot.config also makes a second copy exit at startup. Drop it only while the copies
# start (Unity reads it once at launch) and always put the original back.
$boot = 'C:\XboxGames\Thronefall\Content\thronefall_Data\boot.config'
$bootOrig = [IO.File]::ReadAllText($boot)
try {
    [IO.File]::WriteAllText($boot, ($bootOrig -replace '(?m)^single-instance=.*\r?\n', ''))
    Start-Copy host
    if ($Scenario -ne 'fake') {
        Start-Sleep 15
        Start-Copy client
    }
    Start-Sleep 20
} finally {
    [IO.File]::WriteAllText($boot, $bootOrig)
}
"copies running: $(@(Get-Copies).Count)"

$want = if ($Scenario -eq 'fake') { 1 } else { 2 }
$deadline = (Get-Date).AddSeconds($TimeoutSec)
while ((Get-Date) -lt $deadline) {
    Start-Sleep 5
    $done = @(Get-ChildItem "$bep\tfmp-test-results-*.log" -ErrorAction SilentlyContinue |
              Where-Object { Select-String -Path $_.FullName -Pattern '\sDONE\s' -Quiet })
    if ($done.Count -ge $want) { break }
    if (-not (Get-Copies)) { 'no copy running'; break }
}
Get-ChildItem "$bep\tfmp-test-results-*.log" -ErrorAction SilentlyContinue | ForEach-Object { "===== $($_.Name)"; Get-Content $_.FullName }
Get-Copies | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
'finished'
