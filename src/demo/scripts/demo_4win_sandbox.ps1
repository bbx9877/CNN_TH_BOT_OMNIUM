param(
    [string]$Tag = "demo_4win",
    [string]$Seeds = "31001,31002,31004,31005",
    [int]$Workers = 4,
    [int]$PresentEvery = 8,
    [ValidateSet("PhaseB_LNNNN", "Std_Dual_LNN")][string]$Mode = "PhaseB_LNNNN",
    [string]$GameExe = "",
    [int]$TimeoutSec = 900,
    [int]$OriginX = 24,
    [int]$OriginY = 24,
    [int]$Gap = 14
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
$CfgPath = Join-Path $RepoRoot "configs\lunatic.cfg"

if ([string]::IsNullOrWhiteSpace($GameExe)) { $GameExe = $env:TH07_EXE }
if ([string]::IsNullOrWhiteSpace($GameExe) -or -not (Test-Path $GameExe)) {
    throw "Please specify -GameExe <path-to-th07.exe> or set the TH07_EXE environment variable."
}
foreach ($req in @($GameExe, $BotExe, $FastBootExe, $DllPath, $InjectExe, $DemoDll, $ModelPath, $CfgPath)) {
    if (-not (Test-Path $req)) { throw "MISSING_FILE: $req" }
}

[System.Reflection.Assembly]::LoadFrom($DemoDll) | Out-Null

$wantMd5 = "0126AFCE1E805370D36C3482445E98DA"
$gotMd5 = (Get-FileHash -Algorithm MD5 -Path $GameExe).Hash.ToUpper()
if ($gotMd5 -ne $wantMd5) { throw "PRISTINE_MD5_MISMATCH_PRE: expected $wantMd5 got $gotMd5" }
Write-Host ("MD5_OK={0} (PRISTINE)" -f $gotMd5)

function Cleanup-Procs {
    Get-Process -Name th07, FastBoot, Th07Bot -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 300
}

$pCoreMasks = [Th07DemoNative.NativeHelper]::GetPCoreMasks()
if ($Workers -lt 1) { $Workers = 1 }
if ($Workers -gt $pCoreMasks.Length) { $Workers = $pCoreMasks.Length }

$seedList = @($Seeds -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne "" })
if ($seedList.Count -eq 0) { $seedList = @("31001", "31002", "31004", "31005") }
$seedQueue = New-Object System.Collections.Generic.Queue[string]
foreach ($s in $seedList) { $seedQueue.Enqueue($s) }
$totalSeeds = $seedQueue.Count

$runDir = Join-Path $RepoRoot "runs"
New-Item -ItemType Directory -Force -Path $runDir | Out-Null

Cleanup-Procs
Copy-Item -Path $CfgPath -Destination (Join-Path (Split-Path $GameExe -Parent) "th07.cfg") -Force

$modeExtra = @(
    "--plannerv3", "--lexcurve2",
    "--reachgrid", "--rgstride", "2", "--rgw", "0.50", "--rgpad", "1.5",
    "--valnet", $ModelPath, "--valnetstride", "2", "--valnetw", "1.0",
    "--valnetwall", "1.10", "--valnetalt", "0.60"
)
if ($Mode -eq "PhaseB_LNNNN") { $modeExtra = @("--nofocus", "--nofire") + $modeExtra }

$maskDesc = ($pCoreMasks[0..($Workers - 1)] | ForEach-Object { "0x{0:X}" -f $_ }) -join ","
Write-Host ("PHASE=STARTING_4WIN_SANDBOX Mode={0} Workers={1} Masks=[{2}] PresentEvery={3} Seeds=[{4}]" -f $Mode, $Workers, $maskDesc, $PresentEvery, ($seedList -join ","))

$slots = New-Object object[] $Workers
$completed = 0; $lnnCount = 0; $totBombs = 0
$swAll = [System.Diagnostics.Stopwatch]::StartNew()
$lastDash = [System.Diagnostics.Stopwatch]::StartNew()

