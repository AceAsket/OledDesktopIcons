$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root "dist"
New-Item -ItemType Directory -Force -Path $dist | Out-Null

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    Write-Error "Built-in .NET Framework 64-bit csc.exe not found at $csc"
    exit 1
}

$src = Join-Path $root "src\OledDesktopIcons.cs"
$ico = Join-Path $root "assets\app.ico"
$out = Join-Path $dist "OledDesktopIcons.exe"

& $csc /nologo /target:winexe /platform:x64 /optimize+ /win32icon:$ico /out:$out `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll $src

if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$sizeKB = [math]::Round((Get-Item $out).Length / 1KB, 1)
Write-Host "Built $out ($sizeKB KB)"
