$ErrorActionPreference = 'Stop'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$src = Join-Path $PSScriptRoot 'CpuNabiz.cs'
$ico = Join-Path $PSScriptRoot 'CpuNabiz.ico'
$out = Join-Path $PSScriptRoot 'CpuNabiz.exe'

& $csc /target:winexe /optimize+ /platform:x64 /win32icon:$ico /out:$out `
    /r:System.dll `
    /r:System.Core.dll `
    /r:System.Drawing.dll `
    /r:System.Windows.Forms.dll `
    /r:System.Web.Extensions.dll `
    $src

if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE"
}
Write-Host "Built successfully: $out ($((Get-Item $out).Length) bytes)"