try {
    while ($seedQueue.Count -gt 0 -or @($slots | Where-Object { $null -ne $_ }).Count -gt 0) {
        for ($w = 0; $w -lt $Workers; $w++) {
            if ($null -eq $slots[$w] -and $seedQueue.Count -gt 0) {
                $seed = $seedQueue.Dequeue()
                $mask = $pCoreMasks[$w]
                $logPath = Join-Path $runDir ("{0}_w{1}_s{2}_{3}.log" -f $Tag, $w, $seed, (Get-Date -Format "MMdd_HHmmss"))

                $gpid = -1; $bootOk = $false
                for ($try = 1; $try -le 2; $try++) {
                    $bootOut = & $FastBootExe --nokill --game $GameExe --difficulty 3 --cfg $CfgPath 2>&1
                    $mPid = [regex]::Match(($bootOut | Out-String), "FASTBOOT_OK.*pid=(\d+)")
                    if ($mPid.Success) {
                        $gpid = [int]$mPid.Groups[1].Value
                        $injOut = & $InjectExe $gpid $DllPath 2>&1
                        if ($LASTEXITCODE -eq 0) { $bootOk = $true; break }
                        try { Stop-Process -Id $gpid -Force -ErrorAction SilentlyContinue } catch {}
                        $gpid = -1
                    }
                    Start-Sleep -Milliseconds 400
                }
                if (-not $bootOk) { $completed++; continue }

                [Th07DemoNative.NativeHelper]::TuneProcess($gpid, $mask) | Out-Null
                $title = ("TH07 Sandbox W{0} | Seed {1} | {2} | Render 1/{3}" -f $w, $seed, $Mode, $PresentEvery)
                $tileInfo = [Th07DemoNative.NativeHelper]::TileWindow2x2($gpid, $w, $OriginX, $OriginY, $Gap, $title)
                Write-Host ("  [W{0}] TILED {1}" -f $w, $tileInfo)

                $botArgs = @(
                    "--sandbox", "--sbxlag", "0", "--sbxpresent", "$PresentEvery", "--pv3fast", "1",
                    "--pid", "$gpid", "--frames", "900000", "--stopwhenfrozen", "2500",
                    "--p", "spawnVel=2", "--p", "wallClamp=1", "--p", "bottomMargin=90", "--p", "aimW=80",
                    "--skip", "1", "--fixseed", "$seed", "--seedat", "30", "--log", $logPath
                ) + $modeExtra

                $swSlot = [System.Diagnostics.Stopwatch]::StartNew()
                $bproc = Start-Process -FilePath $BotExe -ArgumentList $botArgs -PassThru -NoNewWindow
                [Th07DemoNative.NativeHelper]::TuneProcess($bproc.Id, $mask) | Out-Null

                $slots[$w] = [PSCustomObject]@{
                    SlotIdx = $w; Seed = $seed; GamePid = $gpid; BotProc = $bproc; LogPath = $logPath; Sw = $swSlot
                }
                Write-Host ("[{0}] [W{1} mask=0x{2:X}] STARTED seed={3} gpid={4} bpid={5}" -f (Get-Date -Format "HH:mm:ss"), $w, $mask, $seed, $gpid, $bproc.Id)
            }
        }

        $anyFinished = $false
        for ($w = 0; $w -lt $Workers; $w++) {
            $sl = $slots[$w]
            if ($null -eq $sl) { continue }
            $timedOut = $sl.Sw.Elapsed.TotalSeconds -ge $TimeoutSec
            if ($sl.BotProc.HasExited -or $timedOut) {
                $sl.Sw.Stop()
                try { if (-not $sl.BotProc.HasExited) { $sl.BotProc.Kill() } } catch {}
                try { Stop-Process -Id $sl.GamePid -Force -ErrorAction SilentlyContinue } catch {}
                Start-Sleep -Milliseconds 150

                $resTxt = if ($timedOut) { "TIMEOUT" } else { "FINISHED" }
                if (Test-Path $sl.LogPath) {
                    $lines = Get-Content $sl.LogPath -Tail 15 -ErrorAction SilentlyContinue
                    $cleared = @($lines | Where-Object { $_ -match '^CLEARED_STOP ' }).Count -gt 0
                    $dl = $lines | Where-Object { $_ -match '^DONE ' } | Select-Object -Last 1
                    if ($dl) {
                        $d = if ($dl -match 'deaths=(\d+)') { [int]$Matches[1] } else { -1 }
                        $b = if ($dl -match 'bombsUsed=(\d+)') { [int]$Matches[1] } else { -1 }
                        $fps = if ($dl -match 'gameFps=(\d+)') { [int]$Matches[1] } else { 0 }
                        if ($b -gt 0) { $totBombs += $b }
                        if ($cleared -and $d -eq 0 -and $b -eq 0) { $resTxt = "LNN"; $lnnCount++ }
                        elseif ($cleared -and $d -eq 0) { $resTxt = "0-death 1CC" }
                        elseif ($cleared) { $resTxt = "1CC" }
                        Write-Host ("[{0}] [W{1}] DONE s{2}: {3} deaths={4} bombs={5} fps={6} wall={7:F1}s" -f
                            (Get-Date -Format "HH:mm:ss"), $w, $sl.Seed, $resTxt, $d, $b, $fps, $sl.Sw.Elapsed.TotalSeconds)
                    }
                }
                $completed++; $slots[$w] = $null; $anyFinished = $true
            }
        }

        if ($lastDash.Elapsed.TotalSeconds -ge 2) {
            $parts = @()
            for ($w = 0; $w -lt $Workers; $w++) {
                $sl = $slots[$w]
                if ($null -eq $sl) { continue }
                $pr = [Th07DemoNative.NativeHelper]::ReadSandboxProgress($sl.GamePid)
                if ($pr.Ok) {
                    $fps = if ($sl.Sw.Elapsed.TotalSeconds -gt 0.5) { [int]($pr.FrameCount / $sl.Sw.Elapsed.TotalSeconds) } else { 0 }
                    $parts += ("W{0}(s{1}):S{2} fs={3} nb={4} b={5:F0} d={6:F0} ~{7}fps" -f $w, $sl.Seed, $pr.Stage, $pr.FramesThisStage, $pr.Bullets, $pr.BombsUsed, $pr.Deaths, $fps)
                } else {
                    $parts += ("W{0}(s{1}):boot" -f $w, $sl.Seed)
                }
            }
            if ($parts.Count -gt 0) { Write-Host ("SBX_DASH {0}/{1} | {2}" -f $completed, $totalSeeds, ($parts -join " | ")) }
            $lastDash.Restart()
        }
        if (-not $anyFinished) { Start-Sleep -Milliseconds 350 }
    }
}
finally {
    for ($w = 0; $w -lt $Workers; $w++) {
        $sl = $slots[$w]
        if ($null -ne $sl) {
            try { if (-not $sl.BotProc.HasExited) { $sl.BotProc.Kill() } } catch {}
            try { Stop-Process -Id $sl.GamePid -Force -ErrorAction SilentlyContinue } catch {}
        }
    }
    Cleanup-Procs
    $swAll.Stop()
    $postMd5 = (Get-FileHash -Algorithm MD5 -Path $GameExe).Hash.ToUpper()
    Write-Host ("SANDBOX_SUMMARY LNN={0}/{1} Bombs={2} Wall={3:F1}s POST_MD5={4} MATCH={5}" -f
        $lnnCount, $totalSeeds, $totBombs, $swAll.Elapsed.TotalSeconds, $postMd5, ($postMd5 -eq $wantMd5))
}
