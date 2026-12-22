param(
    [string]$PythonExe = ""
)

$ErrorActionPreference = "Stop"
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$BinDir = Join-Path $RepoRoot "bin"
$BotExe = Join-Path $BinDir "Th07Bot.exe"

if (-not (Test-Path $BotExe)) {
    throw "Th07Bot.exe not found in $BinDir. Run scripts\build.ps1 first."
}

$failed = 0

Write-Host "=== [1/4] PhysicsTest (36/36 unit tests) ==="
$physOut = & $BotExe --physicstest 2>&1
$physText = ($physOut | Out-String)
Write-Host $physText.Trim()
if ($LASTEXITCODE -ne 0 -or $physText -notmatch "PASS=36\s+FAIL=0") {
    Write-Host "FAIL: PhysicsTest did not achieve PASS=36 FAIL=0" -ForegroundColor Red
    $failed++
}

Write-Host ""
Write-Host "=== [2/4] ValNet v2 & BCNet C# vs PyTorch Numerical Parity ==="
$vnOut = & $BotExe --valnettest (Join-Path $RepoRoot "models\valnet_v2_basin.bin") (Join-Path $RepoRoot "models\valnet_v2_basin_parity.bin") 2>&1
$vnText = ($vnOut | Out-String).Trim()
Write-Host $vnText
if ($LASTEXITCODE -ne 0 -or $vnText -notmatch "VALNETTEST PASS") { $failed++ }

$bcOut = & $BotExe --bctest (Join-Path $RepoRoot "models\bcnet_v1.bin") (Join-Path $RepoRoot "models\bcnet_v1_parity.bin") 2>&1
$bcText = ($bcOut | Out-String).Trim()
Write-Host $bcText
if ($LASTEXITCODE -ne 0 -or $bcText -notmatch "BCTEST PASS") { $failed++ }

Write-Host ""
Write-Host "=== [3/4] PowerShell AST Syntax Verification ==="
$psFiles = Get-ChildItem -Path $RepoRoot -Recurse -Filter "*.ps1"
foreach ($f in $psFiles) {
    $tokens = $null
    $errs = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$tokens, [ref]$errs)
    if ($errs -and $errs.Count -gt 0) {
        Write-Host ("  FAIL PS1: {0} ({1} errors)" -f $f.FullName, $errs.Count) -ForegroundColor Red
        foreach ($e in $errs) { Write-Host ("    Line {0}: {1}" -f $e.Extent.StartLineNumber, $e.Message) }
        $failed++
    } else {
        Write-Host ("  PASS PS1: {0}" -f $f.FullName.Substring($RepoRoot.Length + 1))
    }
}

Write-Host ""
Write-Host "=== [4/4] Python Syntax Verification (py_compile) ==="
if ([string]::IsNullOrWhiteSpace($PythonExe)) {
    if ($env:TH07_PYTHON -and (Test-Path $env:TH07_PYTHON)) { $PythonExe = $env:TH07_PYTHON }
    elseif (Get-Command python -ErrorAction SilentlyContinue) { $PythonExe = (Get-Command python).Source }
}
if ($PythonExe -and (Test-Path $PythonExe)) {
    $pyFiles = Get-ChildItem -Path $RepoRoot -Recurse -Filter "*.py" | Select-Object -ExpandProperty FullName
    & $PythonExe -m py_compile $pyFiles
    if ($LASTEXITCODE -ne 0) {
        Write-Host "  FAIL: py_compile failed" -ForegroundColor Red
        $failed++
    } else {
        foreach ($pf in $pyFiles) {
            Write-Host ("  PASS PY : {0}" -f $pf.Substring($RepoRoot.Length + 1))
        }
    }
} else {
    Write-Host "  SKIP: Python not found (pass -PythonExe <path> to enable py_compile)"
}

Write-Host ""
if ($failed -gt 0) {
    Write-Host "VERIFY FAILED (issues=$failed)" -ForegroundColor Red
    exit 1
}
Write-Host "VERIFY ALL PASSED (0 issues)" -ForegroundColor Green
