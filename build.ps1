$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    Write-Error "Compilador C# (.NET Framework 4.x) nao encontrado em $csc"
    exit 1
}

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$desktop = [Environment]::GetFolderPath("Desktop")
$outExe = Join-Path $desktop "HwGpuMonitor.exe"
$sources = Get-ChildItem -Path (Join-Path $root "src") -Filter "*.cs" -Recurse | ForEach-Object { $_.FullName }

& $csc `
    /nologo `
    /target:winexe `
    /platform:x64 `
    /optimize+ `
    /codepage:65001 `
    /utf8output `
    /r:System.Windows.Forms.dll `
    /r:System.Drawing.dll `
    /r:System.Web.Extensions.dll `
    /out:$outExe `
    $sources

if ($LASTEXITCODE -ne 0) {
    Write-Error "Falha na compilacao. Se o HwGpuMonitor.exe estiver aberto, feche-o antes de compilar."
    exit $LASTEXITCODE
}

Write-Host "Compilado com sucesso: $outExe" -ForegroundColor Green
