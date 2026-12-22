param(
    [string]$Tag = "eval_phaseB",
    [int[]]$Seeds = @(31001, 31002, 31003, 31004),
    [int]$Workers = 4,
    [int]$Lag = 0,
    [int]$Pv3Fast = 1,
    [int]$PinMult = 0,
    [int]$PresentEvery = 0,
    [int]$CurveStat = 1,
    [string]$RecDir = "",
    [int]$RecStride = 2,
    [string]$ExtraArgs = "",
    [string]$GameExe = "",
    [int]$TimeoutSec = 900
)

$ErrorActionPreference = "Stop"
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$BinDir = Join-Path $RepoRoot "bin"
$BotExe = Join-Path $BinDir "Th07Bot.exe"
$FastBootExe = Join-Path $BinDir "FastBoot.exe"
$DllPath = Join-Path $BinDir "Th07Sandbox.dll"
$InjectExe = Join-Path $BinDir "SbxInject.exe"
$DemoDll = Join-Path $BinDir "DemoNative.dll"
$CfgPath = Join-Path $RepoRoot "configs\lunatic.cfg"
$ModelPath = Join-Path $RepoRoot "models\valnet_v2_basin.bin"

if ([string]::IsNullOrWhiteSpace($GameExe)) { $GameExe = $env:TH07_EXE }
if ([string]::IsNullOrWhiteSpace($GameExe) -or -not (Test-Path $GameExe)) {
    throw "Please specify -GameExe <path-to-th07.exe> or set the TH07_EXE environment variable."
}
foreach ($req in @($GameExe, $BotExe, $FastBootExe, $DllPath, $InjectExe, $DemoDll, $CfgPath, $ModelPath)) {
    if (-not (Test-Path $req)) { throw "MISSING_FILE: $req" }
}

[System.Reflection.Assembly]::LoadFrom($DemoDll) | Out-Null

$wantMd5 = "0126AFCE1E805370D36C3482445E98DA"
$gotMd5 = (Get-FileHash -Algorithm MD5 -Path $GameExe).Hash.ToUpper()
if ($gotMd5 -ne $wantMd5) { throw "PRISTINE_MD5_MISMATCH_PRE: expected $wantMd5 got $gotMd5" }

function Cleanup-Procs {
    Get-Process -Name th07, FastBoot, Th07Bot -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 300
}

function Parse-RunLog([int]$Seed, [string]$LogPath, [double]$WallS, [bool]$TimedOut) {
    $cleared = $false; $d = -1; $l = -1; $b = -1; $score = 0; $graze = 0; $fps = 0
    $db1 = 0; $db0 = 0; $frames = 0; $pv3ms = 0.0; $rdms = 0.0; $rescue = 0; $ics = 0
    $hotspots = @()
    if (Test-Path $LogPath) {
        $lines = Get-Content -Path $LogPath -ErrorAction SilentlyContinue
        foreach ($ln in $lines) {
            if ($ln -match '^CLEARED_STOP ') { $cleared = $true }
            elseif ($ln -match '^BOMB .*db=(\d).*stage=(\d+).*spell=(-?\d+)') {
                if ([int]$Matches[1] -eq 1) { $db1++ } else { $db0++ }
                $hotspots += ("S{0}:sp{1}" -f $Matches[2], $Matches[3])
            }
            elseif ($ln -match '^DONE ') {
                if ($ln -match 'deaths=(\d+)') { $d = [int]$Matches[1] }
                if ($ln -match 'lives=(\d+)') { $l = [int]$Matches[1] }
                if ($ln -match 'bombsUsed=(\d+)') { $b = [int]$Matches[1] }
                if ($ln -match 'score=(\d+)') { $score = [long]$Matches[1] }
                if ($ln -match 'graze=(\d+)') { $graze = [int]$Matches[1] }
                if ($ln -match 'decisions=(\d+)') { $frames = [int]$Matches[1] }
                if ($ln -match 'gameFps=(\d+)') { $fps = [int]$Matches[1] }
                if ($ln -match 'readMs=([0-9.]+)') { $rdms = [double]$Matches[1] }
            }
            elseif ($ln -match '^PLANNERV3 ') {
                if ($ln -match 'msPerCall=([0-9.]+)') { $pv3ms = [double]$Matches[1] }
                if ($ln -match 'rescueWins=(\d+)') { $rescue = [int]$Matches[1] }
                if ($ln -match 'icsDemotions=(\d+)') { $ics = [int]$Matches[1] }
            }
        }
    }
    $result = if ($TimedOut) { "TIMEOUT" } elseif ($cleared -and $d -eq 0 -and $b -eq 0) { "LNN" } elseif ($cleared -and $d -eq 0) { "0-death 1CC" } elseif ($cleared) { "1CC" } else { "FAIL" }
    return [PSCustomObject]@{
        Seed = $Seed; Result = $result; Cleared = $cleared; Deaths = $d; Lives = $l;
        BombsUsed = $b; Db1 = $db1; Db0 = $db0; Score = $score; Graze = $graze;
        Frames = $frames; FPS = $fps; WallS = [Math]::Round($WallS, 1);
        PV3ms = $pv3ms; ReadMs = $rdms; Rescue = $rescue; ICS = $ics;
        Hotspots = if ($hotspots.Count -gt 0) { $hotspots -join "," } else { "-" }
    }
}

