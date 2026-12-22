param(
    [string]$GameExe = "",
    [switch]$Mute,
    [switch]$KillOnExit,
    [int]$WinX = 48,
    [int]$WinY = 120
)

$ErrorActionPreference = "Stop"
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..\..")).Path
$BinDir = Join-Path $RepoRoot "bin"
$BotExe = Join-Path $BinDir "Th07Bot.exe"
$FastBootExe = Join-Path $BinDir "FastBoot.exe"
$DemoDll = Join-Path $BinDir "DemoNative.dll"
$ModelPath = Join-Path $RepoRoot "models\valnet_v2_basin.bin"
$cfgRel = if ($Mute) { "configs\lunatic.cfg" } else { "configs\lunatic_audio.cfg" }
$CfgPath = Join-Path $RepoRoot $cfgRel

if ([string]::IsNullOrWhiteSpace($GameExe)) { $GameExe = $env:TH07_EXE }
if ([string]::IsNullOrWhiteSpace($GameExe) -or -not (Test-Path $GameExe)) {
    throw "Please specify -GameExe <path-to-th07.exe> or set the TH07_EXE environment variable."
}
foreach ($req in @($GameExe, $BotExe, $FastBootExe, $DemoDll, $ModelPath, $CfgPath)) {
    if (-not (Test-Path $req)) { throw "MISSING_FILE: $req" }
}

[System.Reflection.Assembly]::LoadFrom($DemoDll) | Out-Null

$expectedMd5 = "0126AFCE1E805370D36C3482445E98DA"
$gotMd5 = (Get-FileHash -Algorithm MD5 -Path $GameExe).Hash.ToUpper()
if ($gotMd5 -ne $expectedMd5) {
    throw "PRISTINE_MD5_MISMATCH: got=$gotMd5 expected=$expectedMd5"
}
Write-Host ("MD5_OK={0} (PRISTINE)" -f $gotMd5)

$runDir = Join-Path $RepoRoot "runs"
New-Item -ItemType Directory -Force -Path $runDir | Out-Null
$logPath = Join-Path $runDir ("live_60fps_{0}.log" -f (Get-Date -Format "MMdd_HHmmss"))

Get-Process -Name th07, FastBoot, Th07Bot -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

Write-Host "PHASE=BOOTING_TH07"
$bootOut = & $FastBootExe --game $GameExe --difficulty 3 --cfg $CfgPath 2>&1
$bootText = ($bootOut | Out-String)
Write-Host $bootText.Trim()
$mPid = [regex]::Match($bootText, "FASTBOOT_OK.*pid=(\d+)")
if (-not $mPid.Success) { throw "FASTBOOT_FAIL: $bootText" }
$gpid = [int]$mPid.Groups[1].Value

[Th07DemoNative.NativeHelper]::TuneProcess($gpid, [uint64]0xFF) | Out-Null
$posInfo = [Th07DemoNative.NativeHelper]::PositionWindow($gpid, $WinX, $WinY, "TH07 Live 60fps | Phase B Dual-Engine LNNNN (Zero-Intrusion)", $true)
Write-Host ("GAME_READY pid={0} {1}" -f $gpid, $posInfo)

$botArgs = @(
    "--frames", "900000",
    "--bmsync",
    "--keepactive",
    "--meminput", "4B9E68",
    "--pid", "$gpid",
    "--log", $logPath,
    "--stopwhenfrozen", "2500",
    "--p", "spawnVel=2",
    "--p", "wallClamp=1",
    "--p", "bottomMargin=90",
    "--p", "aimW=80",
    "--lexcurve2",
    "--plannerv3",
    "--pv3fast", "1",
    "--nofocus",
    "--nofire",
    "--reachgrid",
    "--rgstride", "2",
    "--rgw", "0.50",
    "--rgpad", "1.5",
    "--valnet", $ModelPath,
    "--valnetstride", "2",
    "--valnetw", "1.0",
    "--valnetwall", "1.10",
    "--valnetalt", "0.60",
    "--curvestat",
    "--skip", "1"
)

Write-Host "PHASE=RUNNING_PHASEB_60FPS_LNNNN"
$bp = Start-Process -FilePath $BotExe -ArgumentList $botArgs -PassThru -NoNewWindow
[Th07DemoNative.NativeHelper]::TuneProcess($bp.Id, [uint64]0xFF) | Out-Null

$lastStat = ""
try {
    while (-not $bp.HasExited) {
        Start-Sleep -Milliseconds 1200
        if (Test-Path $logPath) {
            try {
                $tail = Get-Content -Path $logPath -Tail 10 -ErrorAction SilentlyContinue
                $line = $tail | Where-Object { $_ -match '^DONE |^BOMB |^DEATH |^STAGE_CHANGE ' } | Select-Object -Last 1
                if ($line -and $line -ne $lastStat) {
                    $lastStat = $line
                    Write-Host ("LIVE_STAT {0}" -f $line)
                }
            } catch { }
        }
    }
    if (Test-Path $logPath) {
        $sumLines = Get-Content -Path $logPath -Tail 20 -ErrorAction SilentlyContinue |
            Where-Object { $_ -match '^(CLEARED_STOP|DONE|C2STAT|PLANNERV3|VALNET|REACHGRID) ' }
        foreach ($sl in $sumLines) { Write-Host ("SUMMARY {0}" -f $sl) }
    }
}
finally {
    if ($bp -and (-not $bp.HasExited)) { try { $bp.Kill() } catch { } }
    $gpAlive = Get-Process -Id $gpid -ErrorAction SilentlyContinue
    if ($gpAlive) {
        if ($KillOnExit) {
            Stop-Process -Id $gpid -Force -ErrorAction SilentlyContinue
        } else {
            [Th07DemoNative.NativeHelper]::RestoreGetInput($gpid) | Out-Null
        }
    }
    $postMd5 = (Get-FileHash -Algorithm MD5 -Path $GameExe).Hash.ToUpper()
    Write-Host ("POST_MD5={0} MATCH={1}" -f $postMd5, ($postMd5 -eq $expectedMd5))
}
