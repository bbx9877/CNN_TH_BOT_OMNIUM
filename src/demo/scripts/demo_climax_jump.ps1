param(
    [int]$TargetStage = 6,
    [int]$TargetSpell = -1,
    [int]$Seed = 31001,
    [int]$FastPresent = 60,
    [ValidateSet("PhaseB_LNNNN", "Std_Dual_LNN")][string]$Mode = "PhaseB_LNNNN",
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
$DllPath = Join-Path $BinDir "Th07Sandbox.dll"
$InjectExe = Join-Path $BinDir "SbxInject.exe"
$DemoDll = Join-Path $BinDir "DemoNative.dll"
$ModelPath = Join-Path $RepoRoot "models\valnet_v2_basin.bin"
$cfgRel = if ($Mute) { "configs\lunatic.cfg" } else { "configs\lunatic_audio.cfg" }
$CfgPath = Join-Path $RepoRoot $cfgRel

if ([string]::IsNullOrWhiteSpace($GameExe)) { $GameExe = $env:TH07_EXE }
if ([string]::IsNullOrWhiteSpace($GameExe) -or -not (Test-Path $GameExe)) {
    throw "Please specify -GameExe <path-to-th07.exe> or set the TH07_EXE environment variable."
}
foreach ($req in @($GameExe, $BotExe, $FastBootExe, $DllPath, $InjectExe, $DemoDll, $ModelPath, $CfgPath)) {
    if (-not (Test-Path $req)) { throw "MISSING_FILE: $req" }
}

[System.Reflection.Assembly]::LoadFrom($DemoDll) | Out-Null

$expectedMd5 = "0126AFCE1E805370D36C3482445E98DA"
$gotMd5 = (Get-FileHash -Algorithm MD5 -Path $GameExe).Hash.ToUpper()
if ($gotMd5 -ne $expectedMd5) { throw "PRISTINE_MD5_MISMATCH: got=$gotMd5 expected=$expectedMd5" }
Write-Host ("MD5_OK={0} (PRISTINE)" -f $gotMd5)

Get-Process -Name th07, FastBoot, Th07Bot -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

$runDir = Join-Path $RepoRoot "runs"
New-Item -ItemType Directory -Force -Path $runDir | Out-Null
$ts = Get-Date -Format "MMdd_HHmmss"
$ffLog = Join-Path $runDir ("climax_ff_s{0}_{1}.log" -f $Seed, $ts)
$liveLog = Join-Path $runDir ("climax_60fps_s{0}_{1}.log" -f $Seed, $ts)

$targetDesc = if ($TargetSpell -ge 0) { "Stage $TargetStage Spell#$TargetSpell" } else { "Stage $TargetStage Start" }
Write-Host ("PHASE=FAST_FORWARD_TO Target=[{0}] Seed={1} Mode={2}" -f $targetDesc, $Seed, $Mode)

$bootOut = & $FastBootExe --game $GameExe --difficulty 3 --cfg $CfgPath 2>&1
$mPid = [regex]::Match(($bootOut | Out-String), "FASTBOOT_OK.*pid=(\d+)")
if (-not $mPid.Success) { throw "FASTBOOT_FAIL: $($bootOut | Out-String)" }
$gpid = [int]$mPid.Groups[1].Value

$injOut = & $InjectExe $gpid $DllPath 2>&1
if ($LASTEXITCODE -ne 0) {
    Stop-Process -Id $gpid -Force -ErrorAction SilentlyContinue
    throw ("INJECT_FAIL: {0}" -f ($injOut | Out-String).Trim())
}

[Th07DemoNative.NativeHelper]::TuneProcess($gpid, [uint64]0xFF) | Out-Null
[Th07DemoNative.NativeHelper]::PositionWindow($gpid, $WinX, $WinY, ("TH07 Fast-Forward -> {0} | Seed {1}" -f $targetDesc, $Seed), $true) | Out-Null

$modeExtra = @(
    "--lexcurve2", "--plannerv3", "--pv3fast", "1",
    "--reachgrid", "--rgstride", "2", "--rgw", "0.50", "--rgpad", "1.5",
    "--valnet", $ModelPath, "--valnetstride", "2", "--valnetw", "1.0",
    "--valnetwall", "1.10", "--valnetalt", "0.60"
)
if ($Mode -eq "PhaseB_LNNNN") { $modeExtra = @("--nofocus", "--nofire") + $modeExtra }

$ffArgs = @(
    "--sandbox", "--sbxlag", "0", "--sbxpresent", "$FastPresent",
    "--pid", "$gpid", "--frames", "900000", "--stopwhenfrozen", "2500",
    "--p", "spawnVel=2", "--p", "wallClamp=1", "--p", "bottomMargin=90", "--p", "aimW=80",
    "--skip", "1", "--fixseed", "$Seed", "--seedat", "30", "--log", $ffLog
) + $modeExtra

$swFf = [System.Diagnostics.Stopwatch]::StartNew()
$ffBot = Start-Process -FilePath $BotExe -ArgumentList $ffArgs -PassThru -NoNewWindow
[Th07DemoNative.NativeHelper]::TuneProcess($ffBot.Id, [uint64]0xFF) | Out-Null

$liveBot = $null; $reached = $false
$lastReport = [System.Diagnostics.Stopwatch]::StartNew()
$lastFc = 0

try {
    while (-not $ffBot.HasExited) {
        $pr = [Th07DemoNative.NativeHelper]::ReadSandboxProgress($gpid)
        if ($pr.Ok) {
            if ($TargetSpell -lt 0) {
                if ($pr.Stage -ge $TargetStage -and $pr.FramesThisStage -ge 15) { $reached = $true; break }
            } else {
                if ($pr.Stage -ge $TargetStage -and $pr.SpellActive -eq 1 -and $pr.SpellIdx -eq $TargetSpell) { $reached = $true; break }
            }
            if ($lastReport.Elapsed.TotalSeconds -ge 1.5) {
                $df = [int]($pr.FrameCount - $lastFc)
                $fps = if ($lastReport.Elapsed.TotalSeconds -gt 0.1 -and $df -gt 0) { [int]($df / $lastReport.Elapsed.TotalSeconds) } else { 0 }
                $lastFc = $pr.FrameCount
                Write-Host ("FF_STAT stage={0}/{1} fs={2} spell={3} nb={4} lives={5:F0} bombs={6:F0} deaths={7:F0} fps={8} elapsed={9:F1}s" -f
                    $pr.Stage, $TargetStage, $pr.FramesThisStage, $pr.SpellIdx, $pr.Bullets, $pr.Lives, $pr.BombsUsed, $pr.Deaths, $fps, $swFf.Elapsed.TotalSeconds)
                $lastReport.Restart()
            }
        }
        Start-Sleep -Milliseconds 40
    }
    if (-not $reached) { throw "FAST_FORWARD_ENDED_BEFORE_TARGET (check $ffLog)" }

    $swFf.Stop()
    Write-Host ("CLIMAX_TARGET_REACHED! Target=[{0}] in {1:F1}s -> Hot-swapping to Native 60fps..." -f $targetDesc, $swFf.Elapsed.TotalSeconds)

    $detOk = [Th07DemoNative.NativeHelper]::DetachSandboxToNative60($gpid)
    try { if (-not $ffBot.HasExited) { $ffBot.Kill() } } catch { }
    Start-Sleep -Milliseconds 90
    [Th07DemoNative.NativeHelper]::SetUseRelPath($gpid, 0) | Out-Null
    [Th07DemoNative.NativeHelper]::PositionWindow($gpid, $WinX, $WinY, ("TH07 Live 60fps [CLIMAX: {0}] | Phase B Dual-Engine" -f $targetDesc), $true) | Out-Null
    Write-Host ("SANDBOX_DETACHED={0} NATIVE_60FPS_RESTORED=True" -f $detOk)

    $liveArgs = @(
        "--frames", "900000", "--bmsync", "--keepactive", "--meminput", "4B9E68",
        "--pid", "$gpid", "--log", $liveLog, "--stopwhenfrozen", "2500",
        "--p", "spawnVel=2", "--p", "wallClamp=1", "--p", "bottomMargin=90", "--p", "aimW=80",
        "--curvestat", "--skip", "1"
    ) + $modeExtra

    $liveBot = Start-Process -FilePath $BotExe -ArgumentList $liveArgs -PassThru -NoNewWindow
    [Th07DemoNative.NativeHelper]::TuneProcess($liveBot.Id, [uint64]0xFF) | Out-Null
    while (-not $liveBot.HasExited) { Start-Sleep -Milliseconds 1200 }
    if (Test-Path $liveLog) {
        $sumLines = Get-Content -Path $liveLog -Tail 20 -ErrorAction SilentlyContinue |
            Where-Object { $_ -match '^(CLEARED_STOP|DONE|C2STAT|PLANNERV3|VALNET|REACHGRID) ' }
        foreach ($sl in $sumLines) { Write-Host ("SUMMARY {0}" -f $sl) }
    }
}
finally {
    if ($ffBot -and (-not $ffBot.HasExited)) { try { $ffBot.Kill() } catch { } }
    if ($liveBot -and (-not $liveBot.HasExited)) { try { $liveBot.Kill() } catch { } }
    $gpAlive = Get-Process -Id $gpid -ErrorAction SilentlyContinue
    if ($gpAlive) {
        if ($KillOnExit -or (-not $reached)) { Stop-Process -Id $gpid -Force -ErrorAction SilentlyContinue }
        else { [Th07DemoNative.NativeHelper]::RestoreGetInput($gpid) | Out-Null }
    }
    $postMd5 = (Get-FileHash -Algorithm MD5 -Path $GameExe).Hash.ToUpper()
    Write-Host ("POST_MD5={0} MATCH={1}" -f $postMd5, ($postMd5 -eq $expectedMd5))
}