$pCoreMasks = [Th07DemoNative.NativeHelper]::GetPCoreMasks()
if ($Workers -lt 1) { $Workers = 1 }
if ($Workers -gt $pCoreMasks.Length) { $Workers = $pCoreMasks.Length }

$runDir = Join-Path $RepoRoot "runs"
New-Item -ItemType Directory -Force -Path $runDir | Out-Null
Cleanup-Procs
Copy-Item -Path $CfgPath -Destination (Join-Path (Split-Path $GameExe -Parent) "th07.cfg") -Force

$extraTokens = @()
if (-not [string]::IsNullOrWhiteSpace($ExtraArgs)) {
    $extraTokens = @($ExtraArgs.Trim() -split '\s+' | Where-Object { $_ -ne "" })
} else {
    $extraTokens = @(
        "--plannerv3", "--lexcurve2", "--nofocus", "--nofire",
        "--reachgrid", "--rgstride", "2", "--rgw", "0.50", "--rgpad", "1.5",
        "--valnet", $ModelPath, "--valnetstride", "2", "--valnetw", "1.0",
        "--valnetwall", "1.10", "--valnetalt", "0.60"
    )
}

$queue = New-Object System.Collections.Generic.Queue[int]
foreach ($s in $Seeds) { $queue.Enqueue([int]$s) }
$totalSeeds = $queue.Count
$slots = New-Object object[] $Workers
$results = New-Object System.Collections.Generic.List[object]
$swAll = [System.Diagnostics.Stopwatch]::StartNew()

