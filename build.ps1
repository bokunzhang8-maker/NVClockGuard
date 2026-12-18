$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path $csc)) {
    throw "C# compiler not found at $csc (.NET Framework 4.x is required)."
}

$icoPath = Join-Path $root 'assets\app.ico'
if (-not (Test-Path $icoPath)) {
    Write-Host 'Generating application icon...' -ForegroundColor Cyan
    & (Join-Path $root 'scripts\make-icon.ps1')
}

$srcCs = Join-Path $root 'src\NVClockGuard.cs'
$manifest = Join-Path $root 'src\app.manifest'
$outExe = Join-Path $root 'NVClockGuard.exe'

Write-Host 'Compiling NVClockGuard.exe (x64, zero external dependencies)...' -ForegroundColor Cyan
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 `
    /win32manifest:$manifest /win32icon:$icoPath `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    /out:$outExe $srcCs

if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

$sizeKb = (Get-Item $outExe).Length / 1KB
Write-Host ("Build succeeded: {0} ({1:N1} KB)" -f $outExe, $sizeKb) -ForegroundColor Green
