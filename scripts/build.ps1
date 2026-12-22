param(
    [switch]$BuildSandbox
)

$ErrorActionPreference = "Stop"
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$BinDir = Join-Path $RepoRoot "bin"
New-Item -ItemType Directory -Force -Path $BinDir | Out-Null

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "64-bit csc.exe not found at $csc"
}

Write-Host "[BUILD] RepoRoot = $RepoRoot"

# 1. Th07Bot.exe (Dual-Engine Neuro-Symbolic AI)
$botSrc = Get-ChildItem (Join-Path $RepoRoot "src\bot\*.cs") | Select-Object -ExpandProperty FullName
$botOut = Join-Path $BinDir "Th07Bot.exe"
Write-Host "[BUILD] Compiling Th07Bot.exe ($($botSrc.Count) sources)..."
& $csc /nologo /unsafe /optimize+ /target:exe /out:$botOut $botSrc
if ($LASTEXITCODE -ne 0) { throw "Failed to compile Th07Bot.exe" }

# 2. HindsightLabelerBasin.exe (offline multi-threaded forward viability basin labeler)
$lblSrc = @(
    (Join-Path $RepoRoot "src\training\HindsightLabelerBasin.cs"),
    (Join-Path $RepoRoot "src\bot\ValNetFeatures.cs")
)
$lblOut = Join-Path $BinDir "HindsightLabelerBasin.exe"
Write-Host "[BUILD] Compiling HindsightLabelerBasin.exe..."
& $csc /nologo /optimize+ /target:exe /out:$lblOut $lblSrc
if ($LASTEXITCODE -ne 0) { throw "Failed to compile HindsightLabelerBasin.exe" }

# 3. FastBoot.exe (deterministic menu launcher)
$fbOut = Join-Path $BinDir "FastBoot.exe"
Write-Host "[BUILD] Compiling FastBoot.exe..."
& $csc /nologo /optimize+ /target:exe /out:$fbOut (Join-Path $RepoRoot "src\sandbox\FastBoot.cs")
if ($LASTEXITCODE -ne 0) { throw "Failed to compile FastBoot.exe" }

# 4. DemoNative.dll (Win32 helper library)
$dnOut = Join-Path $BinDir "DemoNative.dll"
Write-Host "[BUILD] Compiling DemoNative.dll..."
& $csc /nologo /optimize+ /target:library /out:$dnOut (Join-Path $RepoRoot "src\demo\DemoNative.cs")
if ($LASTEXITCODE -ne 0) { throw "Failed to compile DemoNative.dll" }

# 5. AIBrainViewer.exe (live heatmap + 8-figure gallery)
$vwOut = Join-Path $BinDir "AIBrainViewer.exe"
Write-Host "[BUILD] Compiling AIBrainViewer.exe..."
& $csc /nologo /unsafe /optimize+ /target:winexe /r:System.Drawing.dll /r:System.Windows.Forms.dll /out:$vwOut `
    (Join-Path $RepoRoot "src\demo\AIBrainViewer.cs") `
    (Join-Path $RepoRoot "src\bot\ValNetFeatures.cs")
if ($LASTEXITCODE -ne 0) { throw "Failed to compile AIBrainViewer.exe" }

# 6. DemoControlPanel.exe (GUI control panel)
$cpOut = Join-Path $BinDir "DemoControlPanel.exe"
Write-Host "[BUILD] Compiling DemoControlPanel.exe..."
& $csc /nologo /optimize+ /target:winexe /r:System.Drawing.dll /r:System.Windows.Forms.dll /out:$cpOut `
    (Join-Path $RepoRoot "src\demo\DemoControlPanel.cs")
if ($LASTEXITCODE -ne 0) { throw "Failed to compile DemoControlPanel.exe" }

# 7. Optional: 32-bit x86 Sandbox DLL & injector via MSVC Build Tools
if ($BuildSandbox) {
    $vcvarsCandidates = @(
        "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars32.bat",
        "C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars32.bat",
        "C:\Program Files\Microsoft Visual Studio\2022\Professional\VC\Auxiliary\Build\vcvars32.bat",
        "C:\Program Files\Microsoft Visual Studio\2022\Enterprise\VC\Auxiliary\Build\vcvars32.bat"
    )
    $vcvars = $vcvarsCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $vcvars) {
        throw "vcvars32.bat not found. Install Visual Studio 2022 C++ Build Tools (x86) to build the sandbox."
    }
    $sbxDir = Join-Path $RepoRoot "src\sandbox"
    $dllOut = Join-Path $BinDir "Th07Sandbox.dll"
    $injOut = Join-Path $BinDir "SbxInject.exe"
    $dllObj = Join-Path $BinDir "Th07Sandbox.obj"
    $injObj = Join-Path $BinDir "SbxInject.obj"
    $dllLib = Join-Path $BinDir "Th07Sandbox.lib"
    $dllExp = Join-Path $BinDir "Th07Sandbox.exp"

    Write-Host "[BUILD] Compiling x86 Th07Sandbox.dll and SbxInject.exe via $vcvars..."
    $cmd = "call `"$vcvars`" >nul && cl /nologo /O2 /MT /EHsc /LD `"$sbxDir\Th07Sandbox.cpp`" /Fo`"$dllObj`" /link /OUT:`"$dllOut`" /IMPLIB:`"$dllLib`" user32.lib kernel32.lib && cl /nologo /O2 /MT /EHsc `"$sbxDir\SbxInject.cpp`" /Fo`"$injObj`" /link /OUT:`"$injOut`" kernel32.lib"
    cmd.exe /c $cmd
    if ($LASTEXITCODE -ne 0) { throw "Failed to compile x86 sandbox binaries" }
    Remove-Item -Force -ErrorAction SilentlyContinue $dllObj, $injObj, $dllLib, $dllExp
}

Write-Host "[BUILD] DONE. Outputs in $BinDir"
Get-ChildItem $BinDir | Select-Object Name, Length | Format-Table -AutoSize