try {
    while ($queue.Count -gt 0 -or @($slots | Where-Object { $null -ne $_ }).Count -gt 0) {
        for ($w = 0; $w -lt $Workers; $w++) {
            if ($null -eq $slots[$w] -and $queue.Count -gt 0) {
                $seed = $queue.Dequeue()
                $mask = $pCoreMasks[$w]
                $logPath = Join-Path $runDir ("{0}_s{1}.log" -f $Tag, $seed)

                $bootOut = & $FastBootExe --nokill --game $GameExe --difficulty 3 --cfg $CfgPath 2>&1
                $mPid = [regex]::Match(($bootOut | Out-String), "FASTBOOT_OK.*pid=(\d+)")
                if (-not $mPid.Success) { Write-Host "[W$w] FASTBOOT_FAIL s$seed"; continue }
                $gpid = [int]$mPid.Groups[1].Value
                $injOut = & $InjectExe $gpid $DllPath 2>&1
                if ($LASTEXITCODE -ne 0) {
                    Write-Host "[W$w] INJECT_FAIL s$seed"
                    Stop-Process -Id $gpid -Force -ErrorAction SilentlyContinue
                    continue
                }
                [Th07DemoNative.NativeHelper]::TuneProcess($gpid, $mask) | Out-Null

                $botArgs = @(
                    "--sandbox", "--sbxlag", "$Lag", "--sbxpresent", "$PresentEvery", "--pv3fast", "$Pv3Fast",
                    "--pid", "$gpid", "--frames", "900000", "--stopwhenfrozen", "2500",
                    "--p", "spawnVel=2", "--p", "wallClamp=1", "--p", "bottomMargin=90", "--p", "aimW=80",
                    "--skip", "1", "--fixseed", "$seed", "--seedat", "30", "--log", $logPath
                )
                if ($CurveStat -ne 0) { $botArgs += "--curvestat" }
                if ($PinMult -ne 0) { $botArgs += "--pinmult" }
                if (-not [string]::IsNullOrWhiteSpace($RecDir)) {
                    New-Item -ItemType Directory -Force -Path $RecDir | Out-Null
                    $botArgs += @("--recbin", (Join-Path $RecDir ("{0}_s{1}.trec" -f $Tag, $seed)), "--recstride", "$RecStride")
                }
                $botArgs += $extraTokens

                $swSlot = [System.Diagnostics.Stopwatch]::StartNew()
                $bproc = Start-Process -FilePath $BotExe -ArgumentList $botArgs -PassThru -NoNewWindow
                [Th07DemoNative.NativeHelper]::TuneProcess($bproc.Id, $mask) | Out-Null
                $slots[$w] = [PSCustomObject]@{ Seed = $seed; GamePid = $gpid; BotProc = $bproc; LogPath = $logPath; Sw = $swSlot }
                Write-Host ("[{0}] [W{1} mask=0x{2:X}] Started seed={3} gpid={4} bpid={5}" -f (Get-Date -Format "HH:mm:ss"), $w, $mask, $seed, $gpid, $bproc.Id)
            }
        }

        $anyDone = $false
        for ($w = 0; $w -lt $Workers; $w++) {
            $sl = $slots[$w]
            if ($null -eq $sl) { continue }
            $timedOut = $sl.Sw.Elapsed.TotalSeconds -ge $TimeoutSec
            if ($sl.BotProc.HasExited -or $timedOut) {
                $sl.Sw.Stop()
                try { if (-not $sl.BotProc.HasExited) { $sl.BotProc.Kill() } } catch {}
                try { Stop-Process -Id $sl.GamePid -Force -ErrorAction SilentlyContinue } catch {}
                Start-Sleep -Milliseconds 150
                $row = Parse-RunLog $sl.Seed $sl.LogPath $sl.Sw.Elapsed.TotalSeconds $timedOut
                $results.Add($row)
                $slots[$w] = $null
                $anyDone = $true
                Write-Host ("[{0}] [W{1}] DONE s{2}: {3} deaths={4} bombs={5}({6}/{7}) ics={8} rescue={9} fps={10} wall={11}s hot=[{12}]" -f
                    (Get-Date -Format "HH:mm:ss"), $w, $row.Seed, $row.Result, $row.Deaths, $row.BombsUsed, $row.Db1, $row.Db0, $row.ICS, $row.Rescue, $row.FPS, $row.WallS, $row.Hotspots)
            }
        }
        if (-not $anyDone) { Start-Sleep -Milliseconds 500 }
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
}

$swAll.Stop()
$nLnn = @($results | Where-Object { $_.Result -eq "LNN" }).Count
$nZero = @($results | Where-Object { $_.Cleared -and $_.Deaths -eq 0 }).Count
$totBombs = ($results | Measure-Object -Property BombsUsed -Sum).Sum
$postMd5 = (Get-FileHash -Algorithm MD5 -Path $GameExe).Hash.ToUpper()
Write-Host ("SUMMARY {0}: LNN={1}/{2} | 0-Death={3}/{2} | Bombs={4} | Wall={5:F1}s | POST_MD5={6} MATCH={7}" -f
    $Tag, $nLnn, $results.Count, $nZero, $totBombs, $swAll.Elapsed.TotalSeconds, $postMd5, ($postMd5 -eq $wantMd5))
if ($postMd5 -ne $wantMd5) { throw "PRISTINE_MD5_MISMATCH_POST!" }
